#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace QING_Traits;

/// <summary>角色卡与候选列表共用同一悬停生命周期，候选预览不引用真实角色。</summary>
internal static class TraitMechanismHover
{
    private static MethodInfo? target, editorRow, editorOwned;
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<TraitDegreeData, Trait> Previews = new();
    private static readonly MethodInfo Tip = AccessTools.Method(typeof(TooltipHandler), nameof(TooltipHandler.TipRegion),
        [typeof(Rect), typeof(TipSignal)]);
    private static KeyBindingDef? key, pinKey;
    internal static KeyBindingDef? Key => key ??= DefDatabase<KeyBindingDef>.GetNamedSilentFail("QING_ExpandTraitMechanisms");
    internal static KeyBindingDef? PinKey => pinKey ??= DefDatabase<KeyBindingDef>.GetNamedSilentFail("QING_PinTraitMechanisms");
    internal static string CodeLabel(KeyCode code) => code switch
    {
        KeyCode.None => "QING_Mech_None".Translate().ToString(),
        KeyCode.Mouse2 => "QING_Mech_Middle".Translate().ToString(),
        _ => code.ToStringReadable()
    };

    internal static string BindingLabel(KeyBindingDef? def)
    {
        if (def == null || !KeyPrefs.KeyPrefsData.keyPrefs.TryGetValue(def, out var binding))
            return CodeLabel(KeyCode.None);
        var a = binding.keyBindingA;
        var b = binding.keyBindingB;
        if (a == KeyCode.None) return CodeLabel(b);
        if (b == KeyCode.None || a == b) return CodeLabel(a);
        if (a is KeyCode.LeftShift or KeyCode.RightShift && b is KeyCode.LeftShift or KeyCode.RightShift)
            return "Shift";
        return CodeLabel(a) + " / " + CodeLabel(b);
    }

    internal static string KeyLabel => BindingLabel(Key);

    // 只有浮窗或来源行捕获了按下事件才拦截对应的松开，避免编辑器继续处理同一次点击。
    private static KeyCode captured;
    internal static bool PinPressed
    {
        get
        {
            var e = Event.current;
            if (e.type is not (EventType.MouseDown or EventType.KeyDown) ||
                PinKey is not { } def || !KeyPrefs.KeyPrefsData.keyPrefs.TryGetValue(def, out var binding))
                return false;
            if (e.type == EventType.KeyDown && Find.WindowStack.AnySearchWidgetFocused) return false;
            var code = EventCode(e);
            return code != KeyCode.None && (binding.keyBindingA == code || binding.keyBindingB == code);
        }
    }

    private static KeyCode EventCode(Event e) =>
        e.type is EventType.MouseUp or EventType.MouseDown && e.button is >= 0 and <= 6
            ? (KeyCode)((int)KeyCode.Mouse0 + e.button) : e.keyCode;

    internal static bool CapturePin()
    {
        var e = Event.current;
        var code = EventCode(e);
        bool repeat = e.type == EventType.KeyDown && code == captured;
        captured = code;
        e.Use();
        return !repeat;
    }

    internal static void ConsumeRelease()
    {
        var e = Event.current;
        if (captured == KeyCode.None) return;
        if (e.type is EventType.MouseUp or EventType.KeyUp && EventCode(e) == captured)
        {
            captured = KeyCode.None;
            e.Use();
        }
        else if (e.type == EventType.Repaint && !Input.GetKey(captured))
            captured = KeyCode.None;
    }

