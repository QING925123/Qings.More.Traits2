<#
.SYNOPSIS
    特性登记体检：稀有度定档 / 分类标签 / 心情线 / 表头计数。

.DESCRIPTION
    只读脚本，不修改任何文件。

    新增一个特性时，除了「Def 本体 + 英文翻译 + 可选 C#」，还必须完成三件事：
      ① 稀有度定档 —— 填进 Qing_TraitRarity.xml，或在特性上挂 TraitRarityExtension
      ② 分类标签   —— 填进 Qing_TraitTagDefs.xml 的 traitDefNames
      ③ 心情线     —— 有情绪指向时写 ThoughtDef + requiredTraits

    这三项漏掉游戏不会报错，只会让特性安静地变成白底、无标签、无心情。
    本脚本把「漏了哪些」做成可见的四张表。

    默认只警告，不阻断（符合项目「不要太严格」的约定）；
    加 -Fail 才在「未定档」「未打标」存在时以退出码 1 结束，供 CI 或部署前置使用。

.PARAMETER ModRoot
    MoreTraits\1.7 的路径。默认从脚本位置推导为 ..\MoreTraits\1.7。

.PARAMETER Fail
    存在「未定档」或「未打标」时返回退出码 1。

.PARAMETER Detail
    完整列出「无心情线」的全部特性（默认只列前 15 个）。

.EXAMPLE
    powershell -NoProfile -File .\tools\Check-TraitRegistry.ps1

.EXAMPLE
    powershell -NoProfile -File .\tools\Check-TraitRegistry.ps1 -Detail -Fail
#>
#Requires -Version 5.1
[CmdletBinding()]
param(
    [string]$ModRoot = '',
    [switch]$Fail,
    [switch]$Detail
)

$ErrorActionPreference = 'Stop'

# ---------- 路径推导 ----------
if ([string]::IsNullOrWhiteSpace($ModRoot)) {
    $ModRoot = Join-Path (Split-Path -Parent $PSScriptRoot) 'MoreTraits\1.7'
}
if (-not (Test-Path -LiteralPath $ModRoot)) {
    Write-Host "找不到 1.7 目录：$ModRoot" -ForegroundColor Red
    exit 2
}
$ModRoot = (Resolve-Path -LiteralPath $ModRoot).Path

# ---------- 工具函数 ----------
# 项目里除语言文件外一律 UTF-8 无 BOM；ReadAllText 显式指定编码，避开 PS 5.1 默认按 ANSI 读中文的坑。
function Read-Utf8Text([string]$Path) {
    return [System.IO.File]::ReadAllText($Path, [System.Text.Encoding]::UTF8)
}

# 把 "<li>QING_Foo:2</li>" 归一成 "QING_Foo"
function Get-DefNameFromEntry([string]$Entry) {
    $trimmed = $Entry.Trim()
    $idx = $trimmed.IndexOf(':')
    if ($idx -ge 0) { return $trimmed.Substring(0, $idx) }
    return $trimmed
}

# ---------- ① 收集全部 TraitDef ----------
# 口径与项目里其它脚本一致：只看 1.7\Defs\TraitDefs 下的 .xml，不碰 1.6。
$traitDefs = @{}          # defName -> 特性正文（用于检测 modExtensions）
$abstractCount = 0
$traitDir = Join-Path $ModRoot 'Defs\TraitDefs'
if (-not (Test-Path -LiteralPath $traitDir)) {
    Write-Host "找不到 TraitDefs 目录：$traitDir" -ForegroundColor Red
    exit 2
}

Get-ChildItem -LiteralPath $traitDir -Recurse -Filter *.xml | ForEach-Object {
    # ModExtensions示例.xml 整份都是注释，跳过省点解析时间，也避免误伤。
    if ($_.Name -eq 'ModExtensions示例.xml') { return }

    $text = Read-Utf8Text $_.FullName
    foreach ($m in [regex]::Matches($text, '(?s)<TraitDef(\s[^>]*)?>(.*?)</TraitDef>')) {
        $attr = $m.Groups[1].Value
        $body = $m.Groups[2].Value

        # 模板不参与登记统计（本项目目前 0 个，留个保险）
        if ($attr -match 'Abstract\s*=\s*"true"') {
            $script:abstractCount++
            return
        }

        $dn = [regex]::Match($body, '<defName>([^<]+)</defName>')
        if (-not $dn.Success) { return }

        $name = $dn.Groups[1].Value.Trim()
        if ($name) { $traitDefs[$name] = $body }
    }
}

$totalTraits = $traitDefs.Count

