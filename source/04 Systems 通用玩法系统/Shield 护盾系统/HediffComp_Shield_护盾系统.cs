using RimWorld;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Verse;
using Verse.Sound;
using HarmonyLib;
using Verse.AI;
using QING_Traits.PatchSystem;
using QING_Traits.Patches;

namespace QING_Traits
{
    #region P0修复：护盾联机同步基础设施（纯反射桥接，编译期无MP强依赖）
    /// <summary>
    /// 反射桥接：动态访问Multiplayer模组的API，即使玩家未安装MP也可正常编译运行
    /// 参考：MP-Race-Compatibility-Plus 的 MpRuntimeInfo 符号解析思路
    /// </summary>
    internal static class ShieldMpBridge
    {
        private static bool _initialized;
        private static bool _mpEnabled;

        // MP API 反射缓存（按 rwmt/Multiplayer 源码的精确路径）
        private static System.Reflection.PropertyInfo _piEnabled;           // Multiplayer.API.MP.enabled
        private static System.Reflection.PropertyInfo _piIsInMultiplayer;   // Multiplayer.API.MP.IsInMultiplayer
        private static System.Reflection.PropertyInfo _piIsExecutingSync;   // Multiplayer.API.MP.IsExecutingSyncCommand
        private static System.Reflection.MethodInfo _miRegisterSyncMethod;  // Multiplayer.API.MP.RegisterSyncMethod<...>(...)
        private static Type _syncWorkerType;                                // SyncWorker（RegisterSyncMethod的返回类型）
        private static System.Reflection.MethodInfo _miSetContext;          // syncWorker.SetContext(SyncContext)
        private static System.Reflection.MethodInfo _miCancelIfAnyArgNull;  // syncWorker.CancelIfAnyArgNull()
        private static object _syncContextCurrentMap;                       // SyncContext.CurrentMap 枚举值（=1）

        /// <summary>延迟一次性初始化：检测MP程序集是否存在，并缓存符号引用</summary>
        private static void EnsureInitialized()
        {
            if (_initialized) return;
            _initialized = true;

            try
            {
                // 1. 定位MP核心类型：Multiplayer.API.MP
                Type mpType = null;
                foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
                {
                    mpType = asm.GetType("Multiplayer.API.MP", throwOnError: false);
                    if (mpType != null) break;
                }
                if (mpType == null) return; // 玩家未安装MP模组，静默跳过

                // 2. 反射取属性/方法
                _piEnabled = mpType.GetProperty("enabled", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public);
                _piIsInMultiplayer = mpType.GetProperty("IsInMultiplayer", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public);
                _piIsExecutingSync = mpType.GetProperty("IsExecutingSyncCommand", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public);

                // RegisterSyncMethod 是泛型方法，我们取它的所有泛型定义，后续通过MakeGenericMethod来构造具体签名
                foreach (var mi in mpType.GetMethods(System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public))
                {
                    if (mi.Name == "RegisterSyncMethod" && mi.IsGenericMethodDefinition)
                    {
                        var parms = mi.GetParameters();
                        // 我们需要的是参数是 Delegate 的那个重载（MP官方推荐，避免方法签名匹配歧义）
                        if (parms.Length == 1 && parms[0].ParameterType == typeof(Delegate))
                        {
                            _miRegisterSyncMethod = mi;
                            break;
                        }
                    }
                }

                // 3. 定位返回类型 SyncWorker 及其链式配置方法
                _syncWorkerType = AppDomain.CurrentDomain.GetAssemblies()
                    .Select(a => a.GetType("Multiplayer.API.SyncWorker", throwOnError: false))
                    .FirstOrDefault(t => t != null);
                if (_syncWorkerType != null)
                {
                    _miSetContext = _syncWorkerType.GetMethod("SetContext", [Type.GetType("Multiplayer.API.SyncContext, Multiplayer") ?? typeof(int)]);
                    _miCancelIfAnyArgNull = _syncWorkerType.GetMethod("CancelIfAnyArgNull", Type.EmptyTypes);
                }

                // 4. SyncContext 枚举值：CurrentMap = 1（MP源码定义，是最常用的上下文）
                Type syncContextType = AppDomain.CurrentDomain.GetAssemblies()
                    .Select(a => a.GetType("Multiplayer.API.SyncContext", throwOnError: false))
                    .FirstOrDefault(t => t != null);
                if (syncContextType != null)
                    _syncContextCurrentMap = Enum.ToObject(syncContextType, 1); // 1 = CurrentMap

                // 5. 检测一次 MP.enabled（确认API真的可用）
                if (_piEnabled != null)
                    _mpEnabled = true;
            }
            catch (Exception ex)
            {
                LogUtil.Warning($"[QING_Shield_MP] 桥接初始化失败（不影响单机）: {ex}");
                _mpEnabled = false;
            }
        }

        /// <summary>玩家是否安装了 Multiplayer 模组</summary>
        public static bool Enabled { get { EnsureInitialized(); return _mpEnabled; } }

