param([Parameter(Mandatory)][string]$Game)
$ErrorActionPreference = 'Stop'
$root = Split-Path (Split-Path $PSScriptRoot)
$mod = Join-Path $root 'BepInEx\plugins\StudioVoice'
$loader = Join-Path $root 'BepInEx\core'
$rtc = Join-Path $root 'Some Modeling Agency_Data\Plugins\x86_64\webrtc.dll'
if ((Get-FileHash -LiteralPath $rtc).Hash -ne '4183C74540415BF6D9BBA081503BC4FFBA4E07714FE024B4CF97E9B2802BBED4') {
    throw 'Check Unity WebRTC 3.0.0-pre.8 before building.'
}
& "$PSScriptRoot\Mono\build.ps1" -Game $Game -Core $loader
Copy-Item -LiteralPath "$PSScriptRoot\.build\Mono\StudioVoice.dll" -Destination $mod -Force
Write-Output 'StudioVoice.dll rebuilt. The main branch contains all runtime files.'
