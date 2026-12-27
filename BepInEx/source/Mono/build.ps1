param([Parameter(Mandatory)][string]$Game, [string]$Core)
$ErrorActionPreference = 'Stop'
$Game = (Resolve-Path -LiteralPath $Game).Path
$work = Join-Path (Split-Path $PSScriptRoot) '.build\Mono'
$null = New-Item -ItemType Directory -Force -Path $work
$managed = Join-Path $Game 'Some Modeling Agency_Data\Managed'
$refs = @(Get-ChildItem -LiteralPath $managed -Filter *.dll -File)
$lib = Join-Path (Split-Path (Split-Path $PSScriptRoot)) 'plugins\StudioVoice\lib'
$refs += Get-Item -LiteralPath "$lib\Jint.dll","$lib\Acornima.dll","$lib\System.Runtime.CompilerServices.Unsafe.dll"
$refs += Get-Item -LiteralPath (Join-Path (Split-Path $lib) 'Unity.WebRTC.dll')
if (!$Core) { $Core = Join-Path (Split-Path (Split-Path $PSScriptRoot)) 'core' }
$refs += Get-Item -LiteralPath "$Core\BepInEx.dll","$Core\0Harmony.dll"
$dotnet = (Get-Command dotnet.exe).Source
$compiler = Get-ChildItem "$(Split-Path $dotnet)\sdk\*\Roslyn\bincore\csc.dll" |
    Sort-Object LastWriteTime -Descending | Select-Object -First 1
if (!$compiler) { throw 'Install the .NET 9 SDK to compile StudioVoice.' }
$lines = @('/nologo','/nostdlib+','/target:library','/langversion:latest','/optimize+','/deterministic+',
    "/out:""$work\StudioVoice.dll""")
$lines += $refs | ForEach-Object { '/r:"'+$_.FullName+'"' }
$lines += '/define:STUDIO_WEBRTC'
$lines += Get-ChildItem -LiteralPath $PSScriptRoot -Filter *.cs -File | ForEach-Object { '"'+$_.FullName+'"' }
[IO.File]::WriteAllLines("$work\build.rsp",[string[]]$lines,[Text.Encoding]::UTF8)

$saved = @{}
foreach ($name in 'TEMP','TMP','DOTNET_CLI_HOME','DOTNET_CLI_TELEMETRY_OPTOUT','DOTNET_NOLOGO') {
    $saved[$name] = [Environment]::GetEnvironmentVariable($name)
}
try {
    $env:TMP = $env:TEMP = $env:DOTNET_CLI_HOME = $work
    $env:DOTNET_CLI_TELEMETRY_OPTOUT = $env:DOTNET_NOLOGO = '1'
    & $dotnet $compiler.FullName "@$work\build.rsp"
    if ($LASTEXITCODE) { throw 'StudioVoice compilation failed' }
} finally {
    foreach ($name in $saved.Keys) { [Environment]::SetEnvironmentVariable($name, $saved[$name]) }
}
