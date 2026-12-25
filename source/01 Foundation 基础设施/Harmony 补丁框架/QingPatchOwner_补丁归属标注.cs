using System;

namespace QING_Traits.PatchSystem
{
    /// <summary>
    /// 补丁归属标注
    /// 贴在带 [HarmonyPatch] 的补丁类上，声明这个补丁类由谁负责。
    ///
    /// 存在意义：项目里有 111 处 [HarmonyPatch] 标注散落在模块层之外，
    /// 靠 PatchRegistry 的 PatchAll() 隐式收拢，既没有清单也没有责任人，
    /// 出问题时要靠人翻代码才知道「这个补丁是谁的」。
    /// 本标注把归属关系写在使用处，由 PatchOwnershipAuditor 统一审计，
    /// 归属信息不再依赖人工维护的清单，也就没有清单漂移的余地。
    ///
    /// 用法：在补丁类上追加一行标注，Owner 填模块名（与 IPatchModule.ModuleName 一致，序数比较）
    /// 或框架保留标签。
    ///
    /// 框架保留标签当前共 6 个：Framework / Core / Compatibility / Hediff / Shield / Content。
    /// 这份名单的唯一权威来源是 PatchRegistry 的 frameworkOwners 字段；需要全量枚举时请调
    /// PatchRegistry.GetFrameworkOwners()，不要在本文件里另抄一份——
    /// 注释与实现漂移正是本类当初要解决的问题，别在注释里把它重演一遍。
    /// （本注释此前就只列了 3 个标签，而实现里已是 6 个，漂了整整三个波次。）
    ///
    /// 不填、或填了一个既不是模块名也不是保留标签的值，
    /// 会被审计器分别判为 Undeclared（未声明）与 Dangling（标签无效）。
    /// </summary>
    [AttributeUsage(AttributeTargets.Class, AllowMultiple = false, Inherited = false)]
    public sealed class QingPatchOwnerAttribute : Attribute
    {
        /// <summary>
        /// 归属标签，对应 IPatchModule.ModuleName，或框架保留标签
        /// </summary>
        public string Owner { get; }

        /// <summary>
        /// 构造归属标注
        /// </summary>
        /// <param name="owner">归属标签；传入 null 或空白时归一为空串，由审计器判为未声明</param>
        public QingPatchOwnerAttribute(string owner)
        {
            // 刻意不在构造函数里抛异常：本标注会在启动期被反射读取，
            // 在这里抛出会连累整轮审计，交空串让审计器统一归类更稳。
            Owner = owner ?? string.Empty;
        }
    }
}
