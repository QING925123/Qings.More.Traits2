#nullable enable
using System.Collections;
using HarmonyLib;
using QING_Traits;
using RimWorld;
using Verse;

internal static partial class Probe
{
    private static void Cycles(string path)
    {
        CycleDefs.QING_PerfectCycle = Register<HediffDef>("QING_PerfectCycle");
        CycleDefs.QING_WholePerson = Register<HediffDef>("QING_WholePerson");
        CycleDefs.QING_CYJC = Register<TraitDef>("QING_CYJC");
        CycleDefs.QING_PerfectCycle.comps = [new HediffCompProperties_TraitSource()];
        var type = typeof(Hediff_PerfectCycle);
        var rewards = type.Assembly.GetType("QING_Traits.CycleReward", true)!;
        var roll = AccessTools.Method(rewards, "Roll");
        var roundType = type.Assembly.GetType("QING_Traits.CycleRound", true)!;
        string[] modules = ["Rest", "Food", "Comfort", "Indoors", "Outdoors", "Joy", "Beauty"];
        string[] picks = ["WorkSpeedGlobal", "WorkSpeedGlobal", "WorkSpeedGlobal", "WorkSpeedGlobal",
            "Hunger", "Manipulation", "Armor"];
        var state = new Hediff_PerfectCycle { def = CycleDefs.QING_PerfectCycle };
        var progress = Get<object>(state, "progress");
        var rounds = Get<IList>(progress, "Rounds");
        AccessTools.Field(progress.GetType(), "ReadyTick").SetValue(progress, 300012);
        for (int i = 0; i < 7; i++)
        {
            var obj = Activator.CreateInstance(roundType)!;
            AccessTools.Field(roundType, "Module").SetValue(obj, modules[i]);
            AccessTools.Field(roundType, "Options").SetValue(obj, new List<string> { picks[i], "MoveSpeed", "MeleeHitChance" });
            if (i < 6) AccessTools.Field(roundType, "Choice").SetValue(obj, picks[i]);
            rounds.Add(obj);
        }
        Check(state.CurStage == null, "未升变时不应激活加成");
        Register<StatDef>("WorkSpeedGlobal");
        Register<StatDef>("ArmorRating_Sharp");
        Register<StatDef>("ArmorRating_Blunt");
        Register<PawnCapacityDef>("Manipulation");
        // 用旧版内嵌字段制备存档；依次验证正常存盘、卸下特性存盘与重挂。
        var queueType = type.Assembly.GetType("QING_Traits.CycleQueue", true)!;
        var originalGame = Current.Game;
        var owner = new TestPawn { thingIDNumber = 721 };
        var other = new TestPawn { thingIDNumber = 722 };
        GameComponent queue = null!;
        void FreshGame()
        {
            var game = Blank<Game>();
            queue = (GameComponent)Activator.CreateInstance(queueType, game)!;
            game.components = [queue];
            Current.Game = game;
        }
        FreshGame();
        Scribe.saver.InitSaving(path, "save");
        Scribe_Deep.Look(ref owner, "owner");
        state.def = CycleDefs.QING_WholePerson;
        Scribe_Deep.Look(ref state, "cycle");
        Scribe.saver.FinalizeSaving();
        File.WriteAllText(path, File.ReadAllText(path).Replace("QING_WholePerson", "QING_PerfectCycle"));
        for (int pass = 0; pass < 3; pass++)
        {
            FreshGame();
            owner = null!;
            state = null!;
            Scribe.loader.InitLoading(path);
            Scribe_Deep.Look(ref owner, "owner");
            if (pass < 2)
            {
                Scribe_Deep.Look(ref state, "cycle");
                state.pawn = owner;
            }
            if (pass > 0)
            {
                queue = null!;
                Scribe_Deep.Look(ref queue, "queue", Current.Game);
                Current.Game.components = [queue];
            }
            Scribe.loader.FinalizeLoading();
            if (pass < 2)
                Check(state.TryGetComp<HediffComp_TraitSource>()?.sourcePawn == owner, "旧档来源未恢复");
            else
            {
                state = new Hediff_PerfectCycle { def = CycleDefs.QING_PerfectCycle, pawn = owner };
                Call(state, "BindProgress");
            }
            progress = Get<object>(state, "progress");
            Check(ReferenceEquals(Call(queue, "FindHistory", owner), progress) &&
                  Call(queue, "FindHistory", other) == null, "记录归属错误");
            rounds = Get<IList>(progress, "Rounds");
            Check(rounds.Count == 7 && Get<int>(progress, "ReadyTick") == 300012, "重构次数或冷却丢失");
            for (int i = 0; i < 7; i++)
            {
                var obj = rounds[i]!;
                Check(Get<string>(obj, "Module") == modules[i] &&
                      Get<List<string>>(obj, "Options").First() == picks[i] &&
                      Get<string?>(obj, "Choice") == (i == 6 ? null : picks[i]), "候选或选择丢失");
            }
            if (pass == 0)
            {
                for (int i = 0; i < 100; i++)
                {
                    var offered = (List<string>)roll.Invoke(null, [rounds, true])!;
                    Check(offered.Distinct().Count() == 3 && !offered.Contains("WorkSpeedGlobal") && !offered.Contains("QING_SkillForgetRateFactor"), "候选重复或越限");
                }
            }
            if (pass < 2)
            {
                Scribe.saver.InitSaving(path, "save");
                Scribe_Deep.Look(ref owner, "owner");
                if (pass == 0) Scribe_Deep.Look(ref state, "cycle");
                Scribe_Deep.Look(ref queue, "queue", Current.Game);
                Scribe.saver.FinalizeSaving();
            }
        }
        Check((bool)Call(progress, "Choose", 6, "Armor")! &&
              !(bool)Call(progress, "Choose", 6, "MoveSpeed")!, "旧信丢失或重复结算");
        state.def = CycleDefs.QING_WholePerson;
        Call(queue, "Forget", owner);
        Check(Call(queue, "FindHistory", owner) == null, "最终状态未与循环记录分离");
        Scribe.saver.InitSaving(path, "save");
        Scribe_Deep.Look(ref state, "cycle");
        Scribe.saver.FinalizeSaving();
        state = null!;
        Scribe.loader.InitLoading(path);
        Scribe_Deep.Look(ref state, "cycle");
        Scribe.loader.FinalizeLoading();
        Current.Game = originalGame;
        var stage = state.CurStage ?? throw new InvalidDataException("完整的人未激活");
        Check(stage.statOffsets.Count == 3 && stage.statOffsets.Single(x => x.stat.defName == "WorkSpeedGlobal").value == .6f &&
              stage.capMods.Single().offset == .075f && stage.hungerRateFactorOffset == -.15f,
              "升变叠加、能力或饥饿倍率不符");
    }
}
