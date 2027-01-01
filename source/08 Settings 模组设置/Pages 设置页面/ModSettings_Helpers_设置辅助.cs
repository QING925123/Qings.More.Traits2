using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using Verse;
using RimWorld;

namespace QING_Traits
{
    /// <summary>
    /// 辅助方法模块
    /// </summary>
    public partial class Qing_Mod
    {
        /// <summary>
        /// 随机获取一个特性的等级（根据权重）
        /// 联机兼容：内部改用确定性随机（MPSafeRandom），不再使用 Rand / RandomElementByWeight。
        /// </summary>
        /// <param name="def">特性定义</param>
        /// <param name="pawn">关联角色（可选）；传入后种子区分度更高，同一 tick 内多次抽取也不会退化为同值</param>
        /// <returns>特性等级</returns>
        public static int GetRandomDegree(TraitDef def, Pawn pawn = null)
        {
            if (def?.degreeDatas == null || def.degreeDatas.Count == 0) return 0;
            if (def.degreeDatas.Count == 1) return def.degreeDatas[0].degree;
            // 联机兼容：替换 RandomElementByWeight
            TraitDegreeData picked = MPSafeRandom.SelectFromListByWeight(
                def.degreeDatas, d => d.commonality, pawn, "RandomTraitDegree");
            return picked?.degree ?? def.degreeDatas[0].degree;
        }

        /// <summary>
        /// 格式化描述文本，处理占位符
        /// </summary>
        /// <param name="input">输入文本</param>
        /// <returns>格式化后的文本</returns>
        private static string FormatDescription(string input)
        {
            if (string.IsNullOrEmpty(input)) return "";
            return input.Replace("{PAWN_nameDef}", "QING_Placeholder_PawnNameDef".Translate())
                        .Replace("{PAWN_pronoun}", "QING_Placeholder_PawnPronoun".Translate())
                        .Replace("{PAWN_possessive}", "QING_Placeholder_PawnPossessive".Translate())
                        .Replace("{PAWN_objective}", "QING_Placeholder_PawnObjective".Translate())
                        .Replace("[PAWN_nameDef]", "QING_Placeholder_PawnNameDef".Translate())
                        .Replace("[PAWN_pronoun]", "QING_Placeholder_PawnPronoun".Translate())
                        .Replace("[PAWN_possessive]", "QING_Placeholder_PawnPossessive".Translate())
                        .Replace("[PAWN_objective]", "QING_Placeholder_PawnObjective".Translate());
        }

        // 角色语法解析会经由 MaxHitPoints 读取 Find.TickManager.TicksGame。
        // Find.TickManager 自身直接解引用 Current.Game，主菜单必须从 Game 开始判空。
        internal static bool CanBuildPawnTraitTip => Verse.Current.Game?.tickManager != null;

