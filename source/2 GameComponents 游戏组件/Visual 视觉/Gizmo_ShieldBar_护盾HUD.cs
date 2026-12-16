using RimWorld;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Verse;
using HarmonyLib;
using QING_Traits.PatchSystem;

namespace QING_Traits
{
    /// <summary>
    /// 护盾条Gizmo：显示单个护盾状态的UI组件
    /// </summary>
    [StaticConstructorOnStartup]
    public class ShieldBarGizmo : Gizmo
    {
        /// <summary>护盾Hediff实例</summary>
        public Hediff_Shield shieldHediff;

        /// <summary>关联的Pawn</summary>
        private readonly Pawn pawn;

        /// <summary>缓存的护盾值</summary>
        private float cachedEnergy;
        /// <summary>缓存的最大护盾值</summary>
        private float cachedEnergyMax;
        /// <summary>缓存的护盾是否在冷却中</summary>
        private bool cachedIsInCooldown;

        /// <summary>缓存的护盾值文本（每 60 tick 随缓存刷新，避免每帧插值字符串分配）</summary>
        private string cachedShieldText = "";

        /// <summary>冷却提示文本（翻译结果缓存，避免每帧 Translate）</summary>
        private static string cachedCooldownText;

        /// <summary>文字描边偏移表（静态复用，避免每次绘制分配数组）</summary>
        private static readonly Vector2[] OutlineOffsets =
        [
            new Vector2(-1, -1), new Vector2(1, -1),
            new Vector2(-1, 1), new Vector2(1, 1),
            new Vector2(0, -1), new Vector2(0, 1),
            new Vector2(-1, 0), new Vector2(1, 0)
        ];

        /// <summary>护盾条满状态纹理</summary>
        private static readonly Texture2D FullShieldBarTex = SolidColorMaterials.NewSolidColorTexture(new Color(0.44f, 0.72f, 1f, 0.8f));
        /// <summary>护盾条背景纹理</summary>
        private static readonly Texture2D ShieldBackgroundTex = SolidColorMaterials.NewSolidColorTexture(new Color(0.2f, 0.3f, 0.4f, 0.8f));
        /// <summary>护盾条冷却纹理</summary>
        private static readonly Texture2D ShieldCooldownTex = SolidColorMaterials.NewSolidColorTexture(new Color(0.6f, 0.2f, 0.2f, 0.8f));
        
        /// <summary>
        /// 纹理缓存（Key = 颜色）
        ///
        /// 为什么需要：SolidColorMaterials.NewSolidColorTexture 每次都会 new 一个 Texture2D（2×2）并 Apply，
        /// 护盾条是每帧绘制的 GUI，直接在绘制里调用会持续产生纹理对象。
        ///
        /// 键必须是「有限集合」：
        ///   · uiFillColor / uiBackgroundColor 来自护盾 Def → 每种 Def 一个值，天然有限；
        ///   · 填充色的亮度随护盾能量**连续**变化，所以在 GetFillTexture 里先把亮度量化到固定档位 ——
        ///     否则每个能量值都会生成一个新键、新纹理，长时间游玩后缓存无界增长（这是修复前的真实问题）。
        ///
        /// 为什么丢弃时不 Destroy：这些纹理会在 GUI.DrawTexture 中即时使用，
        /// 销毁正在绘制的纹理会触发 Unity 错误；2×2 纹理成本极低，
        /// 所以只做「容量护栏 + 整体丢弃」，把回收交给 GC / Unity 在安全时机处理。
        /// </summary>
        private static readonly Dictionary<Color, Texture2D> textureCache = [];

        /// <summary>纹理缓存容量上限：正常玩法远达不到，仅作防止无界增长的护栏</summary>
        private const int TextureCacheLimit = 256;

        /// <summary>填充色亮度量化档数：把连续的能量值映射到有限档位，保证缓存键有界</summary>
        private const int FillBrightnessSteps = 32;

