<#
.SYNOPSIS
    从 Def XML 自动推导 DefInjected 键路径，为英文翻译生成/合并骨架文件。

.DESCRIPTION
    本项目是「中文为源」的反向模式：中文直接内联写在 Def XML 里，
    英文通过 Languages/English/DefInjected 注入覆盖。

    键路径的推导规则与 Verse/DefInjectionPackage.SetDefFieldAtPath 的解析方式对应：
        <label>刚愎自用</label>
            -> QING_GBZY.label
        <degreeDatas><li><label>刚愎自用</label></li></degreeDatas>
            -> QING_GBZY.degreeDatas.0.label
        <stages><li><description>……</description></li></stages>
            -> QING_XXX.stages.0.description
    即：列表节点 <li> 用「父字段名 + 从 0 开始的序号」，其余字段直接拼字段名。

    为什么必须自动生成：全项目有 1800+ 条含中文的 Def 字段，手工抄键名几乎必然出错。
    而键名写错的后果（依据 1.6 原版源码 DefInjectionPackage.SetDefFieldAtPath）是：
        throw new InvalidOperationException("Field " + text3 + " does not exist in type " + ...);
    该异常被外层 try/catch 捕获后写进 loadErrors —— 游戏不会崩，
    但控制台刷红字、且那一条翻译静默失效。

    安全设计：
      1. 抽象基类（没有 <defName> 子节点的 Def，例如 RecipeDef Name="..." Abstract="True"）
         不产生任何键；
      2. 只导出「值含汉字」的叶子节点；
      3. 目标目录优先复用已有目录名。RimWorld 对目录名有「去掉末字符再试一次」的
         回退逻辑（LoadedLanguage.cs:270-286），所以现有的 TraitDefs 目录同样指向
         TraitDef。沿用旧目录名可以避免与既有文件产生「重复键」loadError；
      4. 已有英文译文（值不含汉字）一律保留，绝不被中文占位覆盖。

.PARAMETER DefsRoot
    Def XML 根目录。默认 <Mod根>\MoreTraits\1.7\Defs
.PARAMETER OutDir
    DefInjected 输出目录。默认 <Mod根>\MoreTraits\1.7\Languages\English\DefInjected
.PARAMETER ReportPath
    待翻译清单 JSON 的输出路径。留空则不生成。
.PARAMETER WhatIf
    只统计并打印结果，不写入任何文件。

.EXAMPLE
    powershell -File .\tools\Export-DefInjections.ps1 -WhatIf
    powershell -File .\tools\Export-DefInjections.ps1
#>

[CmdletBinding()]
param(
    [string]$DefsRoot,
    [string]$OutDir,
    [string]$ReportPath,
    [switch]$WhatIf
)

$ErrorActionPreference = 'Stop'

# ---- 默认路径：本脚本位于 tools/ 下，Mod 根目录即它的上级 ----
$modRoot = Split-Path -Parent $PSScriptRoot
if ([string]::IsNullOrWhiteSpace($DefsRoot)) { $DefsRoot = Join-Path $modRoot 'MoreTraits\1.7\Defs' }
if ([string]::IsNullOrWhiteSpace($OutDir))   { $OutDir   = Join-Path $modRoot 'MoreTraits\1.7\Languages\English\DefInjected' }

# 与翻译审计共用父模板已有组件的偏移规则，避免生成两份 useLabel。
$inheritance = (Get-Content -LiteralPath (Join-Path $PSScriptRoot 'Translations\TranslationExceptions.json') -Raw -Encoding UTF8 | ConvertFrom-Json).inheritedUseLabel

# 语言文件必须带 UTF-8 BOM（deploy.ps1 的 Set-XmlEncoding 也会强制这一步）
$utf8WithBom = New-Object System.Text.UTF8Encoding $true

# 汉字区间：基本区 + 扩展A + 兼容区
$hanPattern = '[\u4e00-\u9fff\u3400-\u4dbf\uf900-\ufaff]'

function Test-HasHan {
    <# 判断文本是否含汉字（用来区分「中文原文」与「已是英文的译文」）#>
    param([string]$Text)
    if ([string]::IsNullOrEmpty($Text)) { return $false }
    return [regex]::IsMatch($Text, $hanPattern)
}

