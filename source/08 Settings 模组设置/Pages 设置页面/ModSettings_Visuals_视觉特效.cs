using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace QING_Traits;

public partial class Qing_Mod
{
    private readonly List<string> visualTabs = new(3);
    private readonly List<AbilityDef> audioRows = new();
    private readonly List<(string Id, string Label)> passiveRows = new();
    private readonly List<AbilityDef> activeRows = new();
    private readonly Vector2[] visualScroll = new Vector2[3];
    private readonly float[] visualHeight = [680f, 2200f, 1800f];
    private int visualPage;

    private void DoVisualSettings(Rect rect)
    {
        if (visualTabs.Count == 0)
        {
            visualTabs.Add("QING_Settings_Display".Translate());
            visualTabs.Add("QING_Settings_Effects".Translate());
            visualTabs.Add("QING_Audio_Tab".Translate().ToString());
            foreach (var def in DefDatabase<AbilityDef>.AllDefsListForReading)
                if (def.GetModExtension<QING_AbilityAudio>() != null) audioRows.Add(def);
            audioRows.Sort((a, b) => string.Compare(a.label, b.label, System.StringComparison.CurrentCulture));
            foreach (var id in QingPassiveFxAPI.Visuals.Keys)
            {
                var trait = DefDatabase<TraitDef>.GetNamedSilentFail(id);
                var label = trait?.degreeDatas is { Count: > 0 } ? trait.degreeDatas[0].label
                    : DefDatabase<HediffDef>.GetNamedSilentFail(id)?.label;
                if (label != null) passiveRows.Add((id, label));
            }
            foreach (var def in DefDatabase<AbilityDef>.AllDefsListForReading)
                if (def.defName is "QING_FireLane" or "QING_SwiftStep" ||
                    def.GetModExtension<QING_AbilityExtension_ContinuousFx>() != null)
                    activeRows.Add(def);
            activeRows.Sort((a,b) => string.Compare(a.label,b.label,System.StringComparison.CurrentCulture));
        }

        Rect bar = new(rect.x, rect.y, rect.width, QingUITabs.Height);
        int clicked = QingUITabs.Draw(bar, visualTabs, visualPage, QingUITabs.BarIdVisuals);
        if (clicked >= 0) visualPage = clicked;
        rect.yMin = bar.yMax + QingTheme.GapS;
        Rect view = new(0, 0, rect.width - QingTheme.ScrollbarW, Mathf.Max(visualHeight[visualPage], rect.height));
        QingUIScroll.Begin(rect, ref visualScroll[visualPage], view,
            visualPage switch { 0 => QingUIScroll.IdDisplay, 1 => QingUIScroll.IdVisualFx, _ => QingUIScroll.IdSkillAudio });
        Listing_Standard listing = new();
        listing.Begin(view);
        if (visualPage == 0) DrawDisplayOptions(listing);
        else if (visualPage == 1) DrawEffectOptions(listing);
        else DrawAudioOptions(listing);
        listing.End();
        QingUIScroll.End();
        visualHeight[visualPage] = listing.CurHeight + QingTheme.GapM;
    }

