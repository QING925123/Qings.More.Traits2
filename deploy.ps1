<#
================================================================================
 青的更多特性（More Traits）—— 一键编译部署脚本（Release 版本）
--------------------------------------------------------------------------------
 范围说明：本脚本只服务主 Mod（MoreTraits）。
           叙事者项目（sourceStoryteller / QING_QingMingStoryteller）已停止制作，
           不再参与编译与部署，相关处理代码已移除；
           若日后需要恢复，可从 git 历史取回旧版本脚本。

 流程：游戏运行检测 → 编译主项目 → XML 编码规范化 → 复制 DLL
       → 镜像到 Steam Mods → 语言目录名规范化（keyed → Keyed）

 改造要点：
   1. 所有失败路径统一以退出码 1 结束。原脚本用裸 exit（退出码 0），
      编译失败时调用方无法区分成败，自动化会误判为「部署成功」。
   2. 校验目标父目录与 DLL 产物，不再静默新建空目录、也不再静默镜像旧 DLL。
   3. 加游戏运行检测：游戏运行时 DLL 被锁定，复制必然失败。
   4. 语言目录名规范化为 Keyed（跨平台兼容，理由见 Set-KeyedFolderCasing 注释）。

 用法：
   pwsh -File .\deploy.ps1                     # 常规部署
   pwsh -File .\deploy.ps1 -SkipBuild          # 只同步、不编译
   pwsh -File .\deploy.ps1 -Force              # 游戏运行中也强制部署
   pwsh -File .\deploy.ps1 -SkipXmlNormalize   # 不改动源目录 XML 的编码

 注意：本文件必须以 UTF-8 BOM 保存。PowerShell 5.1 读取无 BOM 的 UTF-8
       脚本时会按系统 ANSI 代码页（简体中文为 GBK）解析，导致中文乱码。
================================================================================
#>
param(
    # 游戏 Mods 目录（Steam 库路径变更时用参数覆盖，脚本不会再默默新建空目录）
    [string]$ModPath = 'D:\SteamLibrary\steamapps\common\RimWorld\Mods\MoreTraits',

    # 跳过编译，只做编码规范化与同步
    [switch]$SkipBuild,

    # 跳过 XML 编码规范化（该步骤会就地改写源目录下被 git 跟踪的 XML）
    [switch]$SkipXmlNormalize,

    # 游戏运行中仍强制继续
    [switch]$Force
)

# 把所有非终止性错误提升为终止性错误：
# 原脚本的 Copy-Item 找不到源文件时只打红字就继续跑，最后照样打印「完成」，
# 结果把上一版旧 DLL 镜像进游戏目录，排查起来非常费劲。
$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8

$devPath = $PSScriptRoot

# ============================================================================
# 工具函数
# ============================================================================

function Fail {
    <#
    .SYNOPSIS  输出红色错误信息并以退出码 1 终止脚本。
    .DESCRIPTION 原脚本使用裸 exit，退出码为 0，调用方（含 CI 与自动化助手）
                 无法判断部署是否真的成功，这里统一改为 exit 1。
    #>
    param([Parameter(Mandatory = $true)][string]$Message)

    Write-Host $Message -ForegroundColor Red
    exit 1
}

function Confirm-GameNotRunning {
    <#
    .SYNOPSIS  检测 RimWorld 是否正在运行。
    .DESCRIPTION Mod 的 DLL 一旦被运行中的游戏加载就会被文件锁定，此时复制必然失败；
                 而复制失败若被吞掉，就会出现「脚本报成功、游戏里跑旧代码」的假象。
    #>
    if ($Force) {
        Write-Host '已指定 -Force，跳过游戏运行检测' -ForegroundColor Yellow
        return
    }

    $running = @(Get-Process -ErrorAction SilentlyContinue |
                 Where-Object { $_.ProcessName -like 'RimWorld*' })

    if ($running.Count -gt 0) {
        Fail ("检测到 RimWorld 正在运行（{0}）。游戏运行时 Mod 的 DLL 处于锁定状态，复制会失败。`n请先完全退出游戏，或加 -Force 强制继续。" -f $running[0].ProcessName)
    }
}

