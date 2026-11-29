param([string]$MenuSource=(Join-Path (Split-Path -Parent (Split-Path -Parent $PSScriptRoot)) 'TTBuild/runtime/server/GameServer/GameServer.exe'))
$ErrorActionPreference='Stop'
$repo=Split-Path -Parent $PSScriptRoot
$base=[IO.Path]::GetFullPath([IO.Path]::GetTempPath())
$leaf='TitanLegacyGS-'+[guid]::NewGuid().ToString('N')
$temp=[IO.Directory]::CreateDirectory((Join-Path $base $leaf)).FullName
$menu=(Resolve-Path -LiteralPath $MenuSource).Path
$programs=[Environment]::GetFolderPath('ProgramFilesX86')
$vs=& (Join-Path $programs 'Microsoft Visual Studio/Installer/vswhere.exe') -latest -products '*' -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
Import-Module (Join-Path $vs 'Common7/Tools/Microsoft.VisualStudio.DevShell.dll')
Enter-VsDevShell -VsInstallPath $vs -Arch x86 -HostArch amd64 -SkipAutomaticLocation
$csc=Join-Path $vs 'MSBuild/Current/Bin/Roslyn/csc.exe'
$sources=foreach($name in 'UiText.cs','Profiles.cs','Documents.cs','PackedSections.cs','SectionCatalog.cs','CoreSections.cs','LiveGates.cs','Commands.cs','FileBatch.cs'){Join-Path $repo $name}
$resources=Get-ChildItem -LiteralPath (Join-Path $repo 'Catalog') -Filter '*.tsv' | ForEach-Object {'/resource:'+$_.FullName+',Catalog.'+$_.Name}
Push-Location -LiteralPath $temp
try {
    & cl.exe /nologo /EHsc /O2 /MT (Join-Path $PSScriptRoot 'LegacyGSWindow.cpp') /link /OUT:Fixture.exe user32.lib
    if($LASTEXITCODE){throw 'Native fixture compilation failed.'}
    & $csc /nologo /platform:x86 /langversion:7.3 /r:System.Windows.Forms.dll /out:LegacyVerify.exe $resources $sources (Join-Path $PSScriptRoot 'TestDesktop.cs') (Join-Path $PSScriptRoot 'LegacyGSVerify.cs')
    if($LASTEXITCODE){throw 'Dispatch verification compile failed.'}
    & ./LegacyVerify.exe $menu $temp
    if($LASTEXITCODE){throw "Dispatch verification failed. Fixture $temp"}
}finally{Pop-Location}
$resolved=(Resolve-Path -LiteralPath $temp).Path
if($resolved -eq (Join-Path $base $leaf) -and [IO.Path]::GetFileName($resolved) -match '^TitanLegacyGS-[0-9a-f]{32}$'){
    Remove-Item -LiteralPath $resolved -Recurse -Force
}
