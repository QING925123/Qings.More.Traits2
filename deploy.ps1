# 青的更多特性 自动化编译部署脚本 - Debug版本

# 设置控制台输出编码为 UTF-8 以解决乱码问题
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8

$devPath = "$PSScriptRoot"
$modPath = "D:\SteamLibrary\steamapps\common\RimWorld\Mods\MoreTraits"
$storytellerModPath = "D:\SteamLibrary\steamapps\common\RimWorld\Mods\QING_QingMingStoryteller"

Write-Host "======= 开始构建项目（Debug版本） =======" -ForegroundColor Cyan

# 1. 执行主项目Debug版本编译
Write-Host "编译主项目（Debug）..." -ForegroundColor Gray
dotnet build "$devPath\source\QING_Traits.csproj" -c Debug

if ($LASTEXITCODE -ne 0) {
    Write-Host "主项目编译失败，请检查代码错误！" -ForegroundColor Red
    exit
}

Write-Host "主项目编译成功" -ForegroundColor Green

# 2. 执行叙事者项目Debug版本编译
Write-Host "编译叙事者项目（Debug）..." -ForegroundColor Gray
dotnet build "$devPath\sourceStoryteller\QING_QingMingStoryteller.csproj" -c Debug

if ($LASTEXITCODE -ne 0) {
    Write-Host "叙事者项目编译失败，请检查代码错误！" -ForegroundColor Red
    exit
}

Write-Host "叙事者项目编译成功" -ForegroundColor Green

Write-Host "编译成功，同步文件..." -ForegroundColor Green

# 0. 清除 XML 文件的 UTF-8 BOM（RimWorld 不接受 BOM），但保留语言文件的 BOM
Write-Host "清除 XML 文件 BOM（保留语言文件）..." -ForegroundColor Gray
$xmlFiles = Get-ChildItem "$devPath\MoreTraits" -Filter "*.xml" -Recurse
foreach ($file in $xmlFiles) {
    if ($file.FullName -match "Languages") {
        continue
    }
    $bytes = [System.IO.File]::ReadAllBytes($file.FullName)
    if ($bytes.Length -ge 3 -and $bytes[0] -eq 0xEF -and $bytes[1] -eq 0xBB -and $bytes[2] -eq 0xBF) {
        $newBytes = $bytes[3..($bytes.Length - 1)]
        [System.IO.File]::WriteAllBytes($file.FullName, $newBytes)
        Write-Host "  BOM已移除: $($file.Name)" -ForegroundColor DarkGray
    }
}

# 0.1 确保语言文件有 UTF-8 BOM（环世界需要）
Write-Host "确保语言文件有 BOM..." -ForegroundColor Gray
$langFiles = Get-ChildItem "$devPath\MoreTraits" -Filter "*.xml" -Recurse | Where-Object { $_.FullName -match "Languages" }
$utf8NoBom = New-Object System.Text.UTF8Encoding $false
$utf8WithBom = New-Object System.Text.UTF8Encoding $true
foreach ($lFile in $langFiles) {
    $bytes = [System.IO.File]::ReadAllBytes($lFile.FullName)
    if ($bytes.Length -ge 3 -and $bytes[0] -eq 0xEF -and $bytes[1] -eq 0xBB -and $bytes[2] -eq 0xBF) {
        continue
    }
    $content = [System.IO.File]::ReadAllText($lFile.FullName, $utf8NoBom)
    [System.IO.File]::WriteAllText($lFile.FullName, $content, $utf8WithBom)
}

# 3. 确保目标 Assemblies 目录存在并复制主项目编译好的 DLL
$dllSource = "$devPath\source\bin\Debug\QING_Traits.dll"
$dllDest = "$devPath\MoreTraits\1.6\Assemblies"
if (-not (Test-Path $dllDest)) {
    New-Item -ItemType Directory -Path $dllDest -Force | Out-Null
}
Copy-Item -Path $dllSource -Destination "$dllDest\QING_Traits.dll" -Force
Write-Host "  ✓ 已同步主项目 DLL 到 $dllDest" -ForegroundColor Gray

