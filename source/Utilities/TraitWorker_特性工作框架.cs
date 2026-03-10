// 框架类

using RimWorld;
using Verse;
using System;
using System.Collections.Generic;
using UnityEngine;

namespace QING_Traits
{
    public abstract class TraitWorker
    {
        // === 基础事件 ===
        /// <summary> 特性被添加到Pawn时触发 </summary>
        public virtual void OnAddTrait(Pawn pawn, Trait trait) { }

        /// <summary> 特性被移除时触发 </summary>
        public virtual void OnRemoveTrait(Pawn pawn, Trait trait) { }

        /// <summary> 每Tick调用（约每秒60次） </summary>
        public virtual void Tick(Pawn pawn, Trait trait) { }

        /// <summary> 每小时调用一次 </summary>
        public virtual void TickHour(Pawn pawn, Trait trait) { }

        /// <summary> 每天调用一次 </summary>
        public virtual void TickDay(Pawn pawn, Trait trait) { }

        // === 战斗相关 ===
        /// <summary> 当Pawn造成伤害时触发（包括近战、远程、灵能等） </summary>
        public virtual void OnDealDamage(Pawn pawn, Trait trait, DamageInfo dinfo, Thing victim) { }

        /// <summary> 当Pawn受到伤害时触发 </summary>
        public virtual void OnTakeDamage(Pawn pawn, Trait trait, DamageInfo dinfo) { }

        /// <summary> 当Pawn击杀目标时触发 </summary>
        public virtual void OnKill(Pawn pawn, Trait trait, DamageInfo? dinfo, Pawn victim) { }

        /// <summary> 当Pawn进入战斗状态（拔武器或开始攻击） </summary>
        public virtual void OnEnterCombat(Pawn pawn, Trait trait) { }

        /// <summary> 当Pawn退出战斗状态（收武器或停止攻击） </summary>
        public virtual void OnExitCombat(Pawn pawn, Trait trait) { }

        /// <summary> 当Pawn格挡/闪避攻击时触发 </summary>
        public virtual void OnDodgeAttack(Pawn pawn, Trait trait, DamageInfo dinfo) { }

        // === 灵能相关 ===
        /// <summary> 当Pawn使用灵能能力时触发 </summary>
        public virtual void OnCastPsycast(Pawn pawn, Trait trait, Psycast psycast, LocalTargetInfo target) { }

        /// <summary> 当Pawn获得灵能经验时触发 </summary>
        public virtual void OnGainPsyfocus(Pawn pawn, Trait trait, float amount) { }

        /// <summary> 当Pawn失去灵能焦点时触发 </summary>
        public virtual void OnLosePsyfocus(Pawn pawn, Trait trait, float amount) { }

        // === 社交互动 ===
        /// <summary> 当Pawn与其他Pawn社交互动时触发（聊天、打架、表白等） </summary>
        public virtual void OnSocialInteraction(Pawn pawn, Pawn otherPawn, Trait trait, InteractionDef interaction) { }

        /// <summary> 当Pawn建立新关系时触发（朋友、恋人、仇人等） </summary>
        public virtual void OnGainRelationship(Pawn pawn, Trait trait, Pawn otherPawn, PawnRelationDef relation) { }

        /// <summary> 当Pawn失去关系时触发（分手、绝交等） </summary>
        public virtual void OnLoseRelationship(Pawn pawn, Trait trait, Pawn otherPawn, PawnRelationDef relation) { }

        // === 健康与生命 ===
        /// <summary> 当Pawn被治疗时触发（医疗、自愈等） </summary>
        public virtual void OnHealed(Pawn pawn, Trait trait, Hediff healedHediff) { }

        /// <summary> 当Pawn获得新的Hediff（疾病、伤口、成瘾等） </summary>
        public virtual void OnGainHediff(Pawn pawn, Trait trait, Hediff hediff) { }