    internal static void Install(Harmony harmony)
    {
        InstallEditor(harmony);
        InstallOwnedRows(harmony);
        var candidates = typeof(CharacterCardUtility).GetNestedTypes(BindingFlags.Public | BindingFlags.NonPublic)
            .SelectMany(t => AccessTools.GetDeclaredMethods(t))
            .Where(m => m.ReturnType == typeof(void) && m.GetParameters() is var p && p.Length == 2 &&
                p[0].ParameterType == typeof(Rect) && p[1].ParameterType == typeof(Trait))
            // 测量行高和实际绘制的委托签名相同，只有后者注册提示。
            .Where(m => PatchProcessor.GetOriginalInstructions(m).Count(c => c.Calls(Tip)) == 1).ToList();
        if (candidates.Count != 1)
        {
            Log.Warning("[QING] Trait card draw delegate count: " + candidates.Count + ". Keeping vanilla tooltips.");
            return;
        }
        target = candidates[0];
        harmony.Patch(target, transpiler: new HarmonyMethod(typeof(TraitMechanismHover), nameof(ReplaceTip)));
    }

    internal static void Remove(Harmony harmony)
    {
        if (editorOwned != null) harmony.Unpatch(editorOwned, HarmonyPatchType.Transpiler, harmony.Id);
        if (editorRow != null) harmony.Unpatch(editorRow, HarmonyPatchType.Transpiler, harmony.Id);
        if (target != null) harmony.Unpatch(target, HarmonyPatchType.Transpiler, harmony.Id);
    }

    // Character Editor 1.7 的选择列表只在这个值类型特化中传入特性和程度。
    // 保留原来的筛选、滚动、行命中与点击逻辑，不拦截全局 TipRegion。
    private static void InstallEditor(Harmony harmony)
    {
        var listing = AccessTools.TypeByName("CharacterEditor.Listing_X");
        if (listing == null) return;
        try
        {
            var method = AccessTools.GetDeclaredMethods(listing).SingleOrDefault(m =>
                m.Name == "SelectableText" && !m.IsStatic && m.IsGenericMethodDefinition &&
                m.GetGenericArguments().Length == 1 && m.GetParameters() is var p &&
                p.Length == 14 && p[10].ParameterType == m.GetGenericArguments()[0]);
            if (method == null)
            {
                Log.Warning("[QING] Character Editor trait list signature changed. Keeping editor tooltips.");
                return;
            }
            editorRow = method.MakeGenericMethod(typeof(KeyValuePair<TraitDef, TraitDegreeData>));
            harmony.Patch(editorRow, transpiler: new HarmonyMethod(typeof(TraitMechanismHover), nameof(ReplaceTip)));
        }
        catch (Exception ex)
        {
            Log.Warning("[QING] Character Editor trait preview unavailable: " + ex.Message);
        }
    }

    // 编辑已有特性时走非泛型 TraitListView。仅替换悬停分支的 Ftooltip(trait)，
    // 沿用原行的局部矩形，不改导航按钮和其他类型的列表。
    private static void InstallOwnedRows(Harmony harmony)
    {
        var widgets = AccessTools.TypeByName("CharacterEditor.SZWidgets");
        if (widgets == null) return;
        try
        {
            editorOwned = AccessTools.GetDeclaredMethods(widgets).SingleOrDefault(m =>
                m.Name == "TraitListView" && m.IsStatic && m.GetParameters() is { Length: 13 } p &&
                p[12].ParameterType == typeof(Func<Trait,string>));
            if (editorOwned == null)
            {
                Log.Warning("[QING] Character Editor owned trait list not found.");
                return;
            }
            harmony.Patch(editorOwned, transpiler: new HarmonyMethod(typeof(TraitMechanismHover), nameof(ReplaceOwnedTip)));
        }
        catch (Exception ex)
        {
            Log.Warning("[QING] Character Editor owned traits unavailable: " + ex.Message);
        }
    }

