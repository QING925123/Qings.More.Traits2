# Temporary accessibility census. ASCII only.
$ErrorActionPreference = 'Stop'
$root = Join-Path (Split-Path $PSScriptRoot -Parent) 'source'
$pubRe = '^\s*public\s+((abstract|sealed|static|partial|readonly|unsafe|new)\s+)*(class|struct|interface|enum|record|delegate)(\s|<)'
$anyRe = '^\s*(public|internal|protected|private)?\s*((abstract|sealed|static|partial|readonly|unsafe|new)\s+)*(class|struct|interface|enum|record|delegate)(\s|<)'
$dirs = Get-ChildItem -LiteralPath $root -Directory | Where-Object { $_.Name -match '^\d' } | Sort-Object Name
$grandFiles = 0; $grandDecls = 0; $grandPub = 0
foreach ($d in $dirs) {
  $files = Get-ChildItem -LiteralPath $d.FullName -Recurse -Filter *.cs -File
  $pub = 0; $all = 0; $pubFiles = @{}
  $rows = New-Object System.Collections.Generic.List[string]
  foreach ($f in $files) {
    $fp = 0; $fa = 0
    foreach ($line in [System.IO.File]::ReadAllLines($f.FullName, [System.Text.Encoding]::UTF8)) {
      if ($line -match $anyRe) { $fa++; if ($line -match $pubRe) { $fp++ } }
    }
    if ($fp -gt 0) { $pubFiles[$f.FullName] = $fp; $rows.Add(('{0},{1}' -f $fp, $f.FullName)) }
    $pub += $fp; $all += $fa
  }
  '{0} | files={1} | decls={2} | public={3} | filesWithPublic={4}' -f $d.Name, $files.Count, $all, $pub, $pubFiles.Count
  $grandFiles += $files.Count; $grandDecls += $all; $grandPub += $pub
  $rows | Sort-Object { [int]($_.Split(',')[0]) } -Descending | Select-Object -First 12 | ForEach-Object { '    ' + $_ }
}
'TOTAL | files={0} | decls={1} | public={2}' -f $grandFiles, $grandDecls, $grandPub
