param(
    [string] $NativeSource,
    [string] $NormalServer,
    [string] $CastleServer,
    [string] $StudioAssembly
)
$ErrorActionPreference = 'Stop'
$repo = Split-Path $PSScriptRoot -Parent
$workspace = Split-Path $repo -Parent
if (!$NativeSource) { $NativeSource = Join-Path $workspace 'GameServer/Source' }
if (!$NormalServer) { $NormalServer = Join-Path $workspace 'TTBuild/bin/GameServer.exe' }
if (!$CastleServer) { $CastleServer = Join-Path $workspace 'TTBuild/bin/GameServerCS.exe' }
if (!$StudioAssembly) { $StudioAssembly = Join-Path $repo 'bin/Release/TitanServerStudio.exe' }
$studio = (Resolve-Path -LiteralPath $StudioAssembly).Path
$normal = (Resolve-Path -LiteralPath $NormalServer).Path
$castle = (Resolve-Path -LiteralPath $CastleServer).Path
$src = (Resolve-Path -LiteralPath $NativeSource).Path
$fixture = Join-Path $PSScriptRoot 'GSHost'
$vs = & (Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio/Installer/vswhere.exe') -latest -products '*' -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
Import-Module (Join-Path $vs 'Common7/Tools/Microsoft.VisualStudio.DevShell.dll')
Enter-VsDevShell -VsInstallPath $vs -Arch x86 -HostArch amd64 -SkipAutomaticLocation
$compiler = Join-Path $vs 'MSBuild/Current/Bin/Roslyn/csc.exe'
$base = [IO.Path]::GetFullPath([IO.Path]::GetTempPath())
$leaf = 'TitanStudio-host-' + [guid]::NewGuid().ToString('N')
$temp = [IO.Directory]::CreateDirectory((Join-Path $base $leaf)).FullName
Push-Location -LiteralPath $temp
try {
    foreach ($name in 'ConfigStudioHost.cpp','ConfigStudioHost.h','resource.h') {
        Copy-Item -LiteralPath (Join-Path $src $name) -Destination $temp
    }
    # Use the production translation unit and protocol without starting a server.
    Set-Content -LiteralPath (Join-Path $temp 'stdafx.h') -Value '#include <windows.h>' -Encoding Ascii
    & cl.exe /nologo /EHsc /MT /O2 /I. "/I$src" (Join-Path $fixture 'Probe.cpp') ConfigStudioHost.cpp /link /OUT:Probe.exe user32.lib
    if ($LASTEXITCODE) { throw "Native probe compilation failed ($LASTEXITCODE)." }
    & $compiler /nologo /platform:x86 /target:library /out:TitanServerStudio.exe (Join-Path $fixture 'HostedProbe.cs') (Join-Path $repo 'LiveGates.cs')
    if ($LASTEXITCODE) { throw "Managed probe compilation failed ($LASTEXITCODE)." }
    foreach ($variant in 'Normal','Castle') {
        $instance = [IO.Directory]::CreateDirectory((Join-Path $temp ("配置 " + $variant))).FullName
        Set-Content -LiteralPath (Join-Path $instance 'instance-marker.txt') -Value $variant
        $exe = if ($variant -eq 'Normal') { $normal } else { $castle }
        & ./Probe.exe $variant $exe $instance
        if ($LASTEXITCODE) { throw "$variant host integration failed ($LASTEXITCODE)." }
    }
    Copy-Item -LiteralPath $studio -Destination (Join-Path $temp 'TitanServerStudio.exe') -Force
    Set-Content -LiteralPath (Join-Path $temp 'TitanServerStudio.ini') -Encoding UTF8 -Value "[Workspace]`r`nServerRoot=.`r`nCodePage=1252"
    foreach ($variant in 'Normal','Castle') {
        $instance = Join-Path $temp ("配置 " + $variant)
        $exe = if ($variant -eq 'Normal') { $normal } else { $castle }
        & ./Probe.exe $variant $exe $instance -editor
        if ($LASTEXITCODE) { throw "$variant production editor window failed ($LASTEXITCODE)." }
    }
} finally {
    Pop-Location
    if ((Resolve-Path -LiteralPath $temp).Path -eq [IO.Path]::GetFullPath((Join-Path $base $leaf)) -and $leaf -match '^TitanStudio-host-[a-f0-9]{32}$') {
        Remove-Item -LiteralPath $temp -Recurse -Force
    }
}
