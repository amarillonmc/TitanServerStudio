param([string]$ServerRoot=(Join-Path (Split-Path -Parent (Split-Path -Parent $PSScriptRoot)) 'TTBuild/runtime/server'))
$ErrorActionPreference='Stop'
$repo=Split-Path -Parent $PSScriptRoot
$base=[IO.Path]::GetFullPath([IO.Path]::GetTempPath())
$leaf='TitanScfSections-'+[guid]::NewGuid().ToString('N')
$temp=[IO.Directory]::CreateDirectory((Join-Path $base $leaf)).FullName
$finder=Join-Path ([Environment]::GetFolderPath('ProgramFilesX86')) 'Microsoft Visual Studio/Installer/vswhere.exe'
$csc=& $finder -latest -products '*' -requires Microsoft.Component.MSBuild -find 'MSBuild/Current/Bin/Roslyn/csc.exe' | Select-Object -First 1
$exe=Join-Path $temp 'ScfSectionsVerify.exe'
$refs=foreach($name in 'System','System.Core','System.Drawing','System.Windows.Forms','System.Xml','System.Xml.Linq','System.Data','System.Web.Extensions','System.Numerics'){"/reference:$name.dll"}
$res=Get-ChildItem -LiteralPath (Join-Path $repo 'Catalog') -Filter '*.tsv' | ForEach-Object {'/resource:'+$_.FullName+',Catalog.'+$_.Name}
$src=Get-ChildItem -LiteralPath $repo -Filter '*.cs' | Select-Object -ExpandProperty FullName
& $csc /nologo /platform:x86 /langversion:7.3 /main:TitanServerStudio.ScfSectionsVerify "/out:$exe" $refs $res $src (Join-Path $PSScriptRoot 'ScfSectionsVerify.cs')
if($LASTEXITCODE){throw 'SCF section verification did not compile.'}
& $exe (Resolve-Path -LiteralPath $ServerRoot).Path $temp
if($LASTEXITCODE){throw "SCF section verification failed in $temp"}
$resolved=(Resolve-Path -LiteralPath $temp).Path
if($resolved -eq (Join-Path $base $leaf) -and $leaf -match '^TitanScfSections-[0-9a-f]{32}$'){
    Remove-Item -LiteralPath $resolved -Recurse -Force
}
