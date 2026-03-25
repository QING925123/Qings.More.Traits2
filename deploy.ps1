# 青的更多特性 自动化编译部署脚本

# 设置控制台输出编码为 UTF-8 以解决乱码问题
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8

$devPath = "$PSScriptRoot"
# 请根据你的实际路径修改 modPath
$modPath = "H:\SteamLibrary\steamapps\common\RimWorld\Mods\MoreTraits"

Write-Host "======= 开始构建项目 =======" -ForegroundColor Cyan

# 1. 执行编译
Write-Host "编译主项目..." -ForegroundColor Gray
dotnet build "$devPath\source\QING_Traits.csproj" -c Release

if ($LASTEXITCODE -ne 0) {
    Write-Host "编译失败，请检查代码错误！" -ForegroundColor Red
    exit
}

Write-Host "编译成功，同步文件..." -ForegroundColor Green

# 确保目标 Assemblies 目录存在并复制编译好的 DLL
$dllSource = "$devPath\source\bin\Release\QING_Traits.dll"
$dllDest = "$devPath\MoreTraits\1.6\Assemblies"
if (-not (Test-Path $dllDest)) {
    New-Item -ItemType Directory -Path $dllDest -Force | Out-Null
}
Copy-Item -Path $dllSource -Destination "$dllDest\QING_Traits.dll" -Force
Write-Host "  已同步 DLL 到 $dllDest" -ForegroundColor Gray

# 2. 定义需要从 mods 目录同步的项目列表
$items = @("1.4", "1.5", "1.6", "About", "Textures")

# 3. 循环同步 mods 目录下的内容
foreach ($item in $items) {
    $src = Join-Path "$devPath\MoreTraits" $item
    $dest = Join-Path $modPath $item

    if (Test-Path $src) {
        Write-Host "正在同步: $item" -ForegroundColor Gray

        if (Test-Path $src -PathType Container) {
            if (-not (Test-Path $dest)) {
                New-Item -ItemType Directory -Path $dest -Force | Out-Null
            }
            Copy-Item -Path "$src\*" -Destination $dest -Recurse -Force
        } else {
            $parentDir = Split-Path $dest
            if (-not (Test-Path $parentDir)) {
                New-Item -ItemType Directory -Path $parentDir -Force | Out-Null
            }
            Copy-Item -Path $src -Destination $dest -Force
        }
        Write-Host "  ✓ 完成: $item" -ForegroundColor Green
    }
}

# 4. 同步根目录的 LoadFolders.xml
if (Test-Path "$devPath\MoreTraits\LoadFolders.xml") {
    Copy-Item -Path "$devPath\MoreTraits\LoadFolders.xml" -Destination "$modPath\LoadFolders.xml" -Force
    Write-Host "  ✓ 完成: LoadFolders.xml" -ForegroundColor Green
}

# 5. 复制 mods 文件夹到 D 盘 Steam 目录
$dSteamModPath = "D:\SteamLibrary\steamapps\common\RimWorld\Mods\MoreTraits"
Write-Host "正在复制 mods 到 D 盘 Steam 目录..." -ForegroundColor Gray

if (-not (Test-Path $dSteamModPath)) {
    New-Item -ItemType Directory -Path $dSteamModPath -Force | Out-Null
}

# 使用 cmd /c 执行 robocopy 进行复制
$cmdArgs = "/c robocopy `"$devPath\MoreTraits`" `"$dSteamModPath`" /MIR /MT:8 /R:3 /W:5 /NDL /NFL /NJH"
$process = Start-Process -FilePath "cmd.exe" -ArgumentList $cmdArgs -Wait -NoNewWindow -PassThru

if ($process.ExitCode -lt 8) {
    Write-Host "  ✓ 完成: 已复制到 $dSteamModPath" -ForegroundColor Green
} else {
    Write-Host "  ⚠ 警告: 复制可能未完全成功，退出码: $($process.ExitCode)" -ForegroundColor Yellow
}

Write-Host "======= 部署完成！请重启游戏查看效果 =======" -ForegroundColor Cyan
