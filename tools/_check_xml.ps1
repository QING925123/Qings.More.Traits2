$ErrorActionPreference = "Stop"
$root = "D:\Documents\trae_projects\青的更多特性【More Traits】"
$files = @(
  "$root\MoreTraits\1.7\Defs\HediffDefs\QING_DynamicTrigger.xml",
  "$root\MoreTraits\1.7\Defs\TraitDefs\Qing_Traits_R.xml",
  "$root\MoreTraits\1.7\Defs\ThoughtDefs\QING_Thoughts_Default.xml",
  "$root\MoreTraits\Languages\English\DefInjected\TraitDefs\Qing_Traits_R.xml",
  "$root\MoreTraits\Languages\English\DefInjected\HediffDefs\QING_DynamicTrigger.xml",
  "$root\MoreTraits\Languages\English\DefInjected\ThoughtDefs\QING_Thoughts_Default.xml"
)
foreach ($f in $files) {
  $bytes = [System.IO.File]::ReadAllBytes($f)
  $bom = ($bytes.Length -ge 3 -and $bytes[0] -eq 0xEF -and $bytes[1] -eq 0xBB -and $bytes[2] -eq 0xBF)
  $isLang = $f -like "*\Languages\*"
  $xmlOk = $true
  try { [xml]$null = Get-Content -LiteralPath $f -Raw -Encoding UTF8 } catch { $xmlOk = $_.Exception.Message }
  $rel = $f.Replace($root + "\", "")
  $expect = if ($isLang) { "BOM" } else { "NOBOM" }
  $actual = if ($bom) { "BOM" } else { "NOBOM" }
  $status = if ($actual -eq $expect) { "OK " } else { "BAD" }
  "{0} {1} xml={2} -> {3}" -f $status, $rel, $xmlOk, $actual
}
