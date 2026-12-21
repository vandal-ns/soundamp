$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.IO.Compression.FileSystem
Add-Type -AssemblyName System.IO.Compression
$files=@(
    '.gitignore','LICENSE','README.md','CHANGELOG.md','ROADMAP.md',
    'docs/ARCHITECTURE.md','docs/architecture.html','docs/TESTING.md','docs/KNOWN_ISSUES.md','docs/windows.png',
    'build.ps1','build-web.ps1','test.ps1','prepare-downloads.ps1','package-source.ps1',
    'native/Program.cs','Player.cs','Skin.cs','Extras.cs','Layout.cs','DockWindow.cs',
    'ToolPane.cs','ListSurface.cs','Karaoke.cs','WindowStateStore.cs','PlaybackQueue.cs','WebTest.cs',
    'Equalizer.cs','Tray.cs','SoundAmp.ico','ProviderSelection.cs','Providers/MusicProvider.cs','Providers/ProviderBuild.cs',
    'Providers/Yandex/YandexAdapter.cs','Providers/Yandex/YandexTest.cs','Providers/Yandex/player.js',
    'Providers/Yandex/YandexLibrary.cs','Providers/Yandex/catalog.js',
    'Providers/Zvuk/ZvukAdapter.cs','Providers/Zvuk/ZvukPlayback.cs',
    'Providers/Zvuk/bridge.js','Providers/Zvuk/catalog.js','Providers/Zvuk/consent.js',
    'Providers/Zvuk/controls.js','Providers/Zvuk/queue.js','Providers/Zvuk/wave.js',
    'Providers/Zvuk/audio.js','Providers/browser-eq.js',
    'LocalAudio.cs','AudioPlayback.cs'
)
$out=Join-Path $PSScriptRoot 'dist'
New-Item -ItemType Directory -Force -Path $out | Out-Null
$target=Join-Path $out 'SoundAmp-source.zip'
$stage=Join-Path $out ("SoundAmp-source."+[Guid]::NewGuid().ToString('N')+'.tmp')
foreach($file in $files){
    $item=Get-Item -LiteralPath (Join-Path $PSScriptRoot $file) -Force
    if($item.PSIsContainer -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)){
        throw "Expected a regular file: $file"
    }
}
$zip=[IO.Compression.ZipFile]::Open($stage,[IO.Compression.ZipArchiveMode]::Create)
try {
    foreach($file in $files){
        $path=Join-Path $PSScriptRoot $file
        [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip,$path,"SoundAmp/$file",[IO.Compression.CompressionLevel]::Optimal) | Out-Null
    }
}finally{$zip.Dispose()}
Move-Item -LiteralPath $stage -Destination $target -Force
Get-Item -LiteralPath $target | Select-Object FullName,Length
