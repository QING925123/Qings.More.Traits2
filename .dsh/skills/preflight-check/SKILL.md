---
name: preflight-check
description: 「青的更多特性2」交付/提交前的固定自检清单（按改动类型分支）：编译验证、新增 .cs 是否已登记进 csproj、XML 编码与 BOM、DLC 条件化、Def 与 xpath 校验、翻译键与重复键、API 是否在本机 1.7 程序集里核实过、部署是否必要。当任务即将结束、要「验证一下」「能不能交付」「提交前检查」「编译过不过」时使用；也是写完代码后的最后一道闸。
---

# 交付前自检

**顺序固定：先静态，后编译，最后才谈部署。** 每一步都要有实际观察到的证据，不要说"应该没问题"。

## 1. 按改动类型取检查项

| 你改了什么 | 必查 |
|---|---|
| 新增/改 `.cs` | ① 文件名已写进 `source\QING_Traits.csproj` 的 `<Compile Include>`（`grep` 确认）；② 引用的原版成员在 1.7 程序集里存在且签名一致 |
| 改了 defName / 删了 Def | ① 翻译键会变（跑导出去对比，别留孤儿键）；② 有没有别的 Def 引用它（`grep` 整个 `MoreTraits\1.7`）；③ 存档兼容性要提醒主人 |
| 新增 Def XML | ① defName 唯一；② 文件编码 UTF-8 **无 BOM**；③ 引用 DLC 内容已条件化 |
| 新增/改 Patches | ① xpath 语法与目标节点真实存在；② 不确定存在的节点用 `PatchOperationConditional` 包住；③ 有无同目录文件重复定义同一操作 |
| 改 TraitDef | ① `conflictingTraits` 双向；② 文案里 `{PAWN_*}` 占位符正确；③ 需要新行为时 C# 同步 |
| 碰了翻译 | ① TSV 第 3 列（文件限定）在 defName 跨类型时已填；② 语言文件恰好 1 个 BOM；③ 导出报表里的红色"重复键文件"已处理 |
| 动了 `About.xml` | supportedVersions、modDependencies（只有 `brrainz.harmony` 是硬依赖）、loadAfter 与依赖是两回事 |

## 2. 编译验证（必做）

```powershell
cd 'C:\Users\22594\Documents\trae_projects\青的更多特性【More Traits】'
dotnet build .\source\QING_Traits.csproj -c Release
```

判据：输出里 `0 个错误` 且有 `QING_Traits -> …\source\bin\Release\QING_Traits.dll`。
- 出现 `CS0103`/`CS0246`（找不到类型/成员）→ **极可能是 API 与 1.7 不符**，去 DecompilerServer 核实，不要靠试。
- 既有基线：2 个 `CS8600` 警告（`PatchManager_Event_事件管理.cs:1085-1086`），属历史债务，不是你引入的就不用管。

编译前若只想快查注册情况，直接 `grep` csproj 里有没有你的文件名即可——**没登记就是没编译，而且不会报错。**

## 3. 需要动游戏时才部署

只有主人明确要"进游戏里看效果"才跑：

```powershell
powershell -NoProfile -File .\deploy.ps1     # 注意不是 pwsh
```

部署前确认游戏已关闭；部署后看 `%USERPROFILE%\AppData\LocalLow\Ludeon Studios\RimWorld by Ludeon Studios\Player.log` 的加载报错，而不是只看脚本退出码。

## 4. 报给主人的格式（固定契约）

1. **观察到的证据**（命令 + 关键输出行，不要只给结论）；
2. **实际改动的文件清单**（相对项目根的路径）；
3. **未验证/存疑的部分**（明确说"我没验证 X"，不要糊过去）；
4. **需要主人决策的选项**。

## 5. 硬性停止条件

- 同一个验证连续失败 **两次** → 停下来报告现象、你的假设、建议的下一步，**不许继续换参数试**。
- 发现要改的东西超出了主人批准的方案范围（比如顺手重构、清理无关警告）→ 停下来问。
- 任何需要动 `MoreTraits\1.6\` 的需求 → 先确认这是主人的真实意图（该分支已冻结）。