        /// <summary>当前是否在联机会话中</summary>
        public static bool IsInMultiplayer
        {
            get
            {
                EnsureInitialized();
                try { return _piIsInMultiplayer?.GetValue(null) is true; } catch (System.Exception ex) { LogUtil.ErrorOnce(ex); return false; }
            }
        }

        /// <summary>当前是否正在重放同步命令（用于防止重入同步）</summary>
        public static bool IsExecutingSyncCommand
        {
            get
            {
                EnsureInitialized();
                try { return _piIsExecutingSync?.GetValue(null) is true; } catch (System.Exception ex) { LogUtil.ErrorOnce(ex); return false; }
            }
        }

        /// <summary>
        /// 注册一个同步方法（静态方法）。失败时静默降级，不影响单机运行。
        /// </summary>
        /// <param name="methodDelegate">要注册的静态方法委托（必须是Action/Action{T}/Action{T1,T2}...）</param>
        public static void RegisterSyncMethod(Delegate methodDelegate)
        {
            EnsureInitialized();
            if (!_mpEnabled || _miRegisterSyncMethod == null || methodDelegate == null) return;

            try
            {
                // 构造具体泛型方法：RegisterSyncMethod<委托类型>(Delegate)
                Type delegateType = methodDelegate.GetType();
                var genericMi = _miRegisterSyncMethod.MakeGenericMethod(delegateType);
                object syncWorker = genericMi.Invoke(null, [methodDelegate]);

                // 链式配置：.SetContext(SyncContext.CurrentMap).CancelIfAnyArgNull()
                if (syncWorker != null)
                {
                    if (_miSetContext != null && _syncContextCurrentMap != null)
                        syncWorker = _miSetContext.Invoke(syncWorker, [_syncContextCurrentMap]);
                    if (syncWorker != null && _miCancelIfAnyArgNull != null)
                        _miCancelIfAnyArgNull.Invoke(syncWorker, null);
                }

                LogUtil.Message($"[QING_Shield_MP] 同步方法注册成功: {methodDelegate.Method.Name}");
            }
            catch (Exception ex)
            {
                LogUtil.Warning($"[QING_Shield_MP] 同步方法注册失败（不影响单机）: {methodDelegate.Method.Name} -> {ex}");
            }
        }
    }

    /// <summary>护盾的联机同步动作方法（必须是静态方法，便于MP序列化调用）</summary>
    internal static class ShieldSyncedActions
    {
        /// <summary>联机同步：切换护盾启用/禁用</summary>
        public static void ToggleShield(Hediff_Shield shield)
        {
            if (shield == null) return;
            shield.shieldEnabled = !shield.shieldEnabled;
            Messages.Message(
                shield.ShieldEnabled ? "QING_Shield_EnabledMsg".Translate() : "QING_Shield_DisabledMsg".Translate(),
                MessageTypeDefOf.NeutralEvent
            );
        }

        /// <summary>联机同步：强制重置护盾冷却</summary>
        public static void ForceResetShield(Hediff_Shield shield)
        {
            shield?.ForceShieldReset();
        }
    }

    /// <summary>
    /// 启动时注册护盾的联机同步方法
    /// （RimWorld特性：StaticConstructorOnStartup会在所有Def加载完成后自动调用静态构造函数）
    /// </summary>
    [StaticConstructorOnStartup]
    internal static class HediffCompShieldMpSyncBootstrap
    {
        static HediffCompShieldMpSyncBootstrap()
        {
            if (!ShieldMpBridge.Enabled) return; // 没装MP直接跳过

            // 注册两个同步动作（委托签名必须与上面的静态方法严格对应）
            ShieldMpBridge.RegisterSyncMethod(new Action<Hediff_Shield>(ShieldSyncedActions.ToggleShield));
            ShieldMpBridge.RegisterSyncMethod(new Action<Hediff_Shield>(ShieldSyncedActions.ForceResetShield));
        }
    }
    #endregion

    /// <summary>
    /// 护盾组件：实现护盾的核心逻辑
    /// </summary>
    public class HediffComp_Shield : HediffComp
    {
        private HediffCompProperties_Shield Props => (HediffCompProperties_Shield)props;

        #region Gizmo交互（改进项2 + P0联机兼容修复）

