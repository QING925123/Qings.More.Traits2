# Def XML 与 PatchOperation

## 1. 文件放哪

- 自己的新内容 → `MoreTraits\1.7\Defs\<Def类型>s\*.xml`
- 改已有内容 → `MoreTraits\1.7\Patches\`，沿用相同业务的文件。文件名、目录名和 `<Patch>` 根节点上的 `MayRequire` 都不能替代操作内的条件判断。
- 编码：UTF-8，**不带 BOM**（`deploy.ps1` 会强制纠正；BOM 只留给 `Languages\`）。

## 2. PatchOperation 选用表

| 场景 | Class |
|---|---|
| 给已有节点追加子节点 | `PatchOperationAdd` |
| 只在节点存在时追加（防红字） | `PatchOperationConditional`（`<match>` / `<nomatch>`） |
| 改字段值 | `PatchOperationReplace` |
| 删字段/整个 Def | `PatchOperationRemove` |
| 插到列表指定位置 | `PatchOperationInsert` |
| 按条件整体判断 | `PatchOperationFindMod`（分支）或 `PatchOperationConditional`（节点探针） |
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

## 4. 识别已存在的统一注入（避免重复添加）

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

## 5. 可选内容与重复加载

普通内容不额外绑定 DLC。确实引用可选目标时，先判断缺少目标时应该保留哪些基础功能。

- 整条 Def 依赖可选内容时核对 `MayRequire` 的实际包 ID。只有一项效果依赖时，隔离该项及关联引用，避免整个特性随之消失。
- 补丁按目标节点是否存在分支。可参考 `Qing_ThoughtsPatches_Royalty.xml` 的入口探针。`PatchOperationSequence` 只编排操作，`PatchOperationFindMod` 命中也不能保证目标节点存在。不要用无条件成功掩盖拼写错误。
- 追加前检查父节点、已有子项和其他补丁。重复应用后不应叠加相同扩展。兼容提示由 `QING_CompatTag.xml` 按实际 xpath 注入，核对命中后不要再手挂同一扩展或在机制面板重复写兼容提示。

## 6. 验证

1. 解析 XML，检查编码、标签闭合和类全名。区分 `[defName='X']` 与模板属性 `[@Name='X']`。
2. 对实际输入核对 xpath 的命中集合、前置操作顺序和新增节点。分别检查目标存在、缺失和效果已存在时的结果。注明静态样本未覆盖的继承、其他补丁和运行时解析。
3. `deploy.ps1` 仅处理构建与同步。游戏加载后再查本次日志的补丁失败、类型解析、交叉引用和实际效果。没启动游戏就保留未验证项。
