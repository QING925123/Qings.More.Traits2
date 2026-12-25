using System;
using System.Collections.Generic;
using RimWorld;
using Verse;

namespace QING_Traits.TraitPool
{
    // ═══════════════════════════════════════════════════════════════════
    //  筛选器实现集合
    //
    //  全部只读 Def 数据，与 Pawn 无关（理由见 TraitPoolFilter 的注释）。
    //  每个子类都做了「字段为空 = 不限制」的兜底，避免 XML 少写一个标签
    //  就把整个池筛成空集这种隐蔽事故。
    // ═══════════════════════════════════════════════════════════════════

    /// <summary>
    /// 按 defName 前缀筛选。「仅 QING_ 池」就是靠它。
    ///
    /// &lt;li Class="QING_Traits.TraitPool.TraitPoolFilter_Prefix"&gt;
    ///     &lt;prefixes&gt;&lt;li&gt;QING_&lt;/li&gt;&lt;/prefixes&gt;
    /// &lt;/li&gt;
    /// </summary>
    public class TraitPoolFilter_Prefix : TraitPoolFilter
    {
        /// <summary>前缀列表，命中任意一个即通过</summary>
        public List<string> prefixes = [];

        /// <summary>true 时取反：要求「不匹配任何前缀」</summary>
        public bool invert = false;

        public override bool Matches(TraitDef def, TraitDegreeData data)
        {
            if (prefixes.Count == 0)
            {
                // 没配前缀 = 本筛选器不施加限制。invert 时同理（不能反成「全部排除」）
                return true;
            }

            string defName = def?.defName;
            if (defName.NullOrEmpty())
            {
                return false;
            }

            bool hit = false;
            for (int i = 0; i < prefixes.Count; i++)
            {
                string prefix = prefixes[i];
                if (prefix.NullOrEmpty())
                {
                    continue;
                }

                if (defName.StartsWith(prefix, StringComparison.Ordinal))
                {
                    hit = true;
                    break;
                }
            }

            return invert ? !hit : hit;
        }

        public override string DebugLabel => invert ? "Prefix(not)" : "Prefix";
    }

    /// <summary>
    /// 按自定义标签筛选。标签来自 TraitPoolTagsExtension 或 QING_TraitTagDef.traitDefNames 的反向登记。
    ///
    /// &lt;li Class="QING_Traits.TraitPool.TraitPoolFilter_Tag"&gt;
    ///     &lt;tags&gt;&lt;li&gt;QING_TraitTag_Personality&lt;/li&gt;&lt;/tags&gt;
    ///     &lt;requireAll&gt;false&lt;/requireAll&gt;
    /// &lt;/li&gt;
    /// </summary>
    public class TraitPoolFilter_Tag : TraitPoolFilter
    {
        /// <summary>标签 defName 列表</summary>
        public List<string> tags = [];

        /// <summary>true 时要求全部命中；false（默认）时命中任意一个即可</summary>
        public bool requireAll = false;

        public override bool Matches(TraitDef def, TraitDegreeData data)
        {
            if (tags.Count == 0)
            {
                return true;
            }

            IReadOnlySet<string> owned = TraitPoolRegistry.GetTagsFor(def);
            if (owned == null || owned.Count == 0)
            {
                return false;
            }

            if (requireAll)
            {
                for (int i = 0; i < tags.Count; i++)
                {
                    string tag = tags[i];
                    if (tag.NullOrEmpty())
                    {
                        continue;
                    }

                    if (!owned.Contains(tag))
                    {
                        return false;
                    }
                }

                return true;
            }

            for (int i = 0; i < tags.Count; i++)
            {
                string tag = tags[i];
                if (tag.NullOrEmpty())
                {
                    continue;
                }

                if (owned.Contains(tag))
                {
                    return true;
                }
            }

            return false;
        }

        public override string DebugLabel => requireAll ? "Tag(all)" : "Tag(any)";
    }

    /// <summary>
    /// 按 commonality 筛选。主人要的「commonality &gt; 0f」就是默认参数下它。
    ///
    /// 注意边界语义：下界是**开区间**（必须严格大于 min），上界是**闭区间**（小于等于 max）。
    /// 这样 min=0 的自然读法正好是「> 0」，不用记一个 ±1 的玄学偏移。
    ///
    /// &lt;li Class="QING_Traits.TraitPool.TraitPoolFilter_Commonality"&gt;
    ///     &lt;min&gt;0&lt;/min&gt;
    /// &lt;/li&gt;
    /// </summary>
    public class TraitPoolFilter_Commonality : TraitPoolFilter
    {
        /// <summary>下界（开区间）。默认 0，即要求 commonality 严格大于 0</summary>
        public float min = 0f;

