param([switch]$TestBuild)
$ErrorActionPreference='Stop'
# One player and one WebView session. The API supplies the collection and lyrics.
& "$PSScriptRoot\build-web.ps1" -ApiBuild -TestBuild:$TestBuild
