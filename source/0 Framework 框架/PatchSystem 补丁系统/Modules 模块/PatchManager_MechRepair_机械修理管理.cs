using HarmonyLib;
using RimWorld;
using System;
using System.Linq;
using System.Reflection;
using Verse;
using Verse.AI;

namespace QING_Traits.PatchSystem.MechRepair
{
    /// <summary>
    /// 机械修理管理模块（MechRepair）—— 让「没有能源需求」的机械体能被正常修理。
    ///
    /// 【为什么需要这个模块】
    /// 本 mod 的「万机一枢」（QING_WJYS）用 TraitDegreeData.disablesNeeds 关掉了 MechEnergy，
    /// 于是相关机械体的 pawn.needs.energy 恒为 null（不是 0，是根本没有这个需求实例）。
    /// 而原版 1.7 的机械修理链路全程默认「机械体一定有能源需求」，一共四处会因此失效或抛异常：
    ///
    ///   ① WorkGiver_RepairMech.HasJobOnThing
    ///      `if (pawn2.needs.energy == null) return false;`
    ///      → 自动修理作业永远派发不出来。
    ///   ② JobDriver_RepairMech 的 toil tick 闭包（编译器生成 &lt;MakeNewToils&gt;b__10_2）
    ///      `Mech.needs.energy.CurLevel -= Mech.GetStatValue(StatDefOf.MechEnergyLossPerHP);`
    ///      → 即使玩家手动右键强制修理，驾驶到第一个 HealTick 就空引用、作业中断。
    ///   ③ WorkGiver_HaulMechToCharger.HasJobOnThing
    ///      能源判定的整个 if 块被 energy == null 跳过 → 机械师会把「正常工作的」无能源机械体拖去充电站。
    ///   ④ Building_MechCharger.Tick
    ///      `currentlyChargingMech.needs.energy.CurLevel += 0.00083333335f;`
    ///      → 一旦有机械体被送上充电站，每 tick 一次空引用，日志瞬间刷屏。
    ///
    /// 【处置原则】
    /// **绝不改变「有能源需求」的机械体的原有行为。** 所有补丁的放宽条件统一为：
    ///     mech.needs != null &amp;&amp; mech.needs.energy == null
    /// 即「能源需求被明确关掉」这一种情况；其余一律原版说了算。
    /// 判 needs != null 是为了不把「连 needs 组件都没有」的畸形 Pawn 也放进安全路径。
    ///
    /// 【为什么不直接把 hediff 的 disablesNeeds 去掉】
    /// 那会让机械体重新长出能源条、需要充电、还每秒掉电，
    /// 与「不需要能源的机器人」这个设定本身冲突。改判定、不改需求，才是本 mod 的语义。
    ///
    /// 【覆盖范围】
    /// JobDriver_RepairMechRemote.MakeNewToils 内部是 `base.MakeNewToils()` 迭代器转交，
    /// 复用同一个 toil 与同一个 tick 闭包，所以补丁二同时覆盖「近身修理」与「远程修理」。
    /// </summary>
    public class PatchManager_MechRepair_机械修理管理 : IPatchModule
    {
        /// <summary>
        /// 模块名（必须与补丁类标注的 [QingPatchOwner] 一致；本项目现有手动 harmony.Patch 写法不带属性，保持一致性即可）
        /// </summary>
        public string ModuleName => "MechRepair";

        /// <summary>
        /// 模块描述：返回类型名作为英文标识
        /// </summary>
        public string ModuleDescription => GetType().Name;

