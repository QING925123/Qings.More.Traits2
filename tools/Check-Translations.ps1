# Windows PowerShell 5.1，默认只检查当前工作树。
param(
    [string]$Query,
    [switch]$UpdateIndex,
    [switch]$Report,
    [switch]$Strict
)
$ErrorActionPreference = 'Stop'
try {
    if ($args.Count) { throw "未知参数 $args" }
    $python = (Get-Command python -CommandType Application -ErrorAction Stop | Select-Object -First 1).Source
    $options = @('-B', '-X', 'utf8', (Join-Path $PSScriptRoot 'Translations\audit.py'))
    if ($Query) { $options += @('--query', $Query) }
    if ($UpdateIndex) { $options += '--update-index' }
    if ($Report) { $options += '--report' }
    if ($Strict) { $options += '--strict' }
    & $python @options
    exit $LASTEXITCODE
} catch {
    [Console]::Error.WriteLine($_.Exception.Message)
    exit 2
}
