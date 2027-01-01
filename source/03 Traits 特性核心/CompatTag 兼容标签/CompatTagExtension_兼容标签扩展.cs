using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 特性兼容标签扩展
    /// 挂在 TraitDef 上，声明该特性归属于哪个「解锁来源」标签组（如某个 DLC 或联动 Mod）。
    /// 由 TraitCompatTagInjector 在运行时统一把「解锁于：XXX」标签追加到特性描述末尾，
    /// 从而避免在每个 XML 的 description 里手写这一行。
    ///
    /// 普通联动从 TraitDef 根节点的 MayRequire / MayRequireAnyOf 自动识别。仅自定义来源时加本扩展，
    /// 并补充一个语言 key（QING_CompatTag_&lt;tagGroup&gt;）即可。
    /// </summary>
    public class CompatTagExtension : DefModExtension
    {
        /// <summary>
        /// 标签组名，对应语言 key：QING_CompatTag_&lt;tagGroup&gt;
        /// 例如 "Anomaly" 对应 QING_CompatTag_Anomaly
        /// </summary>
        public string tagGroup;

        /// <summary>
        /// 标签名称的颜色（六位十六进制，不含 #），留空时默认白色（FFFFFF）
        /// </summary>
        public string colorHex;
    }
}