        /// <summary>
        /// 应用补丁（幂等：重复调用不会重复打补丁，Harmony 同 Id 同目标同类型补丁会被替换而非叠加）
        /// </summary>
        public void Patch(Harmony harmony)
        {
            // ===== 补丁一：修理作业派发放行（去除能源需求硬门槛） =====
            MethodInfo repairHasJob = AccessTools.Method(
                typeof(WorkGiver_RepairMech),
                nameof(WorkGiver_RepairMech.HasJobOnThing),
                new[] { typeof(Pawn), typeof(Thing), typeof(bool) });

            if (repairHasJob == null)
            {
                LogUtil.Error("[QING Patch:MechRepair] 未找到 WorkGiver_RepairMech.HasJobOnThing，机械体修理派发放行补丁未生效");
            }
            else
            {
                harmony.Patch(
                    repairHasJob,
                    postfix: new HarmonyMethod(
                        typeof(WorkGiver_RepairMech_HasJobOnThing_Patch),
                        nameof(WorkGiver_RepairMech_HasJobOnThing_Patch.Postfix)));
            }

            // ===== 补丁二：修理 tick 体跳过能源扣除（否则修理工第一下就空引用） =====
            if (JobDriver_RepairMech_TickRepair_Patch.Prepare())
            {
                harmony.Patch(
                    JobDriver_RepairMech_TickRepair_Patch.TickBodyMethod,
                    prefix: new HarmonyMethod(
                        typeof(JobDriver_RepairMech_TickRepair_Patch),
                        nameof(JobDriver_RepairMech_TickRepair_Patch.Prefix)));
            }

            // ===== 补丁三：禁止把「无能源需求」的机械体往充电站搬 =====
            MethodInfo haulHasJob = AccessTools.Method(
                typeof(WorkGiver_HaulMechToCharger),
                nameof(WorkGiver_HaulMechToCharger.HasJobOnThing),
                new[] { typeof(Pawn), typeof(Thing), typeof(bool) });

            if (haulHasJob == null)
            {
                LogUtil.Error("[QING Patch:MechRepair] 未找到 WorkGiver_HaulMechToCharger.HasJobOnThing，搬运机械体到充电站的误派发补丁未生效");
            }
            else
            {
                harmony.Patch(
                    haulHasJob,
                    prefix: new HarmonyMethod(
                        typeof(WorkGiver_HaulMechToCharger_HasJobOnThing_Patch),
                        nameof(WorkGiver_HaulMechToCharger_HasJobOnThing_Patch.Prefix)));
            }

            // ===== 补丁四：充电站 tick 兜底（防止任何来源把无能源机械体接上充电站后每 tick 空引用） =====
            // 三段链路的漏网之鱼的最后一层保险：原版/其它 mod/玩家手动指令都可能把一个
            // energy == null 的机械体送上充电站，而原版 Tick 里没有 null 保护。
            MethodInfo chargerTick = AccessTools.Method(typeof(Building_MechCharger), "Tick", Type.EmptyTypes);

            if (chargerTick == null)
            {
                LogUtil.Error("[QING Patch:MechRepair] 未找到 Building_MechCharger.Tick，充电站空引用兜底补丁未生效");
            }
            else
            {
                harmony.Patch(
                    chargerTick,
                    prefix: new HarmonyMethod(
                        typeof(Building_MechCharger_Tick_Patch),
                        nameof(Building_MechCharger_Tick_Patch.Prefix)));
            }

            // ===== 补丁五：机械复活台空引用兜底（复活无能源需求的机械体） =====
            // 原版 Bill_ResurrectMech.CreateProducts 在 TryResurrect 之后无条件写
            // innerPawn.needs.energy.CurLevel，对 energy == null 的机械体直接空引用；
            // 异常发生在 RemoveAllHediffs / 建立 Overseer 关系之前，会让复活流程半途而废。
            MethodInfo resurrectCreate = AccessTools.Method(
                typeof(Bill_ResurrectMech),
                nameof(Bill_ResurrectMech.CreateProducts));

            if (resurrectCreate == null)
            {
                LogUtil.Error("[QING Patch:MechRepair] 未找到 Bill_ResurrectMech.CreateProducts，复活台空引用兜底补丁未生效");
            }
            else
            {
                harmony.Patch(
                    resurrectCreate,
                    prefix: new HarmonyMethod(
                        typeof(Bill_ResurrectMech_CreateProducts_Patch),
                        nameof(Bill_ResurrectMech_CreateProducts_Patch.Prefix)));
            }
        }

