---
name: def-xml
description: 在「青的更多特性2」里写 Def XML 与 PatchOperation 的实战规范：PatchOperation 家族的选用、本项目实测的 Conditional 安全写法、用 xpath + MayRequire 批量给 DLC 内容打标（QING_CompatTag.xml 的手法）、DLC 未加载时的条件化、以及 XML 文件编码/载入位置（LoadFolders）易错点。当任务是「写/改 Patches」「给原版 Def 加东西」「xpath 怎么写」「补丁没生效/报错」时使用。
---

# Def XML 与 PatchOperation

## 1. 文件放哪

- 自己的新内容 → `MoreTraits\1.7\Defs\<Def类型>s\*.xml`
- 改原版/DLC 的内容 → `MoreTraits\1.7\Patches\`，**按 DLC 分文件**（现有约定）：
  `Qing_ThoughtsPatches_Core.xml`、`_Royalty.xml`、`_Ideology.xml`、`_Biotech.xml`、`_Anomaly.xml`、`_Odyssey.xml`，通用补丁进 `Qing_Patches.xml`，能力类进 `Qing_AbilityPatches_Royalty.xml`。
  分文件不只是整洁——**它本身就是 DLC 条件化的一种手段**（文件里可以直接用只在该 DLC 存在的 Def 名）。
- 编码：UTF-8，**不带 BOM**（`deploy.ps1` 会强制纠正；BOM 只留给 `Languages\`）。

## 2. PatchOperation 选用表

| 场景 | Class |
|---|---|
| 给已有节点追加子节点 | `PatchOperationAdd` |
| 只在节点存在时追加（防红字） | `PatchOperationConditional`（`<match>` / `<nomatch>`） |
| 改字段值 | `PatchOperationReplace` |
| 删字段/整个 Def | `PatchOperationRemove` |
| 插到列表指定位置 | `PatchOperationInsert` |
| 按条件整体判断 | `PatchOperationFindMod` / `PatchOperationSequence` |
| 给 Def 挂自定义扩展数据 | `PatchOperationAddModExtension` |

> 判据：**先问"节点一定存在吗"**。不保证就用 `PatchOperationConditional` 包一层，别指望报错能被忽略——补丁失败会写进 loadErrors。

## 3. 本项目实测写法：Conditional 安全追加

```xml
<Patch>
  <Operation Class="PatchOperationConditional">
    <xpath>/Defs/TraderKindDef[defName="Caravan_Outlander_BulkGoods"]/stockGenerators</xpath>
    <match Class="PatchOperationAdd">
      <xpath>/Defs/TraderKindDef[defName="Caravan_Outlander_BulkGoods"]/stockGenerators</xpath>
      <value>
        <li Class="StockGenerator_SingleDef">
          <thingDef>QING_TraitModificationData</thingDef>
        </li>
      </value>
    </match>
  </Operation>
</Patch>
```

（源文件 `Patches\Qing_Patches.xml`，里面按贸易商类型分块，改商队交易内容去那里照抄结构。）

## 4. 批量给 DLC 内容打标的手法（值得复用）

`Patches\QING_CompatTag.xml` 干的事：给**所有带 `@MayRequire` 的本模组特性**统一挂 `QING_Traits.CompatTagExtension`，由 C# 侧在运行时追加「解锁于：XXX」标签，省掉在每条 description 里手写。

```xml
<Operation Class="PatchOperationAddModExtension">
  <xpath>/Defs/TraitDef[@MayRequire='Ludeon.RimWorld.Royalty'][starts-with(defName,'QING_')]</xpath>
  <value>
    <li Class="QING_Traits.CompatTagExtension">
      <tagGroup>Royalty</tagGroup>
      <colorHex>D4AF37</colorHex>
    </li>
  </value>
</Operation>
```

两个关键点：
1. 补丁在 `MayRequire` **过滤之前**生效，所以能按 `@MayRequire` 属性批量匹配；DLC 不存在时该 Def 之后会被原版过滤掉，标签自然不显示。
2. xpath 可以用 `[starts-with(defName,'QING_')]` 这类谓词圈定自己的内容，避免误伤别的模组。

## 5. DLC 条件化（Biotech 之外都不能假设存在）

- 给 Def 加 `MayRequire="Ludeon.RimWorld.Royalty"` 等属性。
- 或把补丁放进对应 DLC 的补丁文件里、用 `PatchOperationFindMod` 判断。
- C# 侧用 `ModsConfig.RoyaltyActive` / `IdeologyActive` / `AnomalyActive` / `OdysseyActive` 之类的运行时判断。
- **绝不要**因为"本机装了"就写成硬依赖——`About.xml` 只有 `brrainz.harmony` 在 `modDependencies` 里。

## 6. 易错点

- xpath 写 `[defName='X']` 还是 `[@Name='X']`：前者匹配 Def 的 defName 字段，后者匹配 XML 属性（多用于 Abstract 模板）。
- XML 里 `<li>` 的属性（如 `Class="..."`）必须写全命名空间或与现有文件一致的短名。
- 改完不必登记（Defs/Patches 是目录扫描），但**必须验证**：跑 `deploy.ps1` 时若补丁失败，RimWorld 的控制台会刷红字并写进 loadErrors，别只看脚本退出码。
- 改 `Patches` 里的大文件（`Qing_ThoughtsPatches_Core.xml` 有 135 KB）先确认目标块，别整文件重写。
