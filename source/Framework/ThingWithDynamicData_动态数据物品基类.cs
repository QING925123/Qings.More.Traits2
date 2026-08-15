using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using Verse;
using RimWorld;
using Verse.AI;

namespace QING_Traits
{
    /// <summary>
    /// 动态数据物品基类 — QING_Traits v3.0 框架新增
    /// 
    /// 设计目标：
    /// 1. 统一管理携带运行时数据的物品（如特性提取剂、复制剂等）
    /// 2. 实现智能堆叠：只有数据完全相同的同类物品才能堆叠
    /// 3. 提供动态Label、扩展检视面板、右键使用菜单等通用功能
    /// 4. 子类只需重写少量虚方法即可完成业务逻辑
    /// 
    /// 使用方式：
    /// 1. 定义数据类 TData（包含需要持久化的字段）
    /// 2. 继承 ThingWithDynamicData&lt;TData&gt;
    /// 3. 重写 GetDataKey() 定义堆叠规则
    /// 4. 重写 GenerateDynamicLabel() 定义显示名称
    /// 5. 可选重写 ApplyToPawn() / CanApplyTo() 等方法
    /// </summary>
    public abstract class ThingWithDynamicData<TData> : ThingWithComps where TData : class, new()
    {
        #region 数据存储

        /// <summary> 运行时动态数据（持久化到存档） </summary>
        protected TData dynamicData;

        /// <summary> 数据是否已初始化标志 </summary>
        protected bool dataInitialized = false;

        /// <summary>
        /// 获取数据实例（延迟初始化，线程安全读取）
        /// 首次访问时自动创建 TData 实例
        /// </summary>
        public TData Data
        {
            get
            {
                if (!dataInitialized)
                {
                    dynamicData ??= new TData();
                    dataInitialized = true;
                }
                return dynamicData;
            }
        }

        #endregion

        #region 核心虚方法（子类按需重写）

        /// <summary>
        /// 【必须重写】获取用于堆叠比较的数据键
        /// 返回相同字符串的物品可以堆叠，返回不同的不能堆叠
        /// 
        /// 示例：return $"{traitDef.defName}_{traitDegree}";
        /// </summary>
        protected abstract string GetDataKey();

        /// <summary>
        /// 【必须重写】生成动态显示标签后缀
        /// 会追加到基础标签后面，格式为："基础标签 (动态部分)"
        /// 
        /// 示例：返回 "勤劳" → 显示 "特性提取剂 (勤劳)"
        /// </summary>
        protected abstract string GenerateDynamicLabel();

        /// <summary>
        /// 【可选重写】生成检视面板额外信息
        /// 返回 null 则不显示额外信息
        /// </summary>
        protected virtual string GenerateInspectStringExtra() => null;

        /// <summary>
        /// 【可选重写】将物品效果应用到目标Pawn
        /// 在右键菜单选择目标后调用
        /// 注意：此方法应自行处理物品消耗（Destroy/SplitOff）
        /// </summary>
        protected virtual void ApplyToPawn(Pawn target) { }

        /// <summary>
        /// 【可选重写】检查是否可以对指定Pawn使用此物品
        /// 返回 false 时在右键菜单中显示为灰色并提示原因
        /// </summary>
        protected virtual bool CanApplyTo(Pawn target) => true;

        /// <summary>
        /// 【可选重写】获取无法使用的原因文本
        /// 当 CanApplyTo() 返回 false 时显示在菜单中
        /// </summary>
        protected virtual string GetCannotApplyReason(Pawn target) => null;

        /// <summary>
        /// 【可选重写】获取右键菜单的选项标签文字
        /// 默认："将 {this.Label} 使用于..."
        /// </summary>
        protected virtual string GetFloatMenuLabel() => "QING_ItemFloatMenu_ApplyTo".Translate(this.Label);

        #endregion

        #region 基类重写（自动行为，子类通常不需要重写）

        /// <summary>
        /// 自定义堆叠规则实现
        /// 只有类型相同且数据键相同的物品才能堆叠
        /// </summary>
        public override bool CanStackWith(Thing other)
        {
            if (!base.CanStackWith(other)) return false;

            if (other is ThingWithDynamicData<TData> otherDynamic)
            {
                return this.GetDataKey() == otherDynamic.GetDataKey();
            }

            return false;
        }

        /// <summary>
        /// 动态Label生成
        /// 格式："基础Label (动态标签)"
        /// 如果未初始化则只显示基础Label
        /// </summary>
        public override string Label
        {
            get
            {
                if (!dataInitialized) return base.Label;

                string dynamicPart = GenerateDynamicLabel();
                if (string.IsNullOrEmpty(dynamicPart)) return base.Label;

                return $"{base.Label} ({dynamicPart})";
            }
        }

        /// <summary>
        /// 扩展检视面板信息
        /// 在原版信息下方追加自定义内容
        /// </summary>
        public override string GetInspectString()
        {
            StringBuilder sb = new();
            sb.Append(base.GetInspectString());

            if (dataInitialized)
            {
                string extra = GenerateInspectStringExtra();
                if (!string.IsNullOrEmpty(extra))
                {
                    if (sb.Length > 0) sb.AppendLine();
                    sb.Append(extra);
                }
            }

            return sb.ToString();
        }

        #endregion

        #region 右键菜单系统

        /// <summary>
        /// 右键浮动菜单：自动提供"对...使用"选项
        /// 点击后弹出目标Pawn选择列表
        /// </summary>
        public override IEnumerable<FloatMenuOption> GetFloatMenuOptions(Pawn selPawn)
        {
            foreach (var opt in base.GetFloatMenuOptions(selPawn)) yield return opt;

            if (selPawn.Drafted) yield break;

            yield return new FloatMenuOption(GetFloatMenuLabel(), delegate
            {
                List<FloatMenuOption> pawnOptions = [];

                foreach (Pawn p in this.Map.mapPawns.FreeColonists)
                {
                    if (p.Dead) continue;

                    string suffix = "";
                    if (!CanApplyTo(p))
                    {
                        string reason = GetCannotApplyReason(p);
                        suffix = string.IsNullOrEmpty(reason) ? "QING_ItemFloatMenu_CannotUse".Translate() : $" ({reason})";
                    }

                    pawnOptions.Add(new FloatMenuOption($"{p.NameShortColored}{suffix}", delegate
                    {
                        if (!CanApplyTo(p))
                        {
                            Messages.Message(GetCannotApplyReason(p) ?? "QING_Message_CannotApplyToPawn".Translate(),
                                MessageTypeDefOf.RejectInput, false);
                            return;
                        }

                        ApplyToPawn(p);
                    }));
                }

                Find.WindowStack.Add(new FloatMenu(pawnOptions));
            });
        }

        #endregion

        #region 序列化

        /// <summary>
        /// 数据持久化入口
        /// 子类应在自己的 ExposeData 中序列化 TData 的具体字段
        /// 此方法只保存初始化状态标志
        /// </summary>
        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref dataInitialized, "dataInitialized", false);
        }

        #endregion
    }
}
