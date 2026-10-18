---
name: build-and-deploy
description: 「青的更多特性2」的编译与部署实操：deploy.ps1 的六步流程与四个开关、本机只能用 powershell 5.1 不能用 pwsh、产物路径 source\bin\Release\QING_Traits.dll、部署目标 D:\SteamLibrary\...\RimWorld\Mods\MoreTraits、robocopy 退出码 1 属于成功、语言文件 BOM 归一化、以及部署前的存档安全（游戏必须关闭）。当任务是「编译」「部署」「build」「deploy」「怎么让改动进游戏」「robocopy 报错」时使用。
---

# 编译与部署

## 0. 一条铁律：本机是 Windows PowerShell 5.1，没有 pwsh

```powershell
# 正确
powershell -NoProfile -File .\deploy.ps1
# 错误 —— 本机 pwsh 不存在，直接 CommandNotFoundException
pwsh -File .\deploy.ps1
```

（`deploy.ps1` 自己的注释里也写明了这一点。历史文档/脚本注释里出现 `pwsh -File` 的都是遗留写法。）

## 1. deploy.ps1 六步（项目根目录，20341 B）

1. **Confirm-GameNotRunning** —— `Get-Process` 匹配 `RimWorld*`，游戏在跑就 exit 1（改了 DLL 还开着游戏会锁文件）。
2. **dotnet build** —— 实际命令：`dotnet build "$devPath\source\QING_Traits.csproj" -c Release`。
3. **Set-XmlEncoding** —— 纯字节重建编码：`MoreTraits\Languages` 下的语言文件恰好 1 个 UTF-8 BOM，其余 XML 0 个；会修复重复 BOM（`EF BB BF EF BB BF`）。
4. **Copy-ModAssembly** —— `source\bin\Release\QING_Traits.dll` → `MoreTraits\1.7\Assemblies\`。
5. **Copy-ModFolder** —— `robocopy /MIR /MT:8 /R:3 /W:5 /NDL /NFL /NJH /NP` 把 `MoreTraits\` 镜像到 ModPath。
6. **Set-KeyedFolderCasing** —— 把 `keyed` 改成 `Keyed`（依据 1.7 原版 `Verse.LoadedLanguage.LoadData()` 的 `GetDirectory("Keyed")` + `directory.Exists` 判断）。

产物路径：`source\bin\Release\QING_Traits.dll`（工程设了 `AppendTargetFrameworkToOutputPath=false`，所以路径里**没有** `net10.0\` 这一段）。

默认部署目标：`D:\SteamLibrary\steamapps\common\RimWorld\Mods\MoreTraits`。

## 2. 四个开关

| 开关 | 作用 |
|---|---|
| `-ModPath <路径>` | 覆盖部署目标 |
| `-SkipBuild` | 跳过编译（只做拷贝/编码） |
| `-SkipXmlNormalize` | 跳过 XML 编码归一化 |
| `-Force` | 跳过前置检查等强制路径 |

典型用法：

```powershell
# 完整流程
powershell -NoProfile -File .\deploy.ps1
# 只想快速同步一次 XML（不重编译）
powershell -NoProfile -File .\deploy.ps1 -SkipBuild
```

## 3. 看日志时别被这两件事误导

- **robocopy 退出码 1 = 成功**（"有文件被复制"）。日志里 `[MoreTraits] 已镜像到 … （276 文件 / … 字节，robocopy 退出码 1）` 后面跟着 `部署完成，全部步骤成功` 就是正常。只有当脚本抓到 `ERROR` / `RETRY LIMIT EXCEEDED` 文本、或文件数/字节数比对不上时才算失败——**因为实测 robocopy 被拒绝访问时仍会返回退出码 0**，所以脚本用了"写探针 + 文本抓错 + 计数比对"三重把关。
- **脚本本身不写 deploy.log**：项目根那个 `deploy.log` / `deploy_run.log` / `build_errors.txt` 是历史手工重定向留下的。要看真实输出就直接看控制台或自己 `Tee-Object`。

## 4. 编译告警的现状

最近一次构建：`2 个警告，0 个错误`，`已成功生成`，耗时约 4 秒。警告是 `CS8600`（把 null 字面量/可能为 null 的值转成不可空类型），位于 `source\0 Framework 框架\PatchSystem 补丁系统\Modules 模块\PatchManager_Event_事件管理.cs:1085-1086`。这是既有债务，不是你改出来的；不要顺手"清理无关警告"。

## 5. 部署前自检

- 游戏进程已关闭（第 1 步会替你挡，但别指望它）。
- **存档风险**：DLL 与 Def 的改动会影响正在进行的存档，涉及移除 Def、改 stat 语义时要先跟主人说明。
- 改的是 `MoreTraits\1.7\` 或根目录共享资源？→ 会进镜像。改的是 `1.6\`？→ 会一起镜像过去，但那分支冻结，别改。
- 部署后若游戏里没生效：先确认 `%USERPROFILE%\AppData\LocalLow\Ludeon Studios\RimWorld by Ludeon Studios\Player.log` 里的模组加载顺序与报错，再怀疑代码。