        /// <summary>
        /// 获取详细的特性提示文本
        /// </summary>
        /// <param name="def">特性定义</param>
        /// <param name="data">特性等级数据</param>
        /// <returns>特性提示文本</returns>
        /// <remarks>
        /// 【为什么是 static】标签管理页把 tooltip 求值包进 Func&lt;string&gt; 缓存到行数据里，
        /// 而那个行数据是静态缓存的 —— 静态上下文创建委托必须调用静态方法。
        /// </remarks>
        private static string GetDetailedTraitTip(TraitDef def, TraitDegreeData data)
        {
            if (!CanBuildPawnTraitTip)
                return BuildFallbackDescription(def, data);

            try
            {
                // 创建一个临时的pawn对象
                Pawn temporaryPawn = CreateTemporaryPawn();
                
                // 创建一个临时的Trait对象
                Trait trait = new(def, data.degree, false);
                
                // 使用临时pawn作为参数获取TipString
                string tipString = trait.TipString(temporaryPawn) + TraitMechanismExtension.Preview(trait.def, trait.CurrentData);
                
                // 检查tipString是否为空或无效
                if (string.IsNullOrEmpty(tipString) || tipString.Trim().Length < 10)
                {
                    // 如果TipString返回的内容太少，使用回退方法
                    return BuildFallbackDescription(def, data);
                }
                
                // 检查tipString是否仍然包含未解析的占位符
                if (tipString.Contains("{PAWN_") || tipString.Contains("[PAWN_"))
                {
                    // 如果仍然包含占位符，使用FormatDescription处理
                    tipString = FormatDescription(tipString);
                }
                
                // 构建结果
                System.Text.StringBuilder sb = new();
                sb.Append(tipString);
                sb.AppendLine();
                sb.AppendLine();

                // 添加互斥特性信息
                if (Settings.ShowConflictingTraits && def.conflictingTraits != null && def.conflictingTraits.Count > 0)
                {
                    sb.AppendLine("QING_Settings_Tip_Conflicting".Translate().Colorize(Color.yellow));
                    List<string> conflictingLabels = [];
                    foreach (TraitDef conflictingDef in def.conflictingTraits)
                    {
                        if (conflictingDef != null)
                        {
                            string traitLabel = GetTraitLabel(conflictingDef);
                            if (!string.IsNullOrEmpty(traitLabel))
                            {
                                conflictingLabels.Add(traitLabel);
                            }
                        }
                    }
                    if (conflictingLabels.Count > 0)
                    {
                        sb.AppendLine($"- {string.Join("QING_Settings_ListSeparator".Translate(), conflictingLabels)}");
                    }
                    sb.AppendLine();
                }

                // 特性池标签不在这里补：上面那次 trait.TipString() 已经过
                // PatchManager_UI.Trait_TipString_Patch，原版提示里自带「特性池：xxx」一行。
                // 唯一没被覆盖的是下面 fallback 分支（它不调 TipString），所以那里单独补。

                // 添加mod信息
                string modName = def.modContentPack?.Name ?? "Unknown";
                sb.Append(modName.Colorize(Color.gray));

                return sb.ToString();
            }
            catch (System.Exception ex)
            {
                LogUtil.ErrorOnce(ex);
                // 如果出现异常，使用回退方法
                return BuildFallbackDescription(def, data);
            }
        }
        
        /// <summary>
        /// 把「特性池：人格、战斗」这一行接到提示文本末尾。
        /// 标签是注入式体系，原版 TraitDef 一个字段都不改，所以展示端要自己拼。
        /// </summary>
        internal static string AppendTagLine(string tip, TraitDef def)
        {
            if (tip.NullOrEmpty() || def == null || Settings?.ShowTraitPoolTags == false)
            {
                return tip;
            }

            string tagLine = QING_Traits.TraitPool.TraitPoolUtility.GetTagLine(def);
            if (tagLine.NullOrEmpty())
            {
                return tip;
            }

            return tip + "\n\n" + tagLine.Colorize(Color.gray);
        }

        /// <summary>
        /// 占位 Pawn 的静态缓存。
        /// 设置页每构建一次行数据、标签页每求值一次 tooltip 都会走这条链路，
        /// 而 TipString 对 Pawn 只读不写，所以建一次复用即可。
        /// 只在 UI 线程访问，无需加锁。
        /// </summary>
        private static Pawn cachedPlaceholderPawn;

        /// <summary>
        /// Pawn_AgeTracker 的私有 <c>growth</c> 字段（访问器，取不到时为 null）。
        /// </summary>
        /// <remarks>
        /// 【为什么必须反射预置】占位 Pawn 一被读 <c>CurLifeStage</c>（Thing.MaxHitPoints → StatWorker、
        /// NeedsTracker、DevelopmentalStage 等都会读）就会进 Pawn_AgeTracker.RecalculateLifeStageIndex：
        /// · <c>growth</c> 默认 -1f → 走 <c>CalculateInitialGrowth()</c>，该方法末行是
        ///   <c>Find.TickManager.TicksGame</c>，从主菜单打开 Mod 设置时 TickManager 为 null → NRE；
        /// · <c>cachedLifeStageIndex</c> 默认 -1 → CurLifeStageIndex 每次都判定「要重算」。
        /// 预置成 1f / 0 之后：CurLifeStageIndex 直接返回 0；哪怕有人强推重算，
        /// cachedLifeStageIndex == num，也不会进「刷渲染 + 通知生命阶段」分支（占位 Pawn 没有 Drawer）。
        /// 用 AccessTools.Field 取，字段改名时返回 null → 优雅降级为 GetDetailedTraitTip 的 catch 回退。
        /// </remarks>
        private static readonly System.Reflection.FieldInfo AgeTrackerGrowthField =
            HarmonyLib.AccessTools.Field(typeof(Pawn_AgeTracker), "growth");

