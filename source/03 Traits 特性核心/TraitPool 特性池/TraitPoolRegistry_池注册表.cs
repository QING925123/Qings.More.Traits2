using System;
using System.Collections.Generic;
using RimWorld;
using Verse;

namespace QING_Traits.TraitPool
{
    /// <summary>
    /// 特性池注册表
    ///
    /// 【职责】
    /// 1. 建立「特性 → 标签集合」的运行时索引（注入式打标三条通路统一在这里汇总）
    /// 2. 缓存「池 → 条目列表」的判定结果，避免每次抽取都遍历 300+ 特性 × 等级
    /// 3. 统一处理池引用池的环检测与深度上限
    ///
    /// 【三条打标通路】
    ///   ① QING_ 前缀 —— 不在这里存，由「仅 QING 池」的 Prefix 筛选器现算，零维护成本
    ///   ② TraitPoolTagsExtension —— TraitDef 的 modExtensions 手写
    ///   ③ QING_TraitTagDef.traitDefNames —— 标签侧批量反向登记，支持 "Name:degree"
    ///
    /// 【失效时机】
    ///   Def 数据库就绪后首次访问懒构建；玩家在设置里改 commonality / 稀有度后
    ///   必须调用 InvalidateCache()，否则池内容会停留在旧值。
    /// </summary>
    internal static class TraitPoolRegistry
    {
        /// <summary>标签池的 key 前缀。标签池是虚拟池，由本类按标签动态生成，不需要写 Def</summary>
        public const string TagPoolPrefix = "QING_Pool_Tag:";

        /// <summary>池引用池的最大嵌套深度（主人拍板：5 层）</summary>
        public const int MaxRefDepth = 5;

        // ── 索引 ──
        private static readonly Dictionary<string, QING_PoolDef> poolDefs = [];
        private static readonly Dictionary<string, QING_TraitTagDef> tagDefs = [];
        // 建索引时写入集合，查询复用同一只读视图，避免每次筛选都包装或复制标签。
        private static readonly Dictionary<TraitDef, (HashSet<string> Set, IReadOnlySet<string> View)> tagsByTrait = [];
        private static readonly Dictionary<string, IReadOnlyList<TraitPoolEntry>> entryCache = [];

        /// <summary>当前解析链（用于环检测），只会在主线程上被 push / pop</summary>
        private static readonly List<string> resolveStack = [];

        private static readonly IReadOnlySet<string> EmptyTags = new HashSet<string>().AsReadOnly();
        private static readonly IReadOnlyList<TraitPoolEntry> EmptyEntries = [];

        private static bool indexBuilt;
        private static bool warnedCycle;
        private static bool warnedDepth;

        /// <summary>
        /// 索引版本号。每次 BuildIndex 与 InvalidateCache 各自增一次。
        /// 外部缓存（TraitPoolUtility 的标签行文本）靠它判断自己的内容是否过期 ——
        /// 标签被改名/改色/删掉之后，那些缓存必须整体丢弃。
        /// </summary>
        public static int IndexVersion { get; private set; }

        /// <summary>
        /// 标签池 key（"QING_Pool_Tag:XXX"）→ 标签 defName 的解析缓存。
        ///
        /// 【为什么缓存】PoolContains 在池构建期会对「全部特性 × 等级 × 池」调用，
        /// GetPoolLabel 又会在界面每帧被调到；原实现每次都 poolKey.Substring(...)，
        /// 每调用一次就多分配一个短字符串。这个映射是纯字符串派生、与索引内容无关，
        /// 所以一旦算出就永不需要失效（标签被删后残留一条空映射，无害）。
        /// </summary>
        private static readonly Dictionary<string, string> tagNameByPoolKey = [];

        /// <summary>
        /// GetAllTagsSorted 的结果缓存。
        ///
        /// 【失效方式】只置 null、让下次调用重建一个新 List，**绝不 Clear 现有实例** ——
        /// Dialog_TraitTagEditor 会把返回值存成字段跨帧持有，Clear 会让窗口里的标签当场消失。
        /// 只读视图保护列表顺序，不冻结其中的标签定义。
        /// </summary>
        private static IReadOnlyList<QING_TraitTagDef> allTagsSortedCache;

