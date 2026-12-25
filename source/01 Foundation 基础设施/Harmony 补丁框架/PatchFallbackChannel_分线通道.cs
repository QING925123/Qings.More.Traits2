using System;
using HarmonyLib;

namespace QING_Traits.PatchSystem
{
    /// <summary>
    /// 分线通道的降级原因
    /// 用来回答「为什么这条补丁不能走主干总线，必须申请独立通道」。
    /// 每条分线都必须归属其中一个原因，杜绝出现无据可查的野生 Harmony 实例。
    ///
    /// ── 判定顺序（自问自答，答不出「是」就不该走分线）──
    /// 1. 目标类型来自其他 Mod、编译期引用不到？     → ExternalModCompat
    /// 2. 需要在运行期被单独开关、生命周期与主干不同步？ → IndependentLifecycle
    /// 3. 目标方法不稳定、出问题时要能单独摘掉？     → UnstableTarget
    /// 4. 调用频率远高于主干、值得单独观测耗时？     → PerformanceIsolation
    /// 5. 以上都不是？                              → 走主干，不要申请分线。
    ///
    /// 这是排除法而不是归类法：四条问完仍答不出「是」，正确答案就是主干。
    /// 分线是登记在册的例外，不是「不想排队」的出口——每多一条分线，
    /// 就多一份需要单独解释的卸载粒度与观测口径。
    /// </summary>
    public enum PatchFallbackReason
    {
        /// <summary>
        /// 外部 Mod 兼容：被补丁的目标类型来自其他 Mod，
        /// 运行时才能确定其是否存在，因此需要独立通道承载。
        /// 判据：编译期能否直接引用到目标类型？不能，就是这个原因。
        /// 注意：目标 Mod 缺席时补丁必须能安全跳过，绝不允许抛异常连累主干。
        /// </summary>
        ExternalModCompat,

        /// <summary>
        /// 目标方法不稳定：目标方法可能被原版更新或其他 Mod 改写，
        /// 独立通道便于在异常时单独摘除，不波及主干。
        /// 判据：这个方法大概率也被别的 Mod 补过吗？是，就是这个原因。
        /// </summary>
        UnstableTarget,

        /// <summary>
        /// 需要独立卸载粒度：该补丁需要在运行期单独卸载，
        /// 生命周期与主干补丁不同步。
        /// 判据：有没有一个能立刻生效的运行期开关？有，就是这个原因。
        /// </summary>
        IndependentLifecycle,

        /// <summary>
        /// 性能隔离：该补丁的调用频率远高于主干，
        /// 独立通道便于单独观测耗时与单独关闭。
        /// 判据：这个补丁的调用频率是否高到值得单独观测？是，就是这个原因。
        /// </summary>
        PerformanceIsolation,

        /// <summary>
        /// 命名遗留：历史上使用了非规范 ID，通道曾登记在册等待迁移。
        ///
        /// 当前状态：本项目已无任何通道使用本原因（本枚举值已空置）。
        /// ① 已迁回主干：Patch_伤害乘数（原 rimworld.qing.traits.damagefactors）与
        ///    Patch_负重倍率（原 rimworld.qing.traits.carryingcapacity）两个小写 ID 已删除，
        ///    改为直接取主干通道；
        /// ② 已改判原因：ChemicalBlissUtility_化学极乐、CompWuHaiXueMai_污骸血脉、
        ///    Item_TraitMutation_特性突变剂 三处，
        ///    它们的 ID 形如 QING_Traits.*（前缀规范）、补丁目标是原版类型、
        ///    且不经 [HarmonyPatch] 装配器（生命周期与主干不同步），
        ///    按上面的判定顺序已统一改判为 IndependentLifecycle。
        ///
        /// 保留本枚举值，是为了让将来万一再出现历史命名迁移时有据可依；
        /// 而不是让「命名不规范」看起来像一条可以长期存在的合法理由——
        /// 它描述的是一个已经完成的历史状态，从来不是一条可选项。
        /// </summary>
        LegacyNaming
    }

    /// <summary>
    /// 分线通道描述体
    /// 记录一条脱离主干总线、但仍受总线登记、自省与统一卸载管辖的独立 Harmony 通道。
    /// 本类只读，实例统一由 PatchRegistry.GetFallbackChannel 签发。
    /// </summary>
    public sealed class PatchFallbackChannel
    {
        /// <summary>
        /// 通道 ID，即该 Harmony 实例的 ID
        /// </summary>
        public string ChannelId { get; }

        /// <summary>
        /// 降级原因
        /// </summary>
        public PatchFallbackReason Reason { get; }

        /// <summary>
        /// 责任人，通常是申请该通道的源文件名
        /// </summary>
        public string Owner { get; }

        /// <summary>
        /// 目标 Mod 名，仅在 Reason 为 ExternalModCompat 时必填
        /// </summary>
        public string TargetMod { get; }

        /// <summary>
        /// 该通道对应的 Harmony 实例
        /// </summary>
        public Harmony Instance { get; }

        /// <summary>
        /// 登记时间
        /// </summary>
        public DateTime RegisteredAt { get; }

        /// <summary>
        /// 构造一条分线通道记录
        /// </summary>
        /// <param name="channelId">通道 ID</param>
        /// <param name="reason">降级原因</param>
        /// <param name="owner">责任人</param>
        /// <param name="targetMod">目标 Mod 名，可为空</param>
        /// <param name="instance">对应的 Harmony 实例，不能为空</param>
        public PatchFallbackChannel(string channelId, PatchFallbackReason reason, string owner, string targetMod, Harmony instance)
        {
            ChannelId = channelId;
            Reason = reason;
            Owner = owner;
            TargetMod = targetMod;
            Instance = instance;
            RegisteredAt = DateTime.Now;
        }
    }
}
