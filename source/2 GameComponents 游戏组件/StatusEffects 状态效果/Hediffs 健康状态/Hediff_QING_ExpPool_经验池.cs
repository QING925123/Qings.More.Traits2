using System.Collections.Generic;
using System.Text;
using RimWorld;
using UnityEngine;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 经验池 —— 「经验池」特性专用数据载体（自带静默 Hediff）
    ///
    /// 【设计意图】
    /// 大幅简化「成长之路 / Path of Growth」那套完整 RPG 系统，只保留核心循环：
    ///   努力 → 经验进公共池 → 手动分配给任意技能 → 技能涨起来
    /// 与《博德之门3》不同，本实现**不做暂停式加点界面**，池子挂在角色身上持续积累，
    /// 玩家随时打开 Gizmo 面板分配（参考《CDDA》的实践点数风格）。
    ///
    /// 【数据归属】
    /// 本类只存数据，不含逻辑分支；所有加减点、重置、衰减都走公开方法，
    /// 由 Window_QING_ExpPool_经验池窗口 与 HediffComp_QING_ExpPoolDecay 调用。
    ///
    /// 【关键平衡参数】
    ///   XpToPoolRate  = 0.8f  自然学习只有 80% 进池（丢弃 20%），避免完全替代原版学习
    ///   RefundRate    = 0.7f  重置时返还已花费经验的 70%
    ///
    /// 【为什么不做 20 级内标记】
    /// 内部标记（带标记的 5 级）会让玩家舍不得点满、也不敢点高，
    /// 与「我要把点数分配出去看看效果」的爽感冲突，所以不做。
    ///
    /// 【为什么重置不降技能等级】
    /// 降级会连带降总技能等级（影响心情、贵族头衔、部分事件判定），
    /// 重置只回滚「池子这一部分的账」，不动玩家已有的真实等级——
    /// 这是安全边界，不要为了"防拆包"改成降级。
    /// </summary>
    public class Hediff_QING_ExpPool : HediffWithComps
    {
        // ==================== 平衡常量 ====================

        /// <summary>自然学习经验进入池子的比例（丢弃 20%，避免完全替代原版技能学习）</summary>
        public const float XpToPoolRate = 0.8f;

        /// <summary>重置时返还已花费经验的比例</summary>
        public const float RefundRate = 0.7f;

        // ==================== 存档字段 ====================

        /// <summary>池中可用经验</summary>
        public float poolXp;

        /// <summary>已经花掉的累计经验（重置返还算账用）</summary>
        public float spentXp;

        /// <summary>已加点的技能列表（与 grantedLevels 平行数组）</summary>
        private List<SkillDef> grantedDefs = new List<SkillDef>();

        /// <summary>对应技能由本池子提升的层数</summary>
        private List<int> grantedLevels = new List<int>();

        // ==================== 计算属性 ====================

        /// <summary>
        /// 按池子余量反推的等效等级（从 0 级起逐级扣除升级所需经验）。
        /// 用途：决定遗忘速度——池子越大，遗忘越快（软上限）。
        /// </summary>
        public int EffectiveLevel
        {
            get
            {
                float remaining = poolXp;
                int lv = 0;
                int maxLevel = SkillRecord.MaxLevel;
                while (lv < maxLevel)
                {
                    float need = SkillRecord.XpRequiredToLevelUpFrom(lv);
                    if (need <= 0f || remaining < need) break;
                    remaining -= need;
                    lv++;
                }
                return lv;
            }
        }

        /// <summary>本池子累计授予的等级总数</summary>
        public int TotalGrantedLevels
        {
            get
            {
                if (grantedLevels == null) return 0;
                int sum = 0;
                for (int i = 0; i < grantedLevels.Count; i++) sum += grantedLevels[i];
                return sum;
            }
        }

        /// <summary>
        /// 衰减参照等级：取「池子反推等级」与「已授予总层数」的较大值。
        /// 语义：这条角色靠经验池达到的综合水平，决定它遗忘得有多快。
        /// </summary>
        public int DecayReferenceLevel => Mathf.Max(EffectiveLevel, TotalGrantedLevels);

        /// <summary>
        /// 健康标签括号内显示池子余量（如「经验池 (12,300)」）
        /// </summary>
        public override string Label
        {
            get
            {
                string extra = Mathf.Max(0f, poolXp).ToString("F0");
                return def.label + " (" + extra + ")";
            }
        }

        /// <summary>
        /// 悬浮提示：池子余量、等效等级、当前衰减速度
        /// </summary>
        public override string TipStringExtra
        {
            get
            {
                StringBuilder sb = new StringBuilder();
                sb.AppendLine("QING_ExpPool_Tip_Pool".Translate(Mathf.Max(0f, poolXp).ToString("F0")).ToString());
                sb.AppendLine("QING_ExpPool_Tip_EffectiveLevel".Translate(EffectiveLevel).ToString());

                float decay = ComputeDecayPerInterval(pawn, DecayReferenceLevel);
                if (decay <= 0f)
                {
                    sb.Append("QING_ExpPool_Tip_DecayNone".Translate().ToString());
                }
                else
                {
                    sb.Append("QING_ExpPool_Tip_Decay".Translate(decay.ToString("F1")).ToString());
                }
                return sb.ToString().TrimEndNewlines();
            }
        }

        /// <summary>
        /// Gizmo：在角色选中时给出「经验池」按钮，点击打开分配面板。
        /// 只在玩家派系角色上出现——敌人和野生动物不该弹这个按钮。
        /// 注意 1.7 的 Hediff 侧挂点叫 <c>GetGizmos()</c>，
        /// 由 <c>Pawn_HealthTracker.GetGizmos()</c> 遍历 hediffs 收集，返回 null 会被跳过。
        /// </summary>
        public override IEnumerable<Gizmo> GetGizmos()
        {
            if (pawn == null || pawn.Dead) yield break;
            if (pawn.Faction != Faction.OfPlayer) yield break;

            yield return new Command_Action
            {
                defaultLabel = "QING_ExpPool_Gizmo_Label".Translate().ToString(),
                defaultDesc = "QING_ExpPool_Gizmo_Desc".Translate().ToString(),
                icon = TexButton.Info,
                action = OpenExpPoolWindow
            };
        }

        /// <summary>打开经验池分配窗口</summary>
        private void OpenExpPoolWindow()
        {
            if (pawn == null) return;
            Find.WindowStack.Add(new Window_QING_ExpPool(pawn, this));
        }

        // ==================== 池子操作 ====================

        /// <summary>
        /// 增加池中经验（原始经验 × XpToPoolRate）。
        /// </summary>
        /// <param name="rawXp">原始经验（调用方已乘过学习速率修正）</param>
        public void AddXp(float rawXp)
        {
            if (rawXp <= 0f) return;
            poolXp += rawXp * XpToPoolRate;
        }

        /// <summary>读取某技能已由池子提升的层数</summary>
        public int GetGranted(SkillDef skillDef)
        {
            if (skillDef == null || grantedDefs == null) return 0;
            for (int i = 0; i < grantedDefs.Count; i++)
            {
                if (grantedDefs[i] == skillDef)
                {
                    return i < grantedLevels.Count ? grantedLevels[i] : 0;
                }
            }
            return 0;
        }

        /// <summary>记录某技能的授予层数变化（内部维护平行数组，delta 为负时用于回滚）</summary>
        public void AddGranted(SkillDef skillDef, int delta)
        {
            if (skillDef == null || delta == 0) return;
            if (grantedDefs == null) grantedDefs = new List<SkillDef>();
            if (grantedLevels == null) grantedLevels = new List<int>();

            for (int i = 0; i < grantedDefs.Count; i++)
            {
                if (grantedDefs[i] != skillDef) continue;
                int cur = i < grantedLevels.Count ? grantedLevels[i] : 0;
                int next = Mathf.Max(0, cur + delta);
                if (i < grantedLevels.Count) grantedLevels[i] = next;
                else grantedLevels.Add(next);
                return;
            }

            if (delta > 0)
            {
                grantedDefs.Add(skillDef);
                grantedLevels.Add(delta);
            }
        }

        /// <summary>
        /// 尝试把某个技能提升一级（立即生效，不做暂停式确认）。
        /// </summary>
        /// <param name="skillDef">目标技能</param>
        /// <param name="cost">输出：本次实际花费（失败时为 0）</param>
        /// <param name="failKey">输出：失败原因翻译 key（成功时为 null）</param>
        /// <returns>是否成功提升</returns>
        public bool TryGrantNextLevel(SkillDef skillDef, out float cost, out string failKey)
        {
            cost = 0f;
            failKey = null;

            Pawn holder = pawn;
            if (holder?.skills == null)
            {
                failKey = "QING_ExpPool_Fail_NoPawn";
                return false;
            }
            if (skillDef == null)
            {
                failKey = "QING_ExpPool_Fail_NoSkill";
                return false;
            }

            SkillRecord record = holder.skills.GetSkill(skillDef);
            if (record == null)
            {
                failKey = "QING_ExpPool_Fail_NoSkill";
                return false;
            }
            if (record.TotallyDisabled)
            {
                failKey = "QING_ExpPool_Fail_Disabled";
                return false;
            }

            // 用 levelInt（纯基础等级）而不是 Level 属性，避免天赋加成干扰花费计算
            int currentLevel = record.levelInt;
            if (currentLevel >= SkillRecord.MaxLevel)
            {
                failKey = "QING_ExpPool_Fail_MaxLevel";
                return false;
            }

            float need = SkillRecord.XpRequiredToLevelUpFrom(currentLevel);
            if (need <= 0f)
            {
                failKey = "QING_ExpPool_Fail_MaxLevel";
                return false;
            }
            if (poolXp < need)
            {
                failKey = "QING_ExpPool_Fail_NotEnough";
                return false;
            }

            // 扣费 → 升级 → 记账（顺序不可颠倒：先扣费失败就什么都不做）
            poolXp -= need;
            spentXp += need;
            record.levelInt = currentLevel + 1;
            AddGranted(skillDef, 1);
            cost = need;
            return true;
        }

        /// <summary>
        /// 重置全部分配：清空记账，并把已花费经验的 70% 返还池中。
        /// 注意：**不会降低技能等级**（见类注释的「为什么重置不降技能等级」）。
        /// </summary>
        /// <returns>实际返还的经验</returns>
        public float RefundAndReset()
        {
            float refund = spentXp * RefundRate;
            if (refund > 0f) poolXp += refund;
            spentXp = 0f;
            if (grantedDefs != null) grantedDefs.Clear();
            if (grantedLevels != null) grantedLevels.Clear();
            return refund;
        }

        // ==================== 遗忘速度 ====================

        /// <summary>
        /// 原版 <c>SkillRecord.Interval</c> 的每 200 tick 遗忘基准值（按技能等级取值）。
        /// 数值逐字复制自 1.7 的 <c>SkillRecord.Interval</c> switch，
        /// 版本升级后应重新核对（query: DecompilerServer get_decompiled_source SkillRecord:Interval）。
        /// </summary>
        public static float BaseDecayForLevel(int level)
        {
            switch (level)
            {
                case 10: return 0.1f;
                case 11: return 0.2f;
                case 12: return 0.4f;
                case 13: return 0.6f;
                case 14: return 1f;
                case 15: return 1.8f;
                case 16: return 2.8f;
                case 17: return 4f;
                case 18: return 6f;
                case 19: return 8f;
                case 20: return 12f;
                default: return 0f;
            }
        }

        /// <summary>
        /// 计算「每 200 tick」池子应流失的经验量。
        /// 依次叠加：原版基准值 → 惊人记忆力 ×0.5 → 绝对记忆力免疫 → 特性遗忘速率 StatDef。
        /// </summary>
        /// <param name="target">宿主角色</param>
        /// <param name="level">衰减参照等级</param>
        public static float ComputeDecayPerInterval(Pawn target, int level)
        {
            float value = BaseDecayForLevel(level);
            if (value <= 0f) return 0f;
            if (target?.story?.traits == null) return value;

            // 绝对记忆力（Anomaly）：原版 Interval 里是完全跳过遗忘
            if (ModsConfig.AnomalyActive && target.story.traits.HasTrait(TraitDefOf.PerfectMemory))
            {
                return 0f;
            }
            // 惊人记忆力：原版乘 0.5
            if (target.story.traits.HasTrait(TraitDefOf.GreatMemory))
            {
                value *= 0.5f;
            }
            // 复用项目已有的「技能遗忘速率」属性（默认 1，0 = 永不遗忘），语义统一
            StatDef forgetStat = QING_TraitsDefOf.QING_SkillForgetRateFactor;
            if (forgetStat != null)
            {
                value *= target.GetStatValue(forgetStat);
            }
            return value;
        }

        // ==================== 存档 ====================

        /// <summary>存档/读档</summary>
        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref poolXp, "poolXp", 0f);
            Scribe_Values.Look(ref spentXp, "spentXp", 0f);
            Scribe_Collections.Look(ref grantedDefs, "grantedDefs", LookMode.Def);
            Scribe_Collections.Look(ref grantedLevels, "grantedLevels", LookMode.Value);

            if (Scribe.mode != LoadSaveMode.PostLoadInit) return;
            // 平行数组长度兜底：老存档/异常存档不能让面板崩
            if (grantedDefs == null) grantedDefs = new List<SkillDef>();
            if (grantedLevels == null) grantedLevels = new List<int>();
            while (grantedLevels.Count < grantedDefs.Count) grantedLevels.Add(0);
            while (grantedDefs.Count < grantedLevels.Count) grantedDefs.Add(null);
            if (poolXp < 0f) poolXp = 0f;
        }

        // ==================== 静态入口 ====================

        /// <summary>
        /// 取角色身上的经验池 Hediff；没有则返回 null。
        /// 调用频繁（每发子弹的 Learn 都会走），所以 Def 走缓存、hediffSet 一次查找。
        /// </summary>
        public static Hediff_QING_ExpPool GetPool(Pawn target)
        {
            if (target?.health?.hediffSet == null) return null;
            HediffDef def = QING_ExpPoolDefCache.ExpPoolDef;
            if (def == null) return null;
            return target.health.hediffSet.GetFirstHediffOfDef(def) as Hediff_QING_ExpPool;
        }
    }

    /// <summary>
    /// 经验池 HediffDef 的惰性缓存。
    /// 走 GetNamedSilentFail 而不是 [DefOf] 字段：这个 Def 只在本特性模块内部使用，
    /// 不值得污染 QING_TraitsDefOf 的公共字段表；找不到时返回 null 由调用方降级。
    /// </summary>
    internal static class QING_ExpPoolDefCache
    {
        private static HediffDef expPoolDef;
        private static bool searched;

        /// <summary>经验池 HediffDef（找不到时为 null）</summary>
        public static HediffDef ExpPoolDef
        {
            get
            {
                if (!searched)
                {
                    searched = true;
                    expPoolDef = DefDatabase<HediffDef>.GetNamedSilentFail("QING_Hediff_ExpPool");
                }
                return expPoolDef;
            }
        }
    }
}
