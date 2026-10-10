using HarmonyLib;
using RimWorld;
using Verse;
using QING_Traits.PatchSystem;

namespace QING_Traits
{
    /// <summary>
    /// Harmony补丁：监听「词条研究」(QING_EntryResearch) 完成事件，
    /// 研究完成后通过空投仓向殖民地发放一本「青的更多特性说明书」。
    /// 
    /// 因为科技研究无法退回，所以只需监听一次 FinishProject 调用即可避免重复发放。
    /// </summary>
    [HarmonyPatch(typeof(ResearchManager), nameof(ResearchManager.FinishProject))]
    [QingPatchOwner("Event")]
    internal static class Patch_研究完成发放说明书
    {
        /// <summary>
        /// 后置补丁：在科技完成时检测是否为目标科技，是则空投说明书
        /// </summary>
        [HarmonyPostfix]
        private static void FinishProject_Postfix(ResearchProjectDef proj)
        {
            // 防御性检查：只处理词条研究
            if (proj == null || proj.defName != "QING_EntryResearch")
                return;

            try
            {
                // 获取当前活动地图（玩家所在的殖民地地图）
                Map map = Find.CurrentMap;
                if (map == null)
                {
                    LogUtil.Warning("[QING_Traits] 无法获取当前地图，跳过说明书空投");
                    return;
                }

                // 创建说明书物品
                ThingDef bookDef = ThingDef.Named("QING_GlossaryBook");
                if (bookDef == null)
                {
                    LogUtil.Error("[QING_Traits] 找不到说明书物品定义: QING_GlossaryBook");
                    return;
                }

                Thing book = ThingMaker.MakeThing(bookDef);
                if (book == null)
                {
                    LogUtil.Error("[QING_Traits] 创建说明书物品失败");
                    return;
                }

                // 寻找一个安全的空投位置（使用贸易降落点逻辑）
                IntVec3 dropCell = DropCellFinder.TradeDropSpot(map);

                // 组装空投舱信息
                ActiveTransporterInfo dropInfo = new ActiveTransporterInfo();
                dropInfo.innerContainer.TryAdd(book);
                dropInfo.leaveSlag = false;              // 不留残渣，干净降落
                dropInfo.openDelay = 180;                 // 3秒后自动打开（默认110=~2秒）

                // 执行空投
                DropPodUtility.MakeDropPodAt(dropCell, map, dropInfo);

                // 发送全殖民地通知消息
                Messages.Message(
                    "QING_EntryResearch.BookDropped".Translate(),
                    book,
                    MessageTypeDefOf.PositiveEvent
                );
            }
            catch (System.Exception ex)
            {
                LogUtil.Error($"[QING_Traits] 研究完成发放说明书失败: {ex.Message}\n{ex.StackTrace}");
            }
        }
    }
}