        /// <summary>
        /// 获取护盾的Gizmo按钮列表
        /// 
        /// 设计意图：
        /// - 提供玩家对护盾的直接控制能力
        /// - 参考 Polarisbloc 的 ShieldBelt_II 护盾交互设计
        /// - 支持两种操作模式：开关切换 + 强制重置
        /// 
        /// 显示条件：
        /// - 必须配置了 showGizmo = true
        /// - 当前Pawn必须被玩家选中（单选）
        /// 
        /// 按钮类型：
        /// 1. 开关按钮（allowToggle=true时显示）- 切换护盾启用/禁用
        /// 2. 强制重置按钮（仅在护盾冷却中且 allowManualReset=true时显示）
        /// 
        /// 性能优化：
        /// - 使用yield return惰性枚举
        /// - 只在选中状态下创建Gizmo对象
        /// - 图标缓存避免重复加载
        /// 
        /// P0联机兼容：
        /// - 单机/同步重放中：直接本地执行
        /// - 联机点击：调用ShieldSyncedActions静态方法（已通过MP.RegisterSyncMethod注册广播）
        /// </summary>
        public override IEnumerable<Gizmo> CompGetGizmos()
        {
            if (Props == null || !Props.showGizmo) yield break;

            if (Find.Selector.SingleSelectedThing != this.Pawn) yield break;

            // 获取护盾Hediff实例
            if (parent is not Hediff_Shield shieldHediff) yield break;

            // 1. 开关按钮（如果允许切换）
            if (Props.allowToggle)
            {
                Command_Toggle toggleCmd = new()
                {
                    defaultLabel = "QING_Shield_Toggle".Translate(),
                    defaultDesc = "QING_Shield_ToggleDesc".Translate(),
                    isActive = () => shieldHediff.ShieldEnabled,
                    toggleAction = () =>
                    {
                        // P0联机兼容守卫：联机且非同步重放中 → 走同步广播；否则本地直接执行
                        if (ShieldMpBridge.Enabled && ShieldMpBridge.IsInMultiplayer && !ShieldMpBridge.IsExecutingSyncCommand)
                        {
                            ShieldSyncedActions.ToggleShield(shieldHediff);
                        }
                        else
                        {
                            shieldHediff.shieldEnabled = !shieldHediff.shieldEnabled;
                            Messages.Message(
                                shieldHediff.ShieldEnabled ? "QING_Shield_EnabledMsg".Translate() : "QING_Shield_DisabledMsg".Translate(),
                                MessageTypeDefOf.NeutralEvent
                            );
                        }
                    },
                    icon = GetGizmoIcon()
                };
                yield return toggleCmd;
            }

            // 2. 强制重置按钮（仅护盾破损且在冷却中时显示）
            if (Props.allowManualReset && shieldHediff.IsShieldInCooldown && shieldHediff.ShieldEnabled)
            {
                int ticksRemaining = (shieldHediff.ShieldBrokenTick + Props.BrokenCooldownTicks) - GenTicks.TicksGame;

                Command_Action resetCmd = new()
                {
                    defaultLabel = "QING_Shield_ForceReset".Translate(),
                    defaultDesc = "QING_Shield_ForceResetDesc".Translate(
                        TranslationFormatUtility_翻译格式化工具.FormatTicks_GiveHediffStyle(Mathf.Max(0, ticksRemaining)),
                        TranslationFormatUtility_翻译格式化工具.FormatTicks_GiveHediffStyle(Props.manualResetCooldownPenalty)
                    ),
                    action = () =>
                    {
                        // P0联机兼容守卫：联机且非同步重放中 → 走同步广播；否则本地直接执行
                        if (ShieldMpBridge.Enabled && ShieldMpBridge.IsInMultiplayer && !ShieldMpBridge.IsExecutingSyncCommand)
                        {
                            ShieldSyncedActions.ForceResetShield(shieldHediff);
                        }
                        else
                        {
                            shieldHediff.ForceShieldReset();
                        }
                    },
                    icon = GetResetGizmoIcon()
                };
                yield return resetCmd;
            }
        }

        /// <summary>
        /// 获取Gizmo图标（带缓存机制）
        /// </summary>
        private Texture2D GetGizmoIcon()
        {
            if (!string.IsNullOrEmpty(Props.gizmoIconPath))
            {
                return ContentFinder<Texture2D>.Get(Props.gizmoIconPath);
            }
            
            return ContentFinder<Texture2D>.Get("UI/Shields/ShieldOn");
        }

        /// <summary>
        /// 获取重置按钮Gizmo图标（带缓存机制）
        /// </summary>
        private Texture2D GetResetGizmoIcon()
        {
            if (!string.IsNullOrEmpty(Props.resetGizmoIconPath))
            {
                return ContentFinder<Texture2D>.Get(Props.resetGizmoIconPath);
            }
            
            return ContentFinder<Texture2D>.Get("UI/Commands/TemporarilyViolateQuest");
        }

        #endregion

        #region 标签显示（改进项5的一部分）