        // ═══════════════════════════════════════════════════════════════
        //  构建与失效
        // ═══════════════════════════════════════════════════════════════

        /// <summary>懒构建索引。任何对外 API 入口都会先调它。</summary>
        private static void EnsureIndex()
        {
            if (indexBuilt)
            {
                return;
            }

            // 启动计时：特性池索引的首次懒构建。
            // 这是唯一会遍历「全部 TraitDef × 全部等级 × 全部池」的地方，
            // 计时点放在 EnsureIndex 而不是 BuildIndex 内部：后者方法体长，
            // 而这里语义更准 —— 测的就是「第一次访问时付出的建表代价」。
            using (StartupTiming.Measure("pool.buildIndex"))
            {
                BuildIndex();
            }
        }

        /// <summary>
        /// 重建索引。Def 数据库就绪后调用一次即可；后续只在设置变更时主动失效。
        /// 幂等，重复调用安全。
        /// </summary>
        public static void BuildIndex()
        {
            // Def 数据库还没就绪时（启动早期被别的模块意外调到）绝不能建索引：
            // 否则会把空表缓存成「已构建」，之后整局游戏所有池都是空的。
            if (DefDatabase<TraitDef>.AllDefsListForReading.Count == 0)
            {
                return;
            }

            poolDefs.Clear();
            tagDefs.Clear();
            tagsByTrait.Clear();
            entryCache.Clear();
            resolveStack.Clear();

            // ── 1. 收集池定义 ──
            foreach (QING_PoolDef pool in DefDatabase<QING_PoolDef>.AllDefsListForReading)
            {
                if (pool == null || pool.defName.NullOrEmpty())
                {
                    continue;
                }

                poolDefs[pool.defName] = pool;
            }

            // ── 2. 收集标签定义 ──
            foreach (QING_TraitTagDef tag in DefDatabase<QING_TraitTagDef>.AllDefsListForReading)
            {
                if (tag == null || tag.defName.NullOrEmpty())
                {
                    continue;
                }

                tagDefs[tag.defName] = tag;
            }

            // ── 3. 通路②：TraitDef 上的 modExtensions ──
            foreach (TraitDef traitDef in DefDatabase<TraitDef>.AllDefsListForReading)
            {
                if (traitDef == null || traitDef.defName.NullOrEmpty())
                {
                    continue;
                }

                List<DefModExtension> extensions = traitDef.modExtensions;
                if (extensions == null || extensions.Count == 0)
                {
                    continue;
                }

                for (int i = 0; i < extensions.Count; i++)
                {
                    if (extensions[i] is not TraitPoolTagsExtension ext || ext.tags == null)
                    {
                        continue;
                    }

                    for (int j = 0; j < ext.tags.Count; j++)
                    {
                        string tagName = ext.tags[j];
                        if (tagName.NullOrEmpty())
                        {
                            continue;
                        }

                        GetOrCreateTagSet(traitDef).Add(tagName);
                    }
                }
            }

            // ── 4. 通路③：QING_TraitTagDef.traitDefNames 反向登记 ──
            foreach (KeyValuePair<string, QING_TraitTagDef> pair in tagDefs)
            {
                QING_TraitTagDef tag = pair.Value;
                if (tag?.traitDefNames == null || tag.traitDefNames.Count == 0)
                {
                    continue;
                }

                for (int i = 0; i < tag.traitDefNames.Count; i++)
                {
                    string entry = tag.traitDefNames[i];
                    if (entry.NullOrEmpty())
                    {
                        continue;
                    }

                    // 支持 "Name" 与 "Name:degree"，等级限定在这个通路里退化为特性级归属，
                    // 精确到 degree 的场景请改用 TraitPoolFilter_DefName 的 "Name:degree"
                    string traitName = entry;
                    int colon = entry.IndexOf(':');
                    if (colon > 0)
                    {
                        traitName = entry.Substring(0, colon);
                    }

                    TraitDef traitDef = DefDatabase<TraitDef>.GetNamedSilentFail(traitName);
                    if (traitDef == null)
                    {
                        Log.Warning($"[QING_TraitPool] 标签 {tag.defName} 登记的特性 {traitName} 不存在，已跳过");
                        continue;
                    }

                    GetOrCreateTagSet(traitDef).Add(tag.defName);
                }
            }

            // ── 5. 玩家自定义标签与手动归属 ──
            // 必须放在 indexBuilt = true 之前：索引一旦标记完成就不会重建，
            // 这里晚一步就会导致自定义标签在整局里都「查不到」。
            ApplyUserTags();

            // 索引换代：标签排序缓存失效（置 null 而非 Clear，理由见字段注释），
            // 版本号自增以通知外部缓存丢弃旧文本。
            allTagsSortedCache = null;
            IndexVersion++;
            indexBuilt = true;
        }