        /// <summary>上界（闭区间）</summary>
        public float max = float.MaxValue;

        /// <summary>
        /// 是否使用「玩家未修改过的原始 commonality」来判断。
        /// 默认 false —— 跟随玩家在设置里的调整，语义更符合直觉。
        /// </summary>
        public bool useOriginal = false;

        public override bool Matches(TraitDef def, TraitDegreeData data)
        {
            float value = useOriginal
                ? TraitPoolRegistry.GetOriginalCommonality(def, data)
                : TraitPoolRegistry.GetEffectiveCommonality(def, data);

            return value > min && value <= max;
        }

        public override string DebugLabel => $"Commonality({min}<v<={max})";
    }

    /// <summary>
    /// 按稀有度筛选，复用现有 TraitRaritySystem 的六档 B/N/R/SR/SSR/UR。
    ///
    /// &lt;li Class="QING_Traits.TraitPool.TraitPoolFilter_Rarity"&gt;
    ///     &lt;rarities&gt;&lt;li&gt;SR&lt;/li&gt;&lt;li&gt;SSR&lt;/li&gt;&lt;/rarities&gt;
    /// &lt;/li&gt;
    /// </summary>
    public class TraitPoolFilter_Rarity : TraitPoolFilter
    {
        /// <summary>允许的稀有度档位</summary>
        public List<TraitRaritySystem.RarityType> rarities = [];

        /// <summary>
        /// true（默认）= 跟随玩家在「特性设置」里自定义的稀有度，
        /// 与角色界面染色、排序按钮、特性数据包、特性提纯剂使用同一套判定；
        /// false = 只看 Def / TraitRarityListDef 上标注的原始稀有度，忽略玩家覆盖。
        ///
        /// 【为什么默认要跟随】
        /// 曾经数据包用私有判定、界面用公共判定，导致「SR 包刷出 R 级特性」。
        /// 现在池也走同一个入口，就不会再分叉。
        /// 注意：玩家改稀有度后必须调 InvalidateCache()，否则池内容停留在旧档位。
        /// </summary>
        public bool useUserOverride = true;

        public override bool Matches(TraitDef def, TraitDegreeData data)
        {
            if (rarities.Count == 0)
            {
                return true;
            }

            // Settings 尚未初始化（启动早期）时退回原始稀有度，避免访问未就绪的设置表
            bool followUser = useUserOverride && Qing_Mod.Settings != null;

            TraitRaritySystem.RarityType actual = followUser
                ? TraitRaritySystem.TraitColorLoader.GetTraitRarityType(def, data.degree)
                : TraitRaritySystem.TraitColorLoader.GetOriginalRarityType(def, data.degree);

            return rarities.Contains(actual);
        }

        public override string DebugLabel => "Rarity";
    }

    /// <summary>
    /// 按 defName 点名白/黑名单。用于「这个池除了那几个以外全要」这类场景。
    ///
    /// &lt;li Class="QING_Traits.TraitPool.TraitPoolFilter_DefName"&gt;
    ///     &lt;defNames&gt;&lt;li&gt;QING_Foo&lt;/li&gt;&lt;li&gt;QING_Bar:2&lt;/li&gt;&lt;/defNames&gt;
    ///     &lt;whitelist&gt;false&lt;/whitelist&gt;
    /// &lt;/li&gt;
    /// </summary>
    public class TraitPoolFilter_DefName : TraitPoolFilter
    {
        /// <summary>特性名列表，支持 "Name" 或 "Name:degree"</summary>
        public List<string> defNames = [];

        /// <summary>true（默认）= 白名单；false = 黑名单（命中即排除）</summary>
        public bool whitelist = true;

        public override bool Matches(TraitDef def, TraitDegreeData data)
        {
            if (defNames.Count == 0)
            {
                return true;
            }

            string plain = def?.defName;
            if (plain.NullOrEmpty())
            {
                return false;
            }

            string withDegree = plain + ":" + data.degree;

            bool hit = false;
            for (int i = 0; i < defNames.Count; i++)
            {
                string entry = defNames[i];
                if (entry.NullOrEmpty())
                {
                    continue;
                }

                if (entry == plain || entry == withDegree)
                {
                    hit = true;
                    break;
                }
            }

            return whitelist ? hit : !hit;
        }

        public override string DebugLabel => whitelist ? "DefName(white)" : "DefName(black)";
    }

    /// <summary>
    /// 逻辑非：包住另一个筛选器取反。
    /// 复杂条件用「嵌套 Not」比往每个筛选器里都加一个 invert 字段更省事。
    ///
    /// &lt;li Class="QING_Traits.TraitPool.TraitPoolFilter_Not"&gt;
    ///     &lt;inner Class="QING_Traits.TraitPool.TraitPoolFilter_Prefix"&gt;...&lt;/inner&gt;
    /// &lt;/li&gt;
    /// </summary>
    public class TraitPoolFilter_Not : TraitPoolFilter
    {
        /// <summary>被取反的内层筛选器。为空时本筛选器不施加限制（返回 true）</summary>
        public TraitPoolFilter inner;

