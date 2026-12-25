using System;
using RimWorld;
using Verse;
using Verse.AI;

namespace QING_Traits
{
    /// <summary>
    /// 索引型基因库「升级施工」工作派发器
    /// 工作类型：建造（Construction）
    /// 派发两种任务（每次只派发一种，完成后再扫描下一次，天然支持多趟搬运与打断恢复）：
    ///   1. 材料未交齐 → 搬一种仍缺的材料到建筑（不要求建造技能，谁都能搬）；
    ///   2. 材料已交齐 → 技能达标的建造工到建筑相邻格执行施工读条。
    /// </summary>
    public class WorkGiver_UpgradeIndexGeneBank : WorkGiver_Scanner
    {
        #region 扫描配置

        public override ThingRequest PotentialWorkThingRequest =>
            ThingRequest.ForDef(ThingDef.Named("QING_IndexGeneBank"));

        /// <summary>建筑 8x4 不可通行，已移除操作点：小人站在任意相邻格即可搬运/施工</summary>
        public override PathEndMode PathEndMode => PathEndMode.Touch;

        public override bool Prioritized => true;

        #endregion

        #region 任务前置判断

        public override bool HasJobOnThing(Pawn pawn, Thing t, bool forced = false)
        {
            // 统一校验建筑状态
            Comp_QING_IndexGeneBank comp = GetValidComp(t);
            if (comp == null)
            {
                return false;
            }

            // 禁止、可达性与预约检查
            // 注意：建筑已移除操作点，可达性判定同步改为 Touch（任意相邻格）。
            // 无操作点建筑的 InteractionCell 不会返回 Invalid，而是由原版按环序推算出某一个相邻格；
            // 若只用 InteractionCell，可能落到墙后死角，所以这里坚持用 Touch。
            if (t.IsForbidden(pawn) ||
                !pawn.CanReserveAndReach(t, PathEndMode.Touch, pawn.NormalMaxDanger()))
            {
                return false;
            }

            // 正在被拆除时不再升级
            DesignationManager dm = pawn.Map.designationManager;
            if (dm.DesignationOn(t, DesignationDefOf.Deconstruct) != null)
            {
                return false;
            }

            // 情况 1：仍有可搬运的材料 → 任何建造工都可以搬
            if (FindNextMaterial(pawn, comp) != null)
            {
                return true;
            }

            // 情况 2：材料已交齐 → 只有建造技能达标者才能施工
            if (comp.AllMaterialsDelivered() && HasRequiredConstructionSkill(pawn, comp))
            {
                return true;
            }

            return false;
        }

        #endregion

        #region 创建任务

        public override Job JobOnThing(Pawn pawn, Thing t, bool forced = false)
        {
            Comp_QING_IndexGeneBank comp = GetValidComp(t);
            if (comp == null)
            {
                return null;
            }

            // 优先派发搬料任务：TargetA=建筑, TargetB=材料堆
            Thing material = FindNextMaterial(pawn, comp);
            if (material != null)
            {
                Job haulJob = JobMaker.MakeJob(
                    DefDatabase<JobDef>.GetNamed("QING_UpgradeIndexGeneBank"),
                    t, material);
                // 只拿本次还需要的数量，避免一次扛走多余材料
                haulJob.count = Math.Min(material.stackCount, comp.StillNeed(material.def));
                return haulJob;
            }

            // 材料交齐且技能达标 → 纯施工任务：只有 TargetA
            if (comp.AllMaterialsDelivered() && HasRequiredConstructionSkill(pawn, comp))
            {
                return JobMaker.MakeJob(
                    DefDatabase<JobDef>.GetNamed("QING_UpgradeIndexGeneBank"),
                    t);
            }

            return null;
        }

        #endregion

        #region 辅助方法

        /// <summary>取得通过全部状态校验的升级组件，否则返回 null</summary>
        private static Comp_QING_IndexGeneBank GetValidComp(Thing t)
        {
            if (t is not Building_QING_IndexGeneBank bank || !bank.Spawned)
            {
                return null;
            }
            Comp_QING_IndexGeneBank comp = bank.UpgradeComp;
            if (comp == null || comp.IsMaxLevel || !comp.HasUpgradeOrder)
            {
                return null;
            }
            return comp;
        }

        /// <summary>小人建造技能是否达到本次升级要求</summary>
        private static bool HasRequiredConstructionSkill(Pawn pawn, Comp_QING_IndexGeneBank comp)
        {
            QING_IndexGeneBankUpgrade next = comp.NextUpgrade;
            if (next == null)
            {
                return false;
            }
            SkillRecord skill = pawn.skills?.GetSkill(SkillDefOf.Construction);
            return skill != null && skill.Level >= next.constructionSkill;
        }

        /// <summary>
        /// 按升级材料表顺序，找到第一种「仍需交付且地图上存在可搬运堆」的材料
        /// </summary>
        private static Thing FindNextMaterial(Pawn pawn, Comp_QING_IndexGeneBank comp)
        {
            if (comp.NextUpgrade?.cost == null)
            {
                return null;
            }

            foreach (ThingDefCountClass req in comp.NextUpgrade.cost)
            {
                if (req.thingDef == null || comp.StillNeed(req.thingDef) <= 0)
                {
                    continue;
                }

                Thing found = GenClosest.ClosestThingReachable(
                    pawn.Position,
                    pawn.Map,
                    ThingRequest.ForDef(req.thingDef),
                    PathEndMode.ClosestTouch,
                    TraverseParms.For(pawn),
                    9999f,
                    x =>
                    {
                        // 只取地图上散落、未禁止且可预约的材料堆（容器内的物品不会进入该搜索）
                        if (!x.Spawned || x.IsForbidden(pawn.Faction))
                        {
                            return false;
                        }
                        return pawn.CanReserve(x);
                    });

                if (found != null)
                {
                    return found;
                }
            }

            return null;
        }

        #endregion
    }
}
