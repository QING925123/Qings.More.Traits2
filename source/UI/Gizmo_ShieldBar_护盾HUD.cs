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

        /// <summary>
        /// 护盾条Gizmo的构造函数
        /// </summary>
        /// <param name="shieldHediff">护盾健康状态</param>
        /// <param name="pawn">所属的小人</param>
        public ShieldBarGizmo(Hediff_Shield shieldHediff, Pawn pawn)
        {
            this.shieldHediff = shieldHediff;
            this.pawn = pawn;
            // 设置Gizmo的显示顺序，10f确保护盾条显示在右侧，其他Gizmo（如武器切换、指令）显示在左边
            // 为每个护盾设置不同的Order值，确保它们垂直排列
            // 使用护盾的标签作为排序依据，确保相同类型的护盾总是显示在相同位置
            this.Order = 10f + (shieldHediff.Label.GetHashCode() % 100) * 0.1f;
            // 初始化缓存
            UpdateCache();
        }

        /// <summary>
        /// 更新缓存的护盾状态
        /// </summary>
        private void UpdateCache()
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

            // 每15个tick更新一次缓存
            if (Find.TickManager.TicksGame % 15 == 0)
            {
                UpdateCache();
            }

            // 计算Gizmo尺寸
            float width = Mathf.Min(maxWidth, shieldHediff.Props.uiWidth);
            float height = shieldHediff.Props.uiHeight;
            // 添加间距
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
            Texture2D bgTex = SolidColorMaterials.NewSolidColorTexture(bgColor);
            Widgets.FillableBar(barRect, 1f, bgTex);

            // 检查护盾是否在冷却中
            if (cachedIsInCooldown)
            {
                // 绘制冷却状态的护盾条
                float cooldownPercent = Mathf.Clamp01((float)(GenTicks.TicksGame - shieldHediff.shieldBrokenTick) / (float)shieldHediff.Props.BrokenCooldownTicks);
                Rect cooldownRect = new(barRect.x, barRect.y, barRect.width * cooldownPercent, barRect.height);

                // 使用配置的背景颜色作为基础，调整为红色调
                Color cooldownColor = shieldHediff.Props.uiBackgroundColor;
                cooldownColor.r = Mathf.Min(1f, cooldownColor.r * 1.5f + 0.5f);
                cooldownColor.g = Mathf.Max(0f, cooldownColor.g * 0.5f);
                cooldownColor.b = Mathf.Max(0f, cooldownColor.b * 0.5f);
                Texture2D cooldownTex = SolidColorMaterials.NewSolidColorTexture(cooldownColor);
                GUI.DrawTexture(cooldownRect, cooldownTex);

                // 添加冷却动画效果
                float pulse = Mathf.PingPong(Time.time * 0.75f, 0.6f) + 0.4f; // 增加闪烁频率和强度
                GUI.color = new Color(1f, 0.3f, 0.3f, pulse);
                // 绘制脉冲效果
                Widgets.DrawTextureFitted(barRect, TexUI.HighlightTex, 0.6f, 1f);

                // 添加红色边框闪烁效果
                GUI.color = new Color(1f, 0.2f, 0.2f, pulse * 0.8f);
                Widgets.DrawBox(barRect, 2);

                // 绘制冷却文本
                Text.Font = GameFont.Tiny;
                Text.Anchor = TextAnchor.MiddleCenter;
                string cooldownText = "冷却中";
                // 绘制黑色描边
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
                // 绘制主文本
                GUI.color = new Color(1f, 0.4f, 0.4f, pulse);
                Widgets.Label(barRect, cooldownText);
            }
            else
            {
                // 绘制正常状态的护盾条
                Texture2D fillTex = GetFillTexture();
                Widgets.FillableBar(barRect, energyPercent, fillTex);

                // 添加护盾充能动画效果
                if (energyPercent > 0f && energyPercent < 1f)
                {
                    float pulse = Mathf.PingPong(Time.time * 1f, 0.3f) + 0.7f;
                    GUI.color = new Color(1f, 1f, 1f, pulse);
                    float offset = Time.time * 50f % barRect.width;
                    // 确保流光效果只在护盾条填充区域内显示
                    float fillWidth = barRect.width * energyPercent;
                    Rect glowRect = new(barRect.x + offset - fillWidth, barRect.y, fillWidth, barRect.height);
                    // 限制流光效果在护盾条填充区域内
                    glowRect.x = Mathf.Max(glowRect.x, barRect.x);
                    glowRect.width = Mathf.Min(glowRect.width, fillWidth - (glowRect.x - barRect.x));
                    if (glowRect.width > 0)
                    {
                        Widgets.DrawTextureFitted(glowRect, TexUI.HighlightTex, 0.3f, 1f);
                    }
                }

                // 绘制护盾值文本
                Text.Font = GameFont.Tiny;
                Text.Anchor = TextAnchor.MiddleCenter;
                string shieldText = $"{Mathf.FloorToInt(cachedEnergy)}/{Mathf.FloorToInt(cachedEnergyMax)}";
                // 绘制黑色描边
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
                // 绘制主文本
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
        /// <returns>护盾条填充纹理</returns>
        private Texture2D GetFillTexture()
        {
            if (shieldHediff == null || shieldHediff.Props == null)
            {
                return FullShieldBarTex;
            }

            // 使用配置文件中定义的填充颜色
            Color fillColor = shieldHediff.Props.uiFillColor;

            // 根据护盾值百分比调整颜色亮度
            float energyPercent = Mathf.Clamp01(cachedEnergy / Mathf.Max(1f, cachedEnergyMax));
            float brightness = 0.6f + energyPercent * 0.4f; // 亮度范围：0.6-1.0，增加对比度

            // 调整颜色亮度
            fillColor.r = Mathf.Min(1f, fillColor.r * brightness);
            fillColor.g = Mathf.Min(1f, fillColor.g * brightness);
            fillColor.b = Mathf.Min(1f, fillColor.b * brightness);

            return SolidColorMaterials.NewSolidColorTexture(fillColor);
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

            // 护盾值信息
            bool isInCooldown = shieldHediff.IsShieldInCooldown;

            if (isInCooldown)
            {
                // 普通护盾冷却中
                tooltip += $"{"QING_Shield_Cooldown".Translate()}\n";
            }
            else
            {
                tooltip += $"{"QING_Shield_Energy".Translate(string.Format("{0:F0}", shieldHediff.Energy), string.Format("{0:F0}", shieldHediff.EnergyMax))}\n";
            }

            // 伤害吸收因子
            tooltip += $"{"QING_Shield_AbsorbFactor".Translate(string.Format("{0:F1}", shieldHediff.Props.damageAbsorbFactor))}\n";
            tooltip += $"{"QING_Shield_RechargeCooldown".Translate(string.Format("{0:F1}", shieldHediff.Props.secondsToBeginRecharge))}\n";
            tooltip += $"{"QING_Shield_BrokenCooldown".Translate(string.Format("{0:F1}", shieldHediff.Props.brokenCooldownSeconds))}\n";

            // 资源消耗护盾显示资源消耗速度
            if (shieldHediff.Props.enableConsumption)
            {
                string resourceTypeName = GetResourceTypeName(shieldHediff.Props.consumptionType);
                tooltip += $"{"QING_Shield_ResourceConsumptionSpeed".Translate(resourceTypeName, string.Format("{0:F1}", shieldHediff.Props.resourceConsumptionSpeed))}\n";
            }
            // 普通护盾显示恢复速率
            else
            {
                tooltip += $"{"QING_Shield_RechargeRate".Translate(string.Format("{0:F1}", shieldHediff.Props.energyGainPerSecond))}\n";
            }

            return tooltip;
        }

        /// <summary>
        /// 获取资源类型的中文名称
        /// </summary>
        /// <param name="consumptionType">消耗类型</param>
        /// <returns>中文资源类型名称</returns>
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
    /// 护盾HUD补丁：为Pawn添加护盾条Gizmo
    /// </summary>
    [HarmonyPatch(typeof(Pawn), "GetGizmos")]
    public static class ShieldGizmoPatch
    {
        /// <summary>
        /// GetGizmos方法的后缀补丁：在Pawn的Gizmo列表中添加护盾条
        /// </summary>
        [HarmonyPostfix]
        public static void GetGizmosPostfix(Pawn __instance, ref IEnumerable<Gizmo> __result)
        {
            if (__instance == null)
            {
                return;
            }

            // 查找所有护盾类型的Hediff
            List<Hediff_Shield> shieldHediffs = [];
            foreach (Hediff hediff in __instance.health.hediffSet.hediffs)
            {
                if (hediff is Hediff_Shield shieldHediff)
                {
                    shieldHediffs.Add(shieldHediff);
                }
            }

            // 如果没有护盾，直接返回
            if (shieldHediffs.Count == 0)
            {
                return;
            }

            // 为每个护盾创建独立的Gizmo
            List<Gizmo> newGizmos = [.. __result];
            foreach (var shield in shieldHediffs)
            {
                bool hasShieldGizmo = false;
                foreach (Gizmo gizmo in __result)
                {
                    if (gizmo is ShieldBarGizmo existingGizmo && existingGizmo.shieldHediff == shield)
                    {
                        hasShieldGizmo = true;
                        break;
                    }
                }

                if (!hasShieldGizmo)
                {
                    ShieldBarGizmo shieldGizmo = new(shield, __instance);
                    newGizmos.Add(shieldGizmo);
                }
            }

            __result = newGizmos;
        }
    }


}
