#nullable enable
using System.Collections;
using System.Xml.Linq;
using Verse;

internal static partial class Probe
{
    private static void Stars(string path, bool transformed, bool legacy)
    {
        // 1 是真身，2 是当前化身，3 是保留槽，4/5/6 是临时槽（含一具尸体）。
        int active = transformed ? 2 : 1, inVault = transformed ? 1 : 2;
        var bodies = new XElement("innerList");
        foreach (var id in legacy ? new[] { 4, inVault } : [6, 3, 4, inVault, 5])
            bodies.Add(id == 4
                ? XElement.Parse("""<li Class="TestCorpse"><id>40</id><innerContainer><innerList><li Class="TestPawn"><id>4</id></li></innerList></innerContainer></li>""")
                : XElement.Parse($"""<li Class="TestPawn"><id>{id}</id></li>"""));
        static XElement Slot(string key, int id, int war, int life, int craft) =>
            new(key, new XElement("body", id == 4 ? "Thing_Corpse40" : "Thing_Human" + id),
                new XElement("war", war), new XElement("life", life), new XElement("craft", craft),
                new XElement("reconstructed", id != 4));
        var row = new XElement("li", new XElement("active", "Thing_Human" + active),
            new XElement("vault", bodies), new XElement("transformed", transformed),
            new XElement("points", 29), new XElement("meals", 120), new XElement("nextMeal", 40000),
            new XElement("wakeAt", transformed ? 0 : 31000));
        if (legacy)
            row.Add(XElement.Parse("<recent>Thing_Corpse40</recent>"), new XElement("war", 5),
                new XElement("life", 3), new XElement("craft", 1));
        else
            row.Add(new XElement("slotFormat", 1), Slot("current", inVault, 5, 3, 1),
                Slot("saved", 3, 2, 4, 3), new XElement("temporary",
                    Slot("li", 4, 0, 0, 0), Slot("li", 5, 1, 2, 3), Slot("li", 6, 2, 1, 0)));
        new XElement("save", new XElement("manager", new XAttribute("Class", "QING_Traits.StarArchives"),
            new XElement("qingStarArchives", row)), new XElement("activePawn", new XElement("id", active))).Save(path);

        for (int pass = 0; pass <= 2; pass++)
        {
            GameComponent manager = null!;
            TestPawn pawn = null!;
            void Look()
            {
                Scribe_Deep.Look(ref manager, "manager", new object[] { null! });
                Scribe_Deep.Look(ref pawn, "activePawn");
            }
            Scribe.loader.InitLoading(path);
            Look();
            Scribe.loader.FinalizeLoading();
            var archive = Get<IList>(manager, "records").Cast<object>().Single();
            Check(Call(manager, "FindRecord", pawn) == archive && Get<Pawn>(archive, "Active") == pawn &&
                pawn.thingIDNumber == active && Get<bool>(archive, "Transformed") == transformed, "星录持有者错误");
            Check(Get<int>(archive, "Points") == 29 && Get<int>(archive, "meals") == 120 &&
                Get<int>(archive, "NextMeal") == 40000 && Get<int>(archive, "WakeAt") == (transformed ? 0 : 31000),
                "噬星点、吞噬次数或冷却丢失");
            var vault = Get<ThingOwner<Thing>>(archive, "vault");
            var slots = Get<IList>(archive, "temporary");
            var current = Get<object>(archive, "current");
            var saved = Get<object>(archive, "saved");
            var used = new HashSet<Thing>();
            void Verify(object slot, int id, int war, int life, int craft, bool reconstructed)
            {
                var item = Get<Thing>(slot, "Item");
                Check(item != null && vault.Contains(item) && item.holdingOwner == vault && used.Add(item),
                    $"槽位 {id} 引用缺失、重复或不在仓库");
                Check(((Pawn)Call(slot, "get_Body")!).thingIDNumber == id &&
                    Get<int>(slot, "War") == war && Get<int>(slot, "Life") == life &&
                    Get<int>(slot, "Craft") == craft && Get<bool>(slot, "reconstructed") == reconstructed,
                    $"身体 {id} 或强化记录错位");
            }
            // 第一轮读回后调整保留槽，再做第二轮存读。变身期间应拒绝换掉真身。
            bool swapped = !legacy && pass == 2;
            bool promoted = swapped && !transformed;
            if (promoted) Verify(current, 5, 1, 2, 3, true);
            else Verify(current, inVault, 5, 3, 1, !legacy);
            Check(((Pawn)Call(archive, "get_Original")!).thingIDNumber == 1 &&
                ((Pawn)Call(archive, "get_Avatar")!).thingIDNumber == (promoted ? 5 : 2) &&
                (int)Call(archive, "get_AvailableUpgrades")! == 2, "变身关系或升级预算错误");
            Check(slots.Count == (legacy ? 1 : 3), "临时槽数量错误");
            Verify(slots[0]!, 4, 0, 0, 0, false);
            if (legacy)
                Check(Get<Thing?>(saved, "Item") == null, "旧档保留槽应为空");
            else
            {
                if (swapped)
                {
                    if (promoted) Verify(saved, 2, 5, 3, 1, true);
                    else Verify(saved, 5, 1, 2, 3, true);
                    Verify(slots[1]!, 3, 2, 4, 3, true);
                }
                else
                {
                    Verify(saved, 3, 2, 4, 3, true);
                    Verify(slots[1]!, 5, 1, 2, 3, true);
                }
                Verify(slots[2]!, 6, 2, 1, 0, true);
                Check(((Pawn)Call(archive, "get_Expiring")!).thingIDNumber == 6, "淘汰顺序错误");
            }
            Check(vault.Count == used.Count && !vault.Contains(pawn), "仓库出现孤立或重复身体");
            if (pass == 2) break;
            if (pass == 1 && !legacy)
            {
                Call(archive, "Preserve", slots[1]!);
                Check(Get<object>(archive, "saved") != saved, "临时槽未移入保留槽");
                Call(archive, "Promote", Get<object>(archive, "saved"));
                Check((Get<object>(archive, "current") == current) == transformed, "化身切换限制异常");
            }
            Scribe.saver.InitSaving(path, "save");
            Look();
            Scribe.saver.FinalizeSaving();
            var xml = XElement.Load(path);
            Check(xml.Descendants("slotFormat").Single().Value == "1" && !xml.Descendants("recent").Any(),
                "未切换为新版槽位格式");
        }
        if (transformed && !legacy) MissingAvatar(path);
    }