        /// <summary>失效缓存。设置里的 commonality / 稀有度改动后必须调用。</summary>
        public static void InvalidateCache()
        {
            indexBuilt = false;
            entryCache.Clear();
            resolveStack.Clear();
            // 版本号立刻自增（而不是等下次 BuildIndex）：
            // 玩家刚改完标签、重建还没发生的那一帧，界面再去读 GetTagLine 时
            // 也必须已经认为旧文本过期，否则会闪一帧旧名字。
            IndexVersion++;
        }

        private static HashSet<string> GetOrCreateTagSet(TraitDef def)
        {
            if (!tagsByTrait.TryGetValue(def, out var tags))
            {
                HashSet<string> set = [];
                tags = (set, set.AsReadOnly());
                tagsByTrait[def] = tags;
            }

            return tags.Set;
        }

        /// <summary>
        /// 把玩家的自定义标签与手动归属并入索引。
        /// </summary>
        /// <remarks>
        /// 与 XML 预置的三条通路并行：
        ///   · Settings.CustomTraitTags     → 造运行期实例塞进 tagDefs（自定义标签本身）
        ///   · Settings.TraitTagAssignments → 灌进 tagsByTrait（特性 → 标签的人工归属）
        ///
        /// 二者都与 XML 里的预置归属叠加（HashSet 去重），玩家打标签不会覆盖作者写死的分类。
        /// 悬空引用（特性或标签已不存在）静默跳过 —— 那是玩家删改标签后的正常残留，不值得刷日志。
        /// </remarks>
        private static void ApplyUserTags()
        {
            // ── 自定义标签本体 ──
            List<UserTraitTag> customTags = TraitPoolUserTags.GetCustomTags();
            for (int i = 0; i < customTags.Count; i++)
            {
                UserTraitTag userTag = customTags[i];
                if (userTag?.key.NullOrEmpty() != false)
                {
                    continue;
                }

                // 极端情况：玩家自定义标签占用了内建标签的 key（正常流程下不可能，槽位 key 带前缀）
                if (tagDefs.ContainsKey(userTag.key))
                {
                    continue;
                }

                // 排序号给 500+，保证内建标签（10~60）永远排在自定义标签前面
                tagDefs[userTag.key] = QING_TraitTagDef.CreateRuntimeTag(userTag.key, userTag.label, userTag.colorHex, 500 + i);
            }

            // ── 特性 → 标签的人工归属 ──
            List<TraitTagAssignment> assignments = Qing_Mod.Settings?.TraitTagAssignments;
            if (assignments == null || assignments.Count == 0)
            {
                return;
            }

            for (int i = 0; i < assignments.Count; i++)
            {
                TraitTagAssignment assignment = assignments[i];
                if (assignment?.traitDefName.NullOrEmpty() != false || assignment.tagKeys == null)
                {
                    continue;
                }

                TraitDef traitDef = DefDatabase<TraitDef>.GetNamedSilentFail(assignment.traitDefName);
                if (traitDef == null)
                {
                    continue;
                }

                // 玩家显式接管过这个特性：先抹掉 XML / DefModExtension 预置的归属，
                // 再写入玩家自己的选择。没有这一步，「取消内置标签」会被预置归属覆盖回来。
                if (assignment.overrideXml)
                {
                    GetOrCreateTagSet(traitDef).Clear();
                }

                for (int j = 0; j < assignment.tagKeys.Count; j++)
                {
                    string tagKey = assignment.tagKeys[j];
                    if (tagKey.NullOrEmpty() || !tagDefs.ContainsKey(tagKey))
                    {
                        continue;
                    }

                    GetOrCreateTagSet(traitDef).Add(tagKey);
                }
            }
        }

