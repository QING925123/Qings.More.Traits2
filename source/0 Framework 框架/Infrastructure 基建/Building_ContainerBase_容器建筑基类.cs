using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using Verse;
using RimWorld;

namespace QING_Traits
{
    /// <summary>
    /// 容器建筑基类 — QING_Traits v3.0 框架新增
    /// 
    /// 设计目标：
    /// 1. 统一"可以装入物品/Pawn并进行处理"的建筑实现模式
    /// 2. 封装 IThingHolder 接口的样板代码
    /// 3. 提供通用的处理流水线：接受→检查→开始→Tick进度→完成→产出→清理
    /// 4. 子类只需重写业务相关的虚方法即可完成具体功能
    /// 5. 支持两种模式：一次性处理模式 / 持续运行模式（如发电机）
    /// 
    /// 使用方式：
    /// 1. 继承 Building_ContainerBase&lt;TSubject&gt; 指定受试者类型（通常是 Pawn 或 Thing）
    /// 2. 重写 CanAccept() 控制谁能进入
    /// 3. 重写 GenerateProducts() 定义产出物
    /// 4. 可选重写 GetProcessingTicks() / CleanupAfterProcessing() 等
    /// 5. 如需持续运行模式（如发电机），重写 IsContinuousOperation 返回 true
    /// 
    /// 适用场景：
    /// - 特性训练舱、特性稳定仪、特性融合台（一次性处理）
    /// - 生体发电机、生体电池（持续运行）
    /// - 基因萃取池、技能强化装置
    /// - 任何需要"放入→处理→产出"流程的建筑
    /// </summary>
    public abstract class Building_ContainerBase<TSubject> : Building_Enterable, IThingHolder where TSubject : Thing
    {
        #region 容器系统

        /// <summary>
        /// 【子类可设置】最大容量限制
        /// 默认为1，子类可重写以支持多容量
        /// </summary>
        protected virtual int MaxCapacity => 1;

        /// <summary>
        /// 【子类可重写】是否为持续运行模式（如发电机）
        /// 持续模式：处理不会自动结束，Pawn保持在容器内直到手动弹出
        /// 一次性模式：处理完成后自动弹出Pawn（默认）
        /// </summary>
        protected virtual bool IsContinuousOperation => false;

        /// <summary>
        /// 【子类可重写】持续运行模式下的Tick回调
        /// 在每次Tick时调用，用于持续输出（如电力）
        /// </summary>
        protected virtual void OnContinuousOperationTick() { }

        #endregion

        #region IThingHolderWithDrawnPawn 兼容属性（虚属性，子类按需重写）

        /// <summary> 持有Pawn的Y轴绘制偏移（用于渲染） </summary>
        public virtual float HeldPawnDrawPos_Y => DrawPos.y - 0.08108108f;

        /// <summary> 持有Pawn的身体角度 </summary>
        public virtual float HeldPawnBodyAngle => Rotation.Opposite.AsAngle;

        /// <summary> 持有Pawn的姿态 </summary>
        public virtual PawnPosture HeldPawnPosture => PawnPosture.LayingOnGroundNormal;

        /// <summary> Pawn绘制偏移（重写 Building_Enterable 的抽象属性） </summary>
        public override Vector3 PawnDrawOffset => new(0f, 0.1f, 0.22f);

        #endregion

        #region Building_Enterable 抽象方法实现

        /// <summary>
        /// 验证是否可以接受该Pawn进入容器
        /// Building_Enterable 抽象方法的实现
        /// </summary>
        public override AcceptanceReport CanAcceptPawn(Pawn pawn)
        {
            if (pawn == null) return false;
            if (innerContainer.Count >= MaxCapacity) return "Occupied".Translate();
            if (!CanAccept((TSubject)(Thing)pawn)) return false;
            return true;
        }

        /// <summary>
        /// 尝试接受Pawn进入容器
        /// Building_Enterable 抽象方法的实现
        /// </summary>
        public override void TryAcceptPawn(Pawn pawn)
        {
            if (!CanAcceptPawn(pawn).Accepted) return;

            pawn.DeSpawnOrDeselect(DestroyMode.Vanish);
            if (innerContainer.TryAddOrTransfer(pawn, true))
            {
                selectedPawn = null;
                TryStartProcessing();
            }
        }

        #endregion

        #region 处理状态管理

        /// <summary> 是否正在处理中 </summary>
        protected bool isProcessing = false;

        /// <summary> 剩余处理时间（Tick） </summary>
        protected int ticksRemaining = -1;

        /// <summary> 总需处理时间（Tick） </summary>
        protected int totalTicksNeeded = 1000;

