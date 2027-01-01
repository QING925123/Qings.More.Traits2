# 编译与部署

## 构建和部署分开

从项目根执行 AGENTS.md §8 的构建命令。项目或引用改动按 §6、§7 核实编译项和程序集，更新参考 DLL 后全量重建。只需要编译时不运行部署。部署须有明确授权。

## 部署脚本的影响

旧共享翻译已拆到各版本。部署前脚本检查两套语言目录和根目录残留的语言 XML。旧版英文作者说明仍保留根目录的 Markdown。首次从旧布局切换，使用完整镜像并核对旧 XML 已移除。直接解压覆盖会留下重复键。

1. **Confirm-GameNotRunning** —— `Get-Process` 匹配 `RimWorld*`，游戏在跑就 exit 1（改了 DLL 还开着游戏会锁文件）。
2. **dotnet build** —— 实际命令：`dotnet build "$devPath\source\QING_Traits.csproj" -c Release`。
3. **Set-XmlEncoding** —— 纯字节重建编码：`MoreTraits\<版本>\Languages` 下的语言文件恰好 1 个 UTF-8 BOM，其余 XML 0 个；会修复重复 BOM（`EF BB BF EF BB BF`）。
4. **Copy-ModAssembly** —— `source\bin\Release\QING_Traits.dll` → `MoreTraits\1.7\Assemblies\`。
5. **Copy-ModFolder** —— `robocopy /MIR /MT:8 /R:3 /W:5 /NDL /NFL /NJH /NP` 把 `MoreTraits\` 镜像到 ModPath。
6. **Set-KeyedFolderCasing** —— 把 `keyed` 改成 `Keyed`（依据 1.7 原版 `Verse.LoadedLanguage.LoadData()` 的 `GetDirectory("Keyed")` + `directory.Exists` 判断）。

产物路径：`source\bin\Release\QING_Traits.dll`（工程设了 `AppendTargetFrameworkToOutputPath=false`，所以路径里**没有** `net10.0\` 这一段）。

部署目标以 AGENTS.md §1 与本次参数为准。`/MIR` 会删除目标中源目录没有的文件，先确认是专用 Mod 目录，保留需要的本地内容。编码归一化递归扫描源树，先检查冻结目录与未提交改动，避免误写。

## 开关

| 开关 | 作用 |
|---|---|
| `-ModPath <路径>` | 覆盖部署目标 |
| `-SkipBuild` | 仍会从 Release 复制 DLL 并镜像。先核对产物是否来自预期源码，缺失或过期时重新构建 |
| `-SkipXmlNormalize` | 跳过 XML 编码归一化 |
| `-Force` | 仅跳过游戏运行检测，不解除文件锁，不作为常规重试手段 |

典型用法：

```powershell
# 完整流程
powershell -NoProfile -File .\deploy.ps1
# 确认现有 Release 产物正确且已获部署授权后复用
powershell -NoProfile -File .\deploy.ps1 -SkipBuild
```

## 判断同步结果

- `robocopy` 退出码 0–7 仍需检查文本和清单，达到 8 即失败。按脚本核对写入探针、错误文本、文件数和总字节数。必要时比较产物哈希。镜像成功只证明文件同步，不能证明游戏加载成功。
- 脚本本身不写 `deploy.log`。以本次控制台输出或明确重定向的日志为准。

## 编译告警

编译基线见 `AGENTS.md` §6。交付时报告本次实际构建结果。

## 部署前自检

- 游戏进程已关闭（第 1 步会替你挡，但别指望它）。
- **存档风险**：DLL 与 Def 的改动会影响正在进行的存档，涉及移除 Def、改 stat 语义时要先跟主人说明。
- 改的是 `MoreTraits\1.7\` 或根目录共享资源？→ 会进镜像。改的是 `1.6\`？→ 会一起镜像过去，但那分支冻结，别改。
- 部署后若游戏里没生效，按 `AGENTS.md` §2.5 ⑦ 查 1.7 的 `Player.log`，先核对模组加载顺序与报错。
