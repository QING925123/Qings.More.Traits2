using RimWorld;
using Verse;
using Verse.AI;

namespace QING_Traits.MentalStates
{
    /// <summary>
    /// 通用恐慌工作器 —— 回答原版一个问题：「这个角色现在能不能进入这种恐慌？」
    ///
    /// 【判定顺序，与改造前保持一致】
    /// 1. 角色必须已生成到地图上；
    /// 2. 这个 Def 得是恐慌注册表里的，且角色必须拥有对应特性（走 QING_TraitCache 缓存）；
    /// 3. 敌对阵营角色按 HostileBlockChance 概率被拦下，避免战斗中 NPC 集体崩溃；
    /// 4. 原版基类的前置检查（倒地 / 囚犯 / 奴隶 / requiredCapacities 等）；
    /// 5. 最后才做昂贵的半径检测。
    ///
    /// 第 4 步刻意排在半径检测之前：原版那几项判断都是常数级，
    /// 先过滤掉不合格的角色，可以省下大量无意义的范围遍历。
    /// </summary>
    public class MentalStateWorker_QingPanic : MentalStateWorker
    {
        /// <summary>
        /// 敌对角色被阻止进入恐慌的概率：0.9 表示九成被拦下，只有一成真的会恐慌。
        /// 战斗中出现一两个崩溃的敌人是有戏剧性的，全员崩溃就变成滑稽剧了。
        /// </summary>
        private const float HostileBlockChance = 0.9f;

        public override bool StateCanOccur(Pawn pawn)
        {
            if (pawn == null || !pawn.Spawned)
            {
                return false;
            }

            // 用 def.defName 找候选配置，再核对角色身上是否真有对应特性。
            // 这一步同时完成了「这个 Def 是不是我管的」和「这个人怕不怕」两件事，
            // 也是多个恐慌共用一个 Def 的实现基础。
            PanicProfile profile = PanicProfileRegistry.Resolve(this.def?.defName, pawn, requireTrait: true);
            if (profile == null)
            {
                return false;
            }

            // MPSafeRandom 保证联机同步：context 用的是本恐慌专属标识，
            // 不同恐慌的随机序列互不干扰
            if (pawn.HostileTo(Faction.OfPlayer)
                && MPSafeRandom.Chance(HostileBlockChance, pawn, profile.MpContext))
            {
                return false;
            }

            return base.StateCanOccur(pawn)
                && PanicThreatDetector.Detect(profile.ThreatKind, pawn, profile.Radius);
        }
    }
}