    private void DrawAudioOptions(Listing_Standard listing)
    {
        QingUIControls.Toggle(NextBlock(listing, QingTheme.RowH),
            "QING_Audio_Enable".Translate(), ref Settings.EnableSkillAudio);
        Settings.SkillAudioVolume = DrawLabeledIntSlider(NextBlock(listing, QingTheme.SliderH),
            "QING_Audio_Volume", Settings.SkillAudioVolume, 0, 100, QingTheme.Success, 17840);
        Settings.SkillChargeVolume = DrawLabeledIntSlider(NextBlock(listing, QingTheme.SliderH),
            "QING_Audio_Charge", Settings.SkillChargeVolume, 0, 100, QingTheme.Success, 17842);
        DrawSectionHeader(listing, "QING_Audio_Individual".Translate());
        string finish = "QING_Audio_Finish".Translate().ToString();
        string on = "QING_Audio_On".Translate().ToString();
        string off = "QING_Audio_Off".Translate().ToString();
        bool changed = false;
        foreach (var def in audioRows)
        {
            var audio = def.GetModExtension<QING_AbilityAudio>();
            Rect row = NextBlock(listing, QingTheme.RowH);
            float slot = row.width / 10f;
            QingUI.Label(new Rect(row.x, row.y, slot * 3.5f, row.height), def.label, QingTheme.TextMain);
            int count = audio.warmup?.Count ?? 0;
            float step = (audio.off == null ? 4.5f : 2.5f) * slot / System.Math.Max(4, count);
            for (int i = 0; i < count; i++)
                changed |= DrawSoundChoice(new Rect(row.x + 3.5f * slot + i * step, row.y, step - 8f, row.height),
                    (i + 1).ToString(), audio.warmup[i].sound);
            if (audio.off != null)
                changed |= DrawSoundChoice(new Rect(row.x + 6 * slot, row.y, 2 * slot - 8f, row.height), on, audio.finish);
            changed |= DrawSoundChoice(new Rect(row.x + 8 * slot, row.y, 2 * slot - 8f, row.height),
                audio.off != null ? off : finish, audio.off ?? audio.finish);
        }
        if (changed) WriteSettings();
    }

    private static bool DrawSoundChoice(Rect rect, string label, SoundDef sound)
    {
        if (sound == null) return false;
        bool enabled = Settings.SoundEnabled(sound);
        bool previous = enabled;
        Widgets.CheckboxLabeled(rect, label, ref enabled);
        if (previous == enabled) return false;
        if (enabled) Settings.MutedSkillSounds.Remove(sound.defName);
        else Settings.MutedSkillSounds.Add(sound.defName);
        return true;
    }

    private void DrawEffectOptions(Listing_Standard listing)
    {
        bool changed = QingUIControls.Toggle(NextBlock(listing, QingTheme.RowH),
            "QING_Settings_AllFx".Translate(), ref Settings.ShowAllFx, "QING_Settings_AllFx_Desc");
        changed |= QingUIControls.Toggle(NextBlock(listing, QingTheme.RowH),
            "QING_Settings_ActiveFx".Translate(), ref Settings.ShowActiveFx);
        changed |= QingUIControls.Toggle(NextBlock(listing, QingTheme.RowH),
            "QING_Settings_PassiveFx".Translate(), ref Settings.ShowPassiveFx, "QING_Settings_PassiveFx_Desc");
        changed |= QingUIControls.Toggle(NextBlock(listing, QingTheme.RowH),
            "QING_Settings_DeathFx".Translate(), ref Settings.ShowDeathFx);
        listing.Gap(QingTheme.GapM);
        DrawSectionHeader(listing, "QING_Settings_DeathFx".Translate());
        foreach (var def in DefDatabase<QING_DeathFxDef>.AllDefsListForReading)
            changed |= DrawEffectChoice(listing, def.defName, def.label);
        listing.Gap(QingTheme.GapM);
        DrawSectionHeader(listing, "QING_Settings_PassiveFx".Translate());
        foreach (var row in passiveRows)
            changed |= DrawEffectChoice(listing, row.Id, row.Label);
        listing.Gap(QingTheme.GapM);
        DrawSectionHeader(listing, "QING_Settings_ActiveFx".Translate());
        foreach (var def in activeRows)
            changed |= DrawEffectChoice(listing, def.defName, def.label);
        if (changed) WriteSettings();
    }

    private static bool DrawEffectChoice(Listing_Standard listing, string id, string label)
    {
        bool selected = Settings.Selected(id);
        if (!QingUIControls.Toggle(NextBlock(listing, QingTheme.RowH), label, ref selected)) return false;
        if (selected) Settings.VisualChoices.Remove(id);
        else Settings.VisualChoices[id] = false;
        return true;
    }