        /// <summary>
        /// 反注册补丁（必须与 Patch 严格对称）
        /// </summary>
        public void Unpatch(Harmony harmony)
        {
            MethodInfo repairHasJob = AccessTools.Method(
                typeof(WorkGiver_RepairMech),
                nameof(WorkGiver_RepairMech.HasJobOnThing),
                new[] { typeof(Pawn), typeof(Thing), typeof(bool) });
            if (repairHasJob != null)
            {
                harmony.Unpatch(repairHasJob, HarmonyPatchType.Postfix, harmony.Id);
            }

            MethodInfo tickBody = JobDriver_RepairMech_TickRepair_Patch.ResolveTickBody();
            if (tickBody != null)
            {
                harmony.Unpatch(tickBody, HarmonyPatchType.Prefix, harmony.Id);
            }

            MethodInfo haulHasJob = AccessTools.Method(
                typeof(WorkGiver_HaulMechToCharger),
                nameof(WorkGiver_HaulMechToCharger.HasJobOnThing),
                new[] { typeof(Pawn), typeof(Thing), typeof(bool) });
            if (haulHasJob != null)
            {
                harmony.Unpatch(haulHasJob, HarmonyPatchType.Prefix, harmony.Id);
            }

            MethodInfo chargerTick = AccessTools.Method(typeof(Building_MechCharger), "Tick", Type.EmptyTypes);
            if (chargerTick != null)
            {
                harmony.Unpatch(chargerTick, HarmonyPatchType.Prefix, harmony.Id);
            }

            MethodInfo resurrectCreate = AccessTools.Method(
                typeof(Bill_ResurrectMech),
                nameof(Bill_ResurrectMech.CreateProducts));
            if (resurrectCreate != null)
            {
                harmony.Unpatch(resurrectCreate, HarmonyPatchType.Prefix, harmony.Id);
            }
        }
    }

    /// <summary>
    /// 补丁一：WorkGiver_RepairMech.HasJobOnThing —— 后置放行
    ///
    /// 原版该方法的判定顺序（1.7 反编译实证）：
    ///   ModLister.CheckBiotech → CompositionMechRepairable 存在性 → IsMechanoid
    ///   → InAggroMentalState / HostileTo → CanReserve → IsBurning → IsAttacking
    ///   → <b>needs.energy == null 则 false</b> → MechRepairUtility.CanRepair
    ///   → forced ? true : comp.autoRepair
    ///
    /// 这里只在「原版已经拒绝 + 目标是没有能源需求的机械体」时，把除能源外的判定逐条重算一遍。
    /// 之所以重算而不是「无脑返回 true」：这些条件里有 CanReserve 这种会随游戏状态变化的东西，
    /// 无脑放行会让机械师对燃烧中 / 敌对 / 已经被别人预定的机械体派发作业，制造出真实 bug。
    ///
    /// 注意：MechRepairUtility.CanRepair 与 RepairTick 内部都不读 needs.energy（已反编译确认），
    /// 所以放行后不会在下一层再撞上空引用。
    /// </summary>
    public static class WorkGiver_RepairMech_HasJobOnThing_Patch
    {
        /// <summary>
        /// 后置补丁
        /// </summary>
        /// <param name="pawn">执行修理的机械师</param>
        /// <param name="t">修理目标</param>
        /// <param name="forced">是否玩家强制指令</param>
        /// <param name="__result">原版判定结果</param>
        public static void Postfix(Pawn pawn, Thing t, bool forced, ref bool __result)
        {
            // 原版已放行 → 不做任何事
            if (__result)
            {
                return;
            }

            // 只处理「机械体 + 有 needs 组件 + 能源需求被关掉」这一种情况
            if (!(t is Pawn mech) || mech.needs == null || mech.needs.energy != null)
            {
                return;
            }

            try
            {
                if (!ModLister.CheckBiotech("Repair mech"))
                {
                    return;
                }

                CompMechRepairable repairable = mech.TryGetComp<CompMechRepairable>();
                if (repairable == null)
                {
                    return;
                }

                if (!mech.RaceProps.IsMechanoid)
                {
                    return;
                }

                if (mech.InAggroMentalState || mech.HostileTo(pawn))
                {
                    return;
                }

                if (!pawn.CanReserve(t, 1, -1, null, forced))
                {
                    return;
                }

                if (mech.IsBurning())
                {
                    return;
                }

                if (mech.IsAttacking())
                {
                    return;
                }

                if (!MechRepairUtility.CanRepair(mech))
                {
                    return;
                }

                // 非强制指令时尊重玩家的「自动修理」开关（原版语义：!forced → return comp.autoRepair）
                if (!forced && !repairable.autoRepair)
                {
                    return;
                }

                __result = true;
            }
            catch (Exception ex)
            {
                LogUtil.ErrorOnce("[QING Patch:MechRepair] 修理派发放行补丁异常：" + ex.Message, 0x5E11A002);
            }
        }
    }