# ---------- ② 稀有度：表 + 特性扩展 ----------
$rarityFromTable = @{}     # defName -> 档位（只在表里出现）
$rarityTableEntries = 0    # 表内全部条目（含原版特性）
$rarityDeclaredTotal = $null
$rarityDeclaredFileEntries = 0     # 「总计：N」所在文件里的实际条目数
$rarityDeclaredFileName = ''
$rarityDir = Join-Path $ModRoot 'Defs\TraitRarity'

if (Test-Path -LiteralPath $rarityDir) {
    foreach ($f in (Get-ChildItem -LiteralPath $rarityDir -Filter *.xml)) {
        $text = Read-Utf8Text $f.FullName
        $fileEntries = 0

        foreach ($blk in [regex]::Matches($text, '(?s)<QING_Traits\.TraitRaritySystem\.TraitRarityListDef>(.*?)</QING_Traits\.TraitRaritySystem\.TraitRarityListDef>')) {
            $b = $blk.Groups[1].Value
            $rarity = [regex]::Match($b, '<rarity>([^<]+)</rarity>').Groups[1].Value.Trim()

            foreach ($li in [regex]::Matches($b, '<li[^>]*>([^<]+)</li>')) {
                $rarityTableEntries++
                $fileEntries++
                $n = Get-DefNameFromEntry $li.Groups[1].Value
                if ($n -and -not $rarityFromTable.ContainsKey($n)) {
                    $rarityFromTable[$n] = $rarity
                }
            }
        }

        # 表头「总计：N」只对应它所在那个文件的条目数（RimWorld 补充表没有表头，不参与比对）
        if ($null -eq $rarityDeclaredTotal) {
            $h = [regex]::Match($text, '总计[：:]\s*(\d+)')
            if ($h.Success) {
                $rarityDeclaredTotal = [int]$h.Groups[1].Value
                $rarityDeclaredFileEntries = $fileEntries
                $rarityDeclaredFileName = $f.Name
            }
        }
    }
}

# 本 Mod 特性里，有多少是靠表定档的
$rarityInTableForMod = 0
foreach ($k in $rarityFromTable.Keys) {
    if ($traitDefs.ContainsKey($k)) { $rarityInTableForMod++ }
}

$rarityFromExtension = @()  # 用 TraitRarityExtension 直挂的
$rarityMissing = @()        # 两边都没有
$rarityDoubleWrite = @()    # 两边都有（表里那条永不生效）

foreach ($name in $traitDefs.Keys) {
    $hasExt = $traitDefs[$name] -match 'TraitRarityExtension'
    $hasTable = $rarityFromTable.ContainsKey($name)

    if ($hasExt) { $rarityFromExtension += $name }
    if ($hasExt -and $hasTable) { $rarityDoubleWrite += $name }
    if (-not $hasExt -and -not $hasTable) { $rarityMissing += $name }
}
$rarityMissing = @($rarityMissing | Sort-Object)
$rarityDoubleWrite = @($rarityDoubleWrite | Sort-Object)
$rarityCovered = $totalTraits - $rarityMissing.Count

# ---------- ③ 标签：表 + 特性扩展 ----------
$tagMembers = @{}          # defName -> 标签 defName 列表
$tagDefNames = @()         # 所有标签 defName
$tagFile = Join-Path $ModRoot 'Defs\TraitPool\Qing_TraitTagDefs.xml'

if (Test-Path -LiteralPath $tagFile) {
    $text = Read-Utf8Text $tagFile
    foreach ($blk in [regex]::Matches($text, '(?s)<QING_Traits\.TraitPool\.QING_TraitTagDef>(.*?)</QING_Traits\.TraitPool\.QING_TraitTagDef>')) {
        $b = $blk.Groups[1].Value
        $tagName = [regex]::Match($b, '<defName>([^<]+)</defName>').Groups[1].Value.Trim()
        if (-not $tagName) { continue }
        $tagDefNames += $tagName

        $listBlock = [regex]::Match($b, '(?s)<traitDefNames>(.*?)</traitDefNames>')
        if (-not $listBlock.Success) { continue }

        foreach ($li in [regex]::Matches($listBlock.Groups[1].Value, '<li[^>]*>([^<]+)</li>')) {
            $n = Get-DefNameFromEntry $li.Groups[1].Value
            if (-not $n) { continue }
            if (-not $tagMembers.ContainsKey($n)) {
                $tagMembers[$n] = New-Object System.Collections.Generic.List[string]
            }
            if (-not $tagMembers[$n].Contains($tagName)) {
                $tagMembers[$n].Add($tagName)
            }
        }
    }
}

