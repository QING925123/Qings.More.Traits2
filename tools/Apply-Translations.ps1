#Requires -Version 5.1
<#
.SYNOPSIS
    把译好的英文回填进 Languages\English\DefInjected 下的 XML 文件。

.DESCRIPTION
    与 tools\Export-DefInjections.ps1 配对使用，职责分离：
      * Export-DefInjections.ps1 —— 负责「把键铺好」（生成骨架，值先填中文原文占位）
      * Apply-Translations.ps1    —— 负责「把值换掉」（按 TSV 把英文写进去）

    输入是一份 TSV（制表符分隔、UTF-8），每行两列：
        翻译键 <TAB> 英文译文
    例如：
        QING_BXBF.degreeDatas.0.label	Slovenly

    以 # 开头的行会被当作注释跳过，空行忽略。

    安全约束（重要）：
      1. 只替换「当前值含汉字」的键。值已经是纯英文的一律不动，
         所以同一份 TSV 重复运行是幂等的，也不会踩掉既有的人工译文。
      2. TSV 里写了、但 DefInjected 里找不到对应键的，会被单独列出来，
         这是拼写错误的护栏。
      3. 每个被改动的文件在写入前先备份到 -BackupDir，保持相对目录结构。
      4. XML 以 PreserveWhitespace 加载，只改节点文本，缩进与「EN:」注释原样保留。
      5. 写盘时显式使用「带 UTF-8 BOM」的编码 —— RimWorld 的语言文件按约定需要 BOM。

.PARAMETER TranslationFile
    TSV 文件路径（必填）。相对路径按项目根解析。

.PARAMETER DefInjectedDir
    DefInjected 根目录。默认 <项目根>\MoreTraits\1.7\Languages\English\DefInjected。

.PARAMETER BackupDir
    备份目录。默认 <项目根>\已归档\04_翻译与语言备份\Languages_翻译重构\回填前备份。

.PARAMETER WhatIf
    只报告将要发生的改动，不写盘、不备份。

.EXAMPLE
    powershell -NoProfile -File .\tools\Apply-Translations.ps1 -TranslationFile .\tools\Translations\Qing_Traits_B.tsv

.EXAMPLE
    powershell -NoProfile -File .\tools\Apply-Translations.ps1 -TranslationFile .\tools\Translations\Qing_Traits_B.tsv -WhatIf
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [string]$TranslationFile,

    [string]$DefInjectedDir,

    [string]$BackupDir,

    [switch]$WhatIf
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

# ---- 路径：一律以脚本所在目录推导项目根，不受当前工作目录影响 ----
$projectRoot = Split-Path -Parent $PSScriptRoot
if ([string]::IsNullOrWhiteSpace($DefInjectedDir)) {
    $DefInjectedDir = Join-Path $projectRoot 'MoreTraits\1.7\Languages\English\DefInjected'
}
if ([string]::IsNullOrWhiteSpace($BackupDir)) {
    $BackupDir = Join-Path $projectRoot '已归档\04_翻译与语言备份\Languages_翻译重构\回填前备份'
}
if (-not [System.IO.Path]::IsPathRooted($TranslationFile)) {
    $TranslationFile = Join-Path $projectRoot $TranslationFile
}

# 判断字符串里是否含汉字。区间与 Export-DefInjections.ps1 保持一致，两边判定不会打架。
function Test-HasHan {
    param([string]$Text)
    if ([string]::IsNullOrEmpty($Text)) { return $false }
    return [bool]($Text -match '[\u4e00-\u9fff\u3400-\u4dbf\uf900-\ufaff]')
}

# 读取 TSV 并建成 键 -> 译文 的哈希表。
# 用显式 UTF-8 读取，避免 Windows PowerShell 按 GBK 解析导致译文乱码。
function Read-TranslationTable {
    param([string]$Path)

    $table = @{}
    $lines = [System.IO.File]::ReadAllLines($Path, [System.Text.Encoding]::UTF8)
    foreach ($line in $lines) {
        if ([string]::IsNullOrWhiteSpace($line)) { continue }
        if ($line.TrimStart().StartsWith('#')) { continue }

        $parts = $line.Split([char]9)
        if ($parts.Count -lt 2) { continue }

        # 第 1 列：翻译键；第 2 列：英文译文；第 3 列（可选）：文件限定。
        # 为什么需要文件限定：同一个 defName 可能同时是两种 Def 类型（例如 QING_CrystalShield
        # 既是 AbilityDef 又是 HediffDef），两边的 label 相同、description 却完全不同。
        # 这时必须在第 3 列写上目标文件的相对路径片段，把译文只钉在那一个文件上，
        # 否则会把另一个 Def 类型的描述也一起改掉（实测命中数会超过 TSV 条目数，即此故）。
        $key = $parts[0].Trim()
        $val = $parts[1].Trim()
        $fileFilter = ''
        if ($parts.Count -ge 3) { $fileFilter = $parts[2].Trim() }

        if ($key -ne '' -and $val -ne '') { $table[$key] = @{ Val = $val; File = $fileFilter } }
    }
    return $table
}

