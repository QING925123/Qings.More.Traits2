# 第五轮英文实机验证

**14 个继承字段通过三次实测。** 以 [物品注入文件](../../MoreTraits/1.7/Languages/English/DefInjected/ThingDefs/Trait_Item_Version.xml) 为预期值，在地图上放置物品，从实际 CompUsable 实例反查它在 ThingDef.comps 的位置，读取 useLabel，再用殖民者生成 CompFloatMenuOptions。检查每件物品恰好返回一个选项，且文字等于 Use 加去除颜色标签后的实际物品名。动态特性与空槽后缀随样本变化。

## 使用菜单

下表记录第三次的结果。三次均为索引 1 和 2 各七项，原始模板均为 `Use {0_label}`。MechSerumBase 的偏移 +1 在本次加载组合下成立。若父模板、补丁或组件顺序变化，需要重测。

| defName | comps 索引 | 英文菜单 |
|---|---:|---|
| TraitExtractor | 1 | Use Trait Extractor (Empty) |
| TraitRemover | 1 | Use Trait Remover |
| QING_TraitMutationAgent | 1 | Use Trait Mutation Agent (Depressive, Umbral Hunter, Simple-Minded) |
| QING_ArchotechTraitExtractor | 1 | Use Archotech Trait Extractor (Empty) |
| QING_TraitCopier | 1 | Use Trait Copier (Empty) |
| QING_TraitDisk | 2 | Use Trait Disk (Airy Physique) |
| QING_TraitDataPack_B | 2 | Use Trait Data Pack • B |
| QING_TraitDataPack_N | 2 | Use Trait Data Pack • N |
| QING_TraitDataPack_R | 2 | Use Trait Data Pack • R |
| QING_TraitDataPack_SR | 2 | Use Trait Data Pack • SR |
| QING_TraitDataPack_SSR | 2 | Use Trait Data Pack • SSR |
| QING_TraitDataPack_UR | 2 | Use Trait Data Pack • UR |
| QING_CharacteristicPurifiers | 1 | Use Trait Purifier |
| QING_MolecularReassemblyGun | 1 | Use Molecular Reassembly Gun (Empty) |

## 实测范围

- Release 构建零警告、零错误。部署至 AGENTS.md 指定目录后核对 1,011 个文件的 SHA-256。独立副本使用本机相同游戏文件、Harmony、全部官方 DLC、已部署模组及临时测试模组。快速测试使用三个全新英文配置，全部正常退出。第三次同步了并行新增的元气公告。
- 1440×900、1600×900、1920×1080 各测一次。用 Wouter、Taz、Vicky 分别生成 371 条 QING_ 特性 TipString，共 1,113 条。未检出汉字或未替换的花括号参数。未逐条目视或逐项触发机制。
- [原生浮动菜单](../../已归档/04_翻译与语言备份/EnglishLive_273/live/second/shot-45.png) 集中展示游戏生成的 14 个操作，长名称可换行。未点击消耗物品。[原生物品信息卡](../../已归档/04_翻译与语言备份/EnglishLive_273/live/second/shot-95.png) 标题和说明完整，来源保留双语模组名。
- [技能和负重](../../已归档/04_翻译与语言备份/EnglishLive_273/live/second/shot-155.png) 与 [特性绿字](../../已归档/04_翻译与语言备份/EnglishLive_273/live/second/shot-215.png) 用游戏对话框展示实际译文，包含 2.5 天冷却、10 格射程和 30 kg 负重。原始技能栏和手记窗口的空间仍需单独检查。

## 复现的显示问题

1. [公告窗口](../../已归档/04_翻译与语言备份/EnglishLive_273/live/third/notice.png) 右上角的 Mark all as unread 只显示 Mark all as。公告板窗口的 BtnW 固定为 108。底部 Close 按钮还遮挡正文末行。建议按两种语言测量按钮宽度，并在滚动区域下方单独保留关闭按钮空间。
2. 每轮 224 条特性提示的 Trait pools 列表使用中文顿号。TraitPoolUtility_池工具.cs 使用固定分隔符，建议按语言切换。以上为验证发现，未改正式代码。

## 证据与限制

[首次输出](../../已归档/04_翻译与语言备份/EnglishLive_273/live/profile/live.txt) · [第二次输出](../../已归档/04_翻译与语言备份/EnglishLive_273/live/second/live.txt) · [第三次输出](../../已归档/04_翻译与语言备份/EnglishLive_273/live/third/live.txt) · [测试代码](../../已归档/04_翻译与语言备份/EnglishLive_273/live/Probe.cs) · [初始部署清单](../../已归档/04_翻译与语言备份/EnglishLive_273/live/deployed.json)。这些链接指向本机归档，原始日志保留在本机。

运行日志含 Vulkan 覆盖层缺失、创意工坊缺目录和其他模组的依赖声明提示，退出时存在分配警告。第二次测试配置的 showLearningHelper 字段无效，第三次已移除并复测。未发现本模组翻译注入报错。部署后工作区另有护盾、着色器和设置文案变化，不在此次部署快照中。原静态索引的待核对标记是生成器的固定说明，未改写工具或重置现有基线。
