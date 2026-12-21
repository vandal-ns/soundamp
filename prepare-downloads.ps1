$ErrorActionPreference='Stop'
Push-Location -LiteralPath $PSScriptRoot
try {
    # Test the exact bytes that will be distributed. Keep dist\SoundAmp.API.exe untouched.
    $builds=[ordered]@{
        'Yandex'=@('SoundAmp.Yandex','SoundAmp.Yandex.exe')
        'Zvuk'=@('SoundAmp.Zvuk','SoundAmp.Zvuk.exe')
        'All'=@('SoundAmp.API','SoundAmp.exe')
    }
    $target=Join-Path $PSScriptRoot 'downloads\windows-x64'
    New-Item -ItemType Directory -Force -Path $target | Out-Null
    $hashes=foreach($key in $builds.Keys){
        & .\test.ps1 -Provider $key | Out-Host
        $stem,$file=$builds[$key]
        $src=Join-Path $PSScriptRoot "dist\$stem.test.exe"
        $dst=Join-Path $target $file
        $hash=(Get-FileHash -LiteralPath $src -Algorithm SHA256).Hash
        Copy-Item -LiteralPath $src -Destination $dst -Force
        if((Get-FileHash -LiteralPath $dst -Algorithm SHA256).Hash -ne $hash){throw "Copy failed: $file"}
        "$hash  $file"
    }
    Set-Content -LiteralPath (Join-Path $target 'SHA256SUMS.txt') -Encoding ASCII -Value $hashes
    $hashes
} finally {
    Pop-Location
}
