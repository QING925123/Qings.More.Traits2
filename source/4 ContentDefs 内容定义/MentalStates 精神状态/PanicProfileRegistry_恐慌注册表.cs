using System.Collections.Generic;
using Verse;

namespace QING_Traits.MentalStates
{
    /// <summary>
    /// 恐慌注册表 —— 全项目唯一需要维护的「恐慌清单」。
    ///
    /// 【新增一种恐慌的步骤】
    /// 1. 在 PanicThreatKind 里加一个威胁类型，并在 PanicThreatDetector.Detect 里补上检测分支；
    /// 2. 在下面的 Profiles 列表里追加一项 PanicProfile：
    ///    - 新恐慌的 DefName 直接填 "QING_CommonPanic"，XML 一行都不用改；
    ///    - 只有当这个恐慌需要独立的 label / 颜色 / 恢复上限时，才另外建一个 MentalStateDef，
    ///      并把它的 defName 填进 DefName；
    /// 3. 在 TraitDef 里挂 &lt;forcedMentalState&gt;（若是代码手动触发，则改对应的触发代码）。
    ///
    /// 【为什么要有静态索引】
    /// 查询发生在每次精神崩溃判定，以及每 200 tick 的状态维持检查里。
    /// 用字典把 defName → 配置列表预先算好，避免每次都线性扫全表。
    /// </summary>
    public static class PanicProfileRegistry
    {
        /// <summary>
        /// ★★★ 恐慌总表：以后加新恐慌只往这里追加一项 ★★★
        /// </summary>
        private static readonly List<PanicProfile> Profiles = new List<PanicProfile>
        {
            // ── 动物恐惧：10 格内出现野兽就恐慌 ──
            new PanicProfile
            {
                DefName = "QING_AnimalFearPanic",
                TraitDefName = "QING_DWKJ",
                ThreatKind = PanicThreatKind.WildAnimal,
                Radius = 10f,
                MinTicksBeforeRecovery = 100,
                MpContext = "AnimalPanicBlock",
                DebugLabel = "动物恐惧恐慌",
            },

            // ── 战斗惊慌：15 格内有敌人、或自己正在攻击就恐慌 ──
            // 注意：本项的 DefName 被 GameComponent_CSYJManager 用 GetNamedSilentFail 硬编码引用，
            // 改名会让那条手动触发路径静默失效，且不会报错，所以这个字符串不能动。
            new PanicProfile
            {
                DefName = "QING_CombatPanic",
                TraitDefName = "QING_CSYJ",
                ThreatKind = PanicThreatKind.Combat,
                Radius = 15f,
                MinTicksBeforeRecovery = 500,
                MpContext = "CombatPanicBlock",
                DebugLabel = "战斗惊慌崩溃",
            },

            // ── 实体恐惧：10 格内出现异象实体就恐慌（需要 Anomaly DLC） ──
            new PanicProfile
            {
                DefName = "QING_EntityFearPanic",
                TraitDefName = "QING_STKJ",
                ThreatKind = PanicThreatKind.AnomalyEntity,
                Radius = 10f,
                MinTicksBeforeRecovery = 100,
                MpContext = "EntityPanicBlock",
                DebugLabel = "实体恐慌",
            },

            // ── 未来新恐慌的模板（把上面任意一项复制一份改参数即可）──
            // 挂到通用 Def QING_CommonPanic 上时，MentalStateDefs.xml 完全不用改：
            //
            // new PanicProfile
            // {
            //     DefName = "QING_CommonPanic",
            //     TraitDefName = "QING_XXXX",
            //     ThreatKind = PanicThreatKind.XXXXX,
            //     Radius = 10f,
            //     MinTicksBeforeRecovery = 100,
            //     MpContext = "XxxxPanicBlock",
            //     DebugLabel = "某某恐慌",
            // },

            // ── 火焰恐惧：视线内出现明火就恐慌 ──
            // 半径 19.9 格取自原版恐火基因 ThoughtWorker_Pyrophobia.FireRadius，
            // 改动它会让我们这个特质与原版恐火基因的反应范围产生偏差。
            new PanicProfile
            {
                DefName = "QING_FireFearPanic",
                TraitDefName = "QING_HYKJ",
                ThreatKind = PanicThreatKind.Fire,
                Radius = 19.9f,
                MinTicksBeforeRecovery = 100,
                MpContext = "FirePanicBlock",
                DebugLabel = "火焰恐惧恐慌",
            },

            // ── 幽闭恐惧：身处狭小封闭的室内就恐慌 ──
            // 注意：这一项的 Radius 不参与判定（房间大小由 PanicThreatDetector.ConfinedCellThreshold 决定），
            // 填 0 只是表明「本恐慌与距离无关」。
            // 另外「房间」这个威胁不会自己消失，所以靠 MentalStateDef 里的 maxTicksBeforeRecovery
            // 强制给出一段冷却，避免角色被永久锁死在恐慌状态里。
            new PanicProfile
            {
                DefName = "QING_ConfinementPanic",
                TraitDefName = "QING_YBKJ",
                ThreatKind = PanicThreatKind.Confinement,
                Radius = 0f,
                MinTicksBeforeRecovery = 100,
                MpContext = "ConfinementPanicBlock",
                DebugLabel = "幽闭恐惧恐慌",
            },
        };