    /// <summary>
    /// 补丁二：JobDriver_RepairMech 的 toil tick 闭包 —— 前置接管，跳过能源扣除
    ///
    /// 原版闭包体（1.7 反编译实证，方法名 &lt;MakeNewToils&gt;b__10_2）：
    ///   ticksToNextRepair -= delta;
    ///   if (ticksToNextRepair &lt;= 0) {
    ///       Mech.needs.energy.CurLevel -= Mech.GetStatValue(StatDefOf.MechEnergyLossPerHP);  ← 空引用点
    ///       MechRepairUtility.RepairTick(Mech);
    ///       ticksToNextRepair = TicksPerHeal;
    ///   }
    ///   pawn.rotationTracker.FaceTarget(Mech);
    ///   if (pawn.skills != null) pawn.skills.Learn(SkillDefOf.Crafting, 0.05f * delta);
    ///
    /// 本补丁对「有能源需求」的机械体直接 return true 交还原版；只对 energy == null 的目标
    /// 复刻上述流程但去掉扣能源那一行——修理动作本身对无能源机械体不该产生能源成本。
    ///
    /// 成员可见性（1.7 反编译实证）：
    ///   JobDriver_RepairMech.Mech            protected Pawn  属性
    ///   JobDriver_RepairMech.TicksPerHeal    protected int   属性
    ///   JobDriver_RepairMech.ticksToNextRepair protected int 字段
    ///   JobDriver.pawn                       public Pawn     字段
    /// 全部走 Harmony 的字段引用 / 委托缓存，热路径零反射。
    /// </summary>
    public static class JobDriver_RepairMech_TickRepair_Patch
    {
        /// <summary>Mech 属性（目标机械体）的读取委托</summary>
        private static Func<JobDriver_RepairMech, Pawn> mechGetter;

        /// <summary>TicksPerHeal 属性（每次治疗间隔 tick）的读取委托</summary>
        private static Func<JobDriver_RepairMech, int> ticksPerHealGetter;

        /// <summary>ticksToNextRepair 字段（倒计时）的直读写引用</summary>
        private static AccessTools.FieldRef<JobDriver_RepairMech, int> ticksToNextRepairRef;

        /// <summary>解析到的 tick 闭包方法（Unpatch 与 Patch 共用）</summary>
        public static MethodInfo TickBodyMethod { get; private set; }