        // ═══════════════════════════════════════════════════════════════
        //  标签查询
        // ═══════════════════════════════════════════════════════════════

        /// <summary>取某特性归属的标签集合。永不返回 null（无标签时返回空集）。</summary>
        public static IReadOnlySet<string> GetTagsFor(TraitDef def)
        {
            EnsureIndex();

            if (def == null)
            {
                return EmptyTags;
            }

            return tagsByTrait.TryGetValue(def, out var tags) ? tags.View : EmptyTags;
        }

        /// <summary>取某池的 Def 定义。标签池（虚拟池）会返回 null。</summary>
        public static QING_PoolDef GetPoolDef(string poolKey)
        {
            EnsureIndex();

            if (poolKey.NullOrEmpty())
            {
                return null;
            }

            return poolDefs.TryGetValue(poolKey, out QING_PoolDef pool) ? pool : null;
        }

        /// <summary>取标签的 Def 定义</summary>
        public static QING_TraitTagDef GetTagDef(string tagDefName)
        {
            EnsureIndex();

            if (tagDefName.NullOrEmpty())
            {
                return null;
            }

            return tagDefs.TryGetValue(tagDefName, out QING_TraitTagDef tag) ? tag : null;
        }

        /// <summary>真实池（XML 里写出来的 QING_PoolDef）的 key 列表，按 defName 排序</summary>
        public static List<string> GetRealPoolKeys()
        {
            EnsureIndex();

            List<string> keys = new List<string>(poolDefs.Keys);
            keys.Sort(StringComparer.Ordinal);
            return keys;
        }

        /// <summary>
        /// 「特性列表」页池筛选下拉要展示的池 key 列表（不含表示「全部」的首项，由 UI 自己补）。
        /// </summary>
        /// <remarks>
        /// 顺序 = 级别池 → 跨档池 → 标签池：
        ///   1. 真实池里 showInTraitFilter = true 的，稀有度池按 B→N→R→SR→SSR→UR→Any→Declared 排
        ///   2. 全部标签池（内建标签 + 玩家自定义标签）
        ///
        /// QING_Pool_All / QING_Pool_QING / QING_Pool_QINGEnabled / QING_Pool_Vanilla / QING_Pool_DeathLoopTrait
        /// 都在 XML 里设了 showInTraitFilter = false：
        ///   · All            —— UI 首项「全部」已经等价，重复列出只会让玩家在两处选同一件事；
        ///   · QING / Vanilla —— 与「来源」筛选重复；
        ///   · QINGEnabled    —— 语义是「本 Mod 且未禁用」，属于抽取口径，不是分类；
        ///   · DeathLoopTrait —— 内部黑名单池，玩家没有任何理由按它筛。
        /// </remarks>
        public static List<string> GetFilterablePoolKeys()
        {
            EnsureIndex();

            // 稀有度池有固定展示顺序，不能靠 defName 字典序（字典序会把 Any 排到 B 前面），
            // 所以先分两组，各自排完再拼起来。
            List<string> rarityPoolKeys = [];
            List<string> otherPoolKeys = [];

            List<string> poolKeys = GetRealPoolKeys();
            for (int i = 0; i < poolKeys.Count; i++)
            {
                string key = poolKeys[i];
                if (!poolDefs.TryGetValue(key, out QING_PoolDef pool) || pool == null || !pool.showInTraitFilter)
                {
                    continue;
                }

                if (key.StartsWith("QING_Pool_Rarity", StringComparison.Ordinal))
                {
                    rarityPoolKeys.Add(key);
                }
                else
                {
                    otherPoolKeys.Add(key);
                }
            }

            rarityPoolKeys.Sort((a, b) => RarityFilterOrder(a).CompareTo(RarityFilterOrder(b)));

            List<string> result = [];
            result.AddRange(rarityPoolKeys);
            result.AddRange(otherPoolKeys);

            // 标签池：数量随玩家自定义标签变化，没有 Def 可以写开关，所以一律列出
            IReadOnlyList<QING_TraitTagDef> tags = GetAllTagsSorted();
            for (int i = 0; i < tags.Count; i++)
            {
                QING_TraitTagDef tag = tags[i];
                if (tag?.defName.NullOrEmpty() == false)
                {
                    result.Add(TagPoolPrefix + tag.defName);
                }
            }

            return result;
        }