        /// <summary>Pawn_AgeTracker 的私有 <c>cachedLifeStageIndex</c> 字段（访问器，取不到时为 null）。</summary>
        private static readonly System.Reflection.FieldInfo AgeTrackerLifeStageIndexField =
            HarmonyLib.AccessTools.Field(typeof(Pawn_AgeTracker), "cachedLifeStageIndex");

        /// <summary>
        /// 创建一个临时的 pawn 对象，用于解析 PAWN 占位符。
        /// 词条手册窗口也调用本方法，全项目只此一处构造占位 Pawn。
        /// </summary>
        /// <returns>临时 pawn 对象（首次创建后缓存复用）</returns>
        /// <remarks>
        /// 【1.7 必读】1.6 时代这段只建组件、不填 def / kindDef / records，因为当年的原版链路不读它们。
        /// 1.7 起有三条硬依赖，缺任何一条都抛 NullReferenceException：
        /// ① def —— Pawn_HealthTracker 构造器末尾执行 pawn.RaceProps.Humanlike，
        ///    而 Pawn.RaceProps 就是 def.race；所以 def 必须在任何组件之前赋值。
        /// ② kindDef —— Trait.TipString → TaggedString.AdjustedFor → GrammarUtility.RulesForPawn
        ///    的迭代器开头直接取 kind.label / kind.labelMale / kind.labelFemale，对 kind 不判空。
        /// ③ records —— 同一条 RulesForPawn 里调 PawnUtility.EverBeenColonistOrTameAnimal，
        ///    其实现是 pawn.records.GetAsInt(...)。
        /// 组件只建 TipString 链路真正要读的几个：story(+traits) / ageTracker / health(+hediffSet) / records。
        /// 它们的构造器都只是存 pawn 引用，实测不碰额外状态。
        /// 【不要「补齐」needs / skills / abilities / ideo / genes / psychicEntropy】：建 needs 会在
        /// ShouldHaveNeed 里读 pawn.DevelopmentalStage，进而触发 Pawn_AgeTracker.CalculateInitialGrowth，
        /// 而该方法末行是 Find.TickManager.TicksGame —— 从主菜单打开 Mod 设置时 Find.TickManager 为 null，
        /// 这就是 2026-11 的 [Ref 3C23B38C]。TipString 链路根本不读这些组件，不建才是正解。
        /// </remarks>
        internal static Pawn CreateTemporaryPawn()
        {
            if (cachedPlaceholderPawn != null)
            {
                return cachedPlaceholderPawn;
            }

            // 创建一个临时的pawn对象
            Pawn pawn = new()
            {
                // 设置基本属性
                Name = new NameSingle("QING_Placeholder_PawnNameDef".Translate()),
                gender = Gender.Male,
                // 【1.7 必需】必须先于所有组件赋值：Pawn_HealthTracker 构造期要读 pawn.RaceProps
                def = ThingDefOf.Human,
                // 【1.7 必需】GrammarUtility.RulesForPawn 的迭代器开头取 kind.label，无判空
                kindDef = PawnKindDefOf.Colonist
            };
            // 【1.7 必需】PawnUtility.EverBeenColonistOrTameAnimal 读 pawn.records。
            // 不能写进上面的对象初始化器 —— 那里拿不到正在构造的 pawn 变量。
            pawn.records = new Pawn_RecordsTracker(pawn);

            // story：ctor 内部已建 traits = new TraitSet(pawn)
            pawn.story = new(pawn);

            // ageTracker：RulesForPawn 读 AgeBiologicalYears / AgeChronologicalYears（都不碰 TickManager）
            pawn.ageTracker = new(pawn);
            // 【1.7 必需】预置 growth / cachedLifeStageIndex，让 CurLifeStage 永不触发
            // CalculateInitialGrowth（其末行是 Find.TickManager.TicksGame，主菜单下为 null）。
            // 触发点极多：Thing.MaxHitPoints → StatWorker（GenLabel.LabelExtras 无条件算它）、
            // Pawn_NeedsTracker.ShouldHaveNeed、Pawn.DevelopmentalStage…… 详见字段注释。
            AgeTrackerGrowthField?.SetValue(pawn.ageTracker, 1f);
            AgeTrackerLifeStageIndexField?.SetValue(pawn.ageTracker, 0);
            // health：ctor 内部已建 hediffSet / capacities / summaryHealth / surgeryBills / immunity
            pawn.health = new(pawn);
            // 其余组件（needs / skills / abilities / ideo / genes / psychicEntropy）刻意不建，原因见 remarks

            // 建好后缓存：后续 tooltip 求值直接复用，不再重复构造这个重对象
            cachedPlaceholderPawn = pawn;
            
            return pawn;
        }
        
