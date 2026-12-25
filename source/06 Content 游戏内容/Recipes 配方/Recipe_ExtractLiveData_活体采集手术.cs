using System.Collections.Generic;
using RimWorld;
using Verse;

namespace QING_Traits.Recipes
{
    /// <summary>
    /// 活体数据采集手术的RecipeWorker
    /// 对活体角色执行致命数据提取手术，获得15点特性修饰数据
    /// </summary>
    public class QING_Recipe_ExtractLiveData : Recipe_Surgery
    {
        // 翻译Key：QING_ExtractLiveData_Success - 成功采集活体数据
        // English: Successfully extracted live data from {0}, obtained 15 trait modification data.
        
        // 翻译Key：QING_ExtractLiveData_Failed - 手术失败
        // English: Failed to extract live data from {0}, the subject survived but suffered severe damage.

        /// <summary>
        /// 检查该手术是否可以在指定目标上执行
        /// 只能对活着的类人生物执行
        /// </summary>
        public override bool AvailableOnNow(Thing thing, BodyPartRecord part = null)
        {
            if (thing is not Pawn pawn)
            {
                return false;
            }
            // 只能对活着的类人生物执行
            if (!pawn.RaceProps.Humanlike || pawn.Dead)
            {
                return false;
            }
            return base.AvailableOnNow(thing, part);
        }

        /// <summary>
        /// 获取可应用的身体部位（此手术不针对特定部位）
        /// </summary>
        public override IEnumerable<BodyPartRecord> GetPartsToApplyOn(Pawn pawn, RecipeDef recipe)
        {
            // 不针对特定身体部位，返回空列表
            yield break;
        }

        /// <summary>
        /// 执行手术的核心逻辑
        /// </summary>
        public override void ApplyOnPawn(Pawn pawn, BodyPartRecord part, Pawn billDoer, List<Thing> ingredients, Bill bill)
        {
            // 安全检查：确保目标存在且存活
            if (pawn == null || pawn.Dead || pawn.Destroyed)
            {
                return;
            }
            
            // 安全检查：确保施术者存在
            if (billDoer == null)
            {
                return;
            }

            // 检查手术是否失败
            if (CheckSurgeryFail(billDoer, pawn, ingredients, part, bill))
            {
                // 手术失败：目标存活但受到严重伤害
                Messages.Message("QING_ExtractLiveData_Failed".Translate(pawn.NameShortColored), 
                    pawn, MessageTypeDefOf.NegativeHealthEvent);
                return;
            }

            // 记录手术事件
            TaleRecorder.RecordTale(TaleDefOf.DidSurgery, billDoer, pawn);

            // 判断是否为违规行为（对非囚犯/敌对人执行）
            bool isViolation = IsViolationOnPawn(pawn, part, Faction.OfPlayer);
            
            // 产出15个特性修饰数据
            ThingDef traitDataDef = ThingDef.Named("QING_TraitModificationData");
            if (traitDataDef != null)
            {
                // 在目标位置生成物品
                Thing spawnedThing = ThingMaker.MakeThing(traitDataDef);
                spawnedThing.stackCount = 15;
                GenDrop.TryDropSpawn(spawnedThing, pawn.Position, pawn.Map, ThingPlaceMode.Near, out _);
                
                // 发送成功消息
                Messages.Message("QING_ExtractLiveData_Success".Translate(pawn.NameShortColored), 
                    MessageTypeDefOf.PositiveEvent);
            }

            // 杀死目标（使用手术伤害方式）
            DamageInfo dinfo = new(DamageDefOf.SurgicalCut, 99999f, 999f, -1f, null);
            pawn.Kill(dinfo);

            // 如果是违规行为，记录违规
            if (isViolation)
            {
                ReportViolation(pawn, billDoer, pawn.HomeFaction, -70, null);
            }
        }
    }
}
