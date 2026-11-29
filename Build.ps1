param([switch]$Package,[switch]$BuildServers,[string]$NativeBin)
$ErrorActionPreference='Stop'
$vs=Join-Path ([Environment]::GetFolderPath('ProgramFilesX86')) 'Microsoft Visual Studio/Installer/vswhere.exe'
$msbuild=& $vs -latest -products '*' -requires Microsoft.Component.MSBuild -find 'MSBuild/Current/Bin/MSBuild.exe' | Select-Object -First 1
if(!$msbuild){throw '需要 Visual Studio Build Tools 和 .NET Framework 4.8 targeting pack'}
& $msbuild (Join-Path $PSScriptRoot 'TitanServerStudio.csproj') /nologo /v:minimal /p:Configuration=Release
if($LASTEXITCODE){exit $LASTEXITCODE}
if($BuildServers){
    & (Join-Path (Split-Path $PSScriptRoot -Parent) 'GameServer/Build.ps1') -Variant Both
}
if($Package){
    $release=[IO.Directory]::CreateDirectory((Join-Path $PSScriptRoot 'release')).FullName
    $exe=Join-Path $PSScriptRoot 'bin/Release/TitanServerStudio.exe'
    if(!$NativeBin){$NativeBin=Join-Path (Split-Path $PSScriptRoot -Parent) 'TTBuild/bin'}
    $staging=Join-Path $PSScriptRoot 'obj/Package'
    $standalone=[IO.Directory]::CreateDirectory((Join-Path $staging 'Standalone')).FullName
    $normal=[IO.Directory]::CreateDirectory((Join-Path $staging 'GameServer')).FullName
    $castle=[IO.Directory]::CreateDirectory((Join-Path $staging 'GameServerCS')).FullName
    $readme=Join-Path $PSScriptRoot 'README.md'
    $ini=Join-Path $PSScriptRoot 'TitanServerStudio.ini'
    $config=[IO.File]::ReadAllText($ini)
    function Write-Config($folder,$serverPath,$clientPath){
        $t=$config -replace '(?m)^ServerRoot=[^\r\n]*',('ServerRoot='+$serverPath) -replace '(?m)^ClientRoot=[^\r\n]*',('ClientRoot='+$clientPath)
        [IO.File]::WriteAllText((Join-Path $folder 'TitanServerStudio.ini'),$t,[Text.UTF8Encoding]::new($true))
    }
    Write-Config $standalone '' ''
    foreach($dir in $normal,$castle){Write-Config $dir '..' '..\..\client\Mu76573';Copy-Item -LiteralPath $exe -Destination $dir -Force}
    Copy-Item -LiteralPath (Join-Path $NativeBin 'GameServer.exe') -Destination $normal -Force
    Copy-Item -LiteralPath (Join-Path $NativeBin 'GameServerCS.exe') -Destination $castle -Force
    Compress-Archive -LiteralPath $exe,(Join-Path $standalone 'TitanServerStudio.ini'),$readme -DestinationPath (Join-Path $release 'TitanServerStudio-win32.zip') -CompressionLevel Optimal -Force
    Compress-Archive -LiteralPath $normal,$castle,$readme -DestinationPath (Join-Path $release 'TitanGameServer-Studio-win32.zip') -CompressionLevel Optimal -Force
    if(Test-Path -LiteralPath (Join-Path $release 'TitanServerStudio.exe') -PathType Leaf){
        Copy-Item -LiteralPath $exe,$readme -Destination $release -Force
    }
}
