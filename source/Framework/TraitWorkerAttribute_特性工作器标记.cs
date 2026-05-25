using System;

namespace QING_Traits
{
    /// <summary>
    /// 特性工作器标记属性
    /// 用于将 Worker 子类与对应的 TraitDef 自动关联
    /// </summary>
    [AttributeUsage(AttributeTargets.Class, AllowMultiple = false, Inherited = true)]
    public class TraitWorkerForAttribute(string traitDefName) : Attribute
    {
        public string TraitDefName { get; } = traitDefName;
    }
}