function Copy-ModFolder {
    <#
    .SYNOPSIS  用 robocopy 把开发目录镜像到游戏 Mods 目录。
    .DESCRIPTION /MIR 是镜像语义，会删除目标端的多余文件。
                 复制前校验源目录与目标的「父目录」：父目录不存在说明 Steam 库路径
                 已经变更或参数写错，此时必须报错，而不是默默新建一个空目录 ——
                 否则会出现「部署成功但游戏里什么都没变」的最坑情况。

                 已实测的 robocopy 陷阱：目标目录拒绝访问时，它会打印
                 「ERROR 5 (0x00000005) Accessing Destination Directory ... Access is denied.」
                 与「ERROR: RETRY LIMIT EXCEEDED.」，但退出码依然是 0。
                 只判断退出码会漏掉这种「一个文件都没复制」的假成功，故三重把关：
                   ① 目标可写性预检（写入再删除一个临时文件）
                   ② 抓取输出文本，出现 ERROR / RETRY LIMIT EXCEEDED 即判失败
                   ③ 镜像后比对源与目标的文件数与总字节数
    #>
    param(
        [Parameter(Mandatory = $true)][string]$Source,
        [Parameter(Mandatory = $true)][string]$Destination,
        [Parameter(Mandatory = $true)][string]$Label
    )

    if (-not (Test-Path -LiteralPath $Source)) {
        Fail "[$Label] 源目录不存在：$Source"
    }

    $parent = Split-Path -Path $Destination -Parent
    if (-not (Test-Path -LiteralPath $parent)) {
        Fail ("[$Label] 目标父目录不存在：{0}`nSteam 库路径可能已变更，请用 -ModPath 指定正确路径。" -f $parent)
    }

    if (-not (Test-Path -LiteralPath $Destination)) {
        New-Item -ItemType Directory -Path $Destination -Force | Out-Null
    }

    # ① 目标可写性预检：把「没有写权限」的问题在镜像之前就明确报出来，
    #    而不是等 robocopy 返回 0 之后误报成功
    $probeFile = Join-Path $Destination '.__qing_write_probe.tmp'
    try {
        [System.IO.File]::WriteAllText($probeFile, 'probe')
        [System.IO.File]::Delete($probeFile)
    }
    catch {
        Fail "[$Label] 目标目录不可写：$Destination`n$($_.Exception.Message)"
    }

    # 直接调用 robocopy.exe：原脚本绕了一层 cmd /c + Start-Process，多一个进程，
    # 而且 $process 对象没有做空值判断。直调后 $LASTEXITCODE 就是 robocopy 的退出码。
    # 参数：/MIR 镜像 /MT:8 多线程 /R:3 /W:5 重试策略 /NDL /NFL /NJH /NP 精简输出
    $robocopyArgs = @(
        $Source, $Destination,
        '/MIR', '/MT:8', '/R:3', '/W:5', '/NDL', '/NFL', '/NJH', '/NP'
    )

    # ② 捕获输出以便检查错误文本。注意：$ErrorActionPreference = 'Stop' 时，
    #    原生命令的 stderr 经 2>&1 捕获会被包装成终止性错误，所以这里临时切回 Continue。
    $exitCode = -1
    $previousEap = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    try {
        $robocopyOutput = & robocopy.exe @robocopyArgs 2>&1
        $exitCode = $LASTEXITCODE
    }
    finally {
        $ErrorActionPreference = $previousEap
    }

    $outputText = ($robocopyOutput | Out-String)
    Write-Host $outputText.TrimEnd()

    # robocopy 约定：0-7 为正常（含「没有文件需要复制」），8 以上才是失败；
    # 但如上所述，退回 0 也可能是失败，所以文本关键字一起看
    if ($exitCode -ge 8 -or $outputText -match 'RETRY LIMIT EXCEEDED' -or $outputText -match '\bERROR\b') {
        Fail "[$Label] robocopy 镜像失败（退出码 $exitCode），详见上方输出。目标：$Destination"
    }

    # ③ 结果校验：直接比对源与目标的文件数与总字节数，镜像完整时两边必须完全一致
    $sourceFiles = @(Get-ChildItem -LiteralPath $Source -Recurse -File)
    $destFiles = @(Get-ChildItem -LiteralPath $Destination -Recurse -File)
    $sourceBytes = ($sourceFiles | Measure-Object -Property Length -Sum).Sum
    $destBytes = ($destFiles | Measure-Object -Property Length -Sum).Sum

    if ($sourceFiles.Count -ne $destFiles.Count -or $sourceBytes -ne $destBytes) {
        Fail ("[$Label] 镜像结果校验不一致：源 {0} 文件/{1} 字节，目标 {2} 文件/{3} 字节" -f `
            $sourceFiles.Count, $sourceBytes, $destFiles.Count, $destBytes)
    }

    Write-Host ("[{0}] 已镜像到 {1}（{2} 文件 / {3} 字节，robocopy 退出码 {4}）" -f `
        $Label, $Destination, $destFiles.Count, $destBytes, $exitCode) -ForegroundColor Green
}

function Set-XmlEncoding {
    <#
    .SYNOPSIS  规范化 Mod 目录下全部 XML 的编码与 BOM。
    .DESCRIPTION 规则：Languages 目录下的语言文件带 UTF-8 BOM，其余 XML 不带 BOM。
                 原脚本用两次 Get-ChildItem -Recurse 分别做「去 BOM」和「补 BOM」，
                 这里合并成单次递归遍历，少扫一遍磁盘。

                 说明：语言文件「必须」带 BOM 这一条，姐姐没有在原版源码里查到
                 强制依据，此处只是贯彻脚本原有的设计意图。
    #>
    param(
        [Parameter(Mandatory = $true)][string]$Root,
        [Parameter(Mandatory = $true)][string]$Label
    )

    if (-not (Test-Path -LiteralPath $Root)) {
        Write-Host "[$Label] 目录不存在，跳过 XML 规范化：$Root" -ForegroundColor Yellow
        return
    }

    $utf8NoBom = New-Object System.Text.UTF8Encoding $false
    $utf8WithBom = New-Object System.Text.UTF8Encoding $true
    $bomAdded = 0
    $bomRemoved = 0

    foreach ($file in (Get-ChildItem -LiteralPath $Root -Filter '*.xml' -Recurse -File)) {

        # 用 -like 而不是 -match：路径里可能出现括号等正则元字符（例如
        # 「ChineseSimplified (简体中文)」），通配符匹配更安全
        $isLanguageFile = $file.FullName -like '*\Languages\*'
        $bytes = [System.IO.File]::ReadAllBytes($file.FullName)
        $hasBom = ($bytes.Length -ge 3 -and
                   $bytes[0] -eq 0xEF -and $bytes[1] -eq 0xBB -and $bytes[2] -eq 0xBF)

        if ($isLanguageFile) {
            # 语言文件：无 BOM 则用带 BOM 的 UTF-8 重写
            if ($hasBom) { continue }

            $text = [System.IO.File]::ReadAllText($file.FullName, $utf8NoBom)
            [System.IO.File]::WriteAllText($file.FullName, $text, $utf8WithBom)
            $bomAdded++
        }
        else {
            # 非语言 XML：带 BOM 则去掉
            if (-not $hasBom) { continue }

            # 长度守卫：若文件恰好只剩 3 字节（纯 BOM），$bytes[3..2] 会生成降序数组，
            # 传给 WriteAllBytes 会直接抛异常
            if ($bytes.Length -le 3) {
                $empty = New-Object byte[] 0
                [System.IO.File]::WriteAllBytes($file.FullName, $empty)
            }
            else {
                [System.IO.File]::WriteAllBytes($file.FullName, $bytes[3..($bytes.Length - 1)])
            }
            $bomRemoved++
        }
    }

    Write-Host ("[{0}] XML 规范化完成：去 BOM {1} 个，补 BOM {2} 个" -f $Label, $bomRemoved, $bomAdded) -ForegroundColor Green
}

function Set-KeyedFolderCasing {
    <#
    .SYNOPSIS  把 Mod 语言目录里的 keyed 统一改名为 Keyed。
    .DESCRIPTION 依据 1.6 原版源码（已核对）：
                   Verse.LoadedLanguage.LoadData() 调用 GetDirectory("Keyed")，
                   RimWorld.IO.FilesystemDirectory.GetDirectory() 的实现是
                   new FilesystemDirectory(Path.Combine(FullPath, directoryName))，
                   Exists 走 DirectoryInfo.Exists。
                 Windows/NTFS 大小写不敏感，小写 keyed 依然能加载；
                 Linux / macOS 大小写敏感，Exists 为 false 会让整份翻译被静默跳过
                 （原版代码里 if (directory.Exists) 不成立就直接返回，连报错都没有）。
                 所以这里统一规范成 Keyed，属于跨平台兼容修正。
    #>
    param(
        [Parameter(Mandatory = $true)][string]$Root,
        [Parameter(Mandatory = $true)][string]$Label
    )

    if (-not (Test-Path -LiteralPath $Root)) { return }

    # 注意：-like / -eq 在 PowerShell 中都不区分大小写，必须配合 -cne 'Keyed'
    # 才能跳过「本来就叫 Keyed」的目录，否则每轮都会白白改名两次
    $targets = @(Get-ChildItem -LiteralPath $Root -Directory -Recurse -ErrorAction SilentlyContinue |
                 Where-Object { $_.Name -like 'keyed' -and $_.Name -cne 'Keyed' })

    foreach ($dir in $targets) {
        # Windows 文件系统不区分大小写，直接 Rename 成 Keyed 会被判定为「目标已存在」而失败，
        # 因此先改成随机临时名，再改成 Keyed（原脚本同样是两步走）
        $tempName = 'qing_keyed_tmp_' + [guid]::NewGuid().ToString('N').Substring(0, 8)
        Rename-Item -LiteralPath $dir.FullName -NewName $tempName
        Rename-Item -LiteralPath (Join-Path $dir.Parent.FullName $tempName) -NewName 'Keyed'

        Write-Host "[$Label] 语言目录已规范化：$($dir.FullName) -> Keyed" -ForegroundColor Green
    }
}

function Copy-ModAssembly {
    <#
    .SYNOPSIS  把编译产物 DLL 复制进 Mod 的 Assemblies 目录，并校验复制结果。
    .DESCRIPTION 原脚本直接 Copy-Item：源文件缺失只是非终止性错误，脚本会继续往后跑，
                 最终把「上一版旧 DLL」镜像进游戏目录，却依然打印完成。
                 这里改为源缺失即失败，复制后比对文件长度。
    #>
    param(
        [Parameter(Mandatory = $true)][string]$SourceFile,
        [Parameter(Mandatory = $true)][string]$DestDirectory,
        [Parameter(Mandatory = $true)][string]$Label
    )

    if (-not (Test-Path -LiteralPath $SourceFile)) {
        Fail "[$Label] 未找到编译产物：$SourceFile`n（编译可能被 -SkipBuild 跳过，或项目 OutputPath 已被改动）"
    }

    if (-not (Test-Path -LiteralPath $DestDirectory)) {
        New-Item -ItemType Directory -Path $DestDirectory -Force | Out-Null
    }

    $destFile = Join-Path $DestDirectory (Split-Path -Path $SourceFile -Leaf)
    Copy-Item -LiteralPath $SourceFile -Destination $destFile -Force

    # 复制后校验：长度不一致说明复制被中断（例如游戏占用了目标文件）
    $srcInfo = Get-Item -LiteralPath $SourceFile
    $dstInfo = Get-Item -LiteralPath $destFile
    if ($srcInfo.Length -ne $dstInfo.Length) {
        Fail ("[$Label] 复制后校验失败：源 {0} 字节，目标 {1} 字节" -f $srcInfo.Length, $dstInfo.Length)
    }

    Write-Host ("[{0}] DLL 已更新：{1}（{2} 字节，{3:yyyy-MM-dd HH:mm:ss}）" -f `
        $Label, $dstInfo.Name, $dstInfo.Length, $dstInfo.LastWriteTime) -ForegroundColor Green
}

# ============================================================================
# 主流程
# ============================================================================

Write-Host '======= 开始构建项目（Release 版本） =======' -ForegroundColor Cyan

# ---- 步骤 1：游戏运行检测 ----------------------------------------------------
Confirm-GameNotRunning

# ---- 步骤 2：编译主项目 ------------------------------------------------------
if ($SkipBuild) {
    Write-Host '已指定 -SkipBuild，跳过编译' -ForegroundColor Yellow
}
else {
    if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
        Fail '未找到 dotnet 命令，请先安装 .NET SDK 后再运行本脚本。'
    }

    Write-Host '正在编译 source\QING_Traits.csproj（Release）...' -ForegroundColor Gray
    dotnet build "$devPath\source\QING_Traits.csproj" -c Release
    if ($LASTEXITCODE -ne 0) {
        Fail '主项目编译失败，请检查代码错误！'
    }
    Write-Host '主项目编译成功' -ForegroundColor Green
}

# ---- 步骤 3：XML 编码规范化 --------------------------------------------------
# 必须放在镜像之前，这样同步过去的就是正确编码
if ($SkipXmlNormalize) {
    Write-Host '已指定 -SkipXmlNormalize，跳过 XML 编码规范化' -ForegroundColor Yellow
}
else {
    Set-XmlEncoding -Root (Join-Path $devPath 'MoreTraits') -Label 'MoreTraits'
}

# ---- 步骤 4：复制编译产物 ----------------------------------------------------
# 注意：splatting 的 @ 后面必须跟变量名。直接写 @{...} 是哈希表字面量，
# 会被当成一个普通位置参数传入，导致命名参数缺失（PowerShell 5.1 会直接报错）。
$mainAssemblyArgs = @{
    SourceFile    = Join-Path $devPath 'source\bin\Release\QING_Traits.dll'
    DestDirectory = Join-Path $devPath 'MoreTraits\1.6\Assemblies'
    Label         = 'MoreTraits'
}
Copy-ModAssembly @mainAssemblyArgs

# ---- 步骤 5：镜像到游戏 Mods 目录 --------------------------------------------
$modFolderArgs = @{
    Source      = Join-Path $devPath 'MoreTraits'
    Destination = $ModPath
    Label       = 'MoreTraits'
}
Copy-ModFolder @modFolderArgs

# ---- 步骤 6：语言目录名规范化 ------------------------------------------------
# 必须放在镜像之后：robocopy 会把源目录的名字原样带到目标端，
# 先改名会被下一次镜像重新覆盖
Set-KeyedFolderCasing -Root $ModPath -Label 'MoreTraits'

Write-Host '======= 部署完成，全部步骤成功 =======' -ForegroundColor Cyan