        /// <summary>
        /// 构建回退描述，处理没有pawn对象的情况
        /// </summary>
        /// <param name="def">特性定义</param>
        /// <param name="data">特性等级数据</param>
        /// <returns>回退描述文本</returns>
        private static string BuildFallbackDescription(TraitDef def, TraitDegreeData data)
        {
            System.Text.StringBuilder sb = new();

            // 1. 基础描述（使用FormatDescription处理占位符）
            string desc = data.description ?? def.description;
            sb.Append(FormatDescription(desc));
            AppendStaticTraitEffects(sb, def, data);

            // 检查是否有任何属性需要显示
            bool hasAnyStats = data.skillGains.Count > 0 ||
                              (data.statOffsets != null && data.statOffsets.Count > 0) ||
                              (data.statFactors != null && data.statFactors.Count > 0) ||
                              !Mathf.Approximately(data.hungerRateFactor, 1f) ||
                              !Mathf.Approximately(data.painFactor, 1f);

            // 如果有属性，在描述和属性之间添加一个空行（间隔一行）
            if (hasAnyStats)
            {
                sb.AppendLine();
                sb.AppendLine();
            }

            // 2. 技能加成（带颜色）
            if (data.skillGains.Count > 0)
            {
                foreach (var sg in data.skillGains)
                {
                    string color = sg.amount > 0 ? "#00FF00" : "#FF0000";
                    sb.AppendLine($"  · {sg.skill.LabelCap}: <color={color}>{sg.amount.ToStringWithSign()}</color>");
                }
            }

            // 3. 属性偏移（带颜色）
            if (data.statOffsets != null)
            {
                foreach (var offset in data.statOffsets)
                {
                    string valueStr = offset.ValueToStringAsOffset;
                    string color = valueStr.StartsWith("+") ? "#00FF00" : "#FF0000";
                    sb.AppendLine($"  · {offset.stat.LabelCap}: <color={color}>{valueStr}</color>");
                }
            }

            // 4. 属性系数（带颜色）
            if (data.statFactors != null)
            {
                foreach (var factor in data.statFactors)
                {
                    string factorStr = factor.ToStringAsFactor;
                    // 从字符串中判断是否大于1（增益）或小于1（减益）
                    string color = factorStr.Contains("+") || factorStr.Contains("x") && !factorStr.Contains("x0") && !factorStr.Contains("x1.0") ? "#00FF00" : "#FF0000";
                    sb.AppendLine($"  · {factor.stat.LabelCap}: <color={color}>{factorStr}</color>");
                }
            }

            // 5. 常见特殊属性
            if (!Mathf.Approximately(data.hungerRateFactor, 1f))
            {
                string color = data.hungerRateFactor < 1f ? "#00FF00" : "#FF0000";
                sb.AppendLine($"  · {"HungerRate".Translate().CapitalizeFirst()}: <color={color}>{data.hungerRateFactor.ToStringByStyle(ToStringStyle.PercentOne, ToStringNumberSense.Factor)}</color>");
            }

            if (!Mathf.Approximately(data.painFactor, 1f))
            {
                string color = data.painFactor < 1f ? "#00FF00" : "#FF0000";
                sb.AppendLine($"  · {"Pain".Translate().CapitalizeFirst()}: <color={color}>{data.painFactor.ToStringByStyle(ToStringStyle.PercentOne, ToStringNumberSense.Factor)}</color>");
            }

            // 6. 附加热情
            if (def.forcedPassions != null && def.forcedPassions.Count > 0)
            {
                sb.AppendLine();
                sb.AppendLine("QING_Settings_Tip_ForcedPassions".Translate().Colorize(Color.yellow));
                foreach (var skillDef in def.forcedPassions)
                {
                    sb.AppendLine($"  - {skillDef.LabelCap}");
                }
            }

            // 7. 禁用工作
            if (def.disabledWorkTags != WorkTags.None)
            {
                sb.AppendLine();
                sb.AppendLine("QING_Settings_Tip_DisabledWork".Translate().Colorize(Color.yellow));
                foreach (WorkTags workTag in Enum.GetValues(typeof(WorkTags)))
                {
                    if (workTag != WorkTags.None && def.disabledWorkTags.HasFlag(workTag))
                    {
                        string workTagLabel = ("WorkTag_" + workTag).Translate();
                        sb.AppendLine($"  - {workTagLabel}");
                    }
                }
            }

            // 8. 免疫健康状态
            var immunityExtension = def.GetModExtension<TraitHediffImmunityExtension>();
            if (immunityExtension != null && immunityExtension.immuneHediffs != null && immunityExtension.immuneHediffs.Count > 0)
            {
                sb.AppendLine();
                sb.AppendLine("QING_Settings_Tip_Immune".Translate().Colorize(Color.yellow));
                List<string> hediffLabels = [];
                foreach (HediffDef hediffDef in immunityExtension.immuneHediffs)
                {
                    if (hediffDef != null)
                    {
                        hediffLabels.Add(hediffDef.LabelCap);
                    }
                }
                if (hediffLabels.Count > 0)
                {
                    sb.AppendLine($"  - {string.Join("QING_Settings_ListSeparator".Translate(), hediffLabels)}");
                }
            }

            // 9. 互斥特性
            if (Settings.ShowConflictingTraits && def.conflictingTraits != null && def.conflictingTraits.Count > 0)
            {
                sb.AppendLine();
                sb.AppendLine("QING_Settings_Tip_Conflicting".Translate().Colorize(Color.yellow));
                List<string> conflictingLabels = [];
                foreach (TraitDef conflictingDef in def.conflictingTraits)
                {
                    if (conflictingDef != null)
                    {
                        string traitLabel = GetTraitLabel(conflictingDef);
                        if (!string.IsNullOrEmpty(traitLabel))
                        {
                            conflictingLabels.Add(traitLabel);
                        }
                    }
                }
                if (conflictingLabels.Count > 0)
                {
                    sb.AppendLine($"- {string.Join("QING_Settings_ListSeparator".Translate(), conflictingLabels)}");
                }
            }

            string tip = AppendTagLine(sb.ToString().TrimEnd(), def);
            return tip + "\n\n" + (def.modContentPack?.Name ?? "Unknown").Colorize(Color.gray);
        }

