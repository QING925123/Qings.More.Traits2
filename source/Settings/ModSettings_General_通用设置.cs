using System;
using System.Collections.Generic;
using System.Linq;
using QING_Traits.Utilities;
using UnityEngine;
using Verse;
using Verse.Sound;
using RimWorld;

namespace QING_Traits
{
    /// <summary>
    /// 通用设置页面模块
    /// </summary>
    public partial class Qing_Mod
    {
        private Vector2 scrollPositionGeneral;

        /// <summary>
        /// 绘制通用设置页面
        /// </summary>
        /// <param name="inRect">绘制区域</param>
        private void DoGeneralSettings(Rect inRect)
        {
            // 简化内容高度计算，使用足够大的固定值
            // 避免使用临时Listing_Standard导致的重影问题
            float totalContentHeight = 5000f; // 设置为固定大值，确保滚动条范围足够大

            // 创建滚动视图
            Rect viewRect = new(0, 0, inRect.width - 16f, totalContentHeight);
            Widgets.BeginScrollView(inRect, ref scrollPositionGeneral, viewRect);

            float curY = 0f;

            // --- 分组 1: 全局系统控制 ---
            Rect section1Rect = new(0, curY, viewRect.width, 30f);
            DrawSectionHeader(section1Rect, "QING_Settings_General_Title".Translate());

            // 为全局系统控制添加独立区域（3 个开关项，高度按内容收缩）
            Rect generalArea = new(0, curY + 30f, viewRect.width, 165f);
            Widgets.DrawMenuSection(generalArea);
            Rect innerGeneral = generalArea.ContractedBy(15f, 10f);

            Listing_Standard generalList = new();
            generalList.Begin(innerGeneral);
            Rect logRect = generalList.GetRect(36f);
            Widgets.DrawHighlightIfMouseover(logRect);
            Widgets.CheckboxLabeled(logRect, "    " + "QING_Settings_DebugLog".Translate(), ref Settings.ShowDebugLog);
            TooltipHandler.TipRegion(logRect, "QING_Settings_DebugLog_Desc".Translate());

            Rect testMoodRect = generalList.GetRect(36f);
            Widgets.DrawHighlightIfMouseover(testMoodRect);
            Widgets.CheckboxLabeled(testMoodRect, "    " + "QING_Settings_TestMood".Translate(), ref Settings.EnableTestMood);
            TooltipHandler.TipRegion(testMoodRect, "QING_Settings_TestMood_Desc".Translate());

            // 事件触发框架：特性随机选择（勾选后不再弹三选一对话框，直接随机获得并发信告知）
            Rect randomTraitRect = generalList.GetRect(36f);
            Widgets.DrawHighlightIfMouseover(randomTraitRect);
            Widgets.CheckboxLabeled(randomTraitRect, "    " + "QING_Settings_RandomTraitSelection".Translate(), ref Settings.RandomTraitSelection);
            TooltipHandler.TipRegion(randomTraitRect, "QING_Settings_RandomTraitSelection_Desc".Translate());

            // 限伤飘字显示开关已迁移至"其他"页面的特性通知设置区块

            generalList.End();

            curY += 215f;

            // --- 分组 1.5: 特性修饰工作台设置 ---
            Rect section1_5Rect = new(0, curY, viewRect.width, 30f);
            DrawSectionHeader(section1_5Rect, "QING_Settings_TraitWorkbench_Title".Translate());

            // 为特性修饰工作台设置添加独立区域
            Rect workbenchArea = new(0, curY + 30f, viewRect.width, 80f);
            Widgets.DrawMenuSection(workbenchArea);
            Rect innerWorkbench = workbenchArea.ContractedBy(15f, 10f);

            Listing_Standard workbenchList = new();
            workbenchList.Begin(innerWorkbench);
            Rect stripRect = workbenchList.GetRect(36f);
            Widgets.DrawHighlightIfMouseover(stripRect);
            bool oldValue = Settings.StripApparelFromHumanCorpse;
            Widgets.CheckboxLabeled(stripRect, "    " + "QING_Settings_StripApparel".Translate(), ref Settings.StripApparelFromHumanCorpse);
            TooltipHandler.TipRegion(stripRect, "QING_Settings_StripApparel_Desc".Translate());
            
            // 如果设置发生变化，立即应用并保存
            if (oldValue != Settings.StripApparelFromHumanCorpse)
            {
                ApplyTraitWorkbenchSettings();
                Settings.Write();
            }
            workbenchList.End();

            curY += 130f;

            // --- 分组 2: 生存者特性限制 ---
            Rect section2Rect = new(0, curY, viewRect.width, 30f);
            DrawSectionHeader(section2Rect, "QING_Settings_TraitSlots_Title".Translate());

            // 为生存者特性限制添加独立区域
            Rect slotArea = new(0, curY + 30f, viewRect.width, 150f);
            Widgets.DrawMenuSection(slotArea);
            Rect innerSlot = slotArea.ContractedBy(15f, 10f);

            Listing_Standard inner = new();
            inner.Begin(innerSlot);
            inner.Label($"{"QING_Settings_MinTraitSlots".Translate()}: <color=#88ff88>{Settings.minTraitSlots}</color>");
            Settings.minTraitSlots = (int)inner.Slider(Settings.minTraitSlots, 0f, 10f);
            inner.Gap(12f);
            inner.Label($"{"QING_Settings_MaxTraitSlots".Translate()}: <color=#ff8888>{Settings.maxTraitSlots}</color>");
            Settings.maxTraitSlots = (int)inner.Slider(Settings.maxTraitSlots, 1f, 10f);
            if (Settings.maxTraitSlots < Settings.minTraitSlots) Settings.maxTraitSlots = Settings.minTraitSlots;
            inner.End();

            curY += 200f;
            
            // --- 分组 3: 特性概率系统 ---
            Rect section3Rect = new(0, curY, viewRect.width, 30f);
            DrawSectionHeader(section3Rect, "QING_Settings_TraitWeight_Title".Translate());

            // 为特性概率系统添加独立区域
            int maxTraitCount = Math.Max(Settings.maxTraitSlots, Math.Max(Settings.BabyTraitsMax, Settings.ChildrenTraitsMax));
            float weightAreaHeight = 100f + maxTraitCount * 60f + 100f; // 基础内容 + 每个特性条目的高度 + 按钮
            Rect weightArea = new(0, curY + 30f, viewRect.width, weightAreaHeight);
            Widgets.DrawMenuSection(weightArea);
            Rect innerWeight = weightArea.ContractedBy(15f, 10f);

            // 创建特性概率系统的内容区域
            Listing_Standard weightList = new();
            weightList.Begin(innerWeight);
            
            // 权重系统开关
            weightList.CheckboxLabeled("QING_Settings_TraitWeight_Enable".Translate(), ref Settings.EnableTraitWeightSystem);
            weightList.Gap(16f); // 增加间距
            
            if (Settings.EnableTraitWeightSystem)
            {
                // 显示权重说明
                weightList.Label("QING_Settings_TraitWeight_Desc".Translate());
                weightList.Gap(12f);
                
                // 确保概率分布已初始化
                Settings.UpdateProbabilities();
                
                // 计算当前总概率
                float totalProbability = Settings.TraitProbabilities.Values.Sum();
                
                // 显示总概率提示
                GUI.color = totalProbability > 1.01f ? Color.red : (totalProbability < 0.99f ? Color.yellow : Color.green);
                weightList.Label($"{"QING_Settings_TraitWeight_Total".Translate()}: {totalProbability:P2}");
                GUI.color = Color.white;
                
                if (totalProbability > 1.01f)
                {
                    GUI.color = new Color(1f, 0.8f, 0f);
                    weightList.Label("QING_Settings_TraitWeight_Over100".Translate());
                    GUI.color = Color.white;
                    weightList.Gap(12f);
                }
                else
                {
                    weightList.Gap(8f);
                }
                
                // 显示当前概率分布并提供调节滑块
                int min = Settings.minTraitSlots;
                int max = Settings.maxTraitSlots;
                
                for (int i = min; i <= max; i++)
                {
                    // 获取当前概率值
                    float probability = Settings.TraitProbabilities.TryGetValue(i, out float val) ? val : 0f;
                    
                    // 绘制标签和概率值
                    weightList.Label($"{i} {"QING_Settings_TraitWeight_Traits".Translate()}: {probability:P2}");
                    
                    // 添加滑块用于调节概率
                    float sliderValue = probability * 100f; // 转换为百分比显示
                    sliderValue = weightList.Slider(sliderValue, 0f, 100f);
                    
                    // 更新概率值
                    Settings.TraitProbabilities[i] = sliderValue / 100f;
                    weightList.Gap(16f); // 增加每个条目的间距，避免重叠
                }
                
                weightList.Gap(8f);
                
                // 归一化按钮
                if (weightList.ButtonText("QING_Settings_TraitWeight_Normalize".Translate()))
                {
                    Settings.NormalizeProbabilities(Settings.TraitProbabilities);
                }
                weightList.Gap(12f);
                
                // 重置概率按钮
                if (weightList.ButtonText("QING_Settings_TraitWeight_Reset".Translate()))
                {
                    Settings.TraitProbabilities.Clear();
                    Settings.ChildrenTraitProbabilities.Clear();
                    Settings.BabyTraitProbabilities.Clear();
                    Settings.UpdateProbabilities();
                }
            }
            else
            {
                // 权重系统关闭时的提示
                GUI.color = new Color(0.7f, 0.7f, 0.7f);
                weightList.Label("QING_Settings_TraitWeight_Disabled".Translate());
                GUI.color = Color.white;
            }
            
            // 结束当前列表
            weightList.End();
            
            curY += weightAreaHeight + 40f; // 特性概率系统内容高度 + 间距
            
            // 移动年龄分段设置到最下面（提示文本上方）
            // --- 分组 4: Biotech年龄分段设置 ---
            if (ModDetectionUtility.IsBiotechActive)
            {
                Rect section4Rect = new(0, curY, viewRect.width, 30f);
                DrawSectionHeader(section4Rect, "QING_Settings_AgeBased_Title".Translate());
                
                Rect ageArea = new(0, curY + 30f, viewRect.width, 220f);
                Widgets.DrawMenuSection(ageArea);
                Rect innerAge = ageArea.ContractedBy(15f, 10f);
                
                Listing_Standard ageList = new();
                ageList.Begin(innerAge);
                
                // 婴儿设置
                // 开关含义：启用自定义婴儿特性管理（清空原版后按设定数量生成）
                ageList.CheckboxLabeled("QING_Settings_NoTraitsForBabies".Translate(), ref Settings.NoTraitsForBabies);
                if (Settings.NoTraitsForBabies)
                {
                    ageList.Label($"{"QING_Settings_BabyTraitsMin".Translate()}: <color=#88ff88>{Settings.BabyTraitsMin}</color>");
                    Settings.BabyTraitsMin = (int)ageList.Slider(Settings.BabyTraitsMin, 0f, 5f);
                }
                ageList.Gap(12f);
                
                // 儿童设置
                // 开关含义：启用自定义儿童特性管理（清空原版后按设定数量生成）
                ageList.CheckboxLabeled("QING_Settings_NoTraitsForChildren".Translate(), ref Settings.NoTraitsForChildren);
                if (Settings.NoTraitsForChildren)
                {
                    ageList.Label($"{"QING_Settings_ChildrenTraitsMin".Translate()}: <color=#88ff88>{Settings.ChildrenTraitsMin}</color>");
                    Settings.ChildrenTraitsMin = (int)ageList.Slider(Settings.ChildrenTraitsMin, 0f, 8f);
                }
                
                ageList.End();
                
                curY += 270f;
            }

            GUI.color = new Color(0.7f, 0.7f, 0.7f);
            Text.Font = GameFont.Tiny;
            Widgets.Label(new Rect(0, curY, viewRect.width, 40f), "QING_Settings_TraitSlots_Note".Translate());
            Text.Font = GameFont.Small;
            GUI.color = Color.white;

            Widgets.EndScrollView();
        }
    }
}