        /// <summary> 需求恢复周期计数器（用于持续运行模式下定期恢复容器内Pawn的生理需求） </summary>
        private int stasisTickCounter;

        /// <summary>
        /// 【子类可重写】获取完整处理所需的时间（Tick数）
        /// 默认值：60000 Tick（约1游戏天）
        /// 常用参考值：
        ///   - 2500 ≈ 1游戏小时
        ///   - 30000 ≈ 0.5游戏天
        ///   - 60000 ≈ 1游戏天
        /// </summary>
        protected virtual int GetProcessingTicks() => 60000;

        /// <summary> 获取处理进度比例 (0.0 ~ 1.0) </summary>
        public float ProcessingProgress
        {
            get
            {
                if (!isProcessing || totalTicksNeeded <= 0) return 0f;
                return 1f - ((float)ticksRemaining / totalTicksNeeded);
            }
        }

        /// <summary> 是否正在工作中 </summary>
        public new bool IsWorking => isProcessing;

        #endregion

        #region 核心流程方法（模板方法模式）

        /// <summary>
        /// 容器Tick逻辑（替代原Tick override）
        /// 不直接重写Tick()，避免多人联机模组扫描到开放泛型Building_ContainerBase&lt;TSubject&gt;时Harmony补丁失败
        /// 由具体子类的Tick()显式调用此方法
        /// 
        /// 支持两种模式：
        /// 1. 一次性处理模式：倒计时结束后自动完成并弹出Pawn
        /// 2. 持续运行模式：持续运行直到手动弹出（如发电机）
        /// </summary>
        protected void DoContainerTick()
        {

            if (!isProcessing) return;

            // 持续运行模式（如发电机）：优先执行，不受电力检查影响
            if (IsContinuousOperation)
            {
                // 如果没有受试者，停止处理并重置状态
                if (!HasSubject())
                {
                    isProcessing = false;
                    ticksRemaining = -1;
                    // 确保电力输出重置为0
                    CompPowerTrader power = this.GetComp<CompPowerTrader>();
                    if (power != null)
                    {
                        power.PowerOn = false;
                    }
                    return;
                }
                
                // 执行持续运行回调（设置电力输出等）
                OnContinuousOperationTick();

                // 定期恢复容器内Pawn的生理需求（模拟休眠舱效果）
                stasisTickCounter++;
                if (stasisTickCounter >= 6000)
                {
                    stasisTickCounter = 0;
                    RestoreOccupantNeeds();
                }

                return;
            }

            // 一次性处理模式：需要电力输入
            CompPowerTrader powerComp = this.GetComp<CompPowerTrader>();
            if (powerComp != null && !powerComp.PowerOn) return;

            if (ticksRemaining > 0)
            {
                ticksRemaining--;
                OnProcessingTick();
            }
            else
            {
                FinishProcessing();
            }
        }

        /// <summary>
        /// 尝试将受试者装入容器
        /// 会进行容量检查和 CanAccept() 验证
        /// </summary>
        /// <param name="subject">要装入的受试者</param>
        /// <returns>是否成功装入</returns>
        public virtual bool TryAcceptSubject(TSubject subject)
        {
            if (subject == null) return false;
            if (innerContainer.Count >= MaxCapacity) return false;
            if (!CanAccept(subject)) return false;

            return innerContainer.TryAdd(subject);
        }

        /// <summary>
        /// 开始处理流程
        /// 执行前置检查后启动倒计时
        /// </summary>
        public virtual void TryStartProcessing()
        {
            if (isProcessing) return;
            if (!HasSubject()) return;
            if (!HasRequiredIngredients()) return;
            if (!CanStartProcessing()) return;

            isProcessing = true;
            totalTicksNeeded = GetProcessingTicks();
            ticksRemaining = totalTicksNeeded;

            OnProcessingStarted();
        }

