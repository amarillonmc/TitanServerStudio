param([string]$BuildRoot,[string]$ServerRoot)
$ErrorActionPreference='Stop'
$repo=Split-Path $PSScriptRoot -Parent
$workspace=Split-Path $repo -Parent
if(!$BuildRoot){$BuildRoot=Join-Path $workspace 'TTBuild'}
if(!$ServerRoot){$ServerRoot=Join-Path $workspace 'GameServer/ServerConfigs'}
$src=Join-Path $workspace 'GameServer/Source'
$base=[IO.Path]::GetFullPath([IO.Path]::GetTempPath())
$leaf='TitanBotSections-'+[guid]::NewGuid().ToString('N')
$temp=[IO.Directory]::CreateDirectory((Join-Path $base $leaf)).FullName
$instance=[IO.Directory]::CreateDirectory((Join-Path $temp 'GameServer')).FullName
$vswhere=Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio/Installer/vswhere.exe'
$vs=& $vswhere -latest -products '*' -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 Microsoft.Component.MSBuild -property installationPath
$csc=Join-Path $vs 'MSBuild/Current/Bin/Roslyn/csc.exe'
$sources=(Get-ChildItem -LiteralPath $repo -Filter '*.cs').FullName
$resources=Get-ChildItem -LiteralPath (Join-Path $repo 'Catalog') -Filter '*.tsv' | ForEach-Object {'/resource:'+$_.FullName+',Catalog.'+$_.Name}
$fixture=Join-Path $temp 'Fixture.exe'
$references=@('System.Windows.Forms','System.Drawing','System.Data','System.Xml','System.Xml.Linq','System.Numerics','System.Web.Extensions') | ForEach-Object {"/r:$_.dll"}
& $csc /nologo /platform:x86 /langversion:7.3 /main:TitanServerStudio.BotSectionsVerify "/out:$fixture" $references $resources $sources (Join-Path $PSScriptRoot 'BotSectionsVerify.cs')
if($LASTEXITCODE){throw 'Could not build the Bot section fixture'}
& $fixture (Resolve-Path $ServerRoot).Path $temp
if($LASTEXITCODE){throw "Bot editor fixture failed. $temp"}

Import-Module (Join-Path $vs 'Common7/Tools/Microsoft.VisualStudio.DevShell.dll')
Enter-VsDevShell -VsInstallPath $vs -Arch x86 -HostArch amd64 -SkipAutomaticLocation
foreach($variant in 'Normal','Castle'){
    $castle=[int]($variant -eq 'Castle')
    $probe=Join-Path $temp ($variant+'.obj')
    $exe=Join-Path $temp ($variant+'.exe')
    & cl.exe /nologo /c /EHsc /MT /DWIN32 /DNDEBUG /D_WINDOWS /DCURL_STATICLIB /D_MBCS "/DGS_CASTLE=$castle" "/I$src" "/Fo$probe" (Join-Path $PSScriptRoot 'BotSectionsNative.cpp')
    if($LASTEXITCODE){throw "Could not compile the $variant probe"}
    $objects=(Get-ChildItem -LiteralPath (Join-Path $BuildRoot "work/gs/obj/$variant") -Filter '*.obj').FullName
    $rsp=Join-Path $temp 'link.rsp'
    $argsList=@('/nologo','/subsystem:console','/machine:x86','/incremental:no',('/OUT:"'+$exe+'"'),('"'+$probe+'"'))+@($objects|ForEach-Object{'"'+$_+'"'})
    [IO.File]::WriteAllLines($rsp,$argsList,[Text.Encoding]::Default)
    Push-Location -LiteralPath $src
    try{& link.exe ("@"+$rsp);if($LASTEXITCODE){throw "Could not link the $variant reader probe"}}
    finally{Pop-Location}
    $log=Join-Path $temp ($variant+'.log')
    $errors=Join-Path $temp ($variant+'.err')
    $proc=Start-Process -FilePath $exe -WorkingDirectory $instance -WindowStyle Hidden -PassThru -RedirectStandardOutput $log -RedirectStandardError $errors
    if(!$proc.WaitForExit(25000)){Stop-Process -Id $proc.Id;throw "$variant reader timed out. $temp"}
    Get-Content -LiteralPath $log,$errors
    if($proc.ExitCode){throw "$variant reader failed. $temp"}
}
$resolved=(Resolve-Path -LiteralPath $temp).Path
if($resolved -eq (Join-Path $base $leaf) -and [IO.Path]::GetFileName($resolved) -match '^TitanBotSections-[0-9a-f]{32}$'){
    Remove-Item -LiteralPath $resolved -Recurse -Force
}