        /// <summary>按原版 Trait.GetPermaThoughts 的条件匹配永久心情，仅使用定义数据。</summary>
        internal static void AppendStaticTraitEffects(StringBuilder sb, TraitDef def, TraitDegreeData data)
        {
            foreach (ThoughtDef thought in DefDatabase<ThoughtDef>.AllDefsListForReading)
            {
                if (thought.requiredTraits?.Contains(def) != true ||
                    (thought.RequiresSpecificTraitsDegree && thought.requiredTraitsDegree != data.degree) ||
                    !thought.IsSituational || thought.Worker is not ThoughtWorker_AlwaysActive ||
                    thought.stages.NullOrEmpty())
                    continue;

                sb.AppendLine();
                sb.Append($"  · {"PermanentMoodEffect".Translate()} {thought.stages[0].baseMoodEffect.ToStringByStyle(ToStringStyle.Integer, ToStringNumberSense.Offset)}");
            }
            if (data.painOffset != 0f)
            {
                sb.AppendLine();
                sb.Append($"  · {"Pain".Translate()} {data.painOffset.ToStringByStyle(ToStringStyle.PercentOne, ToStringNumberSense.Offset)}");
            }
        }

        /// <summary>
        /// 获取特性标签
        /// </summary>
        /// <param name="traitDef">特性定义</param>
        /// <returns>特性标签</returns>
        private static string GetTraitLabel(TraitDef traitDef)
        {
            if (traitDef == null)
                return "";

            // 尝试获取第一个degree的标签
            if (traitDef.degreeDatas != null && traitDef.degreeDatas.Count > 0)
            {
                string label = traitDef.degreeDatas[0].LabelCap;
                if (!string.IsNullOrEmpty(label))
                {
                    return label;
                }
            }

            // 如果degree标签为空，使用特性定义的标签
            string traitLabel = traitDef.LabelCap;

            // 如果特性标签也为空，使用defName
            if (string.IsNullOrEmpty(traitLabel))
            {
                traitLabel = traitDef.defName;
            }

            return traitLabel;
        }

