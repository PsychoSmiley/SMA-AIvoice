param(
    [Parameter(Mandatory)][string]$Game,
    [string]$Archive,
    [string]$OutDir
)
$ErrorActionPreference = 'Stop'
if (!$OutDir) { $OutDir = Join-Path (Split-Path $PSScriptRoot) '.build\WebRTC' }
$work = [IO.Directory]::CreateDirectory($OutDir).FullName
$managed = Join-Path (Resolve-Path -LiteralPath $Game).Path 'Some Modeling Agency_Data\Managed'
$dotnet = (Get-Command dotnet.exe).Source
$compiler = Get-ChildItem "$(Split-Path $dotnet)\sdk\*\Roslyn\bincore\csc.dll" |
    Sort-Object LastWriteTime -Descending | Select-Object -First 1
if (!$compiler) { throw 'A .NET SDK with Roslyn is required.' }

# The stable 3.0.0 package targets Unity 6. This release supports Unity 2022.
$package = 'com.unity.webrtc-3.0.0-pre.8.tgz'
if (!$Archive) {
    $Archive = Join-Path $work $package
    if (!(Test-Path -LiteralPath $Archive)) {
        & curl.exe --disable --fail --silent --show-error --location --proto '=https' --output $Archive "https://download.packages.unity.com/com.unity.webrtc/-/$package"
        if ($LASTEXITCODE) { throw 'Cannot download the Unity WebRTC package.' }
    }
}
if ((Get-FileHash -LiteralPath $Archive).Hash -ne '9A36D45121FF6F5CEF3E4C77E9F1FB263F88F7567F19ECD9250E8BEEF9F28D54') {
    throw 'Unexpected Unity WebRTC package checksum.'
}
$native = 'package/Runtime/Plugins/x86_64/webrtc.dll'
$names = @(& tar.exe -tf $Archive)
if ($LASTEXITCODE) { throw 'Cannot inspect Unity WebRTC package.' }
& tar.exe -xf $Archive -C $work 'package/Runtime/Scripts' $native 'package/LICENSE.md' 'package/Third Party Notices.md'
if ($LASTEXITCODE) { throw 'Cannot unpack Unity WebRTC package.' }

# Use the package manifest to avoid compiling stray files from previous builds.
$defines = 'UNITY_STANDALONE_WIN,UNITY_STANDALONE,UNITY_64,UNITY_2022_3_OR_NEWER,UNITY_2022_2_OR_NEWER,UNITY_2022_1_OR_NEWER,UNITY_2021_3_OR_NEWER,UNITY_2021_2_OR_NEWER,UNITY_2021_1_OR_NEWER,UNITY_2020_3_OR_NEWER,UNITY_2020_2_OR_NEWER,UNITY_2020_1_OR_NEWER,UNITY_2019_4_OR_NEWER'
$lines = @('/nologo','/nostdlib+','/target:library','/langversion:latest','/optimize+','/unsafe+','/deterministic+',
    "/define:$defines",('/out:"' + $work + '\Unity.WebRTC.dll"'))
$lines += Get-ChildItem -LiteralPath $managed -Filter *.dll -File | ForEach-Object { '/r:"'+$_.FullName+'"' }
$lines += $names | Where-Object { $_ -match '^package/Runtime/Scripts/.+\.cs$' } |
    Sort-Object { Split-Path -Parent $_ },{ Split-Path -Leaf $_ } | ForEach-Object { '"'+(Join-Path $work $_)+'"' }
$lines += '"'+(Join-Path $PSScriptRoot 'WebRTCBootstrap.cs')+'"'
[IO.File]::WriteAllLines("$work\compiler.rsp",[string[]]$lines,[Text.Encoding]::UTF8)

$saved = @{}
foreach ($name in 'TEMP','TMP','DOTNET_CLI_HOME','DOTNET_CLI_TELEMETRY_OPTOUT','DOTNET_NOLOGO') {
    $saved[$name] = [Environment]::GetEnvironmentVariable($name)
}
try {
    $env:TMP = $env:TEMP = $env:DOTNET_CLI_HOME = $work
    $env:DOTNET_CLI_TELEMETRY_OPTOUT = $env:DOTNET_NOLOGO = '1'
    & $dotnet $compiler.FullName "@$work\compiler.rsp"
    if ($LASTEXITCODE) { throw 'WebRTC assembly compilation failed.' }
} finally {
    foreach ($name in $saved.Keys) { [Environment]::SetEnvironmentVariable($name, $saved[$name]) }
}
Copy-Item -LiteralPath (Join-Path $work $native),"$work\package\LICENSE.md","$work\package\Third Party Notices.md" -Destination $work -Force