        public override bool Matches(TraitDef def, TraitDegreeData data)
        {
            return inner == null || !inner.Matches(def, data);
        }

        public override string DebugLabel => "Not";
    }

    /// <summary>
    /// 池引用池：让「人格池 ∪ 战斗池」这类组合不用把筛选器抄两遍。
    ///
    /// 环检测由 TraitPoolRegistry 统一负责（深度上限见 TraitPoolRegistry.MaxRefDepth），
    /// 这里只把当前深度透传下去。
    ///
    /// &lt;li Class="QING_Traits.TraitPool.TraitPoolFilter_PoolRef"&gt;
    ///     &lt;poolDefName&gt;QING_Pool_Tag:QING_TraitTag_Personality&lt;/poolDefName&gt;
    /// &lt;/li&gt;
    /// </summary>
    public class TraitPoolFilter_PoolRef : TraitPoolFilter
    {
        /// <summary>被引用的池 key。标签池写成 "QING_Pool_Tag:&lt;标签defName&gt;"</summary>
        public string poolDefName = "";

        public override bool Matches(TraitDef def, TraitDegreeData data)
        {
            if (poolDefName.NullOrEmpty())
            {
                return true;
            }

            return TraitPoolRegistry.PoolContains(poolDefName, def, data, 1);
        }

        public override string DebugLabel => "PoolRef(" + poolDefName + ")";
    }

    /// <summary>
    /// 按特性的 C# 工作器类筛选。
    /// 用于「只要带 worker 的特性」或「排除某一批实现类」。
    ///
    /// 注意：1.7 的 TraitDef 已经没有 workerClass 字段了，本项目的 worker
    /// 由 TraitWorkerRegistry 反射扫描注册（类上挂 [TraitWorkerTick]），
    /// 所以这里走 TraitWorkerRegistry.HasWorker / GetWorker 查询。
    ///
    /// &lt;li Class="QING_Traits.TraitPool.TraitPoolFilter_DefClass"&gt;
    ///     &lt;requireWorker&gt;true&lt;/requireWorker&gt;
    /// &lt;/li&gt;
    /// </summary>
    public class TraitPoolFilter_DefClass : TraitPoolFilter
    {
        /// <summary>true 时只要挂了工作器的特性</summary>
        public bool requireWorker = false;

        /// <summary>工作器类名白名单（简单类名，如 "TraitWorker_Foo"）。为空表示不限制</summary>
        public List<string> workerClassNames = [];

        public override bool Matches(TraitDef def, TraitDegreeData data)
        {
            if (def == null)
            {
                return false;
            }

            bool hasWorker = TraitWorkerRegistry.HasWorker(def);

            if (requireWorker && !hasWorker)
            {
                return false;
            }

            if (workerClassNames.Count == 0)
            {
                return true;
            }

            if (!hasWorker)
            {
                return false;
            }

            string name = TraitWorkerRegistry.GetWorker(def)?.GetType().Name;
            if (name.NullOrEmpty())
            {
                return false;
            }

            for (int i = 0; i < workerClassNames.Count; i++)
            {
                if (workerClassNames[i] == name)
                {
                    return true;
                }
            }

            return false;
        }

        public override string DebugLabel => "DefClass";
    }

    /// <summary>
    /// 稀有度「已标注」筛选器 —— 只要显式标注过稀有度的特性。
    ///
    /// 判定：特性自带 TraitRarityExtension，或在某个 TraitRarityListDef 的
    /// traitDefNames 里被列出（走 TraitColorLoader.DeclaresRarity）。
    ///
    /// 与 TraitPoolFilter_Rarity 的分工：
    /// - _Rarity 问「这个特性的档位是不是 X」，没标注时会拿全局默认值兜底，
    ///   所以它永远能给出一个档位；
    /// - 本筛选器问「作者/玩家到底有没有给它定过档」。
    ///
    /// 特性磁盘用这个 —— 磁盘的卖点是「稀有度明确」，抽到没标注的特性
    /// 会导致描述里那行「稀有度：X」直接缺失。
    /// </summary>
    public class TraitPoolFilter_RarityDeclared : TraitPoolFilter
    {
        public override bool Matches(TraitDef def, TraitDegreeData data)
        {
            return def != null && TraitRaritySystem.TraitColorLoader.DeclaresRarity(def);
        }

        public override string DebugLabel => "RarityDeclared";
    }
}
