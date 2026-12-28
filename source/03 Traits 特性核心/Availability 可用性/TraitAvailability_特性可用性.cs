#nullable enable
using RimWorld;

namespace QING_Traits;

/// <summary>
/// 旧档和开发工具仍需解析这七个 Def。只在常规候选与发放入口拦截，不删除已持有的特性。
/// 不按前缀、显示名或零权重判断，以免误伤任务专属特性。审计测试核对登记豁免表。
/// </summary>
internal static class TraitAvailability
{
    internal static bool IsInternal(TraitDef? def) => def?.defName is
        "QING_CSTX" or "QING_KB_B" or "QING_KB_N" or "QING_KB_R" or
        "QING_KB_SR" or "QING_KB_SSR" or "QING_KB_UR";
}
