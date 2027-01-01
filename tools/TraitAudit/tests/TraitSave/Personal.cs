#nullable enable
using System.Collections;
using QING_Traits;
using Verse;

internal static partial class Probe
{
    private static void Personal(string path)
    {
        File.WriteAllText(path, """
        <save>
          <quests><totalSuccessCount>17</totalSuccessCount><adventurers><li>
            <owner>Thing_Human526</owner><wins>7</wins><losses>2</losses><legacyWins>6</legacyWins>
            <history><li><name>Test</name><ticksAbs>2001</ticksAbs><success>True</success><promotion>rank1</promotion></li></history>
            <announced><li>rank1</li></announced>
          </li></adventurers></quests>
          <learning><QING_CLPTPools><keys><li>Thing_Human526</li></keys><values><li>
            <poolXp>17326.0859</poolXp><spentXp>33000</spentXp>
            <grantedDefs><li>Mining</li><li>Construction</li></grantedDefs>
            <grantedLevels><li>2</li><li>5</li></grantedLevels>
          </li></values></QING_CLPTPools></learning>
          <shadows><QING_YWZStates><keys><li>Thing_Human526</li></keys><values><li>
            <hasShadow>True</hasShadow><shadowMapId>9</shadowMapId><shadowCellX>41</shadowCellX>
            <shadowCellZ>72</shadowCellZ><shadowExpireTick>19000</shadowExpireTick>
            <fieldActive>True</fieldActive><fieldMapId>8</fieldMapId><fieldCellX>13</fieldCellX>
            <fieldCellZ>37</fieldCellZ><fieldExpireTick>17000</fieldExpireTick>
            <fieldStunGranted>True</fieldStunGranted><fieldStunPriorExpireTick>16000</fieldStunPriorExpireTick>
          </li></values></QING_YWZStates></shadows>
          <books><sdzHabitRecords><li><pawn>Thing_Human526</pawn><day>7</day>
            <readingToday>1234</readingToday><shortDays>2</shortDays></li>
            <li><pawn>Thing_Human123</pawn><day>8</day><readingToday>5300</readingToday><fedToday>True</fedToday></li>
          </sdzHabitRecords></books>
          <hero><id>526</id></hero><reader><id>123</id></reader>
        </save>
        """);
        for (int pass = 0; pass <= 2; pass++)
        {
            GameComponent_QuestTracker tracker = null!;
            GameComponent_QING_CLPTManager learning = null!;
            GameComponent_QING_YWZManager shadows = null!;
            GameComponent_SDZ_Habit books = null!;
            TestPawn hero = null!, reader = null!;
            void Look()
            {
                Scribe_Deep.Look(ref tracker, "quests", new object[] { null! });
                // 原版 World.FinalizeInit 在地图角色反序列化之前。
                if (Scribe.mode == LoadSaveMode.LoadingVars) tracker.FinalizeInit(true);
                Scribe_Deep.Look(ref learning, "learning");
                Scribe_Deep.Look(ref shadows, "shadows");
                Scribe_Deep.Look(ref books, "books", new object[] { null! });
                Scribe_Deep.Look(ref hero, "hero");
                Scribe_Deep.Look(ref reader, "reader");
            }
            Scribe.loader.InitLoading(path);
            Look();
            Scribe.loader.FinalizeLoading();
            worldTracker = tracker;
            new GameComponent_HediffExtension().LoadedGame();
            worldTracker = null;
            Check((bool)Call(tracker, "get_Ready")!, "LoadedGame 未完成冒险者初始化");
            learning.FinalizeInit();
            shadows.FinalizeInit();
            var record = Get<IDictionary>(tracker, "index")[hero]!;
            Check(tracker.TotalSuccessCount == 17 && Get<int>(record, "wins") == 7 &&
                Get<int>(record, "losses") == 2 && Get<int>(record, "legacyWins") == 6 &&
                Get<List<string>>(record, "announced").SequenceEqual(["rank1"]), "冒险者计数或晋升记录丢失");
            var entry = Get<IList>(record, "history").Cast<object>().Single();
            Check(Get<string>(entry, "name") == "Test" && Get<int>(entry, "ticksAbs") == 2001 &&
                Get<bool>(entry, "success") && Get<string>(entry, "promotion") == "rank1", "冒险手记丢失");
            var pool = (CLPTPoolData)Get<IDictionary>(learning, "pools")[hero]!;
            Check(pool.poolXp == 17326.0859f && pool.spentXp == 33000 && pool.TotalGrantedLevels == 7 &&
                pool.GetGranted(mining) == 2, "触类旁通经验或加点错误");
            var state = (YWZShadowData)Get<IDictionary>(shadows, "states")[hero]!;
            Check(state.hasShadow && state.shadowMapId == 9 && state.shadowCellX == 41 && state.shadowCellZ == 72 &&
                state.shadowExpireTick == 19000 && state.fieldActive && state.fieldMapId == 8 &&
                state.fieldCellX == 13 && state.fieldCellZ == 37 && state.fieldExpireTick == 17000 &&
                state.fieldStunGranted && state.fieldStunPriorExpireTick == 16000, "影武者残影或力场丢失");
            var index = Get<IDictionary>(books, "index");
            Check(index.Count == 2 && index[hero] is GameComponent_SDZ_Habit.Record
                { day: 7, readingToday: 1234, shortDays: 2, fedToday: false } &&
                index[reader] is GameComponent_SDZ_Habit.Record { day: 8, readingToday: 5300, fedToday: true },
                "嗜读者读书进度或角色归属错误");
            if (pass == 2) break;
            Scribe.saver.InitSaving(path, "save");
            Look();
            Scribe.saver.FinalizeSaving();
        }
    }
}