        /// <summary>
        /// 在健康面板标签旁显示额外信息
        /// 
        /// 显示内容：
        /// - 🛡 + 百分比：护盾正常且启用
        /// - 💤 + 百分比 + (剩余时间)：护盾处于冷却状态
        /// - ⏸ + 百分比：护盾被手动禁用
        /// 
        /// 设计参考：
        /// Polarisbloc.DrawPsyfocus.CompLabelInBracketsExtra
        /// </summary>
        public override string CompLabelInBracketsExtra
        {
            get
            {
                if (Props == null || parent is not Hediff_Shield shieldHediff) return null;

                float percent = shieldHediff.EnergyPercentage;

                if (shieldHediff.IsShieldInCooldown)
                {
                    int ticksRemaining = (shieldHediff.ShieldBrokenTick + Props.BrokenCooldownTicks) - GenTicks.TicksGame;
                    // 冷却中：显示"冷却"前缀 + 百分比 + 剩余时间
                    return "QING_Shield_Label_Cooldown".Translate(percent.ToString("P0"), TranslationFormatUtility_翻译格式化工具.FormatTicks_GiveHediffStyle(Mathf.Max(0, ticksRemaining)));
                }
                else if (!shieldHediff.ShieldEnabled)
                    // 已禁用：显示"禁用"前缀 + 百分比
                    return "QING_Shield_Label_Disabled".Translate(percent.ToString("P0"));
                else
                    // 正常状态：直接显示百分比
                    return $"{percent:P0}";
            }
        }

        #endregion

        #region 破裂效果提示（v3.0 新增）

        /// <summary>
        /// 在健康面板的提示框中显示护盾的破裂效果摘要
        /// 
        /// 设计意图：
        /// - 仅当配置了 onBreakRewards 才显示，未配置则返回 null（完全向前兼容）
        /// - 列出每种奖励的效果描述，让玩家清楚护盾破裂会触发什么
        /// - 使用翻译 key 支持中英文切换
        /// </summary>
        public override string CompTipStringExtra
        {
            get
            {
                // 未配置破裂奖励则不显示任何内容
                if (Props?.HasBreakRewards != true) return null;
                if (parent is not Hediff_Shield) return null;

                var sb = new System.Text.StringBuilder();
                sb.AppendLine();
                // 纯文字标题，去掉 emoji 表情
                sb.AppendLine("QING_Shield_BreakEffects".Translate());

                int idx = 1;
                foreach (var reward in Props.onBreakRewards)
                {
                    if (reward == null || !reward.IsValid) continue;
                    string desc = GetRewardDescription(reward);
                    if (!string.IsNullOrEmpty(desc))
                    {
                        // 纯文本序号，去掉艺术字颜色样式
                        sb.AppendLine($"  {idx++}. {desc}");
                    }
                }

                return sb.Length > 0 ? sb.ToString().TrimEnd() : null;
            }
        }

        /// <summary>
        /// 生成单个奖励的统一描述（收敛至 QING_TraitRewardExecutor.GetRewardLabel，词条见 QING_RewardLabels.xml）
        /// </summary>
        private string GetRewardDescription(TraitRewardConfig reward)
        {
            return QING_TraitRewardExecutor.GetRewardLabel(reward);
        }

        #endregion
    }

    /// <summary>
    /// 护盾Hediff基类：提供护盾的基础功能
    /// </summary>
    public class Hediff_Shield : HediffWithComps
    {
        /// <summary>获取护盾属性</summary>
        public HediffCompProperties_Shield Props
        {
            get
            {
                HediffComp_Shield shieldComp = this.TryGetComp<HediffComp_Shield>();
                return shieldComp?.props as HediffCompProperties_Shield;
            }
        }

        /// <summary>当前护盾值</summary>
        private float currentEnergy = 100f;
        /// <summary>上次受到伤害的刻</summary>
        public int lastDamageTick;
        // 只用于显示，不随存档持久化。用独立时间戳避免初始充满和奖励回能触发假命中。
        internal int VisualHitTick = -1;
        internal float VisualHitAngle;
        /// <summary>护盾破裂时间</summary>
        public int shieldBrokenTick;
        /// <summary>是否已初始化</summary>
        private bool initializedFromSave;
        /// <summary>护盾是否启用（Gizmo开关控制）</summary>
        public bool shieldEnabled = true;

        /// <summary>护盾能量倍率属性缓存（跨实例复用，避免重复查 Def）</summary>
        private static StatDef cachedShieldEnergyMaxFactor;
        /// <summary>护盾能量偏移属性缓存（跨实例复用，避免重复查 Def）</summary>
        private static StatDef cachedShieldEnergyMaxOffset;

        /// <summary>护盾是否启用（公共属性供Gizmo访问）</summary>
        public bool ShieldEnabled => shieldEnabled;
        
        /// <summary>护盾破裂时间（公共属性供Gizmo访问）</summary>
        public int ShieldBrokenTick => shieldBrokenTick;