function ConvertTo-XmlValue {
    <# 元素文本转义 #>
    param([string]$Text)
    return $Text.Replace('&', '&amp;').Replace('<', '&lt;').Replace('>', '&gt;')
}

function ConvertTo-XmlComment {
    <# 注释文本处理：XML 注释里不允许出现连续的 "--"，尖括号也一并换成安全符号 #>
    param([string]$Text)
    return $Text.Replace('--', '- -').Replace('<', '‹').Replace('>', '›')
}

function Get-ElementChildren {
    <# 只取元素型子节点，忽略注释与空白文本节点 #>
    param([System.Xml.XmlNode]$Node)
    if ($null -eq $Node) { return @() }
    return @($Node.ChildNodes | Where-Object { $_.NodeType -eq [System.Xml.XmlNodeType]::Element })
}

function Add-KeysOfNode {
    <#
      递归收集含中文的字段路径。
      $Node 是一个普通元素；$Path 是它在 DefInjected 键里的完整路径前缀。
    #>
    param(
        [System.Xml.XmlNode]$Node,
        [string]$Path,
        [System.Collections.Generic.List[object]]$Sink
    )

    # ===== 关键修复 =====
    # Get-ElementChildren 在「只有 1 个子元素」时会返回单个 XmlElement
    # （PowerShell 把单元素数组解包成标量），而 XmlElement 的 .Count 实测为 $null 而非 1：
    #     $children.Count -eq 0                     → $null -eq 0  → False（叶子判定失效）
    #     for ($i=0; $i -lt $children.Count; $i++)  → 0 -lt $null  → False（列表循环空转）
    # 后果：所有「只挂一个 <li>」的列表被整段漏掉。实测 343 个 TraitDef 只收集到 18 个键，
    # 正是因为它们的 degreeDatas 下都只挂了一个 <li>。
    # 用 @( ... ) 包住「命令调用」即可稳定拿到数组，.Count 恢复为 0 / 1 / N。
    $children = @(Get-ElementChildren $Node)

    # ---- 叶子节点：值含中文才收集 ----
    if ($children.Count -eq 0) {
        if ($Node -isnot [System.Xml.XmlElement]) { return }
        $text = $Node.InnerText
        if (Test-HasHan $text) {
            $Sink.Add([pscustomobject]@{ Key = $Path; Value = $text })
        }
        return
    }

    # ---- 判断是否为列表（子元素全部是 <li>）----
    $allLi = $true
    foreach ($g in $children) {
        if ($g.Name -ne 'li') { $allLi = $false; break }
    }

    if ($allLi) {
        # 列表：每一 <li> 用从 0 开始的序号续接路径
        for ($i = 0; $i -lt $children.Count; $i++) {
            Add-KeysOfNode -Node $children[$i] -Path ($Path + '.' + $i) -Sink $Sink
        }
    }
    else {
        # 普通嵌套结构：直接续字段名
        foreach ($g in $children) {
            Add-KeysOfNode -Node $g -Path ($Path + '.' + $g.Name) -Sink $Sink
        }
    }
}

