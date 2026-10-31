using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 角色标记数据 —— 单个角色的标记附加信息。
    ///
    /// 设计意图：标记本身由字典的「键」（Pawn）承载，本类只存放附带的元数据，
    /// 便于后续扩展（例如标记颜色、备注文字）而不动存档字段结构。
    /// 实现 IExposable 以支持 Scribe_Collections 的 LookMode.Deep 深拷贝读写。
    /// </summary>
    public class PawnMarkData : IExposable
    {
        /// <summary>标记发生的游戏 tick（用于「按标记时间排序」与悬停提示）</summary>
        public int markedTick;

        /// <summary>标记颜色索引：0=金 1=红 2=青 3=绿 4=紫（解析见 GameComponent_PawnMark.MarkColorOf）</summary>
        public int colorIndex;

        /// <summary>无参构造 —— Scribe 深拷贝必需</summary>
        public PawnMarkData()
        {
        }

        /// <summary>带参构造：记录标记时刻与颜色</summary>
        public PawnMarkData(int markedTick, int colorIndex)
        {
            this.markedTick = markedTick;
            this.colorIndex = colorIndex;
        }

        /// <summary>存档读写：字段名保持稳定，改名会导致旧存档数据丢失</summary>
        public void ExposeData()
        {
            Scribe_Values.Look(ref markedTick, "markedTick", 0);
            Scribe_Values.Look(ref colorIndex, "colorIndex", 0);
        }
    }

    /// <summary>
    /// 角色标记管理器（存档级 GameComponent）。
    ///
    /// 为什么是 GameComponent 而不是 MapComponent：
    /// 标记应当「跨地图保留」——玩家在 A 地图标记了一个角色，去 B 地图再回来时标记不该消失；
    /// MapComponent 只活在单张地图上，换图即等于标记丢失。故挂在 Game 上。
    ///
    /// 性能约定：
    /// 1. 所有对外查询接口都接受调用方传入的 List 或返回只读枚举，避免每次调用都分配新集合；
    /// 2. 清空操作使用「替换新字典引用」而非就地 Clear，防止 GUI 绘制期间与其它线程交错误读；
    /// 3. 脏引用（已销毁 / 已死亡的角色）在 FinalizeInit 与每 2000 tick 的惰性清理里剔除，
    ///    而不是在每次查询时逐条扫描，保证查询路径 O(1)。
    /// </summary>
    public class GameComponent_PawnMark : GameComponent
    {
        /// <summary>清理间隔（tick）：约 33 秒一次，只做一次轻量剔除，不遍历全图</summary>
        private const int CleanupIntervalTicks = 2000;

        /// <summary>默认标记色索引（金色）</summary>
        private const int DefaultColorIndex = 0;

        /// <summary>标记集合：键为角色，值为标记元数据</summary>
        private Dictionary<Pawn, PawnMarkData> marks = new();

        /// <summary>
        /// 读档用的临时键列表（Scribe 专用字段，绝不能改成 ExposeData 内的局部变量）。
        ///
        /// 为什么必须是字段：Scribe 读档分两趟 ——
        ///   LoadingVars 趟把 XML 读进列表（值 PawnMarkData 在此趟读好），
        ///   ResolvingCrossRefs 趟才解析 Pawn 引用并拼装字典。
        /// Pawn 是 LookMode.Reference，解析被推迟到第二趟；若用局部变量，
        /// 第二趟拿到的是重新 new 的空列表，值就丢了 → 报
        /// 「Cannot fill dictionary because there are no values」且标记全部丢失。
        /// 声明为字段可让两趟共享同一份列表，与原版 RitualStagePositions 写法一致。
        /// </summary>
        private List<Pawn> marksWorkingKeys;

        /// <summary>读档用的临时值列表（与 marksWorkingKeys 成对；理由见上）</summary>
        private List<PawnMarkData> marksWorkingValues;

        /// <summary>
        /// 带 Game 参数的构造函数 —— **框架实例化入口，绝不能删**。
        ///
        /// 原版 Verse.Game.FillComponents()（Source/Verse/Game.cs:472-484）对每个
        /// GameComponent 子类执行 `Activator.CreateInstance(item2, this)`，即**传入 Game 实例**；
        /// Mono 在「传了参数」时不会回退到无参构造，找不到匹配签名就直接抛
        /// MissingMethodException 并打印「Could not instantiate a GameComponent of type ...」。
        ///
        /// 注意这里刻意**不写 `: base(game)`**：原版 GameComponent 只提供隐式无参构造
        /// （Source/Verse/GameComponent.cs，不持有 Game 字段，内部一律走 Current.Game），
        /// 写 base(game) 会直接编译失败（CS1729）。项目内的
        /// GameComponent_QXFZManager(Game game) 采用的就是同一写法。
        /// </summary>
        /// <param name="game">框架传入的 Game 实例；本类不持有它，仅用于兼容框架的实例化签名</param>
        public GameComponent_PawnMark(Game game)
        {
            // 本类所有逻辑都通过 Current.Game 取上下文，无需保存 game；
            // 传 null 也不影响运行时行为，故不做校验、不抛异常。
        }

        /// <summary>
        /// 无参构造 —— 供手动 `new` 的调用路径使用（本类不再自行 new，保留以兼容其它写法）。
        /// 框架自动装配走上面的带参构造，两条路径不会同时产出两个实例：
        /// Get() 先查 GetComponent，框架已建好的实例会被直接复用。
        /// </summary>
        public GameComponent_PawnMark()
        {
        }

        #region 获取入口

        /// <summary>
        /// 获取当前存档的标记管理器；不存在时创建并挂载。
        ///
        /// 注意：new 出来的实例必须手动 Add 进 game.components，
        /// 否则它不会被存档读写，标记会在读档后凭空消失。
        /// </summary>
        public static GameComponent_PawnMark Get()
        {
            Game game = Current.Game;
            if (game == null)
            {
                return null;
            }

            GameComponent_PawnMark comp = game.GetComponent<GameComponent_PawnMark>();
            if (comp == null)
            {
                // 走带参构造，与框架的实例化签名保持完全一致，
                // 避免出现「手动建的实例」与「框架建的实例」构造路径不同这类难查的差异。
                comp = new GameComponent_PawnMark(game);
                game.components.Add(comp);
            }

            return comp;
        }

        #endregion

        #region 查询接口

        /// <summary>该角色是否已被标记</summary>
        public bool IsMarked(Pawn pawn)
        {
            if (pawn == null)
            {
                return false;
            }

            // 捕获局部引用后再读，避免与「替换字典引用」操作交错
            Dictionary<Pawn, PawnMarkData> snapshot = marks;
            return snapshot != null && snapshot.ContainsKey(pawn);
        }

        /// <summary>当前标记数量</summary>
        public int Count => marks?.Count ?? 0;

        /// <summary>取标记元数据；未标记返回 null</summary>
        public PawnMarkData GetData(Pawn pawn)
        {
            if (pawn == null)
            {
                return null;
            }

            Dictionary<Pawn, PawnMarkData> snapshot = marks;
            if (snapshot != null && snapshot.TryGetValue(pawn, out PawnMarkData data))
            {
                return data;
            }

            return null;
        }

        /// <summary>
        /// 把全部已标记角色写进调用方提供的 List（不分配新集合，供绘制与筛选复用）。
        /// 返回值为写入条数，方便调用方在不额外分配的前提下判断空集合。
        /// </summary>
        public int GetAll(List<Pawn> outList)
        {
            if (outList == null || marks == null)
            {
                return 0;
            }

            outList.Clear();
            foreach (KeyValuePair<Pawn, PawnMarkData> pair in marks)
            {
                if (pair.Key != null)
                {
                    outList.Add(pair.Key);
                }
            }

            return outList.Count;
        }

        #endregion

        #region 修改接口

        /// <summary>切换标记状态：未标记则标记，已标记则取消。返回切换后是否处于已标记状态。</summary>
        public bool Toggle(Pawn pawn)
        {
            if (pawn == null || pawn.Destroyed)
            {
                return false;
            }

            if (IsMarked(pawn))
            {
                marks.Remove(pawn);
                return false;
            }

            marks[pawn] = new PawnMarkData(GenTicks.TicksGame, DefaultColorIndex);
            return true;
        }

        /// <summary>显式标记（已标记时不重复写入）</summary>
        public void Add(Pawn pawn)
        {
            if (pawn == null || pawn.Destroyed || IsMarked(pawn))
            {
                return;
            }

            marks[pawn] = new PawnMarkData(GenTicks.TicksGame, DefaultColorIndex);
        }

        /// <summary>取消标记（未标记时无副作用）</summary>
        public void Remove(Pawn pawn)
        {
            if (pawn == null || marks == null)
            {
                return;
            }

            marks.Remove(pawn);
        }

        /// <summary>
        /// 清空全部标记。
        /// 用「替换新字典」而非就地 Clear：GUI 绘制期间可能有重入读取，
        /// 就地清空会让读取方看到「字典内部数组已被撕裂」的中间态。
        /// </summary>
        public void ClearAll()
        {
            marks = new Dictionary<Pawn, PawnMarkData>();
        }

        /// <summary>剔除已销毁 / 已死亡 / 空引用的标记条目，返回剔除条数</summary>
        public int PruneInvalid()
        {
            if (marks == null || marks.Count == 0)
            {
                return 0;
            }

            List<Pawn> toRemove = null;
            foreach (KeyValuePair<Pawn, PawnMarkData> pair in marks)
            {
                Pawn pawn = pair.Key;
                if (pawn == null || pawn.Destroyed || pawn.Dead)
                {
                    toRemove ??= [];
                    toRemove.Add(pawn);
                }
            }

            if (toRemove == null)
            {
                return 0;
            }

            for (int i = 0; i < toRemove.Count; i++)
            {
                // 已销毁的 Pawn 在 Unity 里是「伪空引用」：!= null 为 true，
                // 但访问成员会抛 MissingReferenceException。Collection.Remove 只比较引用，
                // 不会访问对象成员，因此对这类键依然安全，一次 Remove 即可。
                marks.Remove(toRemove[i]);
            }

            return toRemove.Count;
        }

        #endregion

        #region 颜色

        /// <summary>标记颜色表：索引与 PawnMarkData.colorIndex 对应</summary>
        private static readonly Color[] MarkColors =
        [
            new Color(1f, 0.82f, 0.25f), // 0 金（默认）
            new Color(1f, 0.35f, 0.35f), // 1 红
            new Color(0.35f, 0.9f, 0.95f), // 2 青
            new Color(0.5f, 0.95f, 0.45f), // 3 绿
            new Color(0.75f, 0.55f, 1f)  // 4 紫
        ];

        /// <summary>按索引取标记颜色；越界时回退为金色</summary>
        public static Color MarkColorOf(int index)
        {
            if (index < 0 || index >= MarkColors.Length)
            {
                return MarkColors[DefaultColorIndex];
            }

            return MarkColors[index];
        }

        /// <summary>默认标记颜色（金色）</summary>
        public static Color DefaultMarkColor => MarkColors[DefaultColorIndex];

        #endregion

        #region 生命周期

        /// <summary>
        /// 存档读写。
        /// 使用 LookMode.Reference 保存 Pawn 引用（RimWorld 会自动做稳定引用映射），
        /// 使用 LookMode.Deep 保存元数据；两者组合可让标记跨存档保留。
        ///
        /// 【为什么必须用带 ref working list 的重载】
        /// 原版 4 参数便捷重载 Look(ref dict, label, keyMode, valueMode) 在
        /// 「键与值里恰好只有一个为 Reference」时会直接 Log.Error
        /// 「You need to provide working lists for the keys and values...」，
        /// 且其内部用的是局部列表，ResolvingCrossRefs 趟无法拼回字典（标记丢失）。
        /// 这里改为传入成对的字段列表（marksWorkingKeys / marksWorkingValues），
        /// 让 LoadingVars 与 ResolvingCrossRefs 两趟共享同一份数据。
        /// </summary>
        public override void ExposeData()
        {
            base.ExposeData();

            Scribe_Collections.Look(ref marks, "QING_PawnMarks",
                LookMode.Reference, LookMode.Deep,
                ref marksWorkingKeys, ref marksWorkingValues);

            // 存档中该字段缺失时（首次启用本功能），Scribe 会把字典置为 null
            marks ??= new Dictionary<Pawn, PawnMarkData>();
        }

        /// <summary>读档完成：清掉加载过程中产生的无效引用，避免后续查询踩到空键</summary>
        public override void FinalizeInit()
        {
            base.FinalizeInit();
            PruneInvalid();
        }

        /// <summary>
        /// 统一 Tick 调度器入口（由 GameComponent_UnifiedTickScheduler 的 2000t 频段调用）。
        ///
        /// 【改动理由】原先重写 GameComponentTick()，每 tick 都要做一次
        /// 「GenTicks.TicksGame - lastCleanupTick &lt; CleanupIntervalTicks」的减法比较才返回，
        /// 而真正干活的 PruneInvalid() 每 2000t 才跑一次。
        /// 改成按 2000t 精确调度后，tick 路径上不再有任何比较开销，清理节奏不变。
        ///
        /// 同时删除了 lastCleanupTick 字段：改由调度器计时后它不再被任何代码读写，
        /// 保留会触发 CS0169（field is never used）警告，破坏项目「0 警告」的编译基线。
        /// 该字段本来就不进存档（ExposeData 只存 marks），删除不会影响老存档。
        /// </summary>
        public static void DoTick()
        {
            Current.Game?.GetComponent<GameComponent_PawnMark>()?.PruneInvalid();
        }

        #endregion
    }
}
