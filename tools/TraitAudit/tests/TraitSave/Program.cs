#nullable enable
using System.Collections;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using HarmonyLib;
using QING_Traits;
using RimWorld;
using Verse;

var root = Directory.GetParent(Path.GetFullPath(args.Single()))!.FullName;
AssemblyLoadContext.Default.Resolving += (context, name) =>
{
    var file = Path.Combine(root, name.Name + ".dll");
    return File.Exists(file) ? context.LoadFromAssemblyPath(file) : null;
};
// 避免入口方法 JIT 在注册依赖路径之前解析 Probe 的游戏类型字段。
Assembly.LoadFrom(Path.Combine(root, "Assembly-CSharp.dll"));
Assembly.GetExecutingAssembly().GetType("Probe", true)!
    .GetMethod("Run", BindingFlags.NonPublic | BindingFlags.Static)!.CreateDelegate<Action>()();

internal static partial class Probe
{
    internal static T Blank<T>() => (T)RuntimeHelpers.GetUninitializedObject(typeof(T));
    internal static TraitDef Adventurer = null!, Learner = null!;
    private static SkillDef mining = null!;
    private static readonly List<string> errors = [];
    private static readonly BindingFlags Fields = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
    internal static T Get<T>(object obj, string key) =>
        (T)obj.GetType().GetField(key, Fields)!.GetValue(obj)!;
    private static object? Call(object obj, string method, params object[] args) =>
        obj.GetType().GetMethod(method, Fields)!.Invoke(obj, args);
    private static void Check(bool ok, string why)
    {
        if (!ok) throw new InvalidDataException(why);
    }

    private static T Register<T>(string name) where T : Def, new()
    {
        var def = Blank<T>();
        def.defName = name;
        var db = (IDictionary)AccessTools.Field(typeof(DefDatabase<T>), "defsByName").GetValue(null)!;
        db[name] = def;
        return def;
    }