function Resolve-OutputFolderName {
    <#
      目标目录名：优先复用已有目录，避免与既有文件重复同一个键。

      XML 标签名可能带命名空间（例如 QING_Traits.EventSystem.QING_EventDef），
      但目录名取最后一段短名更稳：带命名空间的写法虽然也能被
      GenTypes.GetTypeInAnyAssembly 命中，却会和已有的短名目录分裂成两个目录，
      同一类型出现两个目录后，同一个键会被读到两次
      （DefInjectionPackage 会报 Duplicate def-injected translation key）。
    #>
    param([string]$DefType)

    # 取类型短名：最后一个「.」之后的部分
    $short = $DefType
    $dot = $DefType.LastIndexOf('.')
    if ($dot -ge 0) { $short = $DefType.Substring($dot + 1) }

    # ---- 对齐优先（用户要求的结构对齐）----
    # 若 Defs 侧存在一个「去掉末字符恰好等于本类型短名」的顶层目录名，就直接用这个目录名，
    # 让 DefInjected 的第一层目录与 Defs 的目录同名。
    # 依据：LoadedLanguage 解析目录名失败时会去掉末字符重试，故 AbilityDefs 同样指向 AbilityDef。
    # 反例（不能用）：Defs\Buildings\ 去末字符是 Building（不是 Def 类型）→ 落回下面的类型短名逻辑。
    if ($TypeTopDirs.ContainsKey($short)) {
        foreach ($t in $TypeTopDirs[$short]) {
            if ($t.Length -gt 3 -and $t.Substring(0, $t.Length - 1) -eq $short) { return $t }
        }
    }

    # 依次尝试：短名 / 全名 / 各自的复数形式
    # （原版 LoadedLanguage 解析目录名失败时会去掉末字符重试，所以 TraitDefs 这类复数旧目录依然有效）
    foreach ($cand in @($short, $DefType)) {
        if (Test-Path -LiteralPath (Join-Path $OutDir $cand)) { return $cand }
        $plural = $cand + 's'
        if (Test-Path -LiteralPath (Join-Path $OutDir $plural)) { return $plural }
    }

    # 全新的类型：统一用短名建目录
    return $short
}

# ============================================================================
# 第一步：扫描 Def XML，推导全部翻译键
# ============================================================================

if (-not (Test-Path -LiteralPath $DefsRoot)) { throw "Defs 根目录不存在：$DefsRoot" }

$records = New-Object System.Collections.Generic.List[object]
$xmlFiles = @(Get-ChildItem -LiteralPath $DefsRoot -Filter '*.xml' -Recurse -File)

# 相对路径基准：第三步要靠「源文件相对 $DefsRoot 的路径」还原子目录结构
$DefsRootPath = (Resolve-Path -LiteralPath $DefsRoot).Path

# 「Def 类型短名 -> 该类型的源文件在 Defs 侧出现过的顶层目录名」集合。
# Resolve-OutputFolderName 靠它挑选「与 Defs 目录同名」的第一层目录名（结构对齐）。
$TypeTopDirs = @{}

