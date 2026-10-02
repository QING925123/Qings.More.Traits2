using RimWorld;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 事件管理中心兼容层 - 用于旧存档兼容性
    /// </summary>
    /// <remarks>
    /// 构造函数（带游戏实例参数）
    /// </remarks>
    /// <param name="game">游戏实例</param>
    public class Qing_EventManager(Game game) : PatchSystem.EventSystem.Qing_EventManager(game)
    {
    }
}
