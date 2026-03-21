using System.Collections.Generic;
using Verse;

namespace QING_Traits.Storytellers
{
    /// <summary>
    /// 苦难点事件上下文
    /// 用于传递事件相关的数据
    /// </summary>
    public class SufferingEventContext
    {
        /// <summary>
        /// 相关Pawn
        /// </summary>
        public Pawn Pawn { get; set; }

        /// <summary>
        /// 详细原因
        /// </summary>
        public string DetailedReason { get; set; }

        /// <summary>
        /// 附加数据
        /// 用于传递额外的上下文信息
        /// </summary>
        public Dictionary<string, object> AdditionalData { get; set; }

        /// <summary>
        /// 构造函数
        /// </summary>
        public SufferingEventContext()
        {
            AdditionalData = new Dictionary<string, object>();
        }
    }
}
