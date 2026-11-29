param([string]$BuildRoot=(Join-Path (Split-Path -Parent (Split-Path -Parent $PSScriptRoot)) 'TTBuild'),
      [ValidateSet('Normal','Castle','Both')][string]$Variant='Both')
$ErrorActionPreference='Stop'
$build=(Resolve-Path -LiteralPath $BuildRoot).Path
$src=Join-Path (Split-Path $build -Parent) 'GameServer/Source'
$vs=& (Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio/Installer/vswhere.exe') -latest -products '*' -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
Import-Module (Join-Path $vs 'Common7/Tools/Microsoft.VisualStudio.DevShell.dll')
Enter-VsDevShell -VsInstallPath $vs -Arch x86 -HostArch amd64 -SkipAutomaticLocation
$base=[IO.Path]::GetFullPath([IO.Path]::GetTempPath())
$leaf='TitanShopNative-'+[guid]::NewGuid().ToString('N')
$tmp=[IO.Directory]::CreateDirectory((Join-Path $base $leaf)).FullName
$modes=if($Variant -eq 'Both'){'Normal','Castle'}else{$Variant}
foreach($mode in $modes){
    $test=Join-Path $tmp $mode
    foreach($d in 'GameServer','Data/Shops','Data/EventItemBags','SCFData/PointsShops'){[void][IO.Directory]::CreateDirectory((Join-Path $test $d))}
    $inst=Join-Path $test 'GameServer'
    $real=Join-Path $build 'runtime/server/GameServer'
    foreach($entry in @(@('Data01','items.txt'),@('Data44','enc.dat'))){
        $line=Get-Content (Join-Path $real 'SCF_Connect.ini') | Where-Object { $_ -match ('^'+$entry[0]+'\s*=') } | Select-Object -First 1
        Copy-Item -LiteralPath (Join-Path $real $line.Split('=')[1].Trim()) -Destination (Join-Path $inst $entry[1])
    }
    $probe=Join-Path $test 'probe.obj'
    $exe=Join-Path $test 'Probe.exe'
    $castle=[int]($mode -eq 'Castle')
    & cl.exe /nologo /c /EHsc /MT /DWIN32 /DNDEBUG /D_WINDOWS /DCURL_STATICLIB /D_MBCS "/DGS_CASTLE=$castle" "/I$src" "/Fo$probe" (Join-Path $PSScriptRoot 'ShopNative.cpp')
    if($LASTEXITCODE){throw "$mode probe compilation failed"}
    $objs=(Get-ChildItem -LiteralPath (Join-Path $build "work/gs/obj/$mode") -Filter '*.obj').FullName
    $rsp=Join-Path $test 'link.rsp'
    $argsList=@('/nologo','/subsystem:console','/machine:x86','/incremental:no',('/OUT:"'+$exe+'"'),('"'+$probe+'"'))+@($objs|ForEach-Object{'"'+$_+'"'})
    [IO.File]::WriteAllLines($rsp,$argsList,[Text.Encoding]::Default)
    Push-Location -LiteralPath $src
    try{& link.exe ("@"+$rsp);if($LASTEXITCODE){throw "$mode probe link failed"}}
    finally{Pop-Location}
    $p=Start-Process -FilePath $exe -WorkingDirectory $inst -WindowStyle Hidden -PassThru -RedirectStandardOutput ($test+'/out.txt') -RedirectStandardError ($test+'/err.txt')
    if(!$p.WaitForExit(20000)){Stop-Process -Id $p.Id;throw "$mode probe timed out. $test"}
    Get-Content ($test+'/out.txt'),($test+'/err.txt')
    if($p.ExitCode){throw "$mode probe failed ($($p.ExitCode)). $test"}
}
$resolved=(Resolve-Path -LiteralPath $tmp).Path
if($resolved -eq (Join-Path $base $leaf) -and [IO.Path]::GetFileName($resolved) -match '^TitanShopNative-[0-9a-f]{32}$'){
    Remove-Item -LiteralPath $resolved -Recurse -Force
}