$tagMissing = @()
$tagCountBuckets = @{ 0 = 0; 1 = 0; 2 = 0; 3 = 0; More = 0 }
$tagExtensionUsed = @()

foreach ($name in $traitDefs.Keys) {
    $inTable = $tagMembers.ContainsKey($name)
    $byExt = $traitDefs[$name] -match 'TraitPoolTagsExtension'
    if ($byExt) { $tagExtensionUsed += $name }

    $cnt = 0
    if ($inTable) { $cnt += $tagMembers[$name].Count }
    if ($byExt) { $cnt += 1 }

    if ($cnt -eq 0) { $tagMissing += $name }
    if ($cnt -eq 0) { $tagCountBuckets[0]++ }
    elseif ($cnt -eq 1) { $tagCountBuckets[1]++ }
    elseif ($cnt -eq 2) { $tagCountBuckets[2]++ }
    elseif ($cnt -eq 3) { $tagCountBuckets[3]++ }
    else { $tagCountBuckets.More++ }
}
$tagMissing = @($tagMissing | Sort-Object)
$tagCovered = $totalTraits - $tagMissing.Count

# ---------- ④ 心情线：ThoughtDef.requiredTraits + TraitMoodModifier ----------
$moodByThought = @{}       # defName -> ThoughtDef defName
$thoughtCount = 0
$thoughtDir = Join-Path $ModRoot 'Defs\ThoughtDefs'

if (Test-Path -LiteralPath $thoughtDir) {
    foreach ($f in (Get-ChildItem -LiteralPath $thoughtDir -Filter *.xml)) {
        $text = Read-Utf8Text $f.FullName

        # 先拿到每个 ThoughtDef 的 defName，再把它 requiredTraits 里引用的特性挂上去
        foreach ($td in [regex]::Matches($text, '(?s)<ThoughtDef(\s[^>]*)?>(.*?)</ThoughtDef>')) {
            $body = $td.Groups[2].Value
            $tdName = [regex]::Match($body, '<defName>([^<]+)</defName>').Groups[1].Value.Trim()
            if (-not $tdName) { continue }
            $thoughtCount++

            $rt = [regex]::Match($body, '(?s)<requiredTraits>(.*?)</requiredTraits>')
            if (-not $rt.Success) { continue }

            foreach ($li in [regex]::Matches($rt.Groups[1].Value, '<li[^>]*>([^<]+)</li>')) {
                $n = Get-DefNameFromEntry $li.Groups[1].Value
                if (-not $n) { continue }
                if (-not $moodByThought.ContainsKey($n)) { $moodByThought[$n] = $tdName }
            }
        }
    }
}

$moodByExtension = @()
$moodMissing = @()
foreach ($name in $traitDefs.Keys) {
    $hasThought = $moodByThought.ContainsKey($name)
    $hasModifier = $traitDefs[$name] -match 'ModExtension_TraitMoodModifier'
    if ($hasModifier) { $moodByExtension += $name }
    if (-not $hasThought -and -not $hasModifier) { $moodMissing += $name }
}
$moodMissing = @($moodMissing | Sort-Object)
$moodByExtension = @($moodByExtension | Sort-Object)
$moodCovered = $totalTraits - $moodMissing.Count

# ---------- 输出 ----------
$line = '=' * 64
Write-Host $line
Write-Host ' 特性登记体检  Qing''s More Traits 2'
Write-Host " 扫描根: $ModRoot"
Write-Host $line
Write-Host ''
Write-Host ("[TraitDef] {0} 个（跳过 Abstract 模板 {1} 个）" -f $totalTraits, $abstractCount)
Write-Host ''

# ① 稀有度
Write-Host '--- ① 稀有度定档 ---'
Write-Host ("  稀有度表 {0} 条（去重 {1} 个 defName，含原版特性补表），其中本 Mod 特性 {2} 个" -f `
        $rarityTableEntries, $rarityFromTable.Count, $rarityInTableForMod)
Write-Host ("  另有 {0} 个特性用 TraitRarityExtension 直挂" -f $rarityFromExtension.Count)
Write-Host ("  覆盖率 {0}/{1}（{2}）" -f $rarityCovered, $totalTraits, `
        ("{0:P1}" -f ($rarityCovered / [double]$totalTraits)))