        /// <summary> 当Pawn失去Hediff时触发 </summary>
        public virtual void OnCureHediff(Pawn pawn, Trait trait, Hediff hediff) { }

        /// <summary> 当Pawn死亡时触发 </summary>
        public virtual void OnDeath(Pawn pawn, Trait trait, DamageInfo? dinfo) { }

        /// <summary> 当Pawn复活时触发（机械液、灵能复活等） </summary>
        public virtual void OnResurrected(Pawn pawn, Trait trait) { }

        // === 饮食与药物 ===
        /// <summary> 当Pawn进食时触发（食物、药物、毒品等） </summary>
        public virtual void OnIngest(Pawn pawn, Trait trait, Thing ingested, float nutritionGained) { }

        /// <summary> 当Pawn喝酒时触发 </summary>
        public virtual void OnDrinkAlcohol(Pawn pawn, Trait trait, Thing alcohol, float amount) { }

        /// <summary> 当Pawn服用药物时触发 </summary>
        public virtual void OnTakeDrug(Pawn pawn, Trait trait, Thing drug, float dose) { }

        /// <summary> 当Pawn成瘾发作时触发 </summary>
        public virtual void OnAddictionWithdrawal(Pawn pawn, Trait trait, Hediff_Addiction addiction) { }

        // === 工作与技能 ===
        /// <summary> 当Pawn开始某项工作时触发 </summary>
        public virtual void OnStartWork(Pawn pawn, Trait trait, WorkTypeDef workDef) { }

        /// <summary> 当Pawn完成某项工作时触发 </summary>
        public virtual void OnFinishWork(Pawn pawn, Trait trait, WorkTypeDef workDef, float workAmount) { }

        /// <summary> 当Pawn获得技能经验时触发 </summary>
        public virtual void OnGainSkillExp(Pawn pawn, Trait trait, SkillDef skill, float expGained) { }

        /// <summary> 当Pawn升级技能时触发 </summary>
        public virtual void OnSkillLevelUp(Pawn pawn, Trait trait, SkillDef skill, int newLevel) { }

        // === 心情与思考 ===
        /// <summary> 当Pawn心情变化时触发 </summary>
        public virtual void OnMoodChanged(Pawn pawn, Trait trait, float oldMood, float newMood) { }

        /// <summary> 当Pawn获得新的Thought（回忆、心情buff/debuff） </summary>
        public virtual void OnGainThought(Pawn pawn, Trait trait, ThoughtDef thought, ThoughtStage stage) { }

        /// <summary> 当Pawn失去Thought时触发 </summary>
        public virtual void OnRemoveThought(Pawn pawn, Trait trait, ThoughtDef thought) { }

        // === 环境交互 ===
        /// <summary> 当Pawn进入新区域时触发（房间、地图、生物群系等） </summary>
        public virtual void OnEnterZone(Pawn pawn, Trait trait, Zone zone) { }

        /// <summary> 当Pawn天气变化时触发（下雨、暴雪、热浪等） </summary>
        public virtual void OnWeatherChanged(Pawn pawn, Trait trait, WeatherDef newWeather) { }

        /// <summary> 当Pawn温度变化时触发（过热、过冷等） </summary>
        public virtual void OnTemperatureChanged(Pawn pawn, Trait trait, float oldTemp, float newTemp) { }

        // === 其他事件 ===
        /// <summary> 当Pawn招募新成员时触发 </summary>
        public virtual void OnRecruit(Pawn pawn, Trait trait, Pawn recruit) { }

        /// <summary> 当Pawn被囚禁时触发 </summary>
        public virtual void OnImprisoned(Pawn pawn, Trait trait, Pawn jailer) { }

        /// <summary> 当Pawn逃跑时触发 </summary>
        public virtual void OnEscape(Pawn pawn, Trait trait) { }

        /// <summary> 当Pawn被贩卖时触发 </summary>
        public virtual void OnSold(Pawn pawn, Trait trait, Pawn buyer) { }
    }
}