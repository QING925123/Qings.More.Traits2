using System.Collections.Generic;
using RimWorld;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 「触类旁通」特性的经验池数据（纯数据 + 纯计算，不依赖任何 RimWorld 侧挂点）
    ///
    /// 【为什么不再用 Hediff 存】
    /// 旧实现把数据放在静默 Hediff <c>QING_Hediff_ExpPool</c> 上，好处是存档零成本，
    /// 坏处有两处：① 健康面板多出一行假病；② Hediff 缺失即机制失效，玩家看不出为什么。
    /// 现改为挂在 <see cref="GameComponent_QING_CLPTManager"/> 的字典里：
    ///   - 判定入口改为「角色身上有没有 <c>QING_CLPT</c> 这个 TraitDef」，代码直连特性
    ///   - 特性被移除后池子随之作废（<see cref="GameComponent_QING_CLPTManager.PruneInvalid"/> 第 ③ 条），
    ///     与 Def 描述里「移除该特性时移除池」的承诺一致
    ///
    /// 【平衡参数】
    ///   XpToPoolRate = 0.8f  自然学习只有 80% 进池（丢弃 20%），避免完全替代原版学习
    ///   RefundRate   = 0.7f  重置时返还已花费经验的 70%
    ///
    /// 【为什么池子不流失】
    /// 原版 <c>SkillRecord.Interval</c> 自己会给技能扣经验，玩家已经付过一次「遗忘成本」；
    /// 池子再扣一道等于双重惩罚，而且会让「攒着以后用」这件事变得毫无意义。
    /// 现在的语义是：**只截流增长、不额外制造流失**，遗忘交给原版结算。
    ///
    /// 【为什么重置不降技能等级】
    /// 降级会连带降总技能等级（影响心情、贵族头衔、部分事件判定），
    /// 重置只回滚「池子这一部分的账」，不动玩家已有的真实等级——
    /// 这是安全边界，不要为了"防拆包"改成降级。
    ///
    /// 【为什么是 public】
    /// <c>Scribe_Collections.Look(..., LookMode.Deep, ...)</c> 会以反射按字段读写，
    /// 与 <c>GameComponent_PawnMark</c> 的 <c>PawnMarkData</c> 同样理由保持 public，
    /// 把可见性风险挡在存档之外。
    /// </summary>
    public class CLPTPoolData : IExposable
    {
        // ==================== 平衡常量 ====================

        /// <summary>自然学习经验进入池子的比例（丢弃 20%，避免完全替代原版技能学习）</summary>
        public const float XpToPoolRate = 0.8f;

        /// <summary>重置时返还已花费经验的比例</summary>
        public const float RefundRate = 0.7f;

        // ==================== 存档字段 ====================

        /// <summary>池中可用经验</summary>
        public float poolXp;

        /// <summary>已经花掉的累计经验（重置返还算账用）</summary>
        public float spentXp;

        /// <summary>已加点的技能列表（与 grantedLevels 平行数组）</summary>
        private List<SkillDef> grantedDefs = new List<SkillDef>();

        /// <summary>对应技能由本池子提升的层数</summary>
        private List<int> grantedLevels = new List<int>();

        // ==================== 计算属性 ====================

        /// <summary>
        /// 按池子余量反推的等效等级（从 0 级起逐级扣除升级所需经验）。
        /// 仅用于界面展示「这笔经验大约等于几级」，不参与任何结算。
        /// </summary>
        public int EffectiveLevel
        {
            get
            {
                float remaining = poolXp;
                int lv = 0;
                int maxLevel = SkillRecord.MaxLevel;
                while (lv < maxLevel)
                {
                    float need = SkillRecord.XpRequiredToLevelUpFrom(lv);
                    if (need <= 0f || remaining < need) break;
                    remaining -= need;
                    lv++;
                }
                return lv;
            }
        }

        /// <summary>本池子累计授予的等级总数</summary>
        public int TotalGrantedLevels
        {
            get
            {
                if (grantedLevels == null) return 0;
                int sum = 0;
                for (int i = 0; i < grantedLevels.Count; i++) sum += grantedLevels[i];
                return sum;
            }
        }

        // ==================== 池子操作 ====================

        /// <summary>
        /// 增加池中经验（原始经验 × <see cref="XpToPoolRate"/>）。
        /// </summary>
        /// <param name="rawXp">原始经验（调用方已乘过学习速率修正）</param>
        public void AddXp(float rawXp)
        {
            if (rawXp <= 0f) return;
            poolXp += rawXp * XpToPoolRate;
        }

        /// <summary>读取某技能已由池子提升的层数</summary>
        public int GetGranted(SkillDef skillDef)
        {
            if (skillDef == null || grantedDefs == null) return 0;
            for (int i = 0; i < grantedDefs.Count; i++)
            {
                if (grantedDefs[i] == skillDef)
                {
                    return i < grantedLevels.Count ? grantedLevels[i] : 0;
                }
            }
            return 0;
        }

        /// <summary>记录某技能的授予层数变化（内部维护平行数组，delta 为负时用于回滚）</summary>
        public void AddGranted(SkillDef skillDef, int delta)
        {
            if (skillDef == null || delta == 0) return;
            if (grantedDefs == null) grantedDefs = new List<SkillDef>();
            if (grantedLevels == null) grantedLevels = new List<int>();

            for (int i = 0; i < grantedDefs.Count; i++)
            {
                if (grantedDefs[i] != skillDef) continue;
                int cur = i < grantedLevels.Count ? grantedLevels[i] : 0;
                int next = UnityEngine.Mathf.Max(0, cur + delta);
                if (i < grantedLevels.Count) grantedLevels[i] = next;
                else grantedLevels.Add(next);
                return;
            }

            if (delta > 0)
            {
                grantedDefs.Add(skillDef);
                grantedLevels.Add(delta);
            }
        }

        /// <summary>
        /// 尝试把某个技能提升一级（立即生效，不做暂停式确认）。
        /// </summary>
        /// <param name="holder">数据所属角色（必须由调用方传入，本类不再持有 pawn 引用）</param>
        /// <param name="skillDef">目标技能</param>
        /// <param name="cost">输出：本次实际花费（失败时为 0）</param>
        /// <param name="failKey">输出：失败原因翻译 key（成功时为 null）</param>
        /// <returns>是否成功提升</returns>
        public bool TryGrantNextLevel(Pawn holder, SkillDef skillDef, out float cost, out string failKey)
        {
            cost = 0f;
            failKey = null;

            if (holder?.skills == null)
            {
                failKey = "QING_CLPT_Fail_NoPawn";
                return false;
            }
            if (skillDef == null)
            {
                failKey = "QING_CLPT_Fail_NoSkill";
                return false;
            }

            SkillRecord record = holder.skills.GetSkill(skillDef);
            if (record == null)
            {
                failKey = "QING_CLPT_Fail_NoSkill";
                return false;
            }
            if (record.TotallyDisabled)
            {
                failKey = "QING_CLPT_Fail_Disabled";
                return false;
            }

            // 用 levelInt（纯基础等级）而不是 Level 属性，避免天赋加成干扰花费计算
            int currentLevel = record.levelInt;
            if (currentLevel >= SkillRecord.MaxLevel)
            {
                failKey = "QING_CLPT_Fail_MaxLevel";
                return false;
            }

            float need = SkillRecord.XpRequiredToLevelUpFrom(currentLevel);
            if (need <= 0f)
            {
                failKey = "QING_CLPT_Fail_MaxLevel";
                return false;
            }
            if (poolXp < need)
            {
                failKey = "QING_CLPT_Fail_NotEnough";
                return false;
            }

            // 扣费 → 升级 → 记账（顺序不可颠倒：先扣费失败就什么都不做）
            poolXp -= need;
            spentXp += need;
            record.levelInt = currentLevel + 1;
            AddGranted(skillDef, 1);
            cost = need;
            return true;
        }

        /// <summary>
        /// 重置全部分配：清空记账，并把已花费经验的 70% 返还池中。
        /// 注意：**不会降低技能等级**（见类注释的「为什么重置不降技能等级」）。
        /// </summary>
        /// <returns>实际返还的经验</returns>
        public float RefundAndReset()
        {
            float refund = spentXp * RefundRate;
            if (refund > 0f) poolXp += refund;
            spentXp = 0f;
            if (grantedDefs != null) grantedDefs.Clear();
            if (grantedLevels != null) grantedLevels.Clear();
            return refund;
        }

        // ==================== 存档 ====================

        /// <summary>存档/读档</summary>
        public void ExposeData()
        {
            Scribe_Values.Look(ref poolXp, "poolXp", 0f);
            Scribe_Values.Look(ref spentXp, "spentXp", 0f);
            Scribe_Collections.Look(ref grantedDefs, "grantedDefs", LookMode.Def);
            Scribe_Collections.Look(ref grantedLevels, "grantedLevels", LookMode.Value);

            if (Scribe.mode != LoadSaveMode.PostLoadInit) return;
            // 平行数组长度兜底：老存档/异常存档不能让面板崩
            if (grantedDefs == null) grantedDefs = new List<SkillDef>();
            if (grantedLevels == null) grantedLevels = new List<int>();
            while (grantedLevels.Count < grantedDefs.Count) grantedLevels.Add(0);
            while (grantedDefs.Count < grantedLevels.Count) grantedDefs.Add(null);
            if (poolXp < 0f) poolXp = 0f;
        }
    }

    /// <summary>
    /// 「触类旁通」经验池的全局管理器。
    ///
    /// 【为什么是 GameComponent】
    /// 数据要跨存档持久化、不依附任何 Thing、也不该占用健康面板 ——
    /// <c>GameComponent</c> 是唯一同时满足这三条的载体：游戏自动实例化、自动调 ExposeData。
    ///
    /// 【清理策略】
    /// <see cref="PruneInvalid"/> 剔除三类条目：键为 null、已被销毁、**已不再持有本特性**。
    /// 第三条对应 Def 描述的承诺「移除该特性时移除池，不移除已经获得的等级」——
    /// 池中的未分配经验与分配记录一起作废，而技能等级本身挂在 Pawn 的 SkillRecord 上，不受影响。
    /// 死亡角色**不剔除**：仍留在 WorldPawns，复活（复活机械液 / Anomaly 复活）后池子应当还在。
    /// 清理挂在统一 Tick 调度器的 2000t 频段（见 GameComponent_UnifiedTickScheduler），
    /// 所以从摘掉特性到池子真正消失，最多有约 33 秒的窗口。
    /// </summary>
    public class GameComponent_QING_CLPTManager : GameComponent
    {
        /// <summary>角色 → 经验池数据。键为 Pawn 引用，存档走 Reference 模式</summary>
        private Dictionary<Pawn, CLPTPoolData> pools = new Dictionary<Pawn, CLPTPoolData>();

        /// <summary>
        /// 读档用的临时键列表（Scribe 专用字段，绝不能改成 ExposeData 内的局部变量）。
        /// Pawn 是 LookMode.Reference，解析被推迟到第二趟；若用局部变量，
        /// LoadingVars 与 ResolvingCrossRefs 两趟拿到的不是同一份数据，引用拼不回来。
        /// </summary>
        private List<Pawn> poolsWorkingKeys = new List<Pawn>();

        /// <summary>读档用的临时值列表，与 poolsWorkingKeys 一一对应</summary>
        private List<CLPTPoolData> poolsWorkingValues = new List<CLPTPoolData>();

        public GameComponent_QING_CLPTManager()
        {
        }

        public GameComponent_QING_CLPTManager(Game game) : this()
        {
        }

        #region 访问入口

        /// <summary>
        /// 当前游戏的管理器实例；不存在时创建并挂载（无游戏时返回 null）。
        ///
        /// 【为什么需要懒创建】
        /// 本 Mod 没有用 <c>GameComponentDef</c> XML 注册任何 GameComponent（全项目零条），
        /// 所有 GameComponent 都靠「查不到就 new 一个塞进 game.components」的方式自举。
        /// 早期版本这里只写了 <c>GetComponent</c>，结果 Instance 恒为 null：
        /// 补丁里 <c>if (pool == null) return true;</c> 每次放行，技能经验照常上涨、池子永远是空的。
        ///
        /// 【为什么要手动 Add】
        /// 不 Add 进 <c>game.components</c> 的实例不会被 Scribe 序列化，
        /// 池子会在读档后凭空消失。这条与 GameComponent_PawnMark 的处理保持一致。
        ///
        /// 不做静态缓存：换存档 / 退回主菜单都会让旧实例失效，
        /// 而 <c>GetComponent</c> 只是一次几十项的类型判断，热路径上的开销可以忽略。
        /// </summary>
        public static GameComponent_QING_CLPTManager Instance
        {
            get
            {
                Game game = Current.Game;
                if (game == null) return null;

                GameComponent_QING_CLPTManager comp = game.GetComponent<GameComponent_QING_CLPTManager>();
                if (comp == null)
                {
                    // 走带参构造，与框架的实例化签名保持一致
                    comp = new GameComponent_QING_CLPTManager(game);
                    game.components.Add(comp);
                }

                return comp;
            }
        }

        /// <summary>
        /// 取经验池数据，没有就建一个空池子。
        /// 只在「角色确实拥有 QING_CLPT 特性」的调用路径上使用，
        /// 否则会给没特性的角色留下空条目（虽然无害，但会污染存档）。
        /// </summary>
        public CLPTPoolData GetOrCreate(Pawn pawn)
        {
            if (pawn == null) return null;
            if (pools.TryGetValue(pawn, out CLPTPoolData data) && data != null) return data;

            data = new CLPTPoolData();
            pools[pawn] = data;
            return data;
        }

        /// <summary>只读查询：没有数据时返回 null，不创建条目</summary>
        public CLPTPoolData TryGet(Pawn pawn)
        {
            if (pawn == null) return null;
            return pools.TryGetValue(pawn, out CLPTPoolData data) ? data : null;
        }

        /// <summary>角色是否拥有可用池子（有特性且有数据 / 有特性但还没建池子都算 true）</summary>
        public bool HasPool(Pawn pawn)
        {
            return pawn != null && QING_CLPTTraitCache.Has(pawn);
        }

        #endregion

        #region 生命周期

        /// <summary>统一 Tick 调度器入口（2000t 频段，约 33 秒）</summary>
        public static void DoTick()
        {
            Instance?.PruneInvalid();
        }

        /// <summary>读档完成：清掉加载过程中产生的无效引用，避免后续查询踩到空键</summary>
        public override void FinalizeInit()
        {
            base.FinalizeInit();
            PruneInvalid();
        }

        /// <summary>
        /// 剔除无效条目（死亡角色保留，见类注释）。
        /// <para>
        /// 三类判定，任一命中即删池：
        /// ① 键为 null —— 引用解析失败；
        /// ② Pawn.Destroyed —— 对象已销毁；
        /// ③ 已不再持有「触类旁通」—— 对应 Def 描述「移除该特性时移除池」的承诺。
        ///    注意这一条是<b>不可逆</b>的：未分配经验与分配记录一起作废，
        ///    重新获得特性也不会找回；但技能等级挂在 SkillRecord 上，不受影响。
        /// </para>
        /// </summary>
        public void PruneInvalid()
        {
            if (pools == null || pools.Count == 0) return;

            // Def 缺失（改名写错 / 加载失败）时不做第 ③ 条判定，否则会把所有池子误删
            bool checkTrait = QING_CLPTTraitCache.Def != null;

            List<Pawn> invalid = null;
            foreach (Pawn key in pools.Keys)
            {
                // ① ② 空键 / 已销毁：引用必然失效，不必再查特性
                if (key == null || key.Destroyed)
                {
                    invalid ??= new List<Pawn>();
                    invalid.Add(key);
                    continue;
                }

                // ③ 特性被摘除：按描述作废整个池子
                //    Has() 内部已做 null 防御，且对 Def 做了惰性缓存，这里逐键调用开销可忽略
                if (checkTrait && !QING_CLPTTraitCache.Has(key))
                {
                    invalid ??= new List<Pawn>();
                    invalid.Add(key);
                }
            }

            if (invalid == null) return;
            for (int i = 0; i < invalid.Count; i++) pools.Remove(invalid[i]);
        }

        /// <summary>
        /// 存档读写。
        /// 使用 LookMode.Reference 保存 Pawn 引用（RimWorld 会自动做稳定引用映射），
        /// 使用 LookMode.Deep 保存池子数据；两者组合可让池子跨存档保留。
        ///
        /// 【为什么必须用带 ref working list 的重载】
        /// 原版 4 参数便捷重载 Look(ref dict, label, keyMode, valueMode) 在
        /// 「键与值里恰好只有一个为 Reference」时会直接 Log.Error
        /// 「You need to provide working lists for the keys and values...」，
        /// 且其内部用的是局部列表，ResolvingCrossRefs 趟无法拼回字典（数据丢失）。
        /// 这里改为传入成对的字段列表（poolsWorkingKeys / poolsWorkingValues），
        /// 让 LoadingVars 与 ResolvingCrossRefs 两趟共享同一份数据。
        /// </summary>
        public override void ExposeData()
        {
            base.ExposeData();

            Scribe_Collections.Look(ref pools, "QING_CLPTPools",
                LookMode.Reference, LookMode.Deep,
                ref poolsWorkingKeys, ref poolsWorkingValues);

            // 存档中该字段缺失时（首次启用本功能），Scribe 会把字典置为 null
            pools ??= new Dictionary<Pawn, CLPTPoolData>();
        }

        #endregion
    }

    /// <summary>
    /// 「触类旁通」特性 Def 的惰性缓存。
    /// 走 GetNamedSilentFail 而不是 [DefOf] 字段：这个 Def 只在本功能内部使用，
    /// 不值得污染 QING_TraitsDefOf 的公共字段表；找不到时 Has() 返回 false，
    /// 补丁与原版行为完全一致（放行，不做任何改写）。
    /// </summary>
    internal static class QING_CLPTTraitCache
    {
        /// <summary>特性 defName，改 Def 时必须同步这里</summary>
        public const string DefName = "QING_CLPT";

        private static TraitDef traitDef;
        private static bool searched;

        /// <summary>触类旁通 TraitDef（找不到时为 null）</summary>
        public static TraitDef Def
        {
            get
            {
                if (!searched)
                {
                    traitDef = DefDatabase<TraitDef>.GetNamedSilentFail(DefName);
                    // 只在「确实查到了」时锁定结果。
                    // 若在 Def 数据库尚未就绪的极早期被调用过，此时查到的 null 是假阴性，
                    // 锁定它会让 Has() 永远返回 false —— 进而让清理逻辑误删所有池子。
                    searched = traitDef != null;
                }
                return traitDef;
            }
        }

        /// <summary>
        /// 角色是否拥有「触类旁通」。
        /// 调用频率高（每发子弹的 Learn 都走一次），所以 Def 走缓存、只做一次线性查找。
        /// <para>
        /// 【为什么不直接调 <c>TraitSet.HasTrait</c>】
        /// 1.7 的判定是 <c>allTraits[i].def == tDef &amp;&amp; !allTraits[i].Suppressed</c> ——
        /// 特性被压制（基因压制 / 特性互斥压制）时会返回 false。
        /// 而本方法要回答的是「特性还在不在身上」，它决定的动作是销毁经验池
        /// （见 <see cref="GameComponent_QING_CLPTManager.PruneInvalid"/>），那一步不可逆。
        /// 把「被压制」误判成「已移除」等于玩家攒的经验凭空蒸发，所以这里不看 Suppressed。
        /// </para>
        /// <para>
        /// 开销与 <c>HasTrait</c> 完全相同（它内部就是同一个循环），只是少一次属性访问。
        /// </para>
        /// </summary>
        public static bool Has(Pawn pawn)
        {
            TraitDef def = Def;
            if (def == null) return false;

            List<Trait> traits = pawn?.story?.traits?.allTraits;
            if (traits == null) return false;

            for (int i = 0; i < traits.Count; i++)
            {
                if (traits[i].def == def) return true;
            }
            return false;
        }
    }
}
