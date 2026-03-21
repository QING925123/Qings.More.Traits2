using System;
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
        /// </summary>
        /// <param name="def">特性定义</param>
        /// <returns>特性等级</returns>
        public static int GetRandomDegree(TraitDef def)
        {
            if (def.degreeDatas.Count <= 1) return def.degreeDatas.Count > 0 ? def.degreeDatas[0].degree : 0;
            return def.degreeDatas.RandomElementByWeight(d => d.commonality).degree;
        }

        /// <summary>
        /// 格式化描述文本，处理占位符
        /// </summary>
        /// <param name="input">输入文本</param>
        /// <returns>格式化后的文本</returns>
        private string FormatDescription(string input)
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

        /// <summary>
        /// 获取详细的特性提示文本
        /// </summary>
        /// <param name="def">特性定义</param>
        /// <param name="data">特性等级数据</param>
        /// <returns>特性提示文本</returns>
        private string GetDetailedTraitTip(TraitDef def, TraitDegreeData data)
        {
            try
            {
                // 首先检查描述中是否包含PAWN占位符
                string desc = data.description ?? def.description;
                bool hasPawnPlaceholders = desc != null && (desc.Contains("{PAWN_") || desc.Contains("[PAWN_"));
                
                // 如果包含PAWN占位符，先使用FormatDescription处理
                if (hasPawnPlaceholders)
                {
                    // 先处理描述中的占位符
                    string formattedDesc = FormatDescription(desc);
                    
                    // 创建一个临时的pawn对象
                    Pawn temporaryPawn = CreateTemporaryPawn();
                    
                    // 创建一个临时的Trait对象
                    Trait trait = new(def, data.degree, false);
                    
                    // 使用临时pawn作为参数
                    string tipString = trait.TipString(temporaryPawn);
                    
                    // 检查tipString是否仍然包含未解析的占位符
                    if (tipString.Contains("{PAWN_") || tipString.Contains("[PAWN_"))
                    {
                        // 如果仍然包含占位符，使用FormatDescription再次处理
                        tipString = FormatDescription(tipString);
                    }
                    
                    // 构建结果
                    System.Text.StringBuilder sb = new();
                    sb.Append(tipString);
                    sb.AppendLine();
                    sb.AppendLine();
                    
                    // 添加mod信息
                    string modName = def.modContentPack?.Name ?? "Unknown";
                    sb.Append(modName.Colorize(Color.gray));
                    
                    return sb.ToString();
                }
                else
                {
                    // 如果没有PAWN占位符，直接创建临时pawn并调用TipString
                    Pawn temporaryPawn = CreateTemporaryPawn();
                    Trait trait = new(def, data.degree, false);
                    string tipString = trait.TipString(temporaryPawn);
                    
                    System.Text.StringBuilder sb = new();
                    sb.Append(tipString);
                    sb.AppendLine();
                    sb.AppendLine();
                    
                    string modName = def.modContentPack?.Name ?? "Unknown";
                    sb.Append(modName.Colorize(Color.gray));
                    
                    return sb.ToString();
                }
            }
            catch (Exception)
            {
                // 如果出现异常，使用回退方法
                return BuildFallbackDescription(def, data);
            }
        }
        
        /// <summary>
        /// 创建一个临时的pawn对象，用于解析PAWN占位符
        /// </summary>
        /// <returns>临时pawn对象</returns>
        private Pawn CreateTemporaryPawn()
        {
            // 创建一个临时的pawn对象
            Pawn pawn = new();
            
            // 设置基本属性
            pawn.Name = new NameSingle("青茗");
            pawn.gender = Gender.Male;
            
            // 初始化必要的组件
            pawn.story = new(pawn);
            pawn.story.traits = new(pawn);
            
            // 确保pawn有必要的组件来解析PAWN占位符
            pawn.ageTracker = new(pawn);
            pawn.health = new(pawn);
            pawn.needs = new(pawn);
            pawn.skills = new(pawn);
            
            return pawn;
        }
        
        /// <summary>
        /// 构建回退描述，处理没有pawn对象的情况
        /// </summary>
        /// <param name="def">特性定义</param>
        /// <param name="data">特性等级数据</param>
        /// <returns>回退描述文本</returns>
        private string BuildFallbackDescription(TraitDef def, TraitDegreeData data)
        {
            System.Text.StringBuilder sb = new();

            // 1. 基础描述（使用FormatDescription处理占位符）
            string desc = data.description ?? def.description;
            sb.Append(FormatDescription(desc));
            sb.AppendLine();

            // 2. 技能加成
            if (data.skillGains.Count > 0)
            {
                sb.AppendLine();
                foreach (var sg in data.skillGains)
                {
                    sb.AppendLine($"  · {sg.skill.LabelCap}: {sg.amount.ToStringWithSign()}");
                }
            }

            // 3. 属性偏移
            if (data.statOffsets != null)
            {
                foreach (var offset in data.statOffsets)
                {
                    sb.AppendLine($"  · {offset.stat.LabelCap}: {offset.ValueToStringAsOffset}");
                }
            }

            // 4. 属性系数
            if (data.statFactors != null)
            {
                foreach (var factor in data.statFactors)
                {
                    sb.AppendLine($"  · {factor.stat.LabelCap}: {factor.ToStringAsFactor}");
                }
            }

            // 5. 常见特殊属性
            if (!Mathf.Approximately(data.hungerRateFactor, 1f))
                sb.AppendLine($"  · {"HungerRate".Translate().CapitalizeFirst()}: {data.hungerRateFactor.ToStringByStyle(ToStringStyle.PercentOne, ToStringNumberSense.Factor)}");

            if (!Mathf.Approximately(data.painFactor, 1f))
                sb.AppendLine($"  · {"Pain".Translate().CapitalizeFirst()}: {data.painFactor.ToStringByStyle(ToStringStyle.PercentOne, ToStringNumberSense.Factor)}");

            // 6. 附加热情
            if (def.forcedPassions != null && def.forcedPassions.Count > 0)
            {
                sb.AppendLine();
                sb.AppendLine("附加热情:");
                foreach (var skillDef in def.forcedPassions)
                {
                    sb.AppendLine($"  - {skillDef.LabelCap}");
                }
            }

            // 7. 禁用工作
            if (def.disabledWorkTags != WorkTags.None)
            {
                sb.AppendLine();
                sb.AppendLine("禁用工作:");
                foreach (WorkTags workTag in Enum.GetValues(typeof(WorkTags)))
                {
                    if (workTag != WorkTags.None && def.disabledWorkTags.HasFlag(workTag))
                    {
                        string workTagLabel = ("WorkTag_" + workTag).Translate();
                        sb.AppendLine($"  - {workTagLabel}");
                    }
                }
            }

            return sb.ToString();
        }

        /// <summary>
        /// 绘制 section 标题
        /// </summary>
        /// <param name="listing">列表对象</param>
        /// <param name="label">标题文本</param>
        private void DrawSectionHeader(Listing_Standard listing, string label)
        {
            Text.Font = GameFont.Medium;
            GUI.color = new Color(0.4f, 0.8f, 1f);
            listing.Label(label);
            GUI.color = Color.white;
            Text.Font = GameFont.Small;
            listing.GapLine(4f);
            listing.Gap(10f);
        }

        /// <summary>
        /// 绘制 section 标题（使用Rect）
        /// </summary>
        /// <param name="rect">绘制区域</param>
        /// <param name="label">标题文本</param>
        private void DrawSectionHeader(Rect rect, string label)
        {
            Text.Font = GameFont.Medium;
            GUI.color = new Color(0.4f, 0.8f, 1f);
            Widgets.Label(rect, label);
            GUI.color = Color.white;
            Text.Font = GameFont.Small;
            Widgets.DrawLineHorizontal(rect.x, rect.yMax + 8f, rect.width);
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
    }
}