if ($rarityMissing.Count -gt 0) {
    Write-Host ("  [!] 未定档 {0} 个（会落到全局默认档，通常是不着色的 N）:" -f $rarityMissing.Count) -ForegroundColor Yellow
    foreach ($n in $rarityMissing) { Write-Host "      $n" }
} else {
    Write-Host '  [OK] 全部已定档' -ForegroundColor Green
}
if ($rarityDoubleWrite.Count -gt 0) {
    Write-Host ("  [!] 双写 {0} 个（扩展优先，表里那条永不生效，建议删掉表里的一行）:" -f $rarityDoubleWrite.Count) -ForegroundColor Yellow
    foreach ($n in $rarityDoubleWrite) { Write-Host "      $n" }
}
Write-Host ''

# ② 标签
Write-Host '--- ② 分类标签 ---'
Write-Host ("  标签 Def {0} 个；覆盖率 {1}/{2}（{3}）" -f $tagDefNames.Count, $tagCovered, $totalTraits, `
        ("{0:P1}" -f ($tagCovered / [double]$totalTraits)))
Write-Host ("  每特性标签数: 0个={0}  1个={1}  2个={2}  3个={3}  4个及以上={4}" -f `
        $tagCountBuckets[0], $tagCountBuckets[1], $tagCountBuckets[2], $tagCountBuckets[3], $tagCountBuckets.More)
if ($tagMissing.Count -gt 0) {
    Write-Host ("  [!] 未打标 {0} 个（会从所有标签池里消失，玩家筛不到）:" -f $tagMissing.Count) -ForegroundColor Yellow
    foreach ($n in $tagMissing) { Write-Host "      $n" }
} else {
    Write-Host '  [OK] 全部已打标' -ForegroundColor Green
}
if ($tagExtensionUsed.Count -gt 0) {
    Write-Host ("  [i] 用 TraitPoolTagsExtension 单独打标的特性 {0} 个（与表内归属叠加）" -f $tagExtensionUsed.Count)
}
if ($tagCountBuckets.More -gt 0) {
    Write-Host ("  [i] {0} 个特性标签数超过 3，考虑是否该拆成两个特性" -f $tagCountBuckets.More)
}
Write-Host ''

# ③ 心情
Write-Host '--- ③ 心情线 ---'
Write-Host ("  ThoughtDef 共 {0} 条，其中 {1} 个特性通过 requiredTraits 被指向" -f `
        $thoughtCount, $moodByThought.Count)
Write-Host ("  另有 {0} 个特性用 ModExtension_TraitMoodModifier 调整情绪" -f $moodByExtension.Count)
Write-Host ("  有心情线 {0}/{1}" -f $moodCovered, $totalTraits)
if ($moodMissing.Count -gt 0) {
    Write-Host ("  [i] 无心情线 {0} 个（纯能力型可忽略；有情绪指向的才需要补）:" -f $moodMissing.Count)
    $showCount = 15
    if ($Detail) { $showCount = $moodMissing.Count }
    for ($i = 0; $i -lt [Math]::Min($showCount, $moodMissing.Count); $i++) {
        Write-Host "      $($moodMissing[$i])"
    }
    if (-not $Detail -and $moodMissing.Count -gt $showCount) {
        Write-Host ("      …（还有 {0} 个，加 -Detail 看全部）" -f ($moodMissing.Count - $showCount))
    }
}
Write-Host ''

# ④ 表头计数
Write-Host '--- ④ 稀有度表头计数 ---'
if ($null -ne $rarityDeclaredTotal) {
    if ($rarityDeclaredTotal -ne $rarityDeclaredFileEntries) {
        Write-Host ("  [!] {0} 注释声明「总计：{1}」，实际 {2} 条 → 表头已漂移，改表时顺手更新" -f `
                $rarityDeclaredFileName, $rarityDeclaredTotal, $rarityDeclaredFileEntries) -ForegroundColor Yellow
    } else {
        Write-Host '  [OK] 表头计数与实际一致' -ForegroundColor Green
    }
} else {
    Write-Host '  [i] 未找到「总计：N」表头注释，跳过核对'
}
Write-Host ''

# ---------- 结论 ----------
$hardIssues = 0
if ($rarityMissing.Count -gt 0) { $hardIssues++ }
if ($tagMissing.Count -gt 0) { $hardIssues++ }

Write-Host $line
if ($hardIssues -eq 0) {
    Write-Host ' 结论：定档与打标全部到位' -ForegroundColor Green
} else {
    Write-Host (" 结论：{0} 项硬性缺失（未定档 / 未打标）" -f $hardIssues) -ForegroundColor Yellow
}
Write-Host ' 本脚本默认不阻断；加 -Fail 才会以退出码 1 结束。'
Write-Host $line

if ($Fail -and $hardIssues -gt 0) { exit 1 }
exit 0
