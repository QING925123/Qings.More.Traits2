# 特性池、标签与稀有度

[返回架构地图](../../ARCHITECTURE.md)

**排查场景**　某个特性抽不到、标签筛选不对，或设置修改后颜色没更新。

## 阅读顺序

| 文件 | 从哪里查 |
|---|---|
| [Qing_TraitPoolDefs.xml](../../../MoreTraits/1.7/Defs/TraitPool/Qing_TraitPoolDefs.xml) | 从池的 defName 定位候选集合。稀有度池还要查同目录的 Qing_TraitRarityPools.xml。 |
| [Qing_TraitTagDefs.xml](../../../MoreTraits/1.7/Defs/TraitPool/Qing_TraitTagDefs.xml) | 查 traitDefNames 中的标签归属。 |
| [TraitPoolRegistry_池注册表.cs](TraitPoolRegistry_池注册表.cs) | 查 BuildIndex、ApplyUserTags、MatchesPool 和 GetEffectiveCommonality，明确基础配置与用户设置如何合并。 |
| [TraitPoolQuery_池查询.cs](TraitPoolQuery_池查询.cs) | 从 DrawTrait 或 DrawTraits 追踪候选筛选与抽取。只查集合成员时对照 Contains。 |
| [TraitPoolPawnFit_适配闸门.cs](TraitPoolPawnFit_适配闸门.cs) | 检查 IsAllowed 对具体角色的限制。 |
| [Qing_TraitRarity.xml](../../../MoreTraits/1.7/Defs/TraitRarity/Qing_TraitRarity.xml) | 核对列表定档，同时检查特性自身的稀有度扩展，避免重复配置。 |
| [TraitColorLoader_特性颜色加载器.cs](../TraitRarity%20特性稀有度/TraitColorLoader_特性颜色加载器.cs) | 区分 GetOriginalRarityType、GetTraitRarityType 与 ReloadColors。 |
| [TraitPoolUserTags_用户标签存储.cs](TraitPoolUserTags_用户标签存储.cs) | 用户标签变更后查 InvalidateCache 的调用，防止界面已变而索引仍旧。 |
| [RarityOrder_稀有度排序.cs](../TraitRarity%20特性稀有度/RarityOrder_稀有度排序.cs) | 维护显示档位权重。未定档与未知值由各界面选择回退权重，不影响抽取概率。 |

## 状态归属

池索引可以重建。玩家设置保存在设置层，显示颜色和抽取资格分别追踪。

TraitPoolRegistry 持有标签索引和候选条目。GetTagsFor、GetAllTagsSorted、GetEntries 返回共享只读视图，编辑前复制选择集。只读限制针对集合，里面的 Def 仍由定义系统管理。

设置变更调用 InvalidateCache 后，条目缓存立即清空，IndexVersion 递增。下次查询由 EnsureIndex 重建索引。跨帧持有的旧列表不会被清空，需要新结果时重新查询。

## 修改与回归

固定角色对比默认和自定义标签，验证禁用、恢复、保存后重载。调整定档时同步核对颜色与稀有度池。

**关联导航**　[设置入口、保存与生效](../../08%20Settings%20模组设置/README.md) · [缓存与统一调度](../../01%20Foundation%20基础设施/Caching%20缓存框架/README.md)
