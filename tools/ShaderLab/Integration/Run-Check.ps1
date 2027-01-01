param([switch]$Broken,[string]$Game='D:\SteamLibrary\steamapps\common\RimWorld')
$repo=(Resolve-Path "$PSScriptRoot\..\..\..").Path
$Mode=if($Broken){'Broken'}else{'Normal'}
$ErrorActionPreference='Stop'
$local=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\.local'))
$root=Join-Path $local 'production-game'
$target=Join-Path $root 'Mods\QING_ShieldCheck'
if(Get-Process -Name RimWorld -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq (Join-Path $root 'RimWorld.exe') }){ throw '同一个实验副本已启动。' }
if(!(Test-Path "$root\RimWorld.exe")){
    New-Item -ItemType Directory -Force "$root\Data" | Out-Null
    Get-ChildItem -LiteralPath $Game -File | Copy-Item -Destination $root
    Copy-Item -LiteralPath "$Game\Data\Core" -Destination "$root\Data" -Recurse
    Copy-Item -LiteralPath "$Game\vulkan" -Destination $root -Recurse
}
foreach($name in 'Assembly-CSharp.dll','UnityStubs.dll','Waylith.dll','RimWorld.dll'){
    if((Get-FileHash "$root\$name").Hash -ne (Get-FileHash "$Game\$name").Hash){throw "实验副本与游戏不同步 $name"}
}

$utf8=[Text.UTF8Encoding]::new($false)
$dir=Join-Path $local ($Mode+'-'+(Get-Date -Format 'yyyyMMdd-HHmmss'))
$profilePath=Join-Path $dir 'profile'
$mod=Join-Path $root 'Mods\MoreTraits'
New-Item -ItemType Directory -Force "$target\About","$target\1.7\Assemblies","$profilePath\Config",$mod | Out-Null
if(!(Test-Path "$root\Data\Biotech")){Copy-Item "$Game\Data\Biotech" "$root\Data" -Recurse}
foreach($name in 'About','Languages','Textures','Sounds','BookContents','1.7','LoadFolders.xml'){
    Copy-Item -LiteralPath "$repo\MoreTraits\$name" -Destination $mod -Force -Recurse
}
Copy-Item "$repo\source\bin\Release\QING_Traits.dll" "$mod\1.7\Assemblies" -Force
Copy-Item "$PSScriptRoot\bin\Release\net10.0\QING_ShieldCheck.dll" "$target\1.7\Assemblies" -Force
[IO.File]::WriteAllText("$target\About\About.xml",'<ModMetaData><name>Shield Check</name><author>Qing</author><packageId>local.qingshieldcheck</packageId><supportedVersions><li>1.7</li></supportedVersions><description>Local check</description></ModMetaData>',$utf8)
$ver=(Get-Content "$root\Version.txt" -First 1)
[IO.File]::WriteAllText("$profilePath\Config\ModsConfig.xml","<ModsConfigData><version>$ver</version><activeMods><li>brrainz.harmony</li><li>ludeon.rimworld</li><li>ludeon.rimworld.biotech</li><li>qing.more.traits2</li><li>local.qingshieldcheck</li></activeMods><knownExpansions><li>ludeon.rimworld.biotech</li></knownExpansions></ModsConfigData>",$utf8)
[IO.File]::WriteAllText("$profilePath\Config\Prefs.xml",'<PrefsData><screenWidth>1280</screenWidth><screenHeight>800</screenHeight><fullscreen>false</fullscreen><volumeGame>0</volumeGame><volumeMusic>0</volumeMusic><runInBackground>true</runInBackground><automaticPauseMode>Never</automaticPauseMode></PrefsData>',$utf8)
$shader="$mod\1.7\Shaders\Map\QING_FxCrystalShield.frag.glsl"
$valid=[IO.File]::ReadAllText($shader)
$options='-quicktest -QingShieldCheck -NoCrashDialog -NoFileLog -Verbose "-savedatafolder='+$profilePath+'"'
try {
    if($Broken){
        [IO.File]::WriteAllText($shader,$valid.Replace('float strength =','float strength = QING_BAD +'),$utf8)
        $options+=' -QingBroken'
    }
    $process=Start-Process -FilePath "$root\RimWorld.exe" -WorkingDirectory $root -ArgumentList $options -PassThru -WindowStyle Hidden -RedirectStandardOutput "$dir\out.log" -RedirectStandardError "$dir\err.log"
    Write-Output "$Mode PID=$($process.Id) dir=$dir"
    if(!$process.WaitForExit(150000)){
        if($process.Path -eq (Join-Path $root 'RimWorld.exe')){Stop-Process -InputObject $process}
        throw "实验副本超时，请检查 $dir"
    }
} finally {
    if($Broken){[IO.File]::WriteAllText($shader,$valid,$utf8)}
}
Get-Content "$profilePath\check.txt"
if(!(Select-String -Path "$profilePath\check.txt" -Pattern ' done$') -or (Select-String -Path "$dir\out.log" -Pattern 'Substituting magenta fallback')){throw "检查失败 $dir"}
