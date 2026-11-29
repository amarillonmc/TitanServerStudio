param([string]$ServerRoot=(Join-Path (Split-Path -Parent (Split-Path -Parent $PSScriptRoot)) 'TTBuild/runtime/server'))
$ErrorActionPreference='Stop'
$repo=Split-Path $PSScriptRoot -Parent
$base=[IO.Path]::GetFullPath([IO.Path]::GetTempPath())
$leaf='TitanStudioSections-'+[guid]::NewGuid().ToString('N')
$temp=[IO.Directory]::CreateDirectory((Join-Path $base $leaf)).FullName
$vs=Join-Path ([Environment]::GetFolderPath('ProgramFilesX86')) 'Microsoft Visual Studio/Installer/vswhere.exe'
$csc=& $vs -latest -requires Microsoft.Component.MSBuild -products '*' -find 'MSBuild/Current/Bin/Roslyn/csc.exe' | Select-Object -First 1
$refs=foreach($name in 'System','System.Core','System.Drawing','System.Windows.Forms','System.Xml','System.Xml.Linq','System.Data','System.Web.Extensions','System.Numerics'){"/reference:$name.dll"}
$resources=Get-ChildItem -LiteralPath (Join-Path $repo 'Catalog') -Filter '*.tsv' | ForEach-Object {'/resource:'+$_.FullName+',Catalog.'+$_.Name}
$sources=(Get-ChildItem -LiteralPath $repo -Filter '*.cs' -File).FullName
$exe=Join-Path $temp 'SectionVerify.exe'
& $csc /nologo /platform:x86 /langversion:7.3 /main:TitanServerStudio.SectionVerify "/out:$exe" $refs $resources $sources (Join-Path $PSScriptRoot 'TestDesktop.cs') (Join-Path $PSScriptRoot 'SectionVerify.cs')
if($LASTEXITCODE){throw 'Section regression build failed'}
& $exe (Resolve-Path -LiteralPath $ServerRoot).Path $temp
if($LASTEXITCODE){throw "Section regression failed. Fixture at $temp"}
if((Resolve-Path -LiteralPath $temp).Path -eq (Join-Path $base $leaf) -and $leaf -match '^TitanStudioSections-[0-9a-f]{32}$'){
    Remove-Item -LiteralPath $temp -Recurse -Force
}
