using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace QING_Traits.TraitPool
{
    /// <summary>
    /// 特性标签定义
    ///
    /// 一个标签在「特性池系统」里同时承担两个身份：
    ///   1. 分类依据 —— 特性打上该标签后，自动归属到以该标签命名的虚拟池中；
    ///   2. 展示徽章 —— 设置界面、选择对话框、词条手册里显示成带颜色的标签块。
    ///
    /// 虚拟池的 key 固定为 "QING_Pool_Tag:" + defName，
    /// 由 TraitPoolRegistry 在建立索引时自动注册，不需要另外写一个 QING_PoolDef。
    ///
    /// 归属方式有两种（可叠加）：
    ///   A. 在特性自身写 DefModExtension：
    ///      &lt;li Class="QING_Traits.TraitPool.TraitPoolTagsExtension"&gt;
    ///          &lt;tags&gt;&lt;li&gt;QING_TraitTag_Personality&lt;/li&gt;&lt;/tags&gt;
    ///      &lt;/li&gt;
    ///   B. 在本 Def 的 traitDefNames 里列出特性名，批量归属（支持 "Name" 或 "Name:degree"）。
    /// </summary>
    public class QING_TraitTagDef : Def
    {
        // 标签说明直接用基类 Def.description，不要另起同名字段（会隐藏基类字段并产生 CS0108 警告）。

        /// <summary>
        /// 标签颜色（十六进制，不带 #）。用于 UI 染色的标签块与文字。
        /// </summary>
        public string colorHex = "FFFFFF";

        /// <summary>
        /// 可选图标路径。留空则只显示文字标签块。
        /// </summary>
        public string iconPath = "";

        /// <summary>
        /// 批量归属的特性名列表。
        /// 支持两种格式："TraitDefName"（该特性所有等级）或 "TraitDefName:degree"（仅指定等级）。
        /// </summary>
        public List<string> traitDefNames = [];

        /// <summary>
        /// 标签在 UI 排序时的优先级，数值小的排前面。默认 100。
        /// </summary>
        public int displayPriority = 100;

        /// <summary>
        /// 解析本标签的颜色；解析失败回退到白色，绝不抛异常。
        /// </summary>
        public Color GetColor()
        {
            if (colorHex.NullOrEmpty())
            {
                return Color.white;
            }

            string hex = colorHex.StartsWith("#") ? colorHex : "#" + colorHex;
            return ColorUtility.TryParseHtmlString(hex, out Color parsed) ? parsed : Color.white;
        }

        /// <summary>
        /// 本标签对应虚拟池的 key。集中在这里拼，避免各处手写字符串前缀写错。
        /// </summary>
        public string GetPoolKey()
        {
            return TraitPoolRegistry.TagPoolPrefix + defName;
        }

        /// <summary>
        /// 为「玩家自定义标签」造一个运行期临时实例。
        /// </summary>
        /// <remarks>
        /// 【为什么不进 DefDatabase】
        /// 运行期无法往 DefDatabase 里新增 Def（DefDatabase 只在加载期由 XML 填充）。
        /// 但自定义标签必须和内建标签在池 key、颜色、排序、筛选上完全同构，
        /// 否则每个消费点都要写两套分支。
        /// 折中方案：造一个**不注册**的实例，只塞进 TraitPoolRegistry 的 tagDefs 字典，
        /// 让 GetTagDef / GetAllTagsSorted / TraitPoolUtility 全部走同一条路径。
        ///
        /// 【安全性】
        /// 这个实例不参与 Def 的 ResolveReferences / ConfigErrors / 存档序列化，
        /// 只被读 defName、label、colorHex、displayPriority 四个字段，
        /// 所以不会因为没有 modContentPack / shortHash 之类的东西而崩。
        /// </remarks>
        /// <param name="runtimeDefName">运行时 key（形如 QING_UserTag_1）</param>
        /// <param name="runtimeLabel">玩家填写的名字</param>
        /// <param name="runtimeColorHex">颜色（不带 #）</param>
        /// <param name="priority">排序优先级，数值小的排前面</param>
        public static QING_TraitTagDef CreateRuntimeTag(string runtimeDefName, string runtimeLabel, string runtimeColorHex, int priority)
        {
            QING_TraitTagDef tag = new()
            {
                defName = runtimeDefName,
                label = runtimeLabel.NullOrEmpty() ? runtimeDefName : runtimeLabel,
                colorHex = runtimeColorHex.NullOrEmpty() ? TraitPoolUserTags.DefaultColorHex : runtimeColorHex,
                displayPriority = priority,
            };

            return tag;
        }
    }
}