        /// <summary>
        /// 强制重置护盾（带额外冷却惩罚）- 公共方法供Gizmo调用
        /// 
        /// 工作原理：
        /// 1. 立即结束当前冷却期（将shieldBrokenTick前移）
        /// 2. 应用额外冷却惩罚时间（防止滥用）
        /// 3. 重置护盾能量为初始值的30%（惩罚性恢复）
        /// 4. 播放音效和视觉反馈
        /// 
        /// 平衡性设计：
        /// - 手动重置不是免费的，需要付出额外冷却时间的代价
        /// - 重置后只恢复30%能量，不能立即满血复活
        /// - 这样既提供了灵活性，又防止了无限循环利用
        /// 
        /// 参考实现：
        /// Polarisbloc.ShieldBelt_II.ForceReset()
        /// </summary>
        public void ForceShieldReset()
        {
            if (!IsShieldInCooldown || Props == null) return;

            try
            {
                // 计算新的冷却结束时间（当前时间 + 额外惩罚）
                int currentTick = GenTicks.TicksGame;
                int newCooldownEndTick = currentTick + Props.manualResetCooldownPenalty;

                // 如果新的冷却结束时间比原来的更晚，才更新（防止负向调整）
                if (newCooldownEndTick > shieldBrokenTick + Props.BrokenCooldownTicks)
                {
                    shieldBrokenTick = currentTick - Props.BrokenCooldownTicks + Props.manualResetCooldownPenalty;
                }
                else
                {
                    // 直接结束冷却
                    shieldBrokenTick = currentTick - Props.BrokenCooldownTicks - 1;
                }

                // 重置能量为30%（惩罚性恢复，按特性后的实际上限计算）
                currentEnergy = EnergyMax * 0.3f;

                // 播放音效提示
                Props.breakSound?.PlayOneShot(new TargetInfo(pawn.Position, pawn.Map, false));

                // 发送消息通知
                Messages.Message(
                    "QING_Shield_ResetMsg".Translate(pawn.LabelShort),
                    new LookTargets(pawn),
                    MessageTypeDefOf.NeutralEvent
                );
            }
            catch (Exception ex)
            {
                LogUtil.Error($"[QING_Shield] 强制重置护盾时出错: {ex}");
            }
        }

        /// <summary>
        /// 应急扩容：立刻补充护盾值并解除破损冷却。
        /// </summary>
        /// <param name="amount">补充的护盾值（传入当前上限）</param>
        /// <returns>补充后是否达到上限</returns>
        internal bool ApplyEmergencyRefill(float amount)
        {
            if (Props == null) return false;

            float max = EnergyMax;
            if (max <= 0f) return false;

            currentEnergy = Mathf.Min(max, currentEnergy + Mathf.Max(0f, amount));
            shieldBrokenTick = -1;
            lastDamageTick = GenTicks.TicksGame;

            return currentEnergy >= max - 1e-4f;
        }

        /// <summary>护盾是否激活</summary>
        public bool IsShieldActive => currentEnergy > 0f && !TraitSilence.Suppresses(this);
        /// <summary>护盾是否处于冷却状态</summary>
        public bool IsShieldInCooldown => shieldBrokenTick > 0 && GenTicks.TicksGame < shieldBrokenTick + (Props?.BrokenCooldownTicks ?? 180);
        /// <summary>护盾值百分比</summary>
        public float EnergyPercentage
        {
            get
            {
                // 使用实际上限计算，确保特性改变上限后百分比仍然正确
                float energyMax = EnergyMax;
                return energyMax > 0f ? Mathf.Min(1f, currentEnergy / energyMax) : 0f;
            }
        }

        // 仅绘制气泡复用上限，战斗与属性面板继续通过 EnergyMax 实时计算。
        private int renderMaxTick = -1;
        private float renderMax;
        internal float RenderEnergyPercentage(HediffCompProperties_Shield props, int tick)
        {
            if (renderMaxTick != tick)
            {
                renderMax = CalculateEnergyMax(props);
                renderMaxTick = tick;
            }
            // 同刻中弹后能量会变，只复用上限。
            return renderMax > 0f ? Mathf.Min(1f, currentEnergy / renderMax) : 0f;
        }
        /// <summary>当前护盾值</summary>
        public float Energy => currentEnergy;
        /// <summary>战斗和属性面板始终读取当前组件和实时属性。</summary>
        public float EnergyMax => CalculateEnergyMax(Props);

        private float CalculateEnergyMax(HediffCompProperties_Shield props)
        {
            float baseMax = props?.energyMax ?? 100f;
            if (pawn == null) return baseMax;
            float factor = GetShieldEnergyMaxFactor();
            float offset = GetShieldEnergyMaxOffset();
            return Mathf.Max(0f, baseMax * factor + offset);
        }
        /// <summary>有效伤害吸收因子</summary>
        public float EffectiveDamageAbsorbFactor => Props?.damageAbsorbFactor ?? 4f;

        /// <summary>
        /// 读取角色的护盾能量倍率
        /// 属性缺失或数值异常时回退为 1（保持原配置）
        /// </summary>
        private float GetShieldEnergyMaxFactor()
        {
            if (pawn == null) return 1f;

            cachedShieldEnergyMaxFactor ??= DefDatabase<StatDef>.GetNamedSilentFail("QING_ShieldEnergyMaxFactor");
            if (cachedShieldEnergyMaxFactor == null) return 1f;

            float factor = pawn.GetStatValue(cachedShieldEnergyMaxFactor, true, -1);
            if (float.IsNaN(factor) || float.IsInfinity(factor)) return 1f;
            return Mathf.Max(0f, factor);
        }

