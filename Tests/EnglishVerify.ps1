param([string]$RuntimeRoot=(Join-Path (Split-Path -Parent (Split-Path -Parent $PSScriptRoot)) 'TTBuild/runtime'))
$ErrorActionPreference='Stop'
$repo=Split-Path -Parent $PSScriptRoot
$base=[IO.Path]::GetFullPath([IO.Path]::GetTempPath())
$leaf='TitanStudio-English-'+[guid]::NewGuid().ToString('N')
$temp=[IO.Directory]::CreateDirectory((Join-Path $base $leaf)).FullName
$finder=Join-Path ([Environment]::GetFolderPath('ProgramFilesX86')) 'Microsoft Visual Studio/Installer/vswhere.exe'
$compiler=& $finder -latest -products '*' -requires Microsoft.Component.MSBuild -find 'MSBuild/Current/Bin/Roslyn/csc.exe' | Select-Object -First 1
if(!$compiler){throw 'MSBuild with the .NET Framework 4.8 targeting pack is required.'}
$refs=foreach($name in 'System','System.Core','System.Drawing','System.Windows.Forms','System.Xml','System.Xml.Linq','System.Data','System.Web.Extensions','System.Numerics'){"/reference:$name.dll"}
$resources=Get-ChildItem -LiteralPath (Join-Path $repo 'Catalog') -Filter '*.tsv' | ForEach-Object {'/resource:'+$_.FullName+',Catalog.'+$_.Name}
$sources=(Get-ChildItem -LiteralPath $repo -Filter '*.cs' -File).FullName
$exe=Join-Path $temp 'EnglishVerify.exe'
& $compiler /nologo /platform:x86 /langversion:7.3 /main:TitanServerStudio.EnglishVerify "/out:$exe" $refs $resources $sources (Join-Path $PSScriptRoot 'TestDesktop.cs') (Join-Path $PSScriptRoot 'EnglishVerify.cs')
if($LASTEXITCODE){throw "English UI test compile failed. Fixture: $temp"}
& $exe (Resolve-Path -LiteralPath $RuntimeRoot).Path $temp
if($LASTEXITCODE){throw "English UI test failed. Fixture: $temp"}
if((Resolve-Path -LiteralPath $temp).Path -eq (Join-Path $base $leaf) -and $leaf -match '^TitanStudio-English-[0-9a-f]{32}$'){
    Remove-Item -LiteralPath $temp -Recurse -Force
}