        /// <summary>
        /// 护盾条Gizmo的构造函数
        /// </summary>
        /// <param name="shieldHediff">护盾健康状态</param>
        /// <param name="pawn">所属的小人</param>
        public ShieldBarGizmo(Hediff_Shield shieldHediff, Pawn pawn)
        {
            this.shieldHediff = shieldHediff;
            this.pawn = pawn;
            // 【阶段四修复】排序抖动原先用 shieldHediff.Label.GetHashCode()：
            // 字符串哈希在不同运行时 / 进程间不保证一致，联机两端同一条护盾条的图标顺序会不同
            // （纯视觉、不影响游戏状态，但会让两端 HUD 看起来不一样）。
            // 改用跨进程稳定的 DeterministicStringHash，并用位掩码取非负 ——
            // 原写法 % 100 碰到负哈希会得到负数，把图标排到最前面；顺带收敛到 [10, 20) 区间内。
            this.Order = 10f + (MPSafeRandom.DeterministicStringHash(shieldHediff.Label) & 0x7FFFFFFF) % 100 * 0.1f;
            UpdateCache();
        }

        /// <summary>
        /// 更新缓存的护盾状态
        /// </summary>
        public void UpdateCache()
        {
            if (shieldHediff != null)
            {
                cachedEnergy = shieldHediff.Energy;
                cachedEnergyMax = shieldHediff.EnergyMax;
                cachedIsInCooldown = shieldHediff.IsShieldInCooldown;
                cachedShieldText = $"{Mathf.FloorToInt(cachedEnergy)}/{Mathf.FloorToInt(cachedEnergyMax)}";
            }
        }

        /// <summary>
        /// Gizmo的GUI绘制方法
        /// </summary>
        public override GizmoResult GizmoOnGUI(Vector2 topLeft, float maxWidth, GizmoRenderParms parms)
        {
            if (shieldHediff == null || shieldHediff.Props == null)
            {
                return new GizmoResult(GizmoState.Clear);
            }

            // 每60帧更新一次缓存（1秒）
            if (GenTicks.TicksGame % 60 == 0)
            {
                UpdateCache();
            }

            // 计算Gizmo尺寸
            float width = Mathf.Min(maxWidth, shieldHediff.Props.uiWidth);
            float height = shieldHediff.Props.uiHeight;
            float spacing = shieldHediff.Props.uiSpacing;
            Rect rect = new(topLeft.x, topLeft.y, width, height + spacing);

            // 绘制背景
            Widgets.DrawWindowBackground(rect);

            // 绘制护盾条
            Rect barRect = new(rect.x + 5f, rect.y + 5f, width - 10f, height - 10f);
            DrawShieldBar(barRect);

            // 处理鼠标悬停
            if (Mouse.IsOver(rect))
            {
                string tooltip = GetTooltip();
                if (!string.IsNullOrEmpty(tooltip))
                {
                    TooltipHandler.TipRegion(rect, tooltip);
                }
            }

            return new GizmoResult(GizmoState.Clear);
        }

