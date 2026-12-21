param([switch]$TestBuild,[ValidateSet('All','Zvuk','Yandex')][string]$Provider='All')
$ErrorActionPreference='Stop'
# One player and one WebView session. The API supplies the collection and lyrics.
& "$PSScriptRoot\build-web.ps1" -ApiBuild -Provider $Provider -TestBuild:$TestBuild
