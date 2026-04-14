using System;

namespace QING_Traits
{
    /// <summary>
    /// 特性工作器标记属性
    /// 用于将 Worker 子类与对应的 TraitDef 自动关联
    /// 
    /// 使用方式：
    /// [TraitWorkerFor("QING_特性defName")]
    /// public class Worker_QING_特性defName : TraitWorkerBase { ... }
    /// 
    /// 框架启动时会自动扫描所有带有此 Attribute 的类并注册到 Registry
    /// </summary>
    [AttributeUsage(AttributeTargets.Class, AllowMultiple = false, Inherited = true)]
    public class TraitWorkerForAttribute : Attribute
    {
        public string TraitDefName { get; }

        public TraitWorkerForAttribute(string traitDefName)
        {
            TraitDefName = traitDefName;
        }
    }
}