        /// <summary>
        /// 绘制 section 标题
        ///
        /// 视觉交给 QingUI.SectionHeader（左侧 3px 竖色条 + 三段渐隐横线），
        /// 这里只负责向 Listing 要一块固定高度的区域。
        /// 高度取 TitleH + GapM，与旧实现（Medium 行高 + Gap(10)）基本一致，
        /// 因此所有调用方的整体排版不会因为换皮而漂移。
        /// </summary>
        /// <param name="listing">列表对象</param>
        /// <param name="label">标题文本</param>
        private void DrawSectionHeader(Listing_Standard listing, string label)
        {
            Rect rect = listing.GetRect(QingTheme.TitleH + QingTheme.GapM - QingTheme.GapXS);
            QingUI.SectionHeader(rect, label);
        }

        /// <summary>
        /// 绘制 section 标题（使用Rect）
        /// </summary>
        /// <param name="rect">绘制区域</param>
        /// <param name="label">标题文本</param>
        private void DrawSectionHeader(Rect rect, string label)
        {
            QingUI.SectionHeader(rect, label);
        }

        /// <summary>
        /// 截断字符串
        /// </summary>
        /// <param name="input">输入字符串</param>
        /// <param name="maxLength">最大长度</param>
        /// <returns>截断后的字符串</returns>
        private string Truncate(string input, int maxLength)
        {
            if (string.IsNullOrEmpty(input)) return input;
            if (input.Length <= maxLength) return input;
            return input.Substring(0, maxLength) + "...";
        }

        /// <summary>
        /// 应用特性修饰工作台设置
        /// 动态修改配方的 autoStripCorpses 字段
        /// 同时处理新鲜尸体和腐烂尸体配方
        /// </summary>
        public void ApplyTraitWorkbenchSettings()
        {
            // 需要应用设置的配方列表（所有涉及人类尸体的提取配方）
            string[] targetRecipes =
            [
                "QING_ExtractTraitData_Human",   // 新鲜人类尸体
                "QING_ExtractTraitData_Rotten"    // 腐烂尸体（包含人类）
            ];

            foreach (string recipeName in targetRecipes)
            {
                RecipeDef recipe = DefDatabase<RecipeDef>.GetNamedSilentFail(recipeName);
                if (recipe != null)
                {
                    recipe.autoStripCorpses = Settings.StripApparelFromHumanCorpse;
                }
            }
        }
    }
}
