using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using RimWorld;
using Verse;
using QING_Traits.Patches;
using QING_Traits.CacheSystem;
using QING_Traits.PatchSystem.Need;

namespace QING_Traits;

/// <summary>
/// Character Editor 直接编辑 allTraits，不经过 TraitSet 的增删事件。
/// 在编辑器的操作边界比较前后列表，绝不拦截全局 List.Clear 或重置角色。
/// </summary>
[StaticConstructorOnStartup]
internal static class CharacterEditorPatch
{
    private sealed class Edit(Pawn pawn)
    {
        internal readonly Pawn Pawn = pawn;
        internal readonly List<Trait> Before = pawn.story.traits?.allTraits is { } list ? [.. list] : [];
        internal Edit Previous;
    }

    // 整组重抽内部会再调用多次 AddTrait。仅在本次同步调用内合并，异常也必须退出。
    [ThreadStatic] private static Edit randomEdit;
    private static readonly PropertyInfo Api;
    private static readonly PropertyInfo SelectedPawn;

    // 编辑器没有为历史特性记录加成来源。只撤销本次游戏中确实由这里授予的增量。
    private static readonly ConditionalWeakTable<Trait, TraitSkillChanges> Grants = new();

    static CharacterEditorPatch()
    {
        var tool = AccessTools.TypeByName("CharacterEditor.TraitTool");
        if (tool == null) return;
        try
        {
            var harmony = PatchSystem.PatchRegistry.GetFallbackChannel(
                "QING_Traits.CharacterEditorPatch", PatchSystem.PatchFallbackReason.ExternalModCompat,
                "Patch_角色编辑器.cs", "CharacterEditor");
            var add = AccessTools.Method(tool, "AddTrait",
                [typeof(Pawn), typeof(TraitDef), typeof(TraitDegreeData), typeof(bool), typeof(bool), typeof(Trait)]);
            var remove = AccessTools.Method(tool, "RemoveTrait", [typeof(Pawn), typeof(Trait)]);
            if (add != null)
                harmony.Patch(add, prefix: Hook(nameof(BeforeAdd)), postfix: Hook(nameof(AfterEdit)));
            if (remove != null)
                harmony.Patch(remove, prefix: Hook(nameof(BeforeRemove)), postfix: Hook(nameof(AfterEdit)));

            var editor = AccessTools.TypeByName("CharacterEditor.CEditor");
            var bio = AccessTools.TypeByName("CharacterEditor.CEditor+EditorUI+BlockBio");
            if (editor == null || bio == null || add == null) return;
            Api = AccessTools.Property(editor, "API");
            SelectedPawn = AccessTools.Property(editor, "Pawn");
            var random = AccessTools.Method(bio, "ARandomTraits", Type.EmptyTypes);
            if (random == null || Api == null || SelectedPawn == null) return;
            harmony.Patch(random, prefix: Hook(nameof(BeforeRandom)), finalizer: Hook(nameof(EndRandom)));
            LogUtil.DeferDetail("外部 Mod 兼容", "角色编辑器 · 特性编辑与整组重抽");
        }
        catch (Exception ex)
        {
            LogUtil.Warning($"[QING] 角色编辑器特性兼容补丁装配失败：{ex}");
        }
    }

    private static HarmonyMethod Hook(string name) => new(typeof(CharacterEditorPatch), name);

    private static void BeforeRandom(out Edit __state)
    {
        __state = null;
        if (Api.GetValue(null) is not { } api || SelectedPawn.GetValue(api) is not Pawn pawn ||
            pawn.story?.traits?.allTraits == null) return;
        __state = new Edit(pawn) { Previous = randomEdit };
        randomEdit = __state;
    }

    // void Finalizer 保留原始异常。即使编辑器只完成了一部分，也按最终列表收尾。
    private static void EndRandom(Edit __state)
    {
        if (__state == null) return;
        randomEdit = __state.Previous;
        Sync(__state, true);
    }

    private static void BeforeAdd(Pawn pawn, bool random, ref bool doChangeSkillValue, out Edit __state)
    {
        __state = null;
        if (pawn?.story == null) return;
        if (random && randomEdit?.Pawn == pawn)
        {
            // 编辑器逐项加等级，却在下一次重抽直接 Clear。统一在差集上加减实际值。
            doChangeSkillValue = false;
            return;
        }
        __state = new Edit(pawn);
    }

    private static void BeforeRemove(Pawn pawn, out Edit __state) =>
        __state = pawn?.story == null ? null : new Edit(pawn);

    private static void AfterEdit(Edit __state)
    {
        if (__state != null) Sync(__state, false);
    }

    private static void Sync(Edit edit, bool reroll)
    {
        var pawn = edit.Pawn;
        if (pawn.story?.traits?.allTraits is not { } current) return;
        var added = new List<Trait>(current);
        using var batch = GameComponent_HediffExtension.BeginFullCheckBatch();
        foreach (var old in edit.Before)
        {
            if (old?.def == null) continue;
            int index = added.FindIndex(t => ReferenceEquals(t, old));
            if (index < 0)
                index = added.FindIndex(t => t?.def == old.def && t.Degree == old.Degree);
            if (index >= 0)
            {
                // 同等级重抽只换实例，不重置护盾、技能冷却或再次奖励。
                var replacement = added[index];
                added.RemoveAt(index);
                if (old != replacement && Grants.TryGetValue(old, out var prior))
                {
                    Grants.Remove(old);
                    Grants.AddOrUpdate(replacement, prior);
                }
                continue;
            }

            if (Grants.TryGetValue(old, out var changes))
            {
                // 单项编辑的等级由编辑器负责，热情由本兼容层负责。
                changes.Undo(pawn, includeLevels: reroll);
                Grants.Remove(old);
            }
            if (current.Exists(t => t?.def == old.def && t.Degree == old.Degree)) continue;
            TraitAbilityUtility.OnTraitRemoved(pawn, old);
            TraitHediffUtility.OnTraitRemoved(pawn, old);
        }

        foreach (var trait in added)
        {
            if (trait?.def == null || trait.Suppressed) continue;
            TraitAbilityUtility.OnTraitAdded(pawn, trait);
            TraitHediffUtility.OnTraitAdded(pawn, trait);
            var changes = TraitSkillChanges.From(trait.def, trait.CurrentData, includeLevels: reroll);
            Grants.AddOrUpdate(trait, changes.Apply(pawn));
            // 手动添加由 MessageSystem 的 AddTrait 补丁通知。随机入口的参数 traitDef 为空。
            if (reroll) Qing_MessagePatcher.OnTraitAdded(pawn, trait);
        }
        BodyPartHealthFactorCache.SetFactor(pawn);
        if (reroll)
            TraitNeedSync_特性需求同步.Sync(pawn, "CharacterEditor.ARandomTraits", rebuildNeedCache: true);
    }
}