    private static IEnumerable<CodeInstruction> ReplaceOwnedTip(IEnumerable<CodeInstruction> instructions)
    {
        var code = instructions.ToList();
        var over = AccessTools.Method(typeof(Mouse), nameof(Mouse.IsOver), [typeof(Rect)]);
        var invoke = AccessTools.Method(typeof(Func<Trait,string>), "Invoke");
        int hit = code.FindIndex(c => c.Calls(over));
        int call = code.FindIndex(c => c.Calls(invoke));
        if (hit < 1 || !code[hit-1].IsLdloc() || call <= hit + 1 ||
            code.Count(c => c.Calls(over)) != 1 || code.Count(c => c.Calls(invoke)) != 2 ||
            !code[call-2].IsLdarg(12) || !code[call-1].IsLdloc())
        {
            Log.Warning("[QING] Character Editor hover branch changed. Keeping editor tooltips.");
            return code;
        }
        var load = new CodeInstruction(code[hit-1].opcode, code[hit-1].operand);
        load.labels.AddRange(code[call].labels);
        code[call].labels.Clear();
        code[call].opcode = OpCodes.Call;
        code[call].operand = AccessTools.Method(typeof(TraitMechanismHover), nameof(OwnedTip));
        code.Insert(call, load);
        return code;
    }

    private static string OwnedTip(Func<Trait,string> getter, Trait trait, Rect rect)
    {
        if (trait?.def == null) return "";
        ShowRow(rect, new TipSignal(() => getter(trait), trait.GetHashCode()), trait);
        return "";
    }

    private static void EditorTip(Rect rect, TipSignal tip, KeyValuePair<TraitDef,TraitDegreeData> row)
        => Selection(rect, row.Key, row.Value, tip);

    internal static void Selection(Rect rect, TraitDef def, TraitDegreeData data, TipSignal tip)
    {
        if (!Mouse.IsOver(rect)) return;
        if (def == null || data == null)
        {
            TooltipHandler.TipRegion(rect, tip);
            return;
        }
        if (!Previews.TryGetValue(data, out var preview))
            Previews.Add(data, preview = new Trait(def, data.degree, false));
        ShowRow(rect, tip, preview);
    }

    private static void ShowRow(Rect rect, TipSignal tip, Trait preview)
    {
        var wrap = Text.WordWrap;
        var align = Text.Anchor;
        try
        {
            Text.WordWrap = true;
            Text.Anchor = TextAnchor.UpperLeft;
            Region(rect, tip, preview);
        }
        finally { Text.WordWrap = wrap; Text.Anchor = align; }
    }

    private static IEnumerable<CodeInstruction> ReplaceTip(IEnumerable<CodeInstruction> instructions, MethodBase __originalMethod)
    {
        var code = instructions.ToList();
        if (code.Count(c => c.Calls(Tip)) != 1)
        {
            Log.Warning("[QING] Trait tooltip call changed. Keeping vanilla tooltips.");
            return code;
        }
        int i = code.FindIndex(c => c.Calls(Tip));
        bool editor = __originalMethod.DeclaringType?.FullName == "CharacterEditor.Listing_X";
        var arg = editor ? new CodeInstruction(OpCodes.Ldarg_S, (byte)11)
            : new CodeInstruction(__originalMethod.IsStatic ? OpCodes.Ldarg_1 : OpCodes.Ldarg_2);
        arg.labels.AddRange(code[i].labels);
        code[i].labels.Clear();
        code[i].operand = AccessTools.Method(typeof(TraitMechanismHover), editor ? nameof(EditorTip) : nameof(Region));
        code.Insert(i, arg);
        return code;
    }

    // 不跨存档持有 Pawn。主动关闭后须先离开该标签才能再次自动弹出。
    private static System.WeakReference<Trait>? hover;
    private static float since;
    private static int lastFrame = -10;
    private static bool dismissed;
    internal static void Dismiss(Trait trait)
    {
        if (hover != null && hover.TryGetTarget(out var current) && current == trait)
        {
            dismissed = true;
            lastFrame = Time.frameCount;
        }
    }

    // 原版 IsDown 在搜索框聚焦时直接返回 false。仅允许已绑定的 Shift 修饰键穿过搜索焦点。
    internal static bool Held => Key is { } key && (key.IsDown ||
        (Find.WindowStack.AnySearchWidgetFocused && KeyPrefs.KeyPrefsData.keyPrefs.TryGetValue(key, out var binding)
         && (ShiftHeld(binding.keyBindingA) || ShiftHeld(binding.keyBindingB))));

