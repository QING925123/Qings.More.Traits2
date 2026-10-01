using RimWorld;
using Verse;

namespace QING_Storytellers
{
    /// <summary>
    /// 清明叙事者模块的静态初始化入口（[StaticConstructorOnStartup]，游戏启动时执行一次）。
    /// </summary>
    /// <remarks>
    /// 【历史与现状说明 —— 优化核查后改写，2026】
    /// 本类原先的静态构造函数里调用了：
    ///     Scribe.scribeLoader.crossRefLoader.RegisterTypeMigrationHook(
    ///         typeof(QING_Traits.Storytellers.GameComponent_QingMing), typeof(GameComponent_QingMing));
    ///     Scribe.scribeLoader.crossRefLoader.RegisterTypeMigrationHook(
    ///         typeof(QING_Traits.Storytellers.DebugKeyHandler), typeof(DebugKeyHandler));
    /// 其意图是把旧存档中 QING_Traits.Storytellers 命名空间下的类型迁移到当前命名空间 QING_Storytellers。
    ///
    /// 经逐项核对 RimWorld 1.6 源码后确认这段代码既无法编译、也不可能有运行期效果：
    ///   1. Verse/Scribe.cs 的公开成员只有 saver / loader / mode，**没有 scribeLoader** 这个字段；
    ///   2. Verse/ScribeLoader.cs 中持有 CrossRefHandler 的字段名是 crossRefs，**不是 crossRefLoader**；
    ///   3. Verse/CrossRefHandler.cs 只提供 RegisterForCrossRefResolve / ResolveAllCrossReferences /
    ///      TakeResolvedRef / TakeResolvedRefList / Clear，并不存在 RegisterTypeMigrationHook；
    ///      对全部源码搜索 MigrationHook、RenameNode、LegacyName、migration 均无命中
    ///      —— 1.6 没有公开的「类型名迁移钩子」机制。
    ///   4. QING_Traits.Storytellers 命名空间在本工程与主工程中都不存在（当前是 QING_Storytellers）。
    /// 故原调用已注释保留在下方，作为设计记录；存档兼容不再依赖它。
    ///
    /// 将来若确实需要兼容旧存档，可行思路（均需另行核实后再实现）：
    ///   A. 在旧命名空间（QING_Traits.Storytellers）下保留同名空壳类型——前提是旧类型仍存在于某个被引用的程序集里；
    ///   B. 用 Harmony 补丁挂在 Verse.ScribeLoader.InitLoading 之后、FinalizeLoading 之前，
    ///      直接改写内存中存档 XML 的类型节点名，把旧命名空间替换成新命名空间；
    ///   C. 为玩家提供存档修复工具，对 .rws 做纯文本替换（最笨但最稳）。
    /// </remarks>
    [StaticConstructorOnStartup]
    public static class QingMingMod
    {
        static QingMingMod()
        {
            // 当前无需任何启动期初始化动作。
            // 保留静态构造函数，是为了将来能在这里接入存档迁移逻辑（见类型注释中的方案 A / B / C）。
            //
            // 原代码（已失效，仅作记录）：
            // Scribe.scribeLoader.crossRefLoader.RegisterTypeMigrationHook(
            //     typeof(QING_Traits.Storytellers.GameComponent_QingMing), typeof(GameComponent_QingMing));
            // Scribe.scribeLoader.crossRefLoader.RegisterTypeMigrationHook(
            //     typeof(QING_Traits.Storytellers.DebugKeyHandler), typeof(DebugKeyHandler));
        }
    }
}
