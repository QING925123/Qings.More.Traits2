using HarmonyLib;
using RimWorld;
using System.Collections.Generic;
using System.Linq;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 肉仆双生妊娠补丁 - 肉仆特性的小人每次分娩时额外生成一个胎儿
    /// 通过拦截PregnancyUtility.ApplyBirthOutcome方法，在分娩完成后触发第二次分娩
    /// </summary>
    [HarmonyPatch(typeof(PregnancyUtility), "ApplyBirthOutcome")]
    public static class Patch_肉仆双生妊娠
    {
        // 使用HashSet来跟踪正在处理的分娩者，避免递归和重复触发
        // 使用Pawn的ThingID作为唯一标识
        private static readonly HashSet<string> processingPawns = [];

        /// <summary>
        /// 分娩后的处理 - 如果有肉仆特性，则生成额外胎儿
        /// </summary>
        /// <param name="outcome">分娩结果可能性</param>
        /// <param name="quality">分娩质量</param>
        /// <param name="ritual">仪式实例</param>
        /// <param name="genes">基因列表</param>
        /// <param name="geneticMother">基因母亲</param>
        /// <param name="birtherThing">分娩者（可能是代孕母亲）</param>
        /// <param name="father">父亲</param>
        /// <param name="doctor">医生</param>
        /// <param name="lordJobRitual">仪式任务</param>
        /// <param name="assignments">角色分配</param>
        [HarmonyPostfix]
        public static void Postfix(
            RitualOutcomePossibility outcome,
            float quality,
            Precept_Ritual ritual,
            List<GeneDef> genes,
            Pawn geneticMother,
            Thing birtherThing,
            Pawn father = null,
            Pawn doctor = null,
            LordJob_Ritual lordJobRitual = null,
            RitualRoleAssignments assignments = null)
        {
            // 检查分娩者是否有效
            if (birtherThing is not Pawn birther)
                return;

            // 检查是否有肉仆特性 - 使用安全查找方式（肉仆特性依赖Biotech DLC）
            if (birther?.story?.traits?.HasTrait(DefDatabase<TraitDef>.GetNamedSilentFail("QING_RP")) != true)
                return;

            // 获取分娩者的唯一标识
            string pawnId = birther.ThingID;

            // 检查是否已经在处理中（防止递归和重复触发）
            if (processingPawns.Contains(pawnId))
            {
                LogUtil.Message($"[QING_Traits] 肉仆双生妊娠 - {birther.LabelShort} 已经在处理中，跳过");
                return;
            }

            try
            {
                // 标记为处理中
                processingPawns.Add(pawnId);

                LogUtil.Message($"[QING_Traits] 肉仆双生妊娠触发 - {birther.LabelShort} 正在生下额外的胎儿");

                // 获取当前孩子数量，用于验证
                int childCountBefore = geneticMother.relations.Children.Count();

                // 直接执行第二次分娩（不使用延迟执行，避免时序问题）
                // 再次调用ApplyBirthOutcome生成第二个孩子
                PregnancyUtility.ApplyBirthOutcome(
                    outcome,
                    quality,
                    ritual,
                    genes,
                    geneticMother,
                    birtherThing,
                    father,
                    doctor,
                    lordJobRitual,
                    assignments
                );

                // 验证第二个孩子是否成功生成
                int childCountAfter = geneticMother.relations.Children.Count();
                if (childCountAfter > childCountBefore)
                {
                    Pawn secondChild = geneticMother.relations.Children.LastOrDefault();
                    if (secondChild != null)
                    {
                        LogUtil.Message($"[QING_Traits] 肉仆双生妊娠成功 - 第二个孩子 {secondChild.LabelShort} 出生，母亲 {geneticMother.LabelShort} 现在有 {childCountAfter} 个孩子");
                    }
                }
                else
                {
                    LogUtil.Warning($"[QING_Traits] 肉仆双生妊娠 - 未能检测到第二个孩子出生");
                }
            }
            catch (System.Exception ex)
            {
                LogUtil.Error($"[QING_Traits] 肉仆双生妊娠处理出错: {ex}");
            }
            finally
            {
                // 移除处理标记
                processingPawns.Remove(pawnId);
            }
        }
    }
}