# ---- 前置检查 ----
if (-not (Test-Path -LiteralPath $TranslationFile)) {
    throw "找不到翻译文件：$TranslationFile"
}
if (-not (Test-Path -LiteralPath $DefInjectedDir)) {
    throw "找不到 DefInjected 目录：$DefInjectedDir"
}

$table = Read-TranslationTable -Path $TranslationFile
if ($table.Count -eq 0) {
    throw "翻译文件里没有解析出任何条目：$TranslationFile"
}

if (-not $WhatIf -and -not (Test-Path -LiteralPath $BackupDir)) {
    [void](New-Item -ItemType Directory -Path $BackupDir -Force)
}

# 记录 TSV 里哪些键真的落到了某个文件上，跑完用来报「未命中的键」
$hitKeys = New-Object 'System.Collections.Generic.HashSet[string]'

$changedFiles = New-Object 'System.Collections.Generic.List[string]'
$changedKeyCount = 0
$skippedAlreadyEnglish = 0

foreach ($file in (Get-ChildItem -LiteralPath $DefInjectedDir -Recurse -File -Filter *.xml)) {
    # 相对 DefInjected 根的路径，既用于备份目录结构，也用于第 3 列的「文件限定」匹配
    $rel = $file.FullName.Substring($DefInjectedDir.Length).TrimStart('\')

    $doc = New-Object System.Xml.XmlDocument
    $doc.PreserveWhitespace = $true   # 保住缩进，别让回填把文件重排
    $doc.Load($file.FullName)

    if ($null -eq $doc.DocumentElement) { continue }

    $dirty = $false
    foreach ($node in $doc.DocumentElement.ChildNodes) {
        if ($node.NodeType -ne [System.Xml.XmlNodeType]::Element) { continue }

        $key = $node.Name
        if (-not $table.ContainsKey($key)) { continue }

        $entry = $table[$key]

        # 第 3 列非空时，限定字符串必须出现在本文件的相对路径里才允许替换。
        # 用 -like 通配匹配而非相等，这样写「QING_OtherComps.xml」或
        # 「HediffDefs\QING_OtherComps.xml」都能命中，不用把路径写全。
        if ($entry.File -ne '' -and $rel -notlike ('*' + $entry.File + '*')) { continue }

        [void]$hitKeys.Add($key)

        if (-not (Test-HasHan $node.InnerText)) {
            # 已经是英文了 —— 尊重现有译文，不覆盖
            $skippedAlreadyEnglish++
            continue
        }

        # 给 InnerText 赋值时 XmlDocument 会自动转义 & < >，不用手工处理
        $node.InnerText = $entry.Val
        $dirty = $true
        $changedKeyCount++
    }

    if (-not $dirty) { continue }
    $changedFiles.Add($file.FullName)

    if ($WhatIf) { continue }

    # 备份原文件，保持相对目录结构，避免同名文件互相覆盖
    $bakPath = Join-Path $BackupDir ($rel + '.bak')
    $bakParent = Split-Path $bakPath -Parent
    if (-not (Test-Path -LiteralPath $bakParent)) {
        [void](New-Item -ItemType Directory -Path $bakParent -Force)
    }
    Copy-Item -LiteralPath $file.FullName -Destination $bakPath -Force

    # 写回：显式带 UTF-8 BOM，RimWorld 的语言文件按约定需要 BOM
    $settings = New-Object System.Xml.XmlWriterSettings
    $settings.Encoding = New-Object System.Text.UTF8Encoding -ArgumentList $true
    $settings.Indent = $false              # PreserveWhitespace 模式下不能再让 writer 重排缩进
    $settings.OmitXmlDeclaration = $false  # 保留 <?xml version="1.0" encoding="UTF-8"?>

    $writer = [System.Xml.XmlWriter]::Create($file.FullName, $settings)
    try {
        $doc.Save($writer)
    } finally {
        $writer.Close()
    }
}

# ---- 报告 ----
$missed = @($table.Keys | Where-Object { -not $hitKeys.Contains($_) } | Sort-Object)

Write-Host ''
Write-Host '======= 回填结果 =======' -ForegroundColor Cyan
Write-Host ("翻译文件      : {0}" -f $TranslationFile)
Write-Host ("TSV 条目数    : {0}" -f $table.Count)
Write-Host ("命中并替换    : {0}" -f $changedKeyCount)
Write-Host ("已是英文跳过  : {0}" -f $skippedAlreadyEnglish)
Write-Host ("改动文件数    : {0}" -f $changedFiles.Count)
if ($WhatIf) {
    Write-Host '模式          : WhatIf（未写盘、未备份）' -ForegroundColor Yellow
} else {
    Write-Host ("备份目录      : {0}" -f $BackupDir)
}

if ($missed.Count -gt 0) {
    Write-Host ''
    Write-Host ("[警告] TSV 里有 {0} 个键在 DefInjected 中找不到，请检查拼写：" -f $missed.Count) -ForegroundColor Yellow
    foreach ($k in $missed) { Write-Host ("    {0}" -f $k) }
}

if ($changedFiles.Count -gt 0) {
    Write-Host ''
    Write-Host '被改动的文件：'
    foreach ($p in $changedFiles) {
        Write-Host ("    {0}" -f $p.Substring($DefInjectedDir.Length).TrimStart('\'))
    }
}
Write-Host ''
