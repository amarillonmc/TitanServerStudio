param([string]$ServerRoot=(Join-Path (Split-Path -Parent (Split-Path -Parent $PSScriptRoot)) 'TTBuild/runtime/server'))
$ErrorActionPreference='Stop'
$repo=Split-Path -Parent $PSScriptRoot
$base=[IO.Path]::GetFullPath([IO.Path]::GetTempPath())
$leaf='TitanMapVerify-'+[guid]::NewGuid().ToString('N')
$temp=[IO.Directory]::CreateDirectory((Join-Path $base $leaf)).FullName
$programs=[Environment]::GetFolderPath('ProgramFilesX86')
$vs=& (Join-Path $programs 'Microsoft Visual Studio/Installer/vswhere.exe') -latest -products '*' -requires Microsoft.Component.MSBuild -property installationPath
$csc=Join-Path $vs 'MSBuild/Current/Bin/Roslyn/csc.exe'
$sources=foreach($name in 'UiText.cs','Profiles.cs','LiveGates.cs','Documents.cs','PackedSections.cs','SectionCatalog.cs','CoreSections.cs','Commands.cs','FileBatch.cs','MapPicker.cs'){Join-Path $repo $name}
$resources=Get-ChildItem -LiteralPath (Join-Path $repo 'Catalog') -Filter '*.tsv' | ForEach-Object {'/resource:'+$_.FullName+',Catalog.'+$_.Name}
$exe=Join-Path $temp 'MapVerify.exe'
& $csc /nologo /platform:x86 /langversion:7.3 /r:System.Windows.Forms.dll /r:System.Drawing.dll "/out:$exe" $resources $sources (Join-Path $PSScriptRoot 'TestDesktop.cs') (Join-Path $PSScriptRoot 'MapVerify.cs')
if($LASTEXITCODE){throw 'Map verification compile failed.'}
& $exe (Resolve-Path -LiteralPath $ServerRoot).Path $temp
if($LASTEXITCODE){throw "Map verification failed. Fixture $temp"}
$resolved=(Resolve-Path -LiteralPath $temp).Path
if($resolved -eq (Join-Path $base $leaf) -and [IO.Path]::GetFileName($resolved) -match '^TitanMapVerify-[0-9a-f]{32}$'){
    Remove-Item -LiteralPath $resolved -Recurse -Force
}