    private static bool ShiftHeld(KeyCode key) =>
        key is KeyCode.LeftShift or KeyCode.RightShift && Input.GetKey(key);

    private static void Region(Rect rect, TipSignal tip, Trait trait)
    {
        if (!Mouse.IsOver(rect)) return;
        if (trait?.def == null ||
            TraitMechanismExtension.For(trait.def, trait.CurrentData) is not { } sheet)
        {
            TooltipHandler.TipRegion(rect, tip);
            return;
        }
        var active = Find.WindowStack.WindowOfType<Window_TraitMechanism>();
        ConsumeRelease();
        if (active?.Subject == trait && !active.Released)
        {
            active.Touch();
            if (PinPressed) active.ToggleFromKey();
            return;
        }
        if (active?.Pinned == true || active?.OverPanels == true) return;
        bool pin = PinPressed;
        // 兼容把原版延迟提示改成静态文字的角色卡补丁。只修改局部 TipSignal 副本。
        if (tip.textGetter == null)
        {
            string original = tip.text;
            tip.textGetter = () => original.NullOrEmpty() ? trait.pawn == null ? trait.CurrentData.description ?? "" : trait.TipString(trait.pawn) : original;
            tip.text = null;
        }
        bool preview = trait.pawn == null;
        var settings = Qing_Mod.Settings;
        bool auto = settings?.ExpandTraitMechanisms == true;
        var keyDef = Key;
        bool bound = keyDef != null && keyDef.MainKey != KeyCode.None;
        if (!bound && !auto)
        {
            var full = tip.textGetter;
            tip.textGetter = () =>
            {
                string text = full() ?? "";
                return text.Contains(sheet.Preview) ? text : text + sheet.Preview;
            };
            TooltipHandler.TipRegion(rect, tip);
            return;
        }

        int frame = Time.frameCount;
        if (hover == null || !hover.TryGetTarget(out var current) || current != trait || frame - lastFrame > 1)
        {
            hover = new(trait);
            since = Time.realtimeSinceStartup;
            dismissed = false;
        }
        lastFrame = frame;
        active?.Close(false);
        bool manual = bound && ((!Find.WindowStack.AnySearchWidgetFocused && keyDef!.KeyDownEvent) ||
            ((!dismissed || pin) && Held));
        if (manual || (!dismissed && auto && Time.realtimeSinceStartup - since >= settings!.MechanismDelay))
        {
            // 由同一事件的本地坐标与屏幕坐标求偏移，兼容滚动区、不同 UI 缩放。
            var origin = UI.MousePositionOnUIInverted - Event.current.mousePosition;
            rect.x += origin.x;
            rect.y += origin.y;
            string left = tip.textGetter() ?? "";
            if (preview && !sheet.Preview.NullOrEmpty()) left = left.Replace(sheet.Preview, "");
            var window = new Window_TraitMechanism(trait, sheet, rect, Find.WindowStack.currentlyDrawnWindow, left, manual);
            if (pin && manual) window.PinFromOpeningKey();
            Find.WindowStack.Add(window);
            return;
        }
        if (Event.current.type != EventType.Repaint) return;
        // 收起后跳过原版的二次等待，鼠标仍停留时立即恢复原介绍。
        if (dismissed) tip.delay = 0f;
        var getter = tip.textGetter;
        tip.uniqueId = Gen.HashCombineInt(tip.uniqueId, trait.GetHashCode());
        tip.textGetter = () => Brief(getter(), bound, auto && !dismissed);
        TooltipHandler.TipRegion(rect, tip);
    }

    internal static string Brief(string text, bool bound, bool auto)
    {
        string hint = !bound ? "QING_Mech_Soon".Translate().ToString() :
            (auto ? "QING_Mech_Wait" : "QING_Mech_Hint").Translate(KeyLabel).ToString();
        return text + "\n\n<color=#8EDBD5>" + hint + "</color>";
    }
}
