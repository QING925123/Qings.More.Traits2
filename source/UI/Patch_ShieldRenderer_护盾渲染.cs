using HarmonyLib;
using RimWorld;
using System.Collections.Generic;
using UnityEngine;
using Verse;
using System.Reflection;

namespace QING_Traits
{
    /// <summary>
    /// 护盾渲染补丁：在Pawn渲染时绘制护盾泡泡
    /// </summary>
    [StaticConstructorOnStartup]
    [HarmonyPatch(typeof(PawnRenderer), "RenderPawnAt")]
    public static class ShieldRendererPatch
    {
        /// <summary>护盾材质缓存：key=贴图路径, value=材质</summary>
        private static readonly Dictionary<string, Material> ShieldMaterials = [];

        /// <summary>反射字段缓存</summary>
        private static readonly FieldInfo pawnField;

        /// <summary>上次检查是否有护盾的游戏刻</summary>
        private static int lastShieldCheckTick = -1;

        /// <summary>是否有任何Pawn拥有护盾</summary>
        private static bool hasAnyShield = false;

        // 静态构造函数初始化反射缓存
        static ShieldRendererPatch()
        {
            pawnField = typeof(PawnRenderer).GetField("pawn", BindingFlags.NonPublic | BindingFlags.Instance);
        }

        /// <summary>后缀补丁：在Pawn渲染后绘制护盾泡泡</summary>
        public static void Postfix(PawnRenderer __instance, Vector3 drawLoc)
        {
            // 首先检查是否有任何Pawn拥有护盾
            if (!HasAnyShield())
            {
                return;
            }

            // 获取pawn对象（使用缓存的反射字段）
            if (pawnField?.GetValue(__instance) is not Pawn pawn || pawn.Dead || !pawn.Spawned)
            {
                return;
            }

            // 检查距离，太远不渲染
            float distance = (pawn.Position.ToVector3() - Find.Camera.transform.position).MagnitudeHorizontalSquared();
            if (distance > 2500f)
            {
                return;
            }

            // 查找护盾Hediff
            Hediff_Shield shieldHediff = FindShieldHediff(pawn);
            if (shieldHediff == null)
            {
                return;
            }

            // 如果有护盾且护盾值大于0且不在冷却中，绘制护盾泡泡
            if (shieldHediff.Energy > 0f && !shieldHediff.IsShieldInCooldown)
            {
                // 检查是否应该显示护盾泡泡
                if (ShouldShowShieldBubble(pawn, shieldHediff))
                {
                    DrawShieldBubble(drawLoc, shieldHediff);
                }
            }
        }

        /// <summary>
        /// 检查是否有任何Pawn拥有护盾
        /// </summary>
        /// <returns>是否有任何Pawn拥有护盾</returns>
        private static bool HasAnyShield()
        {
            // 每600刻（10秒）检查一次
            if (GenTicks.TicksGame < lastShieldCheckTick + 600 && lastShieldCheckTick != -1)
            {
                return hasAnyShield;
            }

            lastShieldCheckTick = GenTicks.TicksGame;
            hasAnyShield = false;

            // 检查所有殖民地中的殖民者
            foreach (Map map in Find.Maps)
            {
                if (!map.IsPlayerHome)
                    continue;

                foreach (Pawn pawn in map.mapPawns.FreeColonistsSpawned)
                {
                    if (pawn?.health?.hediffSet != null)
                    {
                        foreach (Hediff hediff in pawn.health.hediffSet.hediffs)
                        {
                            if (hediff is Hediff_Shield shield && shield.Energy > 0f && !shield.IsShieldInCooldown)
                            {
                                hasAnyShield = true;
                                return true;
                            }
                        }
                    }
                }
            }

            return hasAnyShield;
        }

        /// <summary>
        /// 查找Pawn的护盾Hediff
        /// </summary>
        /// <param name="pawn">Pawn</param>
        /// <returns>护盾Hediff，如果没有则返回null</returns>
        private static Hediff_Shield FindShieldHediff(Pawn pawn)
        {
            if (pawn?.health?.hediffSet == null)
            {
                return null;
            }

            foreach (Hediff hediff in pawn.health.hediffSet.hediffs)
            {
                if (hediff is Hediff_Shield shield && shield.Energy > 0f && !shield.IsShieldInCooldown)
                {
                    return shield;
                }
            }

            return null;
        }

        /// <summary>
        /// 检查是否应该显示护盾泡泡
        /// </summary>
        /// <param name="pawn">Pawn</param>
        /// <param name="shield">护盾Hediff</param>
        /// <returns>是否应该显示</returns>
        private static bool ShouldShowShieldBubble(Pawn pawn, Hediff_Shield shield)
        {
            // 如果配置为只在征兆时显示，则检查是否征兆
            if (shield.Props != null && shield.Props.showOnlyWhenDrafted)
            {
                return pawn.Drafted;
            }
            // 否则总是显示
            return true;
        }

        /// <summary>
        /// 绘制护盾泡泡
        /// </summary>
        /// <param name="drawLoc">绘制位置</param>
        /// <param name="shield">护盾Hediff</param>
        private static void DrawShieldBubble(Vector3 drawLoc, Hediff_Shield shield)
        {
            // 从护盾属性获取贴图路径
            HediffCompProperties_Shield props = shield.Props;
            if (props == null || string.IsNullOrEmpty(props.shieldGraphicPath))
            {
                return;
            }

            // 获取或创建护盾材质
            Material shieldMat = GetShieldMaterial(props.shieldGraphicPath);
            if (shieldMat == null)
            {
                return;
            }

            // 计算护盾泡泡的位置
            Vector3 position = drawLoc + new Vector3(0f, 0.2f, 0f);

            // 根据护盾值计算缩放比例
            float energyPercentage = shield.EnergyPercentage;

            // 添加脉动动画效果
            float time = GenTicks.TicksGame * 0.01f;
            float pulse = 1f + Mathf.Sin(time) * 0.1f;
            float scale = (1.2f + energyPercentage * 0.3f) * pulse;

            // 添加旋转动画效果
            float rotation = time * 5f;
            Quaternion quaternion = Quaternion.Euler(0f, rotation, 0f);

            // 根据护盾值调整透明度
            float alpha = 0.6f + energyPercentage * 0.3f;
            Color originalColor = shieldMat.color;
            shieldMat.color = new Color(1f, 1f, 1f, alpha);

            // 创建变换矩阵
            Matrix4x4 matrix = Matrix4x4.TRS(position, quaternion, new Vector3(scale, 1f, scale));

            // 绘制护盾泡泡
            Graphics.DrawMesh(MeshPool.plane10, matrix, shieldMat, 0);

            // 恢复原始颜色
            shieldMat.color = originalColor;
        }

        /// <summary>
        /// 获取护盾材质（带缓存）
        /// </summary>
        /// <param name="graphicPath">贴图路径</param>
        /// <returns>护盾材质</returns>
        private static Material GetShieldMaterial(string graphicPath)
        {
            // 如果缓存中有，直接返回
            if (ShieldMaterials.TryGetValue(graphicPath, out Material cachedMat))
            {
                return cachedMat;
            }

            // 创建新材质并缓存
            Material newMat = MaterialPool.MatFrom(graphicPath, ShaderDatabase.TransparentPostLight);
            ShieldMaterials[graphicPath] = newMat;
            return newMat;
        }
    }
}