    // 仅隔离日志窗口、地图枚举和 DefOf 自动扫描，保留真实 Scribe 与组件初始化。
    private static bool LogEntry(string __0, MethodBase __originalMethod)
    {
        Console.Error.WriteLine(__0);
        if (__originalMethod.Name == "Error") errors.Add(__0);
        return false;
    }
    private static bool NoMaps(ref List<Pawn> __result) { __result = []; return false; }
    private static bool SkipEngineWork() => false;
    private static GameComponent_QuestTracker? worldTracker;
    private static bool ResolveWorld(ref GameComponent_QuestTracker? __result)
    {
        __result = worldTracker;
        return false;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static void Run()
    {
        DeepProfiler.enabled = false;
        var harmony = new Harmony("qing.tests.traitsave");
        HarmonyMethod Prefix(string name) => new(typeof(Probe), name);
        foreach (var level in new[] { "Warning", "Error" })
            harmony.Patch(AccessTools.Method(typeof(Log), level, [typeof(string)]), Prefix(nameof(LogEntry)));
        harmony.Patch(AccessTools.PropertyGetter(typeof(PawnsFinder),
            nameof(PawnsFinder.AllMapsCaravansAndTravellingTransporters_Alive_FreeColonists)), Prefix(nameof(NoMaps)));
        harmony.Patch(AccessTools.Method(typeof(DefOfHelper), "EnsureInitializedInCtor"), Prefix(nameof(SkipEngineWork)));
        // 让真实 LoadedGame 决定何时绑定个人记录，跳过无地图环境下的全殖民地扫描。
        harmony.Patch(AccessTools.Method(typeof(GameComponent_QuestTracker), "GetTracker"), Prefix(nameof(ResolveWorld)));
        foreach (var name in new[] { "InitializePlayingState", "ValidateAllConditionalHediffs", "RemoveUnclaimedRangeEffects" })
            harmony.Patch(AccessTools.Method(typeof(GameComponent_HediffExtension), name), Prefix(nameof(SkipEngineWork)));
        ScribeMetaHeaderUtility.modListChanged = true;
        var version = typeof(Pawn).Assembly.GetName().Version!;
        ScribeMetaHeaderUtility.loadedGameVersionMajor = version.Major;
        ScribeMetaHeaderUtility.loadedGameVersionMinor = version.Minor;
        Adventurer = QING_TraitsDefOf.QING_MXZ = Register<TraitDef>("QING_MXZ");
        Learner = Register<TraitDef>("QING_CLPT");
        mining = Register<SkillDef>("Mining");
        Register<SkillDef>("Construction");
        var cache = (IDictionary)AccessTools.Field(typeof(GenTypes), "typeCache").GetValue(null)!;
        var mod = typeof(CLPTPoolData).Assembly;
        Type[] types = [typeof(Hediff_PerfectCycle), typeof(TestPawn), typeof(TestCorpse), typeof(ThingOwner<Thing>), typeof(ThingOwner<Pawn>),
            typeof(CLPTPoolData), typeof(YWZShadowData), typeof(GameComponent_SDZ_Habit.Record),
            typeof(GameComponent_QING_CLPTManager), typeof(GameComponent_QING_YWZManager),
            typeof(GameComponent_SDZ_Habit), typeof(GameComponent_QuestTracker),
            ..new[] { "CycleRound", "CycleProgress", "CycleQueue", "StarArchives", "StarArchive", "StarSlot", "AdventurerProgress", "AdventurerHistoryEntry" }
                .Select(n => mod.GetType("QING_Traits." + n, true)!)];
        foreach (var t in types)
            foreach (var name in new[] { t.FullName, t.Name })
                cache[Activator.CreateInstance(cache.GetType().GetGenericArguments()[0], name, null)!] = t;

        foreach (var test in new (string Name, Action<string> Body)[] {
            ("重构记录", Cycles), ("个人记录", Personal), ("真身", p => Stars(p, false, false)),
            ("化身", p => Stars(p, true, false)), ("旧档真身", p => Stars(p, false, true)),
            ("旧档化身", p => Stars(p, true, true)) })
        {
            // 在可写的探针构建目录中隔离每个用例，不依赖启动脚本继承的系统临时目录权限。
            var path = Path.Combine(AppContext.BaseDirectory, $"trait-save-{Guid.NewGuid():N}.xml");
            try
            {
                Console.WriteLine("检查 " + test.Name);
                test.Body(path);
                Check(errors.Count == 0, string.Join(Environment.NewLine, errors));
            }
            finally { File.Delete(path); }
        }
        Console.WriteLine("PASS 六特性存读，含重构候选、属性结算、星录变身、换槽、迁移、化身缺失与真身唯一性");
    }
}

// 不加载地图、图形和角色全套组件。用最小实体参与原版深存、交叉引用与容器归属恢复。
internal sealed class TestPawn : Pawn
{
    public TestPawn()
    {
        def = Probe.Blank<ThingDef>();
        def.defName = "Human";
        health = Probe.Blank<Pawn_HealthTracker>();
        // 未运行构造器时枚举零值是 Dead，会导致星录拒绝换槽。
        AccessTools.Field(typeof(Pawn_HealthTracker), "healthState").SetValue(health, PawnHealthState.Mobile);
        story = Probe.Blank<Pawn_StoryTracker>();
        story.traits = new TraitSet(this);
        story.traits.allTraits.Add(new Trait { def = Probe.Adventurer });
        story.traits.allTraits.Add(new Trait { def = Probe.Learner });
    }
    public override void ExposeData() => Scribe_Values.Look(ref thingIDNumber, "id");
}

internal sealed class TestCorpse : Corpse
{
    public TestCorpse()
    {
        def = Probe.Blank<ThingDef>();
        def.defName = "Corpse";
    }
    public override void ExposeData()
    {
        Scribe_Values.Look(ref thingIDNumber, "id");
        Scribe_Deep.Look(ref innerContainer, "innerContainer", this);
    }
}