        /// <summary>
        /// 定位编译器生成的 toil tick 闭包。
        ///
        /// 不写死 "&lt;MakeNewToils&gt;b__10_2" 这个编号：该编号由编译器按 lambda 出现顺序分配，
        /// 原版重新编译（甚至只是改了个 lambda 顺序）就会变。改为按「名字前缀 + 签名」匹配：
        /// 无返回值 + 恰好一个 int 参数 —— 在 JobDriver_RepairMech 里这样的闭包只有 tick 体这一个。
        /// </summary>
        public static MethodInfo ResolveTickBody()
        {
            try
            {
                return typeof(JobDriver_RepairMech)
                    .GetMethods(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)
                    .FirstOrDefault(m =>
                        m.Name.StartsWith("<MakeNewToils>b__", StringComparison.Ordinal)
                        && m.ReturnType == typeof(void)
                        && m.GetParameters().Length == 1
                        && m.GetParameters()[0].ParameterType == typeof(int));
            }
            catch (Exception ex)
            {
                LogUtil.Error("[QING Patch:MechRepair] 定位 JobDriver_RepairMech 的 tick 闭包失败：" + ex.Message);
                return null;
            }
        }

        /// <summary>
        /// 预解析成员引用。返回 false 表示补丁二不可装配（此时模块其余三个补丁照常生效）。
        /// </summary>
        public static bool Prepare()
        {
            TickBodyMethod = ResolveTickBody();
            if (TickBodyMethod == null)
            {
                LogUtil.Error("[QING Patch:MechRepair] 未找到 JobDriver_RepairMech 的 toil tick 闭包，修理不扣能源补丁未生效");
                return false;
            }

            try
            {
                MethodInfo mechProperty = AccessTools.PropertyGetter(typeof(JobDriver_RepairMech), "Mech");
                MethodInfo ticksPerHealProperty = AccessTools.PropertyGetter(typeof(JobDriver_RepairMech), "TicksPerHeal");

                if (mechProperty == null || ticksPerHealProperty == null)
                {
                    LogUtil.Error("[QING Patch:MechRepair] 未找到 JobDriver_RepairMech.Mech / TicksPerHeal 属性，修理不扣能源补丁未生效");
                    return false;
                }

                mechGetter = (Func<JobDriver_RepairMech, Pawn>)Delegate.CreateDelegate(
                    typeof(Func<JobDriver_RepairMech, Pawn>), mechProperty);
                ticksPerHealGetter = (Func<JobDriver_RepairMech, int>)Delegate.CreateDelegate(
                    typeof(Func<JobDriver_RepairMech, int>), ticksPerHealProperty);
                ticksToNextRepairRef = AccessTools.FieldRefAccess<JobDriver_RepairMech, int>("ticksToNextRepair");
            }
            catch (Exception ex)
            {
                LogUtil.Error("[QING Patch:MechRepair] 解析 JobDriver_RepairMech 成员引用失败：" + ex.Message);
                return false;
            }

            return mechGetter != null && ticksPerHealGetter != null && ticksToNextRepairRef != null;
        }

        /// <summary>
        /// 前置补丁：返回 false 表示跳过原版 tick 体
        /// </summary>
        /// <param name="__instance">修理作业实例（可能是 JobDriver_RepairMech，也可能是其远程子类实例）</param>
        /// <param name="delta">本 tick 经过的时间</param>
        public static bool Prefix(JobDriver_RepairMech __instance, int delta)
        {
            if (__instance == null || mechGetter == null || ticksPerHealGetter == null || ticksToNextRepairRef == null)
            {
                return true;
            }

            try
            {
                Pawn mech = mechGetter(__instance);

                // 目标已失效：不做事也不碰原版体（原版会空引用），交给 toil 的 FailOnDestroyedOrNull 收尾
                if (mech == null)
                {
                    return false;
                }

                // 有 needs 组件且有能源需求 → 完全是原版的领域，交还原版
                if (mech.needs == null || mech.needs.energy != null)
                {
                    return true;
                }

                int remain = ticksToNextRepairRef(__instance) - delta;
                ticksToNextRepairRef(__instance) = remain;

                if (remain <= 0)
                {
                    // 与补丁一的放行条件同源：只有「能源需求被关掉」的机械体才免能源成本
                    MechRepairUtility.RepairTick(mech);
                    ticksToNextRepairRef(__instance) = ticksPerHealGetter(__instance);
                }

                Pawn worker = __instance.pawn;
                if (worker != null)
                {
                    worker.rotationTracker?.FaceTarget(mech);
                    worker.skills?.Learn(SkillDefOf.Crafting, 0.05f * delta);
                }

                return false;
            }
            catch (Exception ex)
            {
                // 该闭包每 0.5 秒执行一次，绝不允许异常冒到原版 toil 循环里
                LogUtil.ErrorOnce("[QING Patch:MechRepair] 机械修理 tick 补丁异常：" + ex.Message, 0x5E11A003);
                return false;
            }
        }
    }