foreach ($file in $xmlFiles) {
    # 只取文件名（$file.Name）会让 5 个 DLC 下的同名 B.xml 在 Group-Object 时塌成一个文件，
    # 丢掉 Anomaly\ / Biotech\ 等子目录信息。这里保留相对 $DefsRoot 的相对路径作为分组键，
    # 使 DefInjected 的文件分属与 Defs 侧保持同构。
    $relSource = $file.FullName.Substring($DefsRootPath.Length + 1)

    $doc = New-Object System.Xml.XmlDocument
    $doc.Load($file.FullName)
    if ($null -eq $doc.DocumentElement) { continue }

    foreach ($defNode in (Get-ElementChildren $doc.DocumentElement)) {
        if ($defNode -isnot [System.Xml.XmlElement]) { continue }

        # 先找 <defName>：抽象基类（Name="..." Abstract="True" / ParentName 模板）没有它，
        # 自然被跳过，这正是我们想要的行为
        $defName = ''
        foreach ($c in (Get-ElementChildren $defNode)) {
            if ($c.Name -eq 'defName') { $defName = $c.InnerText.Trim(); break }
        }
        if ([string]::IsNullOrWhiteSpace($defName)) { continue }

        # 记录「类型短名 -> 源文件顶层目录名」，供 Resolve-OutputFolderName 挑选对齐目录名。
        # 顶层目录名 = 相对路径里第一个反斜杠之前的部分（源文件在 Defs 根下时为空）。
        # 羁绊在 PostLoad 中投影成原版健康状态，沿用健康状态的注入路径。
        $isBond = $defNode.Name -eq 'QING_Traits.QING_BondDef'
        $exportType = if ($isBond) { 'HediffDef' } else { $defNode.Name }
        $topDir = ''
        $topSep = $relSource.IndexOf('\')
        if ($topSep -ge 0) { $topDir = $relSource.Substring(0, $topSep) }
        if (-not [string]::IsNullOrEmpty($topDir)) {
            $typeShort = $exportType
            $typeDot = $typeShort.LastIndexOf('.')
            if ($typeDot -ge 0) { $typeShort = $typeShort.Substring($typeDot + 1) }
            if (-not $TypeTopDirs.ContainsKey($typeShort)) { $TypeTopDirs[$typeShort] = @() }
            if ($TypeTopDirs[$typeShort] -notcontains $topDir) {
                $TypeTopDirs[$typeShort] = @($TypeTopDirs[$typeShort]) + @($topDir)
            }
        }

        $sink = New-Object System.Collections.Generic.List[object]
        foreach ($c in (Get-ElementChildren $defNode)) {
            if ($c.Name -eq 'defName') { continue }
            Add-KeysOfNode -Node $c -Path ($defName + '.' + $c.Name) -Sink $sink
        }

        foreach ($k in $sink) {
            if ($exportType -eq 'ThingDef' -and $defNode.GetAttribute('ParentName') -eq $inheritance.parent -and
                $inheritance.defs -contains $defName -and $k.Key -match '\.comps\.(\d+)\.useLabel$') {
                $position = [int]$Matches[1] + [int]$inheritance.offset
                $k.Key = $defName + '.comps.' + $position + '.useLabel'
            }
            if ($isBond) {
                # 档名在 stages，消息和进度说明仍由第一个组件提供。
                $k.Key = $k.Key -replace '\.levels\.(\d+)\.(messageKey|descriptionKey|message|description)$', '.comps.0.stages.$1.$2'
                $k.Key = $k.Key -replace '\.levels\.', '.stages.'
            }
            $records.Add([pscustomobject]@{
                DefType = $exportType
                DefName = $defName
                Key     = $k.Key
                Value   = $k.Value
                Source  = $relSource
            })
        }
    }
}

# ============================================================================
# 第二步：读取已有 DefInjected，建立「键 -> 值」映射（保护已有译文）
#         顺带把解析失败的文件报出来（例如双 BOM 文件）
# ============================================================================

$existing = @{}
# 「相对路径（小写）-> 该文件里的键/值列表」：第三步要靠它把「脚本推导不出、
# 但人工补充过的键」原样保留下来（最典型的是 ThoughtDef 顶层 .label：
# 源 Def XML 里根本没有 <label> 节点，可注入它却完全有效）
$existingByFile = @{}
$OutDirPath = ''
if (Test-Path -LiteralPath $OutDir) {
    $OutDirPath = (Resolve-Path -LiteralPath $OutDir).Path
    foreach ($f in @(Get-ChildItem -LiteralPath $OutDir -Filter '*.xml' -Recurse -File)) {
        try {
            $d = New-Object System.Xml.XmlDocument
            $d.Load($f.FullName)
            $list = New-Object System.Collections.Generic.List[object]
            $package = $f.FullName.Substring($OutDirPath.Length + 1).Split('\')[0].ToLowerInvariant()
            foreach ($n in (Get-ElementChildren $d.DocumentElement)) {
                $existing[($package + ':' + $n.Name)] = $n.InnerText
                $list.Add([pscustomobject]@{ Key = $n.Name; Value = $n.InnerText })
            }
            $existingByFile[$f.FullName.Substring($OutDirPath.Length + 1).ToLowerInvariant()] = $list
        }
        catch {
            Write-Warning ('XML 解析失败，已跳过该文件：' + $f.FullName)
            Write-Warning ('    原因：' + $_.Exception.Message)
        }
    }
}

# ============================================================================
# 第三步：按 Def 类型 + 源文件名分组写出
# ============================================================================

$writtenFiles = 0
$keyTotal     = 0
$keyKept      = 0
$keyPlaceholder = 0
$keyOrphanKept  = 0
$usedPaths    = @{}
# 本次真正写出的文件（相对路径小写）：第四步靠它找出「没被覆盖、却含重复键」的旧文件
$writtenRel   = New-Object 'System.Collections.Generic.HashSet[string]'

# 「目录名（小写）-> 本次写出的键」：第四步判重必须限定在同一个目录（= 同一个 Def 类型）内。
# 原因：DefInjectionPackage 是按 Def 类型建的
# （LoadedLanguage.cs:434 `defInjectionPackage = new DefInjectionPackage(defType);`），
# 本项目的 QING_CrystalShield 同时是 AbilityDef 和 HediffDef 的 defName，
# 它们的 .label/.description 落在不同包里各注入各的，并不冲突。
$newKeysByFolder = @{}

# 本次推导出的全部新键：用于判断旧文件里的某个键是否已被别的新文件接手
$newKeySet = New-Object 'System.Collections.Generic.HashSet[string]'


foreach ($g in ($records | Group-Object -Property DefType | Sort-Object Name)) {

    $defType = $g.Name
    $folder  = Resolve-OutputFolderName -DefType $defType
    $prefix = $folder.ToLowerInvariant() + ':'
    foreach ($r in $g.Group) { [void]$newKeySet.Add($prefix + $r.Key) }

    foreach ($sg in ($g.Group | Group-Object -Property Source | Sort-Object Name)) {

        $targetDir  = Join-Path $OutDir $folder
        # 与 Defs 侧结构对齐（用户要求）：去掉 Source 的第一段（Defs 侧顶层目录名），
        # 保留其后的子目录，使 DefInjected 的文件分属与 Defs 同构。
        #   Rituals\Sacrifice\Ritual_Behaviors_Sacrifice.xml -> Sacrifice\Ritual_Behaviors_Sacrifice.xml
        #   TraitDefs\Anomaly\B.xml                           -> Anomaly\B.xml
        #   HediffDefs\QING_Bonds.xml                         -> QING_Bonds.xml（无子目录时保持原名）
        #   根下 SelfManagedHediffConfigDef.xml               -> 保持原名（无分隔符）
        # 注意此时 Source 已是相对 $DefsRoot 的路径，第一段就是 Defs 侧目录名，必须剥掉，
        # 否则会写出 <新目录>\<旧目录名>\... 多一层的错误结构。
        $targetName = Split-Path -Leaf $sg.Name
        $sepIdx = $sg.Name.IndexOf('\')
        if ($sepIdx -ge 0) { $targetName = $sg.Name.Substring($sepIdx + 1) }

        # 极端情况：去掉前缀后仍同名（两个不同子目录的同名源文件）。加类型前缀避免互相覆盖。
        $targetFile = Join-Path $targetDir $targetName
        if ($usedPaths.ContainsKey($targetFile.ToLowerInvariant())) {
            $leaf = $folder + '_' + (Split-Path -Leaf $targetName)
            $dir  = Split-Path -Parent $targetName
            $targetName = if ([string]::IsNullOrEmpty($dir)) { $leaf } else { Join-Path $dir $leaf }
            $targetFile = Join-Path $targetDir $targetName
        }
        $usedPaths[$targetFile.ToLowerInvariant()] = $true

        # 排序保证输出稳定，方便 git diff
        $items = @($sg.Group | Sort-Object Key)

        # 本文件即将写出的全部键
        $newKeysOfFile = New-Object 'System.Collections.Generic.HashSet[string]'
        foreach ($it in $items) { [void]$newKeysOfFile.Add($it.Key) }

        $sb = New-Object System.Text.StringBuilder
        [void]$sb.AppendLine('<?xml version="1.0" encoding="UTF-8"?>')
        [void]$sb.AppendLine('<LanguageData>')
        [void]$sb.AppendLine('	<!-- ===================================================================')
        [void]$sb.AppendLine('	     ' + $defType + ' 英文翻译（DefInjected 机制）')
        [void]$sb.AppendLine('	     本文件由 tools/Export-DefInjections.ps1 自动生成，可重复运行以合并新增键。')
        [void]$sb.AppendLine('	     值仍是中文 = 尚未翻译的占位；「EN:」注释里是 Def XML 的中文原文，仅供对照。')
        [void]$sb.AppendLine('	     =================================================================== -->')
        [void]$sb.AppendLine('')

        foreach ($it in $items) {
            $value = $it.Value
            if ($existing.ContainsKey($prefix + $it.Key) -and -not (Test-HasHan $existing[($prefix + $it.Key)])) {
                # 已有英文译文，原样保留
                $value = $existing[($prefix + $it.Key)]
                $keyKept++
            }
            else {
                # 用中文原文占位：空值不会被注入（DefInjectionPackage 视为 placeholder 跳过赋值）
                $keyPlaceholder++
            }
            [void]$sb.AppendLine('	<!-- EN: ' + (ConvertTo-XmlComment $it.Value) + ' -->')
            [void]$sb.AppendLine('	<' + $it.Key + '>' + (ConvertTo-XmlValue $value) + '</' + $it.Key + '>')
        }

        # ---- 保留该文件原有的、脚本推导不出的键 ----
        # 这类键在源 Def XML 里没有对应节点（最典型的是 ThoughtDef 顶层 <label>：
        # 源 XML 从不写 <label>，但注入 <DefName>.label 对 ThoughtDef 完全有效），
        # 一旦被覆盖写掉就是净损失，因此原样搬过来。
        $relKey = ($folder + '\' + $targetName).ToLowerInvariant()
        $orphans = New-Object System.Collections.Generic.List[object]
        $orphanSrc = $null
        if ($existingByFile.ContainsKey($relKey)) {
            $orphanSrc = $existingByFile[$relKey]
        }
        else {
            # 回退查找：第一层目录名或子目录结构变了（结构对齐）之后，精确路径对不上，
            # 此时按「纯文件名」在旧文件表里找唯一匹配，避免人工补充的键被静默丢弃。
            # 只接受唯一匹配：B.xml 这类多个 DLC 下同名的文件会命中多条，宁可跳过也不猜。
            $leafLower = (Split-Path -Leaf $targetName).ToLowerInvariant()
            $hitList = @()
            foreach ($oldRel in $existingByFile.Keys) {
                if ((Split-Path -Leaf $oldRel) -eq $leafLower) { $hitList += $oldRel }
            }
            if ($hitList.Count -eq 1) { $orphanSrc = $existingByFile[$hitList[0]] }
        }
        if ($null -ne $orphanSrc) {
            foreach ($o in $orphanSrc) {
                if ($newKeysOfFile.Contains($o.Key)) { continue }
                # 已被别的新文件接手 -> 不能再写一遍，否则就是重复键
                if ($newKeySet.Contains($prefix + $o.Key)) { continue }
                $orphans.Add($o)
            }
        }

        if ($orphans.Count -gt 0) {
            [void]$sb.AppendLine('')
            [void]$sb.AppendLine('	<!-- ===================================================================')
            [void]$sb.AppendLine('	     以下键在源 Def XML 里找不到对应节点，属于人工补充的既有内容，')
            [void]$sb.AppendLine('	     由脚本原样保留。确认不再需要后再手工删除。')
            [void]$sb.AppendLine('	     =================================================================== -->')
            foreach ($o in $orphans) {
                [void]$sb.AppendLine('	<' + $o.Key + '>' + (ConvertTo-XmlValue $o.Value) + '</' + $o.Key + '>')
                $keyOrphanKept++
            }
        }

        [void]$sb.AppendLine('</LanguageData>')

        [void]$writtenRel.Add($relKey)

        # 记录「本目录 -> 本次写出的键」，供第四步做同类型内的重复键判断
        $folderKey = $folder.ToLowerInvariant()
        if (-not $newKeysByFolder.ContainsKey($folderKey)) {
            $newKeysByFolder[$folderKey] = New-Object 'System.Collections.Generic.HashSet[string]'
        }
        foreach ($it in $items) { [void]$newKeysByFolder[$folderKey].Add($it.Key) }

        if (-not $WhatIf) {
            # 目标文件名现在可能带子目录（如 Anomaly\B.xml），要按它真实的父目录建，
            # 否则 WriteAllText 会因目录不存在而抛异常。
            $targetParent = Split-Path -Parent $targetFile
            if (-not (Test-Path -LiteralPath $targetParent)) {
                New-Item -ItemType Directory -Path $targetParent -Force | Out-Null
            }
            # 用带 BOM 的 UTF-8 写出：语言文件必须恰好 1 个 BOM
            [System.IO.File]::WriteAllText($targetFile, $sb.ToString(), $utf8WithBom)
        }

        $writtenFiles++
        $keyTotal += $items.Count
    }
}

# ============================================================================
# 第四步：报告
# ============================================================================

# 本次没扫到、但文件里还存在的键（Def 改名或删除后的遗留）
# 注意：$newKeySet 已在第三步之前建好，这里直接复用
$orphanKeys = @($existing.Keys | Where-Object { -not $newKeySet.Contains($_) })

# 既有文件里「本次没被覆盖、却和同目录新文件撞键」的那些：同一目录 = 同一 Def 类型
# = 同一个 DefInjectionPackage，游戏启动时会报 Duplicate def-injected translation key，
# 必须删除或归档。判重只在同目录内进行：跨类型的同名键各注入各的，不冲突。
$staleFiles = @()
foreach ($kv in $existingByFile.GetEnumerator()) {
    if ($writtenRel.Contains($kv.Key)) { continue }
    $seg = $kv.Key.Split('\')
    if ($seg.Count -lt 2) { continue }
    $folderKey = $seg[0]
    if (-not $newKeysByFolder.ContainsKey($folderKey)) { continue }
    $folderKeys = $newKeysByFolder[$folderKey]
    $clash = @($kv.Value | Where-Object { $folderKeys.Contains($_.Key) })
    if ($clash.Count -gt 0) {
        $staleFiles += [pscustomobject]@{ File = $kv.Key; ClashKeys = $clash.Count }
    }
}
$staleFiles = @($staleFiles | Sort-Object File)

Write-Host ''
Write-Host '==================== DefInjected 导出报告 ====================' -ForegroundColor Cyan
Write-Host ('  模式            : ' + $(if ($WhatIf) { 'WhatIf（只统计，不落盘）' } else { '写入' }))
Write-Host ('  Defs 根目录     : ' + $DefsRoot)
Write-Host ('  输出目录        : ' + $OutDir)
Write-Host ('  Def XML 文件数  : ' + $xmlFiles.Count)
Write-Host ('  含中文的翻译键  : ' + $records.Count)
Write-Host ('  涉及 Def 类型   : ' + @($records | Group-Object DefType).Count)
Write-Host ('  待写出的文件数  : ' + $writtenFiles)
Write-Host ('  保留已有英文    : ' + $keyKept)
Write-Host ('  需新翻译（占位）: ' + $keyPlaceholder)
Write-Host ('  保留人工补充键  : ' + $keyOrphanKept)
Write-Host ('  未匹配的旧键    : ' + $orphanKeys.Count)
Write-Host ''
Write-Host '  ---- 按 Def 类型统计（缺口从大到小）----' -ForegroundColor Cyan

$records | Group-Object DefType |
    Sort-Object Count -Descending |
    Select-Object -First 30 |
    ForEach-Object {
        Write-Host ('    ' + $_.Count.ToString().PadLeft(5) + '  ' + $_.Name)
    }

if ($staleFiles.Count -gt 0) {
    Write-Host ''
    Write-Host '  ---- 必须删除/归档的旧文件（与本次新键重复，游戏会报 Duplicate key）----' -ForegroundColor Red
    foreach ($s in $staleFiles) {
        Write-Host ('    ' + $s.File.PadRight(54) + $s.ClashKeys + ' 条重复键')
    }
}

if ($orphanKeys.Count -gt 0) {
    Write-Host ''
    Write-Host '  ---- 未匹配的旧键（前 20 条，Def 可能已改名/删除）----' -ForegroundColor Yellow
    $orphanKeys | Select-Object -First 20 | ForEach-Object { Write-Host ('    ' + $_) }
}

if ($WhatIf) {
    Write-Host ''
    Write-Host '  [WhatIf] 未写入任何文件。去掉 -WhatIf 即可落盘。' -ForegroundColor Yellow
}

# 可选：输出待翻译清单
if (-not [string]::IsNullOrWhiteSpace($ReportPath) -and -not $WhatIf) {
    $reportDir = Split-Path -Parent $ReportPath
    if (-not [string]::IsNullOrWhiteSpace($reportDir) -and -not (Test-Path -LiteralPath $reportDir)) {
        New-Item -ItemType Directory -Path $reportDir -Force | Out-Null
    }
    $records | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath $ReportPath -Encoding UTF8
    Write-Host ('  待翻译清单已写出: ' + $ReportPath) -ForegroundColor Green
}