        /// <summary>
        /// 稀有度池在筛选下拉里的排序权重。
        /// </summary>
        /// <remarks>
        /// B → N → R → SR → SSR → UR 是稀有度递增的自然顺序；
        /// Any（任意已标注档位）与 Declared（作者显式标注过）属于「跨档」集合，排在具体档位之后。
        /// 不认识的 key 统一排最后，保证将来新增池不会插到中间打乱顺序。
        /// </remarks>
        private static int RarityFilterOrder(string poolKey)
        {
            if (poolKey.NullOrEmpty())
            {
                return 999;
            }

            switch (poolKey)
            {
                case "QING_Pool_Rarity_B": return 10;
                case "QING_Pool_Rarity_N": return 20;
                case "QING_Pool_Rarity_R": return 30;
                case "QING_Pool_Rarity_SR": return 40;
                case "QING_Pool_Rarity_SSR": return 50;
                case "QING_Pool_Rarity_UR": return 60;
                case "QING_Pool_Rarity_Any": return 70;
                default: return 900;
            }
        }

        /// <summary>全部标签定义的只读列表，按 displayPriority 升序（数字小的排前面）</summary>
        /// <remarks>
        /// 返回的是**共享缓存实例**：调用方只读遍历，不得 Sort / Add / Remove。
        /// 原实现每次调用都 new List + Sort，而标签管理页一次绘制里要取两遍（内置分组 + 全部），
        /// 于是每帧白跑两轮排序。
        /// </remarks>
        public static IReadOnlyList<QING_TraitTagDef> GetAllTagsSorted()
        {
            EnsureIndex();

            if (allTagsSortedCache != null)
            {
                return allTagsSortedCache;
            }

            List<QING_TraitTagDef> list = new List<QING_TraitTagDef>(tagDefs.Values);
            list.Sort((a, b) =>
            {
                int pa = a?.displayPriority ?? 999;
                int pb = b?.displayPriority ?? 999;
                if (pa != pb)
                {
                    return pa.CompareTo(pb);
                }

                // 同优先级时按名字排（用 label 而非 LabelCap，后者在本工程 1.7 上取不到文本）
                string la = a?.label;
                string lb = b?.label;
                if (la.NullOrEmpty())
                {
                    la = a?.defName;
                }

                if (lb.NullOrEmpty())
                {
                    lb = b?.defName;
                }

                return string.Compare(la, lb, StringComparison.CurrentCulture);
            });

            allTagsSortedCache = list.AsReadOnly();
            return allTagsSortedCache;
        }