    /// <summary>
    /// 补丁三：WorkGiver_HaulMechToCharger.HasJobOnThing —— 前置拦截
    ///
    /// 原版（1.7 反编译实证）的能源判定整块包在 `if (pawn2.needs.energy != null) { ... }` 里：
    /// 里面才是「没电自停（Downed / IsLowEnergySelfShutdown）才值得搬」「不够电才搬」
    /// 「SelfShutdown 工作模式不搬」这些条件。energy == null 时整块被跳过，
    /// 于是连「满血的、正常工作的」无能源机械体也会一路通过，最后靠 GetClosestCharger 判定为 true
    /// → 机械师跑去把好好的机械体拖到充电站。
    ///
    /// 处置：明确拒绝「有 needs 但无能源需求」的机械体；其余保持原版。
    /// </summary>
    public static class WorkGiver_HaulMechToCharger_HasJobOnThing_Patch
    {
        /// <summary>
        /// 前置补丁：返回 false 表示直接给结果，不跑原版
        /// </summary>
        /// <param name="t">候选搬运目标</param>
        /// <param name="__result">原版结果（本补丁直接改写）</param>
        public static bool Prefix(Thing t, ref bool __result)
        {
            if (t is Pawn mech && mech.needs != null && mech.needs.energy == null)
            {
                __result = false;
                return false;
            }

            return true;
        }
    }

    /// <summary>
    /// 补丁四：Building_MechCharger.Tick —— 前置兜底
    ///
    /// 原版 Tick 中段：`currentlyChargingMech.needs.energy.CurLevel += 0.00083333335f;`
    /// 对 energy == null 的机械体，这行每 tick 抛一次空引用。补丁三已经堵死了「工作派发」这条来源，
    /// 但玩家手动指令、其它 mod 的作业、以及读档时残留的正在充电状态仍可能把它送上充电站。
    ///
    /// 处置：只要发现正在充电的机械体没有能源需求，就 StopCharging()（public）把它摘下来，
    /// 之后原版 Tick 里 currentlyChargingMech 已为 null，走的是安全分支。
    /// 开销：每个充电站每 tick 两次字段读 + 一次 null 比较，可忽略。
    /// </summary>
    public static class Building_MechCharger_Tick_Patch
    {
        /// <summary>
        /// 前置补丁（不改返回值，只做清理）
        /// </summary>
        /// <param name="__instance">充电站实例</param>
        public static void Prefix(Building_MechCharger __instance)
        {
            if (__instance == null)
            {
                return;
            }

            try
            {
                // currentlyChargingMech 字段是 private，公开只读入口是这个属性
                Pawn charging = __instance.CurrentlyChargingMech;
                if (charging != null && charging.needs != null && charging.needs.energy == null)
                {
                    __instance.StopCharging();
                }
            }
            catch (Exception ex)
            {
                LogUtil.ErrorOnce("[QING Patch:MechRepair] 充电站空引用兜底补丁异常：" + ex.Message, 0x5E11A004);
            }
        }
    }

