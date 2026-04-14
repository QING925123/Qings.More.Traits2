using RimWorld;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 事件管理中心兼容层 - 用于旧存档兼容性
    /// </summary>
    public class Qing_EventManager : PatchSystem.EventSystem.Qing_EventManager
    {
        /// <summary>
        /// 构造函数（带游戏实例参数）
        /// </summary>
        /// <param name="game">游戏实例</param>
        public Qing_EventManager(Game game) : base(game)
        {
        }
    }
}