        /// <summary>
        /// 读取角色的护盾能量偏移
        /// 属性缺失或数值异常时回退为 0（保持原配置）
        /// </summary>
        private float GetShieldEnergyMaxOffset()
        {
            if (pawn == null) return 0f;

            cachedShieldEnergyMaxOffset ??= DefDatabase<StatDef>.GetNamedSilentFail("QING_ShieldEnergyMaxOffset");
            if (cachedShieldEnergyMaxOffset == null) return 0f;

            float offset = pawn.GetStatValue(cachedShieldEnergyMaxOffset, true, -1);
            if (float.IsNaN(offset) || float.IsInfinity(offset)) return 0f;
            return offset;
        }

        /// <summary>有效护盾恢复速率（每刻）</summary>
        public float EffectiveEnergyGainPerTick => Props?.EnergyGainPerTick ?? 0.01f;

        public override void PostMake()
        {
            base.PostMake();
            // 初始护盾按特性后的实际上限充满；Props 为空时 EnergyMax 会回退为 100
            currentEnergy = EnergyMax;
            // 初始化lastDamageTick为当前时间，避免护盾立即开始恢复
            lastDamageTick = GenTicks.TicksGame;
            // 初始化shieldBrokenTick为负值，确保护盾在初始化时不会进入冷却状态
            shieldBrokenTick = -1;
            initializedFromSave = true;
        }

        /// <summary>
        /// 添加到 Pawn 后登记持盾者，渲染时直接查询地图索引
        /// </summary>
        public override void PostAdd(DamageInfo? dinfo)
        {
            base.PostAdd(dinfo);
            ShieldRenderCache.Track(this, true);
        }

        /// <summary>
        /// 从 Pawn 移除后：丢弃渲染缓存中的旧引用，避免绘制一个已不存在的护盾
        /// </summary>
        public override void PostRemoved()
        {
            base.PostRemoved();
            ShieldRenderCache.Track(this, false);
        }

        /// <summary>
        /// 每帧更新护盾状态
        /// 使用tick间隔控制刷新频率，降低性能占用
        /// </summary>
        public override void PostTick()
        {
            base.PostTick();

            if (Props == null)
            {
                return;
            }

            int currentTick = GenTicks.TicksGame;

            // 处理冷却状态：冷却期间不恢复护盾
            if (IsShieldInCooldown)
            {
                return;
            }

            // 使用 IsHashIntervalTick 替代手动计数器，获得天然错峰
            if (pawn == null || !pawn.IsHashIntervalTick(Props.tickInterval))
            {
                return;
            }

            // 上限可能因特性变化而升降；上限下降时立即收紧当前值，避免出现 120/100
            float energyMaxNow = EnergyMax;
            if (currentEnergy > energyMaxNow)
            {
                currentEnergy = energyMaxNow;
            }

            // 处理护盾值恢复：冷却结束后，延迟时间过后开始恢复
            if (currentTick >= lastDamageTick + Props.TicksToBeginRecharge)
            {
                // 检查护盾是否已满（复用本次 PostTick 已读取的上限，避免重复 GetStatValue）
                if (currentEnergy >= energyMaxNow)
                {
                    return;
                }

                // 如果启用了消耗系统
                if (Props.enableConsumption)
                {
                    // 根据消耗类型获取当前资源值
                    float currentResourceValue = GetCurrentResourceValue();

                    // 如果资源值不足，不恢复护盾
                    if (currentResourceValue <= 0f)
                    {
                        return;
                    }

                    // 计算本次消耗的资源值（基于资源消耗速度和tick间隔）
                    float consumptionAmount = Props.resourceConsumptionSpeed / 60f * Props.tickInterval;
                    bool canConsume = ConsumeResource(consumptionAmount);

                    if (canConsume)
                    {
                        // 对于资源消耗护盾，恢复量等于资源消耗量（1%资源值 = 1点护盾）
                        float energyToGain = consumptionAmount;
                        float newEnergy = Mathf.Min(energyMaxNow, currentEnergy + energyToGain);
                        currentEnergy = newEnergy;
                    }
                }
                else
                {
                    // 未启用消耗系统时，正常恢复护盾值（乘以tick间隔保持总恢复量）
                    float energyToGain = EffectiveEnergyGainPerTick * Props.tickInterval;
                    float newEnergy = Mathf.Min(energyMaxNow, currentEnergy + energyToGain);
                    currentEnergy = newEnergy;
                }
            }
        }

        /// <summary>
        /// 获取当前资源值（百分比）
        /// 使用策略模式替代硬编码的switch语句
        /// </summary>
        private float GetCurrentResourceValue()
        {
            if (!Props.enableConsumption)
                return 0f;

            var strategy = ShieldResourceStrategyFactory.GetStrategy(Props.consumptionType);
            return strategy?.GetCurrentResourceValue(pawn) ?? 0f;
        }