    /// <summary>
    /// 补丁五：Bill_ResurrectMech.CreateProducts —— 机械复活台空引用兜底
    ///
    /// 原版（1.7 反编译实证）：
    /// <code>
    /// Pawn innerPawn = base.Gestator.ResurrectingMechCorpse.InnerPawn;
    /// ResurrectionUtility.TryResurrect(innerPawn, new ResurrectionParams { dontSpawn = true });
    /// innerPawn.needs.energy.CurLevel = innerPawn.needs.energy.MaxLevel * 0.5f;   // ← 无判空
    /// innerPawn.health.RemoveAllHediffs();
    /// base.BoundPawn.relations.AddDirectRelation(PawnRelationDefOf.Overseer, innerPawn);
    /// if (innerPawn.IsWorldPawn()) Find.WorldPawns.RemovePawn(innerPawn);
    /// return innerPawn;
    /// </code>
    ///
    /// 没有能源需求的机械体（本 mod 的万机一枢「内置能源」）被送去机械复活台时，
    /// TryResurrect 成功后那一行立刻空引用 → 复活出来的机械体健康状态没被重置、
    /// 也没有与机械师建立 Overseer 从属关系，等于造出一个半成品孤儿机械体。
    ///
    /// 处置：只在「目标没有能源需求」时接管，逐行复刻原方法但跳过能量赋值那一行；
    /// 其余情况（有能源需求的机械体）一律返回 true，交还原版。
    /// 之所以用 Prefix 复刻而不是用 Finalizer 吞异常：异常点后面还有三步副作用，
    /// 吞掉异常会留下没有归属的机械体，比崩溃更难查。
    /// </summary>
    public static class Bill_ResurrectMech_CreateProducts_Patch
    {
        /// <summary>
        /// 前置补丁：返回 false 表示跳过原版方法，并使用本补丁写好的 __result
        /// </summary>
        /// <param name="__instance">机械复活台的当前作业</param>
        /// <param name="__result">原版返回值（本补丁直接改写）</param>
        public static bool Prefix(Bill_ResurrectMech __instance, ref Thing __result)
        {
            Pawn innerPawn = null;

            try
            {
                if (__instance == null)
                {
                    return true;
                }

                // Gestator / ResurrectingMechCorpse 都是 public 属性，无需反射
                Building_MechGestator gestator = __instance.Gestator;
                Corpse corpse = gestator?.ResurrectingMechCorpse;
                innerPawn = corpse?.InnerPawn;

                // 目标不明 → 交回原版（原版会自己报错，行为不变）
                if (innerPawn == null)
                {
                    return true;
                }

                // 有 needs 且有能源需求 → 原版的领域，绝不插手
                if (innerPawn.needs == null || innerPawn.needs.energy != null)
                {
                    return true;
                }

                // 以下逐行复刻原方法，只跳过 innerPawn.needs.energy.CurLevel = ... 那一行
                ResurrectionUtility.TryResurrect(innerPawn, new ResurrectionParams
                {
                    dontSpawn = true
                });

                innerPawn.health?.RemoveAllHediffs();

                Pawn overseer = __instance.BoundPawn;
                if (overseer != null && overseer.relations != null)
                {
                    overseer.relations.AddDirectRelation(PawnRelationDefOf.Overseer, innerPawn);
                }

                // 1.7 起 Pawn.IsWorldPawn 扩展方法移到了 RimWorld.Planet.WorldPawnsUtility，
                // 其实现就是 Find.WorldPawns.Contains(p)；这里直接用等价写法，免去多余的 using。
                if (Find.WorldPawns.Contains(innerPawn))
                {
                    Find.WorldPawns.RemovePawn(innerPawn);
                }

                __result = innerPawn;
                return false;
            }
            catch (Exception ex)
            {
                LogUtil.ErrorOnce("[QING Patch:MechRepair] 复活台无能源机械体兜底补丁异常：" + ex.Message, 0x5E11A005);

                // 若复活其实已经成功（异常发生在后三步），必须返回已有的 Pawn，
                // 否则原版会从头再跑一遍 TryResurrect，把刚复活的机械体再复活一次。
                if (innerPawn != null && !innerPawn.Dead)
                {
                    __result = innerPawn;
                    return false;
                }

                return true;
            }
        }
    }
}
