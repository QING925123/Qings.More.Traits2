param([ValidateSet('Cold','Warm','Watch','Cyan','Invalid','Crystal','Stress','Batch','BatchFault')][string]$Mode='Cold',
    [string]$Game='D:\SteamLibrary\steamapps\common\RimWorld')
$ErrorActionPreference='Stop'
$local=Join-Path $PSScriptRoot '.local'
$root=Join-Path $local 'game'
$profilePath=Join-Path $local 'profile'
$target=Join-Path $root 'Mods\QING_ShaderLab'
if(Get-Process -Name RimWorld -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq (Join-Path $root 'RimWorld.exe') }){ throw '同一个实验副本已启动。' }
# 冷启动单独保存旧缓存，避免覆盖上一轮证据。
if($Mode -eq 'Cold' -and (Test-Path "$profilePath\ShaderCache")){
    Rename-Item -LiteralPath "$profilePath\ShaderCache" -NewName ("prior-"+[guid]::NewGuid().ToString('N'))
}
if(!(Test-Path "$root\RimWorld.exe")){
    New-Item -ItemType Directory -Force "$root\Data" | Out-Null
    Get-ChildItem -LiteralPath $Game -File | Copy-Item -Destination $root
    Copy-Item -LiteralPath "$Game\Data\Core" -Destination "$root\Data" -Recurse
    Copy-Item -LiteralPath "$Game\vulkan" -Destination $root -Recurse
}
foreach($name in 'Assembly-CSharp.dll','UnityStubs.dll','Waylith.dll','RimWorld.dll'){
    if((Get-FileHash "$root\$name").Hash -ne (Get-FileHash "$Game\$name").Hash){throw "实验副本与游戏不同步 $name"}
}
New-Item -ItemType Directory -Force "$target\1.7\Assemblies","$profilePath\Config" | Out-Null
Copy-Item -Path "$PSScriptRoot\QING_ShaderLab\*" -Destination $target -Recurse -Force
Copy-Item -LiteralPath "$PSScriptRoot\bin\Release\net10.0\QING_ShaderLab.dll" -Destination "$target\1.7\Assemblies" -Force
$utf8=[System.Text.UTF8Encoding]::new($false)
$ver=((Get-Content "$root\Version.txt" -First 1) -split ' ')[0]
[IO.File]::WriteAllText("$profilePath\Config\ModsConfig.xml","<ModsConfigData><version>$ver</version><activeMods><li>ludeon.rimworld</li><li>qing.shaderlab</li></activeMods></ModsConfigData>",$utf8)
[IO.File]::WriteAllText("$profilePath\Config\Prefs.xml",'<PrefsData><screenWidth>1280</screenWidth><screenHeight>800</screenHeight><fullscreen>false</fullscreen><volumeGame>0</volumeGame><volumeMusic>0</volumeMusic><runInBackground>true</runInBackground><automaticPauseMode>Never</automaticPauseMode></PrefsData>',$utf8)
$shader="$target\1.7\Shaders\Map\QING_LabProbe.frag.glsl"
$src=[IO.File]::ReadAllText($shader)
if($Mode -eq 'Cyan'){[IO.File]::WriteAllText($shader,$src.Replace('vec3(1.0, 0.0, 0.8)','vec3(0.0, 1.0, 1.0)'),$utf8)}
if($Mode -eq 'Invalid'){[IO.File]::WriteAllText($shader,$src.Replace('vec3 key =','vec3 key = QING_INVALID +'),$utf8)}
$dir=Join-Path $local ($Mode+'-'+(Get-Date -Format 'yyyyMMdd-HHmmss'))
New-Item -ItemType Directory -Path $dir|Out-Null
$captures=@('lab.txt','scene-60.png','scene-145.png','scene-360.png')
if($Mode -eq 'Crystal'){$captures=@('lab.txt')+@(0..119 | ForEach-Object { 'crystal-{0:D3}.png' -f $_ })}
if($Mode -eq 'Stress'){$captures=@('lab.txt','stress.csv','follow.csv')+@(0..5 | ForEach-Object { "follow-$_.png" })}
if($Mode -eq 'Batch'){$captures=@('lab.txt','batch.csv')+@(0..9 | ForEach-Object { "batch-$_.png" })}
if($Mode -eq 'BatchFault'){$captures=@('lab.txt','batch.failed','batch-0.png')}
foreach($name in $captures){
    if(Test-Path "$profilePath\$name"){Move-Item -LiteralPath "$profilePath\$name" -Destination "$dir\previous-$name"}
}
$options='-quicktest -QingShaderLab -NoCrashDialog -NoFileLog -Verbose "-savedatafolder='+$profilePath+'"'
if($Mode -eq 'Crystal'){$options+=' -QingCrystal'}
if($Mode -eq 'Stress'){$options+=' -QingStressShield'}
if($Mode -eq 'Watch'){$options+=' -WatchShaders';[IO.File]::WriteAllText("$profilePath\watch.flag",'local',$utf8)}
if($Mode -like 'Batch*'){$options+=' -QingBatch'}
if($Mode -eq 'BatchFault'){
    $options+=' -QingBatchFault'
    $bad="$target\1.7\Shaders\Map\QING_CrystalBatch.frag.glsl"
    $valid=[IO.File]::ReadAllText($bad)
    [IO.File]::WriteAllText($bad,$valid.Replace('float strength =','float strength = QING_INVALID +'),$utf8)
}
try {
$process=Start-Process -FilePath "$root\RimWorld.exe" -WorkingDirectory $root -ArgumentList $options -PassThru -WindowStyle Hidden -RedirectStandardOutput "$dir\out.log" -RedirectStandardError "$dir\err.log"
Write-Output "$Mode PID=$($process.Id) dir=$dir"
if($Mode -eq 'BatchFault'){
    # 仅在隔离实验中监视当前进程的专用日志。
    for($i=0;$i -lt 600 -and !$process.HasExited;$i++){
        if(Select-String -LiteralPath "$dir\out.log" -Pattern 'failed to warm.*QING_CrystalBatch|Failed to compile shader.*QING_CrystalBatch'){
            [IO.File]::WriteAllText("$profilePath\batch.failed",'compile',$utf8)
            break
        }
        Start-Sleep -Milliseconds 100
    }
}
if(!$process.WaitForExit(150000)){throw "实验进程未自动退出，检查 $dir"}
} finally {
    if($Mode -eq 'BatchFault'){[IO.File]::WriteAllText($bad,$valid,$utf8)}
}
foreach($name in $captures){
    if(Test-Path "$profilePath\$name"){Copy-Item -LiteralPath "$profilePath\$name" -Destination "$dir\$name"}
}
if(Test-Path "$dir\lab.txt"){Get-Content "$dir\lab.txt"}
[IO.File]::WriteAllText($shader,$src,$utf8)
if($Mode -eq 'Crystal'){
    if(!(Select-String -Path "$dir\lab.txt" -Pattern '275 crystal done') -or
        @(Get-ChildItem "$dir\crystal-*.png").Count -ne 120 -or
        (Select-String -Path "$dir\out.log" -Pattern 'Substituting magenta fallback|failed to warm.*QING_Crystal')){
        throw "水晶护盾采集或编译失败，请核对 $dir"
    }
} elseif($Mode -eq 'Stress'){
    if(!(Select-String -Path "$dir\lab.txt" -Pattern 'stress done') -or
        @(Get-ChildItem "$dir\follow-*.png").Count -ne 6 -or
        (Select-String -Path "$dir\out.log" -Pattern 'Substituting magenta fallback|failed to warm.*QING_Crystal')){
        throw "压测或跟随检查未完成，请核对 $dir"
    }
} elseif($Mode -eq 'Batch'){
    if(!(Select-String -Path "$dir\lab.txt" -Pattern 'batch done') -or
        @(Get-ChildItem "$dir\batch-*.png").Count -ne 10 -or
        (Select-String -Path "$dir\out.log" -Pattern 'Substituting magenta fallback|failed to warm.*QING_Crystal')){
        throw "合批或受击检查未通过，请核对 $dir"
    }
} elseif($Mode -eq 'BatchFault'){
    if(!(Test-Path "$dir\batch.failed") -or !(Test-Path "$dir\batch-0.png") -or
        !(Select-String -Path "$dir\lab.txt" -Pattern 'fallback done')){throw "故障注入未通过 $dir"}
} elseif($Mode -ne 'Invalid'){
    if(!(Test-Path "$dir\lab.txt") -or !(Select-String -Path "$dir\lab.txt" -Pattern '415 done') -or
        @(Get-ChildItem "$dir\scene-*.png").Count -ne 3){throw "实验未完成，请核对 $dir"}
}
Write-Output "请检查 $dir 下的截图与日志"