        /// <summary>
        /// 消耗资源值
        /// 使用策略模式替代硬编码的switch语句
        /// </summary>
        /// <param name="amount">消耗量（1点护盾 = 1%资源值）</param>
        /// <returns>是否成功消耗</returns>
        private bool ConsumeResource(float amount)
        {
            if (!Props.enableConsumption)
                return false;

            var strategy = ShieldResourceStrategyFactory.GetStrategy(Props.consumptionType);
            return strategy != null && strategy.ConsumeResource(pawn, amount);
        }

        /// <summary>
        /// 被击中时扣除资源（P0 修复：让 Props.hitConsumptionAmount 真正生效）
        ///
        /// 背景：
        ///   hitConsumptionAmount 此前是一个**从未被读取的死字段** ——
        ///   属性定义、XML 文档、配置示例都写了「被击中时的消耗值」，但没有任何代码调用它，
        ///   被击中时完全不扣资源，全套消耗资源只发生在充能阶段。属于文档承诺与实现脱节。
        ///
        /// 设计取舍：
        /// · 资源不足时不阻止吸收伤害，只是扣不动（用 ConsumeResource 的返回值忽略即可）。
        ///   理由：护盾的「能不能扛」由能量值决定，「扣不扣得动资源」由恢复期决定；
        ///   若让资源不足直接导致护盾失效，会把现有护盾的强度悄悄砍掉一大截，
        ///   而这两个护盾 Def 里 hitConsumptionAmount 都配着 2.0，属于平衡敏感改动。
        /// · 失败时静默跳过，不打日志：受击是高频事件，日志会刷屏。
        /// · 对条件型策略（Outdoors/Indoors/Beauty）本调用是无害的：
        ///   它们的 ConsumeResource 不扣除任何资源，只返回条件判定结果。
        /// </summary>
        private void ConsumeHitResource()
        {
            // 防御性空值检查：未启用消耗系统、或配置为 0/负值时不消耗
            if (Props == null || !Props.enableConsumption) return;
            if (Props.hitConsumptionAmount <= 0f) return;

            // amount 的单位是「百分比」，与 Props.hitConsumptionAmount 的定义一致
            ConsumeResource(Props.hitConsumptionAmount);
        }

        /// <summary>
        /// 尝试吸收伤害
        /// </summary>
        /// <param name="incoming">伤害信息</param>
        /// <param name="damageAmount">伤害量</param>
        /// <returns>是否成功吸收伤害</returns>
        public bool TryAbsorbDamage(DamageInfo incoming, ref float damageAmount)
        {
            if (Props == null || !IsShieldActive || IsShieldInCooldown ||
                !float.IsFinite(currentEnergy) || !float.IsFinite(damageAmount) || damageAmount <= 0f ||
                !float.IsFinite(Props.damageAbsorbFactor) || Props.damageAbsorbFactor <= 0f)
            {
                return false;
            }

            // 计算需要吸收的伤害量
            float damageToAbsorb = damageAmount;
            float energyNeeded = damageToAbsorb / Props.damageAbsorbFactor;

            // 进入这里必然发生吸收。全吸收与部分吸收都只写一次，破盾仍交给原有破裂表现。
            if (Props.useCrystalShader)
            {
                VisualHitTick = GenTicks.TicksGame;
                VisualHitAngle = incoming.Angle;
            }

            if (currentEnergy >= energyNeeded)
            {
                // 护盾值足够，完全吸收伤害
                currentEnergy -= energyNeeded;
                damageAmount = 0f;

                // 记录最后受到伤害的时间
                lastDamageTick = GenTicks.TicksGame;

                // 播放吸收伤害音效
                Props.absorbSound?.PlayOneShot(new TargetInfo(pawn.Position, pawn.Map));

                // 显示受击视觉效果
                ShowAbsorbEffect();

                // 被击中时额外扣除资源（未启用消耗系统或消耗值为 0 时为空操作）
                ConsumeHitResource();

                return true;
            }
            else
            {
                // 护盾值不足，部分吸收伤害
                float absorbedDamage = currentEnergy * Props.damageAbsorbFactor;
                damageAmount -= absorbedDamage;
                currentEnergy = 0f;

                // 记录最后受到伤害的时间
                lastDamageTick = GenTicks.TicksGame;

                // 记录护盾破裂时间
                shieldBrokenTick = GenTicks.TicksGame;

                // 播放护盾破裂音效
                Props.breakSound?.PlayOneShot(new TargetInfo(pawn.Position, pawn.Map));

                // 显示破裂视觉效果
                ShowBreakEffect();

                // 触发破裂奖励效果（向前兼容：未配置 onBreakRewards 则直接返回，不执行任何操作）
                OnShieldBroken();

                // 被击破的那一次同样算「被击中」，一并扣除资源
                ConsumeHitResource();

                // 应急扩容：击破瞬间补满护盾（受 2 小时冷却限制）
                EmergencyExpansionUtility.OnModShieldBroken(this);

                return true;
            }
        }

