param([string]$ServerRoot,[string]$CastleRoot)
$ErrorActionPreference='Stop'
$repo=Split-Path $PSScriptRoot -Parent
$workspace=Split-Path $repo -Parent
if(!$ServerRoot){$ServerRoot=Join-Path $workspace 'TTBuild/runtime/server'}
if(!$CastleRoot){$CastleRoot=Join-Path $workspace 'GameServer/ServerConfigs'}
$tempRoot=[IO.Path]::GetFullPath([IO.Path]::GetTempPath())
$leaf='TitanStudio-core-'+[Guid]::NewGuid().ToString('N')
$temp=[IO.Directory]::CreateDirectory((Join-Path $tempRoot $leaf)).FullName
$finder=Join-Path ([Environment]::GetFolderPath('ProgramFilesX86')) 'Microsoft Visual Studio/Installer/vswhere.exe'
$csc=& $finder -latest -products '*' -requires Microsoft.Component.MSBuild -find 'MSBuild/Current/Bin/Roslyn/csc.exe' | Select-Object -First 1
$sources=foreach($n in 'UiText.cs','Profiles.cs','LiveGates.cs','Commands.cs','FileBatch.cs','Documents.cs','PackedSections.cs','SectionCatalog.cs','CoreSections.cs'){Join-Path $repo $n}
$resources=Get-ChildItem -LiteralPath (Join-Path $repo 'Catalog') -Filter '*.tsv' | ForEach-Object {'/resource:'+$_.FullName+',Catalog.'+$_.Name}
$exe=Join-Path $temp 'CoreVerify.exe'
& $csc /nologo /platform:x86 /langversion:7.3 /r:System.Windows.Forms.dll "/out:$exe" $resources $sources (Join-Path $PSScriptRoot 'CoreVerify.cs')
if($LASTEXITCODE){throw 'Core test compilation failed'}
& $exe (Resolve-Path $ServerRoot).Path (Resolve-Path $CastleRoot).Path $temp
if($LASTEXITCODE){throw "Core verification failed in $temp"}
if((Resolve-Path -LiteralPath $temp).Path -eq (Join-Path $tempRoot $leaf) -and $leaf -match '^TitanStudio-core-[0-9a-f]{32}$'){
    Remove-Item -Recurse -Force -LiteralPath $temp
}