    // active 引用破损时，优先找回仍然存在的化身。删去化身实体后才走真身回归。
    private static void MissingAvatar(string path)
    {
        var xml = XElement.Load(path);
        Check((int?)xml.Descendants("activeId").Single() == 2, "变身存档未保存化身编号");
        xml.Descendants("active").Single().Value = "null";
        GameComponent manager = null!;
        TestPawn outside = null!;
        object Read(bool hasOutside)
        {
            manager = null!;
            outside = null!;
            Scribe.loader.InitLoading(path);
            Scribe_Deep.Look(ref manager, "manager", new object[] { null! });
            if (hasOutside) Scribe_Deep.Look(ref outside, "activePawn");
            Scribe.loader.FinalizeLoading();
            var archive = Get<IList>(manager, "records").Cast<object>().Single();
            var vault = Get<ThingOwner<Thing>>(archive, "vault");
            Check(Get<int>(archive, "Points") == 29 && Get<int>(archive, "meals") == 120 &&
                Get<int>(archive, "NextMeal") == 40000, "恢复期间星录进度丢失");
            var temp = Get<IList>(archive, "temporary");
            var saved = Get<object>(archive, "saved");
            Check(temp.Count == 3 && Get<int>(saved, "Life") == 2 &&
                Get<int>(temp[1]!, "Craft") == 3, "保留槽或临时强化丢失");
            var items = new[] { saved, temp[0]!, temp[1]!, temp[2]! }.Select(slot => Get<Thing>(slot, "Item")).ToArray();
            Check(items.Select(item => item.thingIDNumber).SequenceEqual([5, 40, 3, 6]) &&
                items.All(item => vault.Contains(item) && item.holdingOwner == vault), "其他身体错位或脱离仓库");
            return archive;
        }
        void Save(bool includePawn)
        {
            Scribe.saver.InitSaving(path, "save");
            Scribe_Deep.Look(ref manager, "manager", new object[] { null! });
            if (includePawn) Scribe_Deep.Look(ref outside, "activePawn");
            Scribe.saver.FinalizeSaving();
            var saved = XElement.Load(path);
            Check(saved.Descendants("id").Count(x => x.Value == "1") == 1, "真身重复保存或丢失");
        }
        xml.Save(path);
        var record = Read(true);
        Check(Get<Pawn>(record, "Active") == outside && outside.thingIDNumber == 2 &&
            Get<bool>(record, "Transformed"), "化身仍在时未按编号重新绑定");
        xml.Element("activePawn")!.Remove();
        xml.Save(path);
        record = Read(false);
        Check(Get<Pawn?>(record, "Active") == null, "找不到化身时误认了其他身体");
        Call(record, "RecoverMissingAvatar", 1000); // 独立进程没有家园地图
        Save(false);
        record = Read(false);
        Check(Get<int>(record, "activeId") == 2, "等待期间丢失化身编号");

        // 损坏的备用编号误指仓库真身时，既不能把它绑定成化身，也不能尝试生成。
        xml.Descendants("activeId").Single().Value = "1";
        xml.Save(path);
        record = Read(false);
        int attempts = 0;
        Call(record, "ReturnFromMissingAvatar", (Action<Pawn>)(_ => attempts++), 1200);
        Check(attempts == 0 && Get<Pawn?>(record, "Active") == null &&
            Get<ThingOwner<Thing>>(record, "vault").Count == 5, "编号冲突时仍交出了真身");

        // 旧版没有 activeId。无论等待、生成失败还是读档重试，不能丢失真身。
        xml.Descendants("activeId").Remove();
        xml.Save(path);
        record = Read(false);
        var original = (TestPawn)Call(record, "get_Original")!;
        var vault = Get<ThingOwner<Thing>>(record, "vault");
        Check(original.thingIDNumber == 1 && vault.Count == 5 && vault.Contains(original), "待恢复真身不在仓库");
        // ThingOwner.NotifyAdded 会遍历 Find.Maps 清除指定操作，空地图列表仍需实际存在。
        var game = Blank<Game>();
        HarmonyLib.AccessTools.Field(typeof(Game), "maps").SetValue(game, new List<Map>());
        var gameField = HarmonyLib.AccessTools.Field(typeof(Current), "gameInt");
        void Return(Action<Pawn> place)
        {
            var previous = Current.Game;
            gameField.SetValue(null, game);
            try { Call(record, "ReturnFromMissingAvatar", place, 1200); }
            finally { gameField.SetValue(null, previous); }
        }
        Return(p => { attempts++; Check(p == original && p.holdingOwner == null, "未交出原真身"); });
        Check(attempts == 1 && vault.Count == 5 && original.holdingOwner == vault &&
            Get<bool>(record, "Transformed"), "放置失败后真身未回仓");
        // 用另一个实际容器代表接收方。重复请求不得再次交出真身。
        var destination = new ThingOwner<Thing>((IThingHolder)record);
        Return(p => { attempts++; Check(p == original && destination.TryAdd(p, false), "真身交付失败"); });
        Return(_ => attempts++);
        Check(attempts == 2 && destination.Count == 1 && vault.Count == 4 && !vault.Contains(original) &&
            Call(manager, "FindRecord", original) == record, "恢复重复执行或归属异常");
        Check(destination.Remove(original), "测试接收方未持有真身");
        outside = original;
        for (int round = 0; round < 2; round++)
        {
            Save(true);
            record = Read(true);
            Check(Get<Pawn>(record, "Active") == outside && outside.thingIDNumber == 1 &&
                !Get<bool>(record, "Transformed") && Get<ThingOwner<Thing>>(record, "vault").Count == 4 &&
                Call(record, "get_Avatar") == null && (int)Call(record, "get_Total")! == 0 &&
                Get<int>(record, "WakeAt") == 1200 + 10 * RimWorld.GenDate.TicksPerDay,
                "回归后真身、破碎槽或沉寂期限错误");
            Return(_ => attempts++);
            Check(attempts == 2, "重载后重复回归");
        }
        Console.WriteLine("星录：化身重绑、编号冲突保护、无家园等待、回仓重试、唯一真身及回归后两轮存读通过");
    }
}