# 4. 确保叙事者项目目标 Assemblies 目录存在并复制编译好的 DLL
$storytellerDllSource = "$devPath\sourceStoryteller\bin\Debug\QING_Storytellers.dll"
$storytellerDllDest = "$devPath\QING_QingMingStoryteller\1.6\Assemblies"
if (-not (Test-Path $storytellerDllDest)) {
    New-Item -ItemType Directory -Path $storytellerDllDest -Force | Out-Null
}
Copy-Item -Path $storytellerDllSource -Destination "$storytellerDllDest\QING_Storytellers.dll" -Force
Write-Host "  ✓ 已同步叙事者项目 DLL 到 $storytellerDllDest" -ForegroundColor Gray

# 5. 将 MoreTraits 文件夹复制到 Steam Mods 目录，全部替换
Write-Host "正在复制 MoreTraits 到 Steam Mods 目录..." -ForegroundColor Gray

if (-not (Test-Path $modPath)) {
    New-Item -ItemType Directory -Path $modPath -Force | Out-Null
}

# 使用 robocopy 进行镜像复制（全部替换）
$cmdArgs = "/c robocopy `"$devPath\MoreTraits`" `"$modPath`" /MIR /MT:8 /R:3 /W:5 /NDL /NFL /NJH"
$process = Start-Process -FilePath "cmd.exe" -ArgumentList $cmdArgs -Wait -NoNewWindow -PassThru

if ($process.ExitCode -lt 8) {
    Write-Host "  ✓ 完成: 已复制 MoreTraits 到 $modPath" -ForegroundColor Green
} else {
    Write-Host "  ⚠ 警告: MoreTraits 复制可能未完全成功，退出码: $($process.ExitCode)" -ForegroundColor Yellow
}

# 6. 将 QING_QingMingStoryteller 文件夹复制到 Steam Mods 目录，全部替换
Write-Host "正在复制 QING_QingMingStoryteller 到 Steam Mods 目录..." -ForegroundColor Gray

if (-not (Test-Path $storytellerModPath)) {
    New-Item -ItemType Directory -Path $storytellerModPath -Force | Out-Null
}

# 使用 robocopy 进行镜像复制（全部替换）
$cmdArgs = "/c robocopy `"$devPath\QING_QingMingStoryteller`" `"$storytellerModPath`" /MIR /MT:8 /R:3 /W:5 /NDL /NFL /NJH"
$process = Start-Process -FilePath "cmd.exe" -ArgumentList $cmdArgs -Wait -NoNewWindow -PassThru

if ($process.ExitCode -lt 8) {
    Write-Host "  ✓ 完成: 已复制 QING_QingMingStoryteller 到 $storytellerModPath" -ForegroundColor Green
} else {
    Write-Host "  ⚠ 警告: QING_QingMingStoryteller 复制可能未完全成功，退出码: $($process.ExitCode)" -ForegroundColor Yellow
}

# 7. 确保游戏目录中的语言文件夹名为 Keyed（大写K）
Write-Host "检查语言目录名..." -ForegroundColor Gray
$langDirs = Get-ChildItem "$modPath" -Directory -Recurse | Where-Object { $_.Name -eq "keyed" }
foreach ($dir in $langDirs) {
    $tempName = "keyed_temp_" + [guid]::NewGuid().ToString("N").Substring(0,8)
    Rename-Item -Path $dir.FullName -NewName $tempName
    Rename-Item -Path (Join-Path $dir.Parent.FullName $tempName) -NewName "Keyed"
    Write-Host "  已重命名: keyed -> Keyed" -ForegroundColor DarkGray
}

Write-Host "======= 部署完成！请重启游戏查看效果 =======" -ForegroundColor Cyan