        /// <summary>
        /// 处理完成 — 核心模板方法
        /// 
        /// 执行顺序：
        /// 1. 获取当前受试者引用
        /// 2. 调用 GenerateProducts() 让子类决定产物
        /// 3. 尝试通过 TryStoreToAdjacent() 存入相邻建筑
        /// 4. 若无法存入则放置在建筑所在格（ThingPlaceMode.Near 会自动向外寻找合法落点）
        /// 5. 触发 OnProcessingCompleted() 事件钩子
        /// 6. finally块中确保执行 CleanupAfterProcessing() 清理
        /// </summary>
        protected virtual void FinishProcessing()
        {
            isProcessing = false;
            ticksRemaining = -1;

            TSubject subject = GetSubject();

            try
            {
                List<Thing> products = GenerateProducts(subject);

                if (products != null && products.Count > 0)
                {
                    if (!TryStoreToAdjacent(products))
                    {
                        foreach (Thing product in products)
                        {
                            // 注意：容器建筑已移除 def 级"操作点"（hasInteractionCell=false），
                            // 此时 InteractionCell 会返回 IntVec3.Invalid，不能再用作落点。
                            // 这里改用建筑自身所在格，ThingPlaceMode.Near 会从该格向外搜索合法落点。
                            GenPlace.TryPlaceThing(product, this.Position, this.Map, ThingPlaceMode.Near);
                        }
                    }
                }

                OnProcessingCompleted(subject, products);
            }
            finally
            {
                CleanupAfterProcessing(subject);
            }
        }

        /// <summary>
        /// 弹出容器内所有内容到建筑周边空地
        /// 同时重置处理状态
        /// 
        /// 对于持续运行模式的建筑（如发电机），这是手动停止运行的方式
        /// </summary>
        public virtual void EjectAll()
        {
            // 在弹出前允许子类执行清理逻辑（如移除Hediff、应用惩罚等）
            OnBeforeEject();

            // 注意：容器建筑已移除 def 级"操作点"，InteractionCell 会返回 IntVec3.Invalid，
            // 因此改用建筑自身所在格；ThingPlaceMode.Near 会自动向外寻找可放置的空地，
            // 保证"弹出"按钮始终有效，绝不会出现小人被永久困在容器内的情况。
            innerContainer.TryDropAll(this.Position, this.Map, ThingPlaceMode.Near);
            isProcessing = false;
            ticksRemaining = -1;
            selectedPawn = null;
        }

        /// <summary>
        /// 【子类可重写】弹出前的回调
        /// 用于执行清理逻辑（如移除Stasis Hediff、应用低温休眠症惩罚等）
        /// </summary>
        protected virtual void OnBeforeEject() { }

        #endregion

        #region 休眠需求恢复

        /// <summary>
        /// 恢复容器内Pawn的所有生理需求至满值
        /// 模拟远古休眠舱的生理冻结效果
        /// 仅在持续运行模式下定期调用（每6000 Tick一次）
        /// </summary>
        protected virtual void RestoreOccupantNeeds()
        {
            TSubject subject = GetSubject();
            if (subject is not Pawn pawn || pawn.needs == null) return;

            List<Need> needs = pawn.needs.AllNeeds;
            for (int i = 0; i < needs.Count; i++)
            {
                Need need = needs[i];
                if (need != null && need.CurLevel < need.MaxLevel)
                {
                    need.CurLevel = need.MaxLevel;
                }
            }
        }

        #endregion

        #region 查询方法

        /// <summary> 容器内是否有受试者 </summary>
        public bool HasSubject() => innerContainer.Count > 0;

        /// <summary> 获取容器内的受试者（第一个匹配类型的） </summary>
        public TSubject GetSubject()
        {
            for (int i = 0; i < innerContainer.Count; i++)
            {
                if (innerContainer[i] is TSubject subject) return subject;
            }
            return null;
        }

        /// <summary> 获取当前容器内的物品总数 </summary>
        public int SubjectCount => innerContainer.Count;

        #endregion

        #region 子类扩展点（按需重写）

        #region 接受/启动阶段

        /// <summary>
        /// 【建议重写】验证是否可以接受该受试者进入容器
        /// 用于类型检查、状态检查、权限检查等
        /// </summary>
        protected virtual bool CanAccept(TSubject subject) => true;

        /// <summary>
        /// 【可选重写】检查是否具备所需材料/条件
        /// 默认返回true（不需要额外材料）
        /// 有材料需求的子类应重写此方法
        /// </summary>
        protected virtual bool HasRequiredIngredients() => true;

        /// <summary>
        /// 【可选重写】最终启动前的一次性检查
        /// 在所有其他检查通过后调用，用于复杂的组合条件判断
        /// </summary>
        protected virtual bool CanStartProcessing() => true;

        /// <summary>
        /// 处理正式开始时触发的事件钩子
        /// 可用于播放音效、显示消息、修改Pawn状态等
        /// </summary>
        protected virtual void OnProcessingStarted() { }

        #endregion

        #region 处理中阶段

        /// <summary>
        /// 【可选重写】每个处理Tick触发
        /// 用于实时特效、周期性效果等
        /// 注意：此方法性能敏感，避免复杂计算
        /// </summary>
        protected virtual void OnProcessingTick() { }

        #endregion