        /// <summary>
        /// 绘制护盾条
        /// </summary>
        private void DrawShieldBar(Rect barRect)
        {
            // 计算护盾值百分比
            float energyPercent = Mathf.Clamp01(cachedEnergy / Mathf.Max(1f, cachedEnergyMax));

            // 保存原始颜色
            Color originalColor = GUI.color;

            // 绘制背景
            Color bgColor = shieldHediff.Props.uiBackgroundColor;
            Texture2D bgTex = GetCachedTexture(bgColor);
            Widgets.FillableBar(barRect, 1f, bgTex);

            // 检查护盾是否在冷却中
            if (cachedIsInCooldown)
            {
                // 绘制冷却状态的护盾条
                float cooldownPercent = Mathf.Clamp01((float)(GenTicks.TicksGame - shieldHediff.shieldBrokenTick) / (float)shieldHediff.Props.BrokenCooldownTicks);
                Rect cooldownRect = new(barRect.x, barRect.y, barRect.width * cooldownPercent, barRect.height);

                Color cooldownColor = shieldHediff.Props.uiBackgroundColor;
                cooldownColor.r = Mathf.Min(1f, cooldownColor.r * 1.5f + 0.5f);
                cooldownColor.g = Mathf.Max(0f, cooldownColor.g * 0.5f);
                cooldownColor.b = Mathf.Max(0f, cooldownColor.b * 0.5f);
                Texture2D cooldownTex = GetCachedTexture(cooldownColor);
                GUI.DrawTexture(cooldownRect, cooldownTex);

                // 添加冷却动画效果
                float pulse = Mathf.PingPong(Time.time * 0.75f, 0.6f) + 0.4f;
                GUI.color = new Color(1f, 0.3f, 0.3f, pulse);
                Widgets.DrawTextureFitted(barRect, TexUI.HighlightTex, 0.6f, 1f);

                // 添加红色边框闪烁效果
                GUI.color = new Color(1f, 0.2f, 0.2f, pulse * 0.8f);
                Widgets.DrawBox(barRect, 2);

                // 绘制冷却文本
                Text.Font = GameFont.Tiny;
                Text.Anchor = TextAnchor.MiddleCenter;
                // 玩家可见：护盾条上的冷却提示，走 Keyed 翻译 key
                // 文本缓存：翻译结果只解析一次，不在每帧重复 Translate
                cachedCooldownText ??= "QING_Gizmo_ShieldCooldown".Translate();
                string cooldownText = cachedCooldownText;
                GUI.color = Color.black;
                foreach (Vector2 offset in OutlineOffsets)
                {
                    Rect offsetRect = new(barRect.x + offset.x, barRect.y + offset.y, barRect.width, barRect.height);
                    Widgets.Label(offsetRect, cooldownText);
                }
                GUI.color = new Color(1f, 0.4f, 0.4f, pulse);
                Widgets.Label(barRect, cooldownText);
            }
            else
            {
                // 绘制正常状态的护盾条
                Texture2D fillTex = GetFillTexture(energyPercent);
                Widgets.FillableBar(barRect, energyPercent, fillTex);

                // 绘制护盾值文本（缓存于 UpdateCache，避免每帧插值字符串分配）
                Text.Font = GameFont.Tiny;
                Text.Anchor = TextAnchor.MiddleCenter;
                string shieldText = cachedShieldText;
                GUI.color = Color.black;
                foreach (Vector2 offset in OutlineOffsets)
                {
                    Rect offsetRect = new(barRect.x + offset.x, barRect.y + offset.y, barRect.width, barRect.height);
                    Widgets.Label(offsetRect, shieldText);
                }
                GUI.color = Color.white;
                Widgets.Label(barRect, shieldText);
            }

            // 恢复原始颜色
            GUI.color = originalColor;
            Text.Anchor = TextAnchor.UpperLeft;
        }

        /// <summary>
        /// 获取护盾条填充纹理
        /// </summary>
        private Texture2D GetFillTexture(float energyPercent)
        {
            if (shieldHediff == null || shieldHediff.Props == null)
            {
                return FullShieldBarTex;
            }

            Color fillColor = shieldHediff.Props.uiFillColor;
            // 亮度随能量连续变化，必须先量化成有限档位 ——
            // 否则 Color 作缓存键会为每一个能量值生成一张新纹理，缓存无界增长
            float brightness = 0.6f + energyPercent * 0.4f;
            brightness = Mathf.Round(brightness * FillBrightnessSteps) / FillBrightnessSteps;
            fillColor.r = Mathf.Min(1f, fillColor.r * brightness);
            fillColor.g = Mathf.Min(1f, fillColor.g * brightness);
            fillColor.b = Mathf.Min(1f, fillColor.b * brightness);

            return GetCachedTexture(fillColor);
        }

        /// <summary>
        /// 获取缓存的纹理
        /// </summary>
        private static Texture2D GetCachedTexture(Color color)
        {
            if (textureCache.TryGetValue(color, out Texture2D cachedTexture))
            {
                return cachedTexture;
            }

            // 容量护栏：填充色已量化，正常玩法到不了上限；
            // 万一触发，说明又出现了「连续颜色」的调用点，此时整体丢弃重建，避免无界增长
            if (textureCache.Count >= TextureCacheLimit)
            {
                textureCache.Clear();
            }

            Texture2D newTexture = SolidColorMaterials.NewSolidColorTexture(color);
            textureCache[color] = newTexture;
            return newTexture;
        }

