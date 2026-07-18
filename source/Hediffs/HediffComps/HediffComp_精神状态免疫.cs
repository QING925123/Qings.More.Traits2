using System.Collections.Generic;
using System.Linq;
using System.Text;
using Verse;
using Verse.AI;

namespace QING_Traits
{
    // ====================================================================
    //  精神状态免疫组件实例
    //  用途：挂载在Hediff上的运行时组件，提供模式判断查询接口
    //  本身不执行拦截逻辑，仅作为数据载体供Harmony补丁查询
    // ====================================================================

    /// <summary>
    /// 精神状态免疫Hediff组件实例
    /// 作为数据载体挂载在带有免疫能力的Hediff上
    /// Harmony补丁通过此组件判断是否应该拦截某个精神状态
    /// 同时在健康面板上展示当前免疫的精神状态列表
    /// </summary>
    public class HediffComp_MentalImmunity : HediffComp
    {
        /// <summary>
        /// 获取类型安全的属性引用（避免每次强制转换）
        /// </summary>
        public HediffCompProperties_MentalImmunity Props
        {
            get
            {
                return (HediffCompProperties_MentalImmunity)this.props;
            }
        }

        // ----------------------------------------------------------------
        //  核心判断方法：给定一个精神状态定义，判断是否应该被免疫拦截
        // ----------------------------------------------------------------

        /// <summary>
        /// 判断指定精神状态是否应该被免疫拦截
        /// 根据当前配置的模式返回结果：
        /// - All模式 → 始终返回true（全部免疫）
        /// - Blacklist模式 → 仅当stateDef在列表中时返回true
        /// </summary>
        /// <param name="stateDef">待判断的精神状态定义</param>
        /// <returns>true表示应该拦截该精神状态</returns>
        public bool ShouldBlockMentalState(MentalStateDef stateDef)
        {
            // 防御性检查：null输入不拦截，交给原版逻辑处理
            if (stateDef == null)
                return false;

            return this.Props.immunityMode switch
            {
                QING_MentalImmunityMode.All => true,// 默认模式：免疫全部精神状态
                QING_MentalImmunityMode.Blacklist => this.Props.MentalStatesSet.Contains(stateDef),// 黑名单模式：仅在列表中的状态才免疫
                _ => false,// 未知模式默认不拦截
            };
        }

        // ----------------------------------------------------------------
        //  健康面板显示
        // ----------------------------------------------------------------

        /// <summary>
        /// 额外提示信息（显示在健康状态悬浮面板中）
        /// 格式：
        /// All模式   → 免疫精神状态: 全部免疫
        /// Blacklist → 免疫精神状态: 狂暴恍惚, 恐慌逃窜, ...
        /// </summary>
        public override string CompTipStringExtra
        {
            get
            {
                StringBuilder sb = new();

                sb.Append("QING_MentalImmunity.ImmuneStates".Translate());

                switch (this.Props.immunityMode)
                {
                    case QING_MentalImmunityMode.All:
                        // 全部免疫：直接显示固定文本
                        sb.Append("QING_MentalImmunity.AllImmune".Translate());
                        break;

                    case QING_MentalImmunityMode.Blacklist:
                        // 黑名单模式：列出所有配置的免疫状态名称
                        HashSet<MentalStateDef> states = this.Props.MentalStatesSet;
                        if (states.Count > 0)
                        {
                            List<string> names = [];
                            foreach (MentalStateDef def in states)
                            {
                                if (def != null && !string.IsNullOrEmpty(def.label))
                                {
                                    names.Add(def.label);
                                }
                            }
                            sb.Append(string.Join(", ", names));
                        }
                        else
                        {
                            sb.Append("QING_MentalImmunity.None".Translate());
                        }
                        break;

                    default:
                        sb.Append("QING_MentalImmunity.None".Translate());
                        break;
                }

                return sb.ToString();
            }
        }
    }
}