        /// <summary>
        /// 从标签池 key（"QING_Pool_Tag:XXX"）里取出标签 defName；不是标签池则返回 null。
        /// </summary>
        /// <remarks>
        /// 结果按 key 缓存 —— 池构建期与界面每帧都会走到这里，而 Substring 每次都要新分配字符串。
        /// 该映射是纯字符串派生，与索引内容无关，所以永不需要失效。
        /// </remarks>
        public static string GetTagNameFromPoolKey(string poolKey)
        {
            if (poolKey.NullOrEmpty())
            {
                return null;
            }

            if (tagNameByPoolKey.TryGetValue(poolKey, out string cached))
            {
                return cached;
            }

            if (!poolKey.StartsWith(TagPoolPrefix, StringComparison.Ordinal))
            {
                return null;
            }

            string tagName = poolKey.Substring(TagPoolPrefix.Length);
            tagNameByPoolKey[poolKey] = tagName;
            return tagName;
        }

        // ═══════════════════════════════════════════════════════════════
        //  commonality 读取（统一入口，避免各处重复 fallback 逻辑）
        // ═══════════════════════════════════════════════════════════════

        /// <summary>Def 上写死的原始 commonality（不管玩家在设置里改成多少）</summary>
        public static float GetOriginalCommonality(TraitDef def, TraitDegreeData data)
        {
            if (def == null || data == null)
            {
                return 0f;
            }

            return def.degreeDatas.Count <= 1
                ? def.GetGenderSpecificCommonality(Gender.None)
                : data.commonality;
        }

        /// <summary>玩家设置生效后的 commonality。设置未初始化时回退原始值。</summary>
        public static float GetEffectiveCommonality(TraitDef def, TraitDegreeData data)
        {
            if (def == null || data == null)
            {
                return 0f;
            }

            Qing_ModSettings settings = Qing_Mod.Settings;
            if (settings == null)
            {
                return GetOriginalCommonality(def, data);
            }

            return settings.GetCommonality(def, data);
        }

        // ═══════════════════════════════════════════════════════════════
        //  池判定
        // ═══════════════════════════════════════════════════════════════

        /// <summary>
        /// 判断某个 (特性, 等级) 是否属于指定池。
        /// poolKey 可以是 QING_PoolDef 的 defName，也可以是 "QING_Pool_Tag:标签名" 形式的虚拟标签池。
        /// </summary>
        public static bool PoolContains(string poolKey, TraitDef def, TraitDegreeData data, int depth = 0)
        {
            EnsureIndex();

            if (poolKey.NullOrEmpty() || def == null || data == null || TraitAvailability.IsInternal(def))
            {
                return false;
            }

            // ── 环检测 ──
            if (resolveStack.Contains(poolKey))
            {
                if (!warnedCycle)
                {
                    warnedCycle = true;
                    Log.Warning($"[QING_TraitPool] 池 {poolKey} 存在循环引用，该引用分支已跳过");
                }

                return false;
            }

            // ── 深度上限（主人拍板 5 层） ──
            if (resolveStack.Count >= MaxRefDepth)
            {
                if (!warnedDepth)
                {
                    warnedDepth = true;
                    Log.Warning($"[QING_TraitPool] 池引用深度超过 {MaxRefDepth} 层，{poolKey} 的引用分支已跳过");
                }

                return false;
            }

            resolveStack.Add(poolKey);
            try
            {
                // 虚拟标签池
                if (poolKey.StartsWith(TagPoolPrefix, StringComparison.Ordinal))
                {
                    // 走带缓存的解析（原来这里每次 Substring 都新分配一个字符串）
                    string tagName = GetTagNameFromPoolKey(poolKey);
                    return tagName != null && GetTagsFor(def).Contains(tagName);
                }

                if (!poolDefs.TryGetValue(poolKey, out QING_PoolDef pool) || pool == null)
                {
                    return false;
                }

                return MatchesPool(pool, def, data);
            }
            finally
            {
                resolveStack.Remove(poolKey);
            }
        }

