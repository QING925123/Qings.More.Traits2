using RimWorld;
using Verse;
using Verse.AI;

namespace QING_Traits.MentalStates
{
    /// <summary>
    /// 通用恐慌精神状态 —— 三种（以及未来所有）恐慌共用这一个类。
    ///
    /// 【统一后的生命周期】
    /// 1. 触发：由 TraitDef 的 forcedMentalState 自动拉起，或由 GameComponent 手动 TryStartMentalState；
    /// 2. 维持：每 CheckInterval tick 检测一次威胁，威胁还在就把时间戳刷新到现在，恢复计时被不断推迟；
    /// 3. 恢复：威胁消失并静置满对应的 MinTicksBeforeRecovery 之后，调用 RecoverFromState()。
    ///
    /// 【具体怕什么】完全由 PanicProfileRegistry 里登记的 PanicProfile 决定，
    /// 本类不含任何针对某一种威胁的硬编码，因此新增恐慌不需要碰这个文件。
    /// </summary>
    public class MentalState_QingPanic : MentalState
    {
        /// <summary>
        /// 最后一次确认到威胁的游戏 tick；-1 表示本次状态内还没有记录。
        /// 恢复判定完全依赖这个时间戳。
        /// </summary>
        private int lastThreatSeenTick = -1;

        /// <summary>本次状态对应的恐慌配置，首次用到时解析并缓存，避免每 tick 都查表。</summary>
        private PanicProfile profile;

        /// <summary>是否已经为「找不到配置」的情况打过日志，避免每 200 tick 刷屏。</summary>
        private bool loggedMissingProfile;

        /// <summary>威胁检测间隔（tick）≈ 3.3 秒，兼顾性能与响应速度。</summary>
        private const int CheckInterval = 200;

        /// <summary>
        /// 恐慌不允许被原版的 recoveryMtbDays 掷骰子提前结束。
        /// 必须等威胁真的离开、并静置够时长才恢复，否则「恐慌」会退化成随机抽搐。
        /// 注意：这条只关掉随机恢复分支，def.maxTicksBeforeRecovery 的硬性上限仍然生效
        /// （战斗惊慌崩溃就依赖 2000 tick 的上限兜底）。
        /// </summary>
        protected override bool CanEndBeforeMaxDurationNow => false;

        /// <summary>恐慌期间关闭随机社交，角色不会在旁边有野兽时还去闲聊。</summary>
        public override RandomSocialMode SocialModeMax()
        {
            return RandomSocialMode.Off;
        }

        /// <summary>
        /// 本次状态对应的配置。
        ///
        /// 这里刻意用 requireTrait: false：状态已经开始了，此时再去核对特性只会引入
        /// 「中途失去特性 → 查不到配置 → 无法恢复」的死角。
        /// 找不到对应特性时退回该 Def 下的第一项，保证状态一定能走完恢复流程。
        /// </summary>
        private PanicProfile Profile
        {
            get
            {
                if (this.profile == null)
                {
                    this.profile = PanicProfileRegistry.Resolve(this.def?.defName, this.pawn, requireTrait: false);
                }
                return this.profile;
            }
        }

        public override void MentalStateTick(int delta)
        {
            base.MentalStateTick(delta);

            // 稀疏采样：恐慌以百 tick 为尺度，没必要逐帧扫描半径内的所有东西
            if (!this.pawn.IsHashIntervalTick(CheckInterval, delta))
            {
                return;
            }

            PanicProfile current = this.Profile;
            if (current == null)
            {
                // 注册表里没有登记这个 Def，说明配置漏了。
                // 直接恢复而不是无限维持，免得角色被一个查不到来源的状态永远困住。
                if (!this.loggedMissingProfile)
                {
                    this.loggedMissingProfile = true;
                    LogUtil.Warning($"[QING_Traits] 精神状态 {this.def?.defName} 未在恐慌注册表中登记，已直接退出该状态。");
                }
                base.RecoverFromState();
                return;
            }

            bool threatPresent = this.lastThreatSeenTick < 0
                || PanicThreatDetector.Detect(current.ThreatKind, this.pawn, current.Radius);

            if (threatPresent)
            {
                // 威胁仍在：刷新时间戳，恢复计时被无限推迟
                this.lastThreatSeenTick = Find.TickManager.TicksGame;
                return;
            }

            // 威胁已消失：静置够时长才恢复
            if (this.lastThreatSeenTick >= 0
                && Find.TickManager.TicksGame >= this.lastThreatSeenTick + current.MinTicksBeforeRecovery)
            {
                base.RecoverFromState();
            }
        }

        /// <summary>
        /// 数据持久化。
        ///
        /// 字段名沿用改造前各自的旧名（lastAnimalSeenTick / lastCombatTick / lastEntitySeenTick），
        /// 这样旧存档加载时不会丢计时数据，也不需要写任何存档迁移。
        /// 一个状态类要同时兼容三个旧名字，所以按当前 def 选择读取哪个标签；
        /// 以后新增的恐慌统一用 lastThreatSeenTick。
        /// </summary>
        public override void ExposeData()
        {
            base.ExposeData();

            Scribe_Values.Look(ref this.lastThreatSeenTick, this.LegacyTickFieldName, -1, false);
        }

        /// <summary>旧存档中使用的持久化字段名，依据当前 Def 决定。</summary>
        private string LegacyTickFieldName
        {
            get
            {
                switch (this.def?.defName)
                {
                    case "QING_AnimalFearPanic":
                        return "lastAnimalSeenTick";

                    case "QING_CombatPanic":
                        return "lastCombatTick";

                    case "QING_EntityFearPanic":
                        return "lastEntitySeenTick";

                    default:
                        // 新增恐慌共用统一字段名
                        return "lastThreatSeenTick";
                }
            }
        }
    }
}