    private void DrawDisplayOptions(Listing_Standard listing)
    {
        // ========== UI显示设置 ==========
        DrawSectionHeader(listing, "QING_Settings_UI_Title".Translate());

        // 使用菜单区域包裹UI显示设置
        // 高度 = 10 行开关 × (RowH + GapS) + 段尾 GapM + 上下内边距 20
        // （说明小字已撤除，比原来少 40；阅历排除开关已挪到「通用 → 年龄分段特性设置」）
        Rect uiSettingsRect = NextBlock(listing, 424f);
        QingUI.Panel(uiSettingsRect);
        Rect innerUIRect = uiSettingsRect.ContractedBy(15f, 10f);

        Listing_Standard uiListing = new();
        uiListing.Begin(innerUIRect);

        // 1. 显示附加热情
        bool showPassions = Settings.ShowForcedPassions;
        QingUIControls.Toggle(uiListing.GetRect(QingTheme.RowH),
            "QING_Settings_UI_ShowForcedPassions".Translate(), ref Settings.ShowForcedPassions,
            "QING_Settings_UI_ShowForcedPassions_Tooltip");
        if (Settings.ShowForcedPassions != showPassions)
        {
            WriteSettings();
        }
        uiListing.Gap(QingTheme.GapS);

        // 2. 显示禁用工作
        bool showWorkTags = Settings.ShowDisabledWorkTags;
        QingUIControls.Toggle(uiListing.GetRect(QingTheme.RowH),
            "QING_Settings_UI_ShowDisabledWorkTags".Translate(), ref Settings.ShowDisabledWorkTags,
            "QING_Settings_UI_ShowDisabledWorkTags_Tooltip");
        if (Settings.ShowDisabledWorkTags != showWorkTags)
        {
            WriteSettings();
        }
        uiListing.Gap(QingTheme.GapS);

        // 3. 显示免疫健康状态
        bool showImmuneHediffs = Settings.ShowImmuneHediffs;
        QingUIControls.Toggle(uiListing.GetRect(QingTheme.RowH),
            "QING_Settings_UI_ShowImmuneHediffs".Translate(), ref Settings.ShowImmuneHediffs,
            "QING_Settings_UI_ShowImmuneHediffs_Tooltip");
        if (Settings.ShowImmuneHediffs != showImmuneHediffs)
        {
            WriteSettings();
        }
        uiListing.Gap(QingTheme.GapS);

        // 4. 显示互斥特性
        bool showConflictingTraits = Settings.ShowConflictingTraits;
        QingUIControls.Toggle(uiListing.GetRect(QingTheme.RowH),
            "QING_Settings_UI_ShowConflictingTraits".Translate(), ref Settings.ShowConflictingTraits,
            "QING_Settings_UI_ShowConflictingTraits_Tooltip");
        if (Settings.ShowConflictingTraits != showConflictingTraits)
        {
            WriteSettings();
        }
        uiListing.Gap(QingTheme.GapS);

        // 5. 显示技能遗忘速度
        bool showSkillForgetRate = Settings.ShowSkillForgetRate;
        QingUIControls.Toggle(uiListing.GetRect(QingTheme.RowH),
            "QING_Settings_UI_ShowSkillForgetRate".Translate(), ref Settings.ShowSkillForgetRate,
            "QING_Settings_UI_ShowSkillForgetRate_Tooltip");
        if (Settings.ShowSkillForgetRate != showSkillForgetRate)
        {
            WriteSettings();
        }
        uiListing.Gap(QingTheme.GapS);

        // 6. 显示特性排序按钮
        bool showTraitSortButton = Settings.showTraitSortButton;
        QingUIControls.Toggle(uiListing.GetRect(QingTheme.RowH),
            "QING_Settings_UI_ShowTraitSortButton".Translate(), ref Settings.showTraitSortButton,
            "QING_Settings_UI_ShowTraitSortButton_Tooltip");
        if (Settings.showTraitSortButton != showTraitSortButton)
        {
            WriteSettings();
        }
        uiListing.Gap(QingTheme.GapS);

        // 7. 显示联动解锁标签（DLC/联动Mod 归属标签，切换后即时生效）
        bool showCompatTags = Settings.ShowTraitCompatTags;
        QingUIControls.Toggle(uiListing.GetRect(QingTheme.RowH),
            "QING_Settings_UI_ShowCompatTags".Translate(), ref Settings.ShowTraitCompatTags,
            "QING_Settings_UI_ShowCompatTags_Tooltip");
        if (Settings.ShowTraitCompatTags != showCompatTags)
        {
            // 立即重建所有特性描述，无需重启游戏
            TraitCompatTagInjector.Apply(Settings.ShowTraitCompatTags);
            WriteSettings();
        }
        uiListing.Gap(QingTheme.GapS);

        // 7.5 显示特性池标签（注入式：特性自身不带标签，显示时才补「特性池：xxx」一行）
        bool showTraitPoolTags = Settings.ShowTraitPoolTags;
        QingUIControls.Toggle(uiListing.GetRect(QingTheme.RowH),
            "QING_Settings_UI_ShowTraitPoolTags".Translate(), ref Settings.ShowTraitPoolTags,
            "QING_Settings_UI_ShowTraitPoolTags_Tooltip");
        if (Settings.ShowTraitPoolTags != showTraitPoolTags)
        {
            WriteSettings();
        }
        uiListing.Gap(QingTheme.GapS);

        // 8. 界面动画（P4）：扫描线、呼吸光、开关拇指滑行、数值跳动。
        // 默认关 —— 纯装饰性动效，不该在玩家只想改个设置时挡路；
        // 低配机与晕动症玩家也默认不受影响，想要科技感的人自己打开。
        bool enableUIAnimations = Settings.EnableUIAnimations;
        QingUIControls.Toggle(uiListing.GetRect(QingTheme.RowH),
            "QING_Settings_UI_Animations".Translate(), ref Settings.EnableUIAnimations,
            "QING_Settings_UI_Animations_Desc");
        if (Settings.EnableUIAnimations != enableUIAnimations)
        {
            WriteSettings();
        }
        uiListing.Gap(QingTheme.GapM);

        bool showLimitMote = Settings.ShowLimitDamageMote;
        QingUIControls.Toggle(uiListing.GetRect(QingTheme.RowH),
            "QING_Settings_ShowLimitDamageMote".Translate(),
            ref Settings.ShowLimitDamageMote,
            "QING_Settings_ShowLimitDamageMote_Desc");
        if (showLimitMote != Settings.ShowLimitDamageMote)
        {
            WriteSettings();
        }

        uiListing.End();

        listing.Gap(30f);

        // ========== 染色覆盖设置 ==========
        DrawSectionHeader(listing, "QING_Settings_ColorOverride_Title".Translate());

        // 使用菜单区域包裹染色覆盖设置
        // 高度 = 1 行 RowH 34 + 上下内边距 20（说明小字已撤除）
        Rect colorOverrideRect = NextBlock(listing, 64f);
        QingUI.Panel(colorOverrideRect);
        Rect innerColorOverrideRect = colorOverrideRect.ContractedBy(15f, 10f);

        Listing_Standard colorOverrideListing = new();
        colorOverrideListing.Begin(innerColorOverrideRect);

        // 强制特性染色开关
        bool forceColorOverride = Settings.ForceColorOverride;
        QingUIControls.Toggle(colorOverrideListing.GetRect(QingTheme.RowH),
            "QING_Settings_ForceColorOverride".Translate(), ref Settings.ForceColorOverride,
            "QING_Settings_ForceColorOverride_Tooltip");
        if (Settings.ForceColorOverride != forceColorOverride)
        {
            WriteSettings();
            // 设置变更后重新应用颜色和补丁
            TraitRaritySystem.TraitColorLoader.ReloadColors();
            Qing_PatchManager.ReapplyColorPatches();
        }

        colorOverrideListing.End();
    }
}