        #region 完成阶段

        /// <summary>
        /// 【核心虚方法】根据受试者生成产物列表
        /// 
        /// 返回值说明：
        /// - 非 null 列表：生成的物品（自动尝试存入或放置）
        /// - 空列表：无物理产物（纯效果型，如添加Hediff）
        /// 
        /// 典型用法：
        /// // 物品产出型
        /// return new List&lt;Thing&gt; { MakeItem(...) };
        /// 
        /// // 效果型（无产物）
        /// target.health.AddHediff(...);
        /// return new List&lt;Thing&gt;();
        /// </summary>
        protected virtual List<Thing> GenerateProducts(TSubject subject) => [];

        /// <summary>
        /// 处理完成后触发的事件钩子
        /// 可用于发送消息、触发事件、统计数据等
        /// </summary>
        protected virtual void OnProcessingCompleted(TSubject subject, List<Thing> products) { }

        /// <summary>
        /// 【重要】清理工作 — 在finally块中保证执行
        /// 
        /// 默认行为：
        /// - 持续运行模式：保持Pawn在容器内（不做任何操作）
        /// - 一次性处理模式：销毁容器内所有内容
        /// 
        /// 子类可根据需求重写此方法
        /// </summary>
        protected virtual void CleanupAfterProcessing(TSubject subject)
        {
            // 持续运行模式不清理，Pawn保持在容器内
            if (IsContinuousOperation) return;
            
            // 一次性处理模式：销毁内容
            innerContainer.ClearAndDestroyContents();
        }

        /// <summary>
        /// 【可选重写】尝试将产物存入相邻的兼容建筑
        /// 默认不启用邻接传输
        /// 启用后可配合 BuildingLinkUtility 实现
        /// </summary>
        protected virtual bool TryStoreToAdjacent(List<Thing> products)
        {
            return false;
        }

        #endregion

        #endregion

        #region Gizmo 系统

        /// <summary>
        /// Gizmo生成入口
        /// 自动提供基础Gizmo + 弹出按钮 + 子类自定义Gizmo
        /// </summary>
        public override IEnumerable<Gizmo> GetGizmos()
        {
            foreach (var g in base.GetGizmos()) yield return g;

            if (innerContainer.Count > 0 && !isProcessing)
            {
                yield return new Command_Action
                {
                    defaultLabel = "QING_Gizmo_EjectAll".Translate(),
                    icon = ContentFinder<Texture2D>.Get("UI/Designators/Cancel"),
                    action = delegate { EjectAll(); }
                };
            }

            foreach (var g in GetCustomGizmos()) yield return g;

            if (Prefs.DevMode && !isProcessing)
            {
                yield return new Command_Action
                {
                    defaultLabel = "DEBUG: Fill",
                    action = delegate { DebugFill(); }
                };
            }
        }

        /// <summary>
        /// 【子类扩展点】添加自定义Gizmo按钮
        /// 如："置入殖民者"、"选择目标"等
        /// </summary>
        protected virtual IEnumerable<Gizmo> GetCustomGizmos()
        {
            yield break;
        }

        /// <summary>
        /// Debug辅助：填满材料（开发模式专用）
        /// 子类可重写以适配自己的材料系统
        /// </summary>
        protected virtual void DebugFill() { }

        #endregion

        #region 检视面板

        /// <summary>
        /// 扩展检视面板信息
        /// 显示处理状态、进度、内容物数量等
        /// 子类可重写此方法自定义显示内容
        /// </summary>
        public override string GetInspectString()
        {
            StringBuilder sb = new();
            sb.Append(base.GetInspectString());

            // 持续运行模式不显示处理进度（避免与子类内容重复）
            if (isProcessing && !IsContinuousOperation)
            {
                if (sb.Length > 0) sb.AppendLine();
                sb.Append("QING_Inspect_Processing".Translate(ProcessingProgress.ToStringPercent()));
            }

            return sb.ToString();
        }

        #endregion

        #region 序列化

        /// <summary>
        /// 数据持久化
        /// 保存容器内容、处理状态、进度等信息到存档
        /// </summary>
        public override void ExposeData()
        {
            // Building_Enterable 已保存 innerContainer 与 selectedPawn，不能再次深存容器。
            base.ExposeData();
            Scribe_Values.Look(ref isProcessing, "isProcessing", false);
            Scribe_Values.Look(ref ticksRemaining, "ticksRemaining", -1);
            Scribe_Values.Look(ref totalTicksNeeded, "totalTicksNeeded", 1000);

            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                selectedPawn = null;
            }
        }

        #endregion
    }
}
