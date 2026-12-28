# Windows PowerShell 5.1。调度与退出码由 Python 统一管理。
param(
    [string]$Mode = 'Full',
    [string[]]$Probe,
    [switch]$Strict,
    [string]$GameDataPath = 'D:\SteamLibrary\steamapps\common\RimWorld\Data'
)
$ErrorActionPreference = 'Stop'
try {
    if ($args.Count) { throw "未知参数 $args" }
    $python = (Get-Command python -CommandType Application -ErrorAction Stop | Select-Object -First 1).Source
    & $python -B -c "import sys; sys.exit(int(sys.version_info < (3, 10)))"
    if ($LASTEXITCODE -ne 0) { throw '需要 Python 3.10 或更高版本' }
    $entry = Join-Path $PSScriptRoot 'TraitAudit\run_regression.py'
    $options = @('-B', '-X', 'utf8', $entry, '--mode', $Mode, '--data', [IO.Path]::GetFullPath($GameDataPath))
    if ($Probe) { $options += @('--probe', ($Probe -join ',')) }
    if ($Strict) { $options += '--strict' }
    & $python @options
    exit $LASTEXITCODE
} catch {
    [Console]::Error.WriteLine($_.Exception.Message)
    exit 2
}