        /// <summary>defName → 该 Def 下的全部恐慌配置；静态构造时一次性建好。</summary>
        private static readonly Dictionary<string, List<PanicProfile>> IndexByDefName;

        /// <summary>特性 defName → 恐慌配置；用于「角色身上有哪个恐惧特性」的反查。</summary>
        private static readonly Dictionary<string, PanicProfile> IndexByTraitDefName;

        static PanicProfileRegistry()
        {
            IndexByDefName = new Dictionary<string, List<PanicProfile>>();
            IndexByTraitDefName = new Dictionary<string, PanicProfile>();

            for (int i = 0; i < Profiles.Count; i++)
            {
                PanicProfile profile = Profiles[i];

                // 注册表是手写的，字段漏填是最常见的低级错误，在这里一次性全拦下来
                if (string.IsNullOrEmpty(profile.DefName) || string.IsNullOrEmpty(profile.TraitDefName))
                {
                    LogUtil.Error($"[QING_Traits] 恐慌注册表第 {i} 项缺少 DefName 或 TraitDefName，该项已被忽略。");
                    continue;
                }

                if (!IndexByDefName.TryGetValue(profile.DefName, out List<PanicProfile> list))
                {
                    list = new List<PanicProfile>(1);
                    IndexByDefName.Add(profile.DefName, list);
                }
                list.Add(profile);

                if (IndexByTraitDefName.ContainsKey(profile.TraitDefName))
                {
                    // 同一个特性挂两种恐慌会让判定结果变得不确定，必须当场报错
                    LogUtil.Error($"[QING_Traits] 恐慌注册表中特性 {profile.TraitDefName} 被重复登记，后一项已被忽略。");
                    continue;
                }
                IndexByTraitDefName.Add(profile.TraitDefName, profile);
            }
        }

        /// <summary>
        /// 取出某个 MentalStateDef 下的全部恐慌配置。
        /// 调用方随后应按角色实际拥有的特性进一步筛选；找不到时返回 null。
        /// </summary>
        public static List<PanicProfile> ForDef(string defName)
        {
            if (string.IsNullOrEmpty(defName))
            {
                return null;
            }
            return IndexByDefName.TryGetValue(defName, out List<PanicProfile> list) ? list : null;
        }

        /// <summary>按特性 defName 精确取出对应配置，取不到返回 null。</summary>
        public static PanicProfile ForTrait(string traitDefName)
        {
            if (string.IsNullOrEmpty(traitDefName))
            {
                return null;
            }
            return IndexByTraitDefName.TryGetValue(traitDefName, out PanicProfile profile) ? profile : null;
        }

        /// <summary>
        /// 在某个 MentalStateDef 下，挑出「目标角色身上确实拥有对应特性」的那一项配置。
        /// 这是支持「多个恐慌共用一个 Def」的关键：Def 只是外壳，特性才是身份。
        /// </summary>
        /// <param name="defName">当前精神状态的 defName</param>
        /// <param name="pawn">待判定的角色</param>
        /// <param name="requireTrait">
        /// true：必须命中角色实际拥有的特性，否则返回 null（触发判定阶段用）；
        /// false：命中不了时退回该 Def 下的第一项（状态维持阶段用，防止角色卡在无法恢复的恐慌里）。
        /// </param>
        public static PanicProfile Resolve(string defName, Pawn pawn, bool requireTrait = true)
        {
            List<PanicProfile> candidates = ForDef(defName);
            if (candidates == null || candidates.Count == 0)
            {
                return null;
            }

            if (pawn != null)
            {
                for (int i = 0; i < candidates.Count; i++)
                {
                    if (QING_TraitCache.HasTrait(pawn, candidates[i].TraitDefName))
                    {
                        return candidates[i];
                    }
                }
            }

            // 找不到匹配特性时按调用方的语义决定：触发阶段放弃，维持阶段兜底。
            return requireTrait ? null : candidates[0];
        }
    }
}
