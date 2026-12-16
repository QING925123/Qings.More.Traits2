using HarmonyLib;
using RimWorld;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using UnityEngine;
using Verse;
using QING_Traits.PatchSystem;

namespace QING_Traits
{
    /// <summary>
    /// 护盾渲染补丁：在Pawn渲染时绘制护盾泡泡
    /// </summary>
    [StaticConstructorOnStartup]
    [HarmonyPatch(typeof(PawnRenderer), "RenderPawnAt")]
    [QingPatchOwner("Shield")]
    internal static class ShieldRendererPatch
    {
        /// <summary>护盾材质缓存：key=贴图路径, value=材质</summary>
        /// <summary>
        /// 护盾材质缓存（Key = 贴图路径）
        ///
        /// 三条设计约束（勿随手改）：
        ///   1. 键是贴图路径，数量 = 护盾贴图种类数，天然有限，不会无界增长；
        ///   2. 材质来自 MaterialPool.MatFrom —— 那是**原版对象池**，同一路径的材质
        ///      可能被原版其它绘制代码共用，所以绝不能在这里 Destroy，
        ///      销毁池中材质会让其它使用者的贴图变粉 / 报错；
        ///   3. 因此它不接入缓存注册中心清理：它是纯资源索引、不持有游戏状态，
        ///      跨存档复用同一份池材质正是 MaterialPool 的设计意图。
        /// </summary>
        private static readonly Dictionary<string, Material> ShieldMaterials = [];

        /// <summary>PawnRenderer.pawn 字段的强类型访问器（Harmony 生成的委托，零反射分配）</summary>
        private static readonly AccessTools.FieldRef<PawnRenderer, Pawn> PawnRef
            = AccessTools.FieldRefAccess<PawnRenderer, Pawn>("pawn");

        /// <summary>上次检查是否有护盾的游戏刻</summary>
        private static int lastShieldCheckTick = -1;

        /// <summary>是否有任何Pawn拥有护盾</summary>
        private static bool hasAnyShield = false;

        /// <summary>护盾渲染距离阈值（平方）</summary>
        private const float RenderDistanceSquared = 2500f;

        /// <summary>动画参数上次计算的游戏刻（同刻只算一次，N 个护盾共享）</summary>
        private static int lastAnimationTick = -1;

        /// <summary>缓存的动画参数</summary>
        private static float cachedPulse;
        private static float cachedRotation;

        /// <summary>后缀补丁：在Pawn渲染后绘制护盾泡泡</summary>
        public static void Postfix(PawnRenderer __instance, Vector3 drawLoc)
        {
            // 首先检查是否有任何Pawn拥有护盾
            if (!HasAnyShield())
            {
                return;
            }

            // 获取pawn对象（强类型 FieldRef 委托访问，避免每帧 FieldInfo.GetValue 装箱与反射开销）
            Pawn pawn = PawnRef(__instance);
            if (pawn == null || pawn.Dead || !pawn.Spawned)
            {
                return;
            }

            // 检查距离，太远不渲染
            float distance = (pawn.Position.ToVector3() - Find.Camera.transform.position).MagnitudeHorizontalSquared();
            if (distance > RenderDistanceSquared)
            {
                return;
            }

            // 查找护盾Hediff（按 Pawn 缓存引用，仅在 Hediff 增删时失效）
            Hediff_Shield shieldHediff = ShieldRenderCache.GetOrFind(pawn);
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
        /// 更新动画参数：按游戏刻计算，同一刻内无论有多少个护盾只算一次三角函数
        /// </summary>
        private static void UpdateAnimationParameters()
        {
            int tick = GenTicks.TicksGame;
            if (tick == lastAnimationTick)
            {
                return;
            }
            lastAnimationTick = tick;
            float time = tick * 0.005f; // 降低动画速度
            cachedPulse = 1f + Mathf.Sin(time) * 0.08f; // 减小脉动幅度
            cachedRotation = time * 3f; // 降低旋转速度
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

            // 更新动画参数（按需更新）
            UpdateAnimationParameters();

            // 计算护盾泡泡的位置
            Vector3 position = drawLoc + new Vector3(0f, 0.2f, 0f);

            // 根据护盾值计算缩放比例
            float energyPercentage = shield.EnergyPercentage;

            // 使用缓存的动画参数
            float scale = (1.2f + energyPercentage * 0.3f) * cachedPulse;
            Quaternion quaternion = Quaternion.Euler(0f, cachedRotation, 0f);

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

    /// <summary>
    /// 护盾 Hediff 的按 Pawn 引用缓存：
    /// - 渲染每帧都要找 Hediff_Shield，原实现每帧遍历 hediffSet.hediffs；
    /// - 这里缓存「该 Pawn 是否拥有护盾 Hediff」的查找结果，Hediff 增删时由 Hediff_Shield 主动失效；
    /// - 用 ConditionalWeakTable 绑定 Pawn 生命周期，Pawn 被回收后条目自动消失，不泄漏、不跨档残留；
    /// - 只缓存 Hediff 引用，能量/冷却等动态条件仍由调用方每帧判断。
    /// </summary>
    internal static class ShieldRenderCache
    {
        private sealed class Entry
        {
            public Hediff_Shield Shield;
        }

        private static readonly ConditionalWeakTable<Pawn, Entry> Cache = new();
        private static readonly ConditionalWeakTable<Pawn, Entry>.CreateValueCallback CreateEntry
            = static _ => new Entry();

        /// <summary>获取或扫描 Pawn 的护盾 Hediff；没有则缓存 null 结果，等待增删时失效</summary>
        public static Hediff_Shield GetOrFind(Pawn pawn)
        {
            if (pawn == null)
            {
                return null;
            }

            if (Cache.TryGetValue(pawn, out Entry entry))
            {
                return entry.Shield;
            }

            Hediff_Shield found = null;
            HediffSet set = pawn.health?.hediffSet;
            if (set != null)
            {
                List<Hediff> hediffs = set.hediffs;
                for (int i = 0; i < hediffs.Count; i++)
                {
                    if (hediffs[i] is Hediff_Shield shield)
                    {
                        found = shield;
                        break;
                    }
                }
            }

            entry = Cache.GetValue(pawn, CreateEntry);
            entry.Shield = found;
            return found;
        }

        /// <summary>Hediff_Shield 增删时调用，丢弃该 Pawn 的缓存条目</summary>
        public static void Invalidate(Pawn pawn)
        {
            if (pawn != null)
            {
                Cache.Remove(pawn);
            }
        }
    }
}

