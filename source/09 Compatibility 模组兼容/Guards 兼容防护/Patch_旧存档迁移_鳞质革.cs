using System;
using HarmonyLib;
using Verse;
using QING_Traits.PatchSystem;

namespace QING_Traits.Patches
{
    /// <summary>
    /// 旧存档迁移：鳞质革（QING_ScaleLeather）→ 原版蜥蜴皮（Leather_Lizard）
    ///
    /// ═══════ 为什么需要这个补丁 ═══════
    /// 本模组已删除 QING_ScaleLeather 材料定义，但旧存档中可能仍存在该物品
    /// （仓储、背包、商队、以及用它作为材质制作的衣物等）。
    /// 若直接删除 def，Scribe 在读档时找不到该 def，物品会被游戏直接销毁。
    ///
    /// ═══════ 迁移原理 ═══════
    /// RimWorld 存档加载时，Scribe 解析每个 def 引用都会经过
    /// BackCompatibility.BackCompatibleDefName(Type, string) 这个中枢方法。
    /// 我们在此方法前挂一个 Harmony 前缀，当解析的 ThingDef 名称为已删除的
    /// QING_ScaleLeather 时，直接返回重定向结果 Leather_Lizard 并跳过原方法，
    /// 从而让所有旧存档引用（物品本体 / 材质 stuff 引用 / 存储过滤器等）
    /// 在反序列化之前就被统一替换为原版蜥蜴皮，一件不丢。
    ///
    /// ═══════ 兼容性说明 ═══════
    /// - 新存档完全无感：def 已删除，新产出直接生成 Leather_Lizard，永不触发本补丁。
    /// - 旧存档只迁移一次：替换后的存档再次保存时，已写入 Leather_Lizard，补丁变为惰性。
    /// - 精确匹配：仅在 defType==ThingDef 且 defName 完全等于 QING_ScaleLeather 时生效，
    ///   不会影响任何其它 def 的解析。
    /// </summary>
    [HarmonyPatch(typeof(BackCompatibility), nameof(BackCompatibility.BackCompatibleDefName))]
    [QingPatchOwner("Compatibility")]
    internal static class Patch_旧存档迁移_鳞质革
    {
        [HarmonyPriority(Priority.First)]
        public static bool Prefix(Type defType, string defName, ref string __result)
        {
            // 防御性空值检查（Scribe 链路是读档核心，必须稳）
            if (defType == null || string.IsNullOrEmpty(defName))
            {
                return true; // 参数异常时放行原方法，不干预
            }

            // 仅当解析的是 ThingDef 且名称匹配已删除的鳞质革时，才进行重定向
            if (defType == typeof(ThingDef) && defName == "QING_ScaleLeather")
            {
                __result = "Leather_Lizard";
                return false; // 跳过原方法，直接返回重定向结果
            }

            return true;
        }
    }
}