        /// <summary>
        /// 获取Tooltip内容
        /// </summary>
        private string GetTooltip()
        {
            if (shieldHediff == null || shieldHediff.Props == null)
            {
                return "";
            }

            string tooltip = $"<b>{shieldHediff.LabelCap}</b>\n";
            bool isInCooldown = shieldHediff.IsShieldInCooldown;

            if (isInCooldown)
            {
                tooltip += $"{"QING_Shield_Cooldown".Translate()}\n";
            }
            else
            {
                tooltip += $"{"QING_Shield_Energy".Translate(string.Format("{0:F0}", shieldHediff.Energy), string.Format("{0:F0}", shieldHediff.EnergyMax))}\n";
            }

            tooltip += $"{"QING_Shield_AbsorbFactor".Translate(string.Format("{0:F1}", shieldHediff.Props.damageAbsorbFactor))}\n";
            tooltip += $"{"QING_Shield_RechargeCooldown".Translate(string.Format("{0:F1}", shieldHediff.Props.secondsToBeginRecharge))}\n";
            tooltip += $"{"QING_Shield_BrokenCooldown".Translate(string.Format("{0:F1}", shieldHediff.Props.brokenCooldownSeconds))}\n";

            if (shieldHediff.Props.enableConsumption)
            {
                string resourceTypeName = GetResourceTypeName(shieldHediff.Props.consumptionType);
                tooltip += $"{"QING_Shield_ResourceConsumptionSpeed".Translate(resourceTypeName, string.Format("{0:F1}", shieldHediff.Props.resourceConsumptionSpeed))}\n";

                // 新增：显示当前资源值，回答玩家最常问的「护盾为什么不恢复」
                // 资源耗尽 / 环境条件不成立时，PostTick 会直接跳过充能，此前 UI 毫无提示。
                // pawn 理论上必然存在（Gizmo 由 Pawn 创建），这里仍做防御性判断。
                if (pawn != null)
                {
                    IShieldResourceStrategy strategy = ShieldResourceStrategyFactory.GetStrategy(shieldHediff.Props.consumptionType);
                    float currentResourceValue = strategy?.GetCurrentResourceValue(pawn) ?? 0f;
                    tooltip += $"{"QING_Shield_CurrentResourceValue".Translate(resourceTypeName, string.Format("{0:F0}%", currentResourceValue))}\n";
                }
            }
            else
            {
                tooltip += $"{"QING_Shield_RechargeRate".Translate(string.Format("{0:F1}", shieldHediff.Props.energyGainPerSecond))}\n";
            }

            return tooltip;
        }

        /// <summary>
        /// 获取资源类型的本地化名称
        ///
        /// 原先这里是 7 分支 switch，硬枚举每个枚举值到翻译 key 的映射；
        /// 新增一种资源类型时必须同步改「枚举、策略类、工厂字典、此处 switch」四处。
        /// 现在统一委托给 ShieldResourceStrategyFactory.GetDisplayName，
        /// 命名约定（QING_ResourceType_&lt;枚举名&gt;）与容错回退只在工厂维护一处。
        /// </summary>
        private string GetResourceTypeName(ShieldResourceType consumptionType)
        {
            return ShieldResourceStrategyFactory.GetDisplayName(consumptionType);
        }

        /// <summary>
        /// 获取Gizmo的宽度
        /// </summary>
        public override float GetWidth(float maxWidth)
        {
            return Mathf.Min(maxWidth, 140f);
        }
    }

    /// <summary>
    /// 护盾HUD补丁：为Pawn添加护盾条Gizmo
    /// </summary>
    [HarmonyPatch(typeof(Pawn), "GetGizmos")]
    [QingPatchOwner("Shield")]
    internal static class ShieldGizmoPatch
    {
        /// <summary>
        /// GetGizmos方法的后缀补丁：在Pawn的Gizmo列表中添加护盾条
        /// </summary>
        [HarmonyPostfix]
        public static void GetGizmosPostfix(Pawn __instance, ref IEnumerable<Gizmo> __result)
        {
            // 快速路径：空值检查
            if (__instance == null)
            {
                return;
            }

            // 快速路径：只对玩家殖民地的Pawn添加护盾条
            if (!__instance.IsColonist)
            {
                return;
            }

            // 查找所有护盾类型的Hediff并创建Gizmo
            List<ShieldBarGizmo> shieldGizmos = [];
            foreach (Hediff hediff in __instance.health.hediffSet.hediffs)
            {
                // 检查是否为护盾类型（不检查Energy，因为护盾被击破后需要显示冷却状态）
                if (hediff is Hediff_Shield shieldHediff)
                {
                    ShieldBarGizmo gizmo = new(shieldHediff, __instance);
                    shieldGizmos.Add(gizmo);
                }
            }

            // 如果有护盾Gizmo，添加到结果中
            if (shieldGizmos.Count > 0)
            {
                __result = __result.Concat(shieldGizmos);
            }
        }
    }
}