        /// <summary>池的完整判定：tags 快捷字段 + allOf / anyOf / noneOf</summary>
        private static bool MatchesPool(QING_PoolDef pool, TraitDef def, TraitDegreeData data)
        {
            // tags 是「任一命中」的快捷写法，等价于在 anyOf 里塞一个 Tag 筛选器
            if (pool.tags != null && pool.tags.Count > 0)
            {
                IReadOnlySet<string> owned = GetTagsFor(def);
                bool hit = false;
                for (int i = 0; i < pool.tags.Count; i++)
                {
                    string tag = pool.tags[i];
                    if (tag.NullOrEmpty())
                    {
                        continue;
                    }

                    if (owned.Contains(tag))
                    {
                        hit = true;
                        break;
                    }
                }

                if (!hit)
                {
                    return false;
                }
            }

            if (!AllOfMatch(pool.allOf, def, data))
            {
                return false;
            }

            if (!AnyOfMatch(pool.anyOf, def, data))
            {
                return false;
            }

            return NoneOfMatch(pool.noneOf, def, data);
        }

        /// <summary>allOf：全部通过才 true；列表为空视为不限制</summary>
        private static bool AllOfMatch(List<TraitPoolFilter> filters, TraitDef def, TraitDegreeData data)
        {
            if (filters == null || filters.Count == 0)
            {
                return true;
            }

            for (int i = 0; i < filters.Count; i++)
            {
                TraitPoolFilter filter = filters[i];
                if (filter == null)
                {
                    continue;
                }

                if (!filter.Matches(def, data))
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>anyOf：至少一个通过；列表为空视为不限制</summary>
        private static bool AnyOfMatch(List<TraitPoolFilter> filters, TraitDef def, TraitDegreeData data)
        {
            if (filters == null || filters.Count == 0)
            {
                return true;
            }

            for (int i = 0; i < filters.Count; i++)
            {
                TraitPoolFilter filter = filters[i];
                if (filter == null)
                {
                    continue;
                }

                if (filter.Matches(def, data))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>noneOf：全部不通过才 true；列表为空视为不限制</summary>
        private static bool NoneOfMatch(List<TraitPoolFilter> filters, TraitDef def, TraitDegreeData data)
        {
            if (filters == null || filters.Count == 0)
            {
                return true;
            }

            for (int i = 0; i < filters.Count; i++)
            {
                TraitPoolFilter filter = filters[i];
                if (filter == null)
                {
                    continue;
                }

                if (filter.Matches(def, data))
                {
                    return false;
                }
            }

            return true;
        }

        // ═══════════════════════════════════════════════════════════════
        //  条目列表（带缓存）
        // ═══════════════════════════════════════════════════════════════

        /// <summary>
        /// 取某个池包含的全部 (特性, 等级) 条目。
        /// 结果按池 key 缓存，设置变更后由 InvalidateCache() 清掉。
        /// 只读视图随条目一起缓存。设置变化后重新查询，旧视图不会自动更新。
        /// </summary>
        public static IReadOnlyList<TraitPoolEntry> GetEntries(string poolKey)
        {
            EnsureIndex();

            if (poolKey.NullOrEmpty())
            {
                return EmptyEntries;
            }

            if (entryCache.TryGetValue(poolKey, out IReadOnlyList<TraitPoolEntry> cached))
            {
                return cached;
            }

            List<TraitPoolEntry> result = [];

            foreach (TraitDef traitDef in DefDatabase<TraitDef>.AllDefsListForReading)
            {
                if (traitDef?.degreeDatas == null || traitDef.degreeDatas.Count == 0)
                {
                    continue;
                }

                for (int i = 0; i < traitDef.degreeDatas.Count; i++)
                {
                    TraitDegreeData data = traitDef.degreeDatas[i];
                    if (data == null)
                    {
                        continue;
                    }

                    if (!PoolContains(poolKey, traitDef, data))
                    {
                        continue;
                    }

                    result.Add(new TraitPoolEntry(traitDef, data));
                }
            }

            cached = result.AsReadOnly();
            entryCache[poolKey] = cached;
            return cached;
        }

        /// <summary>池内的条目数量（UI 展示用，走缓存）</summary>
        public static int GetEntryCount(string poolKey)
        {
            return GetEntries(poolKey).Count;
        }
    }
}
