using RimWorld;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Verse;
using HarmonyLib;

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

        /// <summary>护盾条满状态纹理</summary>
        private static readonly Texture2D FullShieldBarTex = SolidColorMaterials.NewSolidColorTexture(new Color(0.44f, 0.72f, 1f, 0.8f));
        /// <summary>护盾条背景纹理</summary>
        private static readonly Texture2D ShieldBackgroundTex = SolidColorMaterials.NewSolidColorTexture(new Color(0.2f, 0.3f, 0.4f, 0.8f));
        /// <summary>护盾条冷却纹理</summary>
        private static readonly Texture2D ShieldCooldownTex = SolidColorMaterials.NewSolidColorTexture(new Color(0.6f, 0.2f, 0.2f, 0.8f));
        
        /// <summary>纹理缓存</summary>
        private static readonly Dictionary<Color, Texture2D> textureCache = new();

        /// <summary>
        /// 护盾条Gizmo的构造函数
        /// </summary>
        /// <param name="shieldHediff">护盾健康状态</param>
        /// <param name="pawn">所属的小人</param>
        public ShieldBarGizmo(Hediff_Shield shieldHediff, Pawn pawn)
        {
            this.shieldHediff = shieldHediff;
            this.pawn = pawn;
            this.Order = 10f + (shieldHediff.Label.GetHashCode() % 100) * 0.1f;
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
                string cooldownText = "冷却中";
                GUI.color = Color.black;
                Vector2[] offsets =
                [
                    new Vector2(-1, -1), new Vector2(1, -1),
                    new Vector2(-1, 1), new Vector2(1, 1),
                    new Vector2(0, -1), new Vector2(0, 1),
                    new Vector2(-1, 0), new Vector2(1, 0)
                ];
                foreach (Vector2 offset in offsets)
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

                // 绘制护盾值文本
                Text.Font = GameFont.Tiny;
                Text.Anchor = TextAnchor.MiddleCenter;
                string shieldText = $"{Mathf.FloorToInt(cachedEnergy)}/{Mathf.FloorToInt(cachedEnergyMax)}";
                GUI.color = Color.black;
                Vector2[] offsets =
                [
                    new Vector2(-1, -1), new Vector2(1, -1),
                    new Vector2(-1, 1), new Vector2(1, 1),
                    new Vector2(0, -1), new Vector2(0, 1),
                    new Vector2(-1, 0), new Vector2(1, 0)
                ];
                foreach (Vector2 offset in offsets)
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
            float brightness = 0.6f + energyPercent * 0.4f;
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
            }
            else
            {
                tooltip += $"{"QING_Shield_RechargeRate".Translate(string.Format("{0:F1}", shieldHediff.Props.energyGainPerSecond))}\n";
            }

            return tooltip;
        }

        /// <summary>
        /// 获取资源类型的中文名称
        /// </summary>
        private string GetResourceTypeName(ShieldResourceType consumptionType)
        {
            return consumptionType switch
            {
                ShieldResourceType.Food => (string)"QING_ResourceType_Food".Translate(),
                ShieldResourceType.Rest => (string)"QING_ResourceType_Rest".Translate(),
                ShieldResourceType.Comfort => (string)"QING_ResourceType_Comfort".Translate(),
                ShieldResourceType.Outdoors => (string)"QING_ResourceType_Outdoors".Translate(),
                ShieldResourceType.Indoors => (string)"QING_ResourceType_Indoors".Translate(),
                ShieldResourceType.Joy => (string)"QING_ResourceType_Joy".Translate(),
                ShieldResourceType.Beauty => (string)"QING_ResourceType_Beauty".Translate(),
                _ => "",
            };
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
    /// 护盾HUD补丁：为Pawn添加护盾条Gizmo（激进优化版）
    /// </summary>
    [HarmonyPatch(typeof(Pawn), "GetGizmos")]
    public static class ShieldGizmoPatch
    {
        /// <summary>
        /// 全局缓存：Pawn ID -> 护盾Gizmo列表
        /// </summary>
        private static readonly Dictionary<int, List<ShieldBarGizmo>> globalGizmoCache = new();

        /// <summary>
        /// 全局缓存：Pawn ID -> 上次检查的游戏刻
        /// </summary>
        private static readonly Dictionary<int, int> lastCheckTick = new();

        /// <summary>
        /// 缓存检查间隔（游戏刻）
        /// </summary>
        private const int CacheCheckInterval = 1800; // 30秒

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

            int pawnId = __instance.thingIDNumber;
            int currentTick = GenTicks.TicksGame;

            // 检查是否需要更新缓存
            bool needUpdate = false;
            if (!lastCheckTick.TryGetValue(pawnId, out int lastTick))
            {
                needUpdate = true;
            }
            else if (currentTick - lastTick > CacheCheckInterval)
            {
                needUpdate = true;
            }

            // 如果需要更新缓存
            if (needUpdate)
            {
                lastCheckTick[pawnId] = currentTick;
                
                // 查找所有护盾类型的Hediff
                List<ShieldBarGizmo> newGizmos = new();
                foreach (Hediff hediff in __instance.health.hediffSet.hediffs)
                {
                    // 检查是否为护盾类型（不检查Energy，因为护盾被击破后需要显示冷却状态）
                    if (hediff is Hediff_Shield shieldHediff)
                    {
                        ShieldBarGizmo gizmo = new(shieldHediff, __instance);
                        newGizmos.Add(gizmo);
                    }
                }

                // 更新缓存
                if (newGizmos.Count > 0)
                {
                    globalGizmoCache[pawnId] = newGizmos;
                }
                else
                {
                    globalGizmoCache.Remove(pawnId);
                }
            }

            // 如果有缓存的Gizmo，添加到结果中
            if (globalGizmoCache.TryGetValue(pawnId, out List<ShieldBarGizmo> cachedGizmos))
            {
                // 更新缓存的护盾值
                foreach (var gizmo in cachedGizmos)
                {
                    gizmo.UpdateCache();
                }

                // 直接返回缓存的Gizmo，避免创建新列表
                __result = __result.Concat(cachedGizmos);
            }
        }
    }
}