        /// <summary>
        /// 护盾破裂时触发的奖励效果
        /// 
        /// 设计意图：
        /// - 通过 QING_TraitRewardExecutor 通用奖励系统执行破裂奖励列表
        /// - 支持灭火泡沫、致盲烟雾、EMP爆炸等专属效果，以及 Hediff/Mood/SpawnItem 等任意奖励组合
        /// - 完全向前兼容：未配置 onBreakRewards 则直接返回，不影响现有护盾行为
        /// - 每次破裂都会触发，无独立冷却（按需求设计）
        /// </summary>
        private void OnShieldBroken()
        {
            // 防御性空值检查：未配置奖励则直接返回
            if (Props?.onBreakRewards == null || Props.onBreakRewards.Count == 0) return;

            // Pawn 必须已生成且有地图，否则爆炸/生成类效果会失败
            if (pawn == null || !pawn.Spawned || pawn.MapHeld == null) return;

            try
            {
                // 委托给通用奖励执行器：
                // - traitHolder = 护盾持有者（用于 Self 目标解析、Custom 效果位置等）
                // - organizer = null（护盾破裂无组织者概念）
                // - map = Pawn 当前所在地图
                QING_TraitRewardExecutor.ExecuteRewardList(
                    Props.onBreakRewards,
                    traitHolder: pawn,
                    organizer: null,
                    map: pawn.MapHeld);
            }
            catch (Exception ex)
            {
                LogUtil.Error($"[QING_Shield] 护盾破裂奖励执行异常: {ex}");
            }
        }

        /// <summary>
        /// 显示吸收伤害的视觉效果
        /// </summary>
        /// <param name="damageInfo">伤害信息</param>
        private void ShowAbsorbEffect()
        {
            // 使用FleckMaker创建闪电发光效果
            FleckMaker.ThrowLightningGlow(pawn.DrawPos, pawn.Map, 0.5f);
        }

        /// <summary>
        /// 显示护盾破裂的视觉效果
        /// </summary>
        private void ShowBreakEffect()
        {
            // 使用FleckMaker创建爆炸闪光效果
            FleckMaker.ThrowExplosionCell(pawn.Position, pawn.Map, FleckDefOf.ExplosionFlash, Color.cyan);
        }

        /// <summary>
        /// 保存护盾状态
        /// </summary>
        public override void ExposeData()
        {
            base.ExposeData();
            if (Scribe.mode == LoadSaveMode.PostLoadInit) ShieldRenderCache.Track(this, true);
            Scribe_Values.Look(ref currentEnergy, "currentEnergy", 0f);
            Scribe_Values.Look(ref lastDamageTick, "lastDamageTick", 0);
            Scribe_Values.Look(ref shieldBrokenTick, "shieldBrokenTick", 0);
            Scribe_Values.Look(ref initializedFromSave, "initializedFromSave", false);
            Scribe_Values.Look(ref shieldEnabled, "shieldEnabled", true);
        }
    }

    /// <summary>
    /// 伤害拦截补丁：拦截伤害并尝试用护盾吸收
    /// </summary>
    [HarmonyPatch(typeof(Pawn), "PreApplyDamage")]
    [QingPatchOwner("Shield")]
    internal static class ShieldDamagePatch
    {
        /// <summary>
        /// 每层 TryAbsorbDamage 已将参数改写为余额。只传递该余额，避免再减前一层的吸收量。
        /// 先快照再处理，破盾奖励可能在受击过程中增删健康状态。
        /// </summary>
        [HarmonyPrefix]
        public static void PreApplyDamagePrefix(Pawn __instance, ref DamageInfo dinfo, out bool __state)
        {
            __state = false;
            float incoming = dinfo.Amount;
            if (incoming <= 0f || !float.IsFinite(incoming) ||
                __instance?.health?.hediffSet?.hediffs is not { } hediffs) return;

            List<Hediff_Shield> shields = null;
            foreach (var hediff in hediffs)
                if (hediff is Hediff_Shield shield)
                    (shields ??= []).Add(shield);
            if (shields == null) return;
            if (shields.Count > 1) shields.Sort(static (a, b) => b.Energy.CompareTo(a.Energy));

            float remaining = incoming;
            foreach (var shield in shields)
            {
                float next = remaining;
                if (!shield.TryAbsorbDamage(dinfo, ref next) || !float.IsFinite(next)) continue;
                remaining = Math.Clamp(next, 0f, remaining);
                if (remaining <= 0f) break;
            }
            if (remaining >= incoming) return;
            dinfo.SetAmount(remaining);
            __state = remaining <= 0f;
        }

        // 保留原版受击通知。原方法会重写 out absorbed，故在它返回后确认全吸收。
        // 其他来源已判定吸收或重新产生了正伤害时，不覆盖其结果。
        [HarmonyPostfix]
        public static void PreApplyDamagePostfix(bool __state, ref DamageInfo dinfo, ref bool absorbed)
        {
            if (__state && dinfo.Amount <= 0f) absorbed = true;
        }
    }
}
