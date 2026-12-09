# Temporary: unique QING_Traits types referenced from XML Class= attributes. ASCII only.
$ErrorActionPreference = 'Stop'
$root = Join-Path (Split-Path $PSScriptRoot -Parent) 'MoreTraits\1.7'
$files = Get-ChildItem -LiteralPath $root -Recurse -Filter *.xml -File
$re = 'Class="(QING_Traits\.[A-Za-z0-9_\.\+]+)"'
$set = New-Object 'System.Collections.Generic.HashSet[string]'
$hits = 0
foreach ($f in $files) {
  $txt = [System.IO.File]::ReadAllText($f.FullName, [System.Text.Encoding]::UTF8)
  foreach ($m in [regex]::Matches($txt, $re)) {
    $hits++
    [void]$set.Add($m.Groups[1].Value)
  }
}
'xmlClassHits={0} uniqueTypes={1}' -f $hits, $set.Count
$set | Sort-Object
