param([switch]$TestBuild,[switch]$ApiBuild,[ValidateSet('All','Zvuk','Yandex')][string]$Provider='All')
$ErrorActionPreference='Stop'
Set-Location $PSScriptRoot
New-Item -ItemType Directory -Force bin | Out-Null
$libs='Microsoft.Web.WebView2.Core.dll','Microsoft.Web.WebView2.WinForms.dll','WebView2Loader.dll'
if(@($libs | Where-Object {!(Test-Path -LiteralPath "bin\$_")}).Count){
  Invoke-WebRequest -UseBasicParsing https://api.nuget.org/v3-flatcontainer/microsoft.web.webview2/1.0.2903.40/microsoft.web.webview2.1.0.2903.40.nupkg -OutFile sdk.zip
  Expand-Archive sdk.zip sdk -Force
  Copy-Item sdk\lib\net462\Microsoft.Web.WebView2.Core.dll,sdk\lib\net462\Microsoft.Web.WebView2.WinForms.dll bin -Force
  Copy-Item sdk\runtimes\win-x64\native\WebView2Loader.dll bin
}
New-Item -ItemType Directory -Force dist | Out-Null
$resources=foreach($name in $libs){
    "/resource:bin\$name,$name"
}
$app=if($Provider -eq 'Zvuk'){'SoundAmp.Zvuk'}elseif($Provider -eq 'Yandex'){'SoundAmp.Yandex'}elseif($ApiBuild){'SoundAmp.API'}else{'SoundAmp'}
$output="dist\$app.test.exe"
$defines=if($ApiBuild){'/define:WEB,API_BUILD'}else{'/define:WEB'}
$fx="$env:windir\Microsoft.NET\Framework64\v4.0.30319"
$win="$env:windir\System32\WinMetadata"
$runtime=(Get-ChildItem "$env:windir\Microsoft.NET\assembly\GAC_MSIL\System.Runtime\*\System.Runtime.dll" | Select-Object -First 1).FullName
$refs=@("/r:$runtime","/r:$fx\System.Runtime.WindowsRuntime.dll","/r:$win\Windows.Foundation.winmd","/r:$win\Windows.Media.winmd","/r:$win\Windows.Storage.winmd","/r:$win\Windows.System.winmd","/r:$win\Windows.Devices.winmd","/r:$win\Windows.Networking.winmd")
foreach($lib in 'System.Runtime.InteropServices.WindowsRuntime','System.Threading.Tasks','System.Collections'){
 $dll=(Get-ChildItem "$env:windir\Microsoft.NET\assembly\GAC_MSIL\$lib\*\$lib.dll" | Select-Object -First 1).FullName
 $refs+="/r:$dll"
}
$features=@('/win32icon:SoundAmp.ico','Tray.cs','LocalAudio.cs','AudioPlayback.cs','WindowStateStore.cs','PlaybackQueue.cs','Equalizer.cs',
            'Providers\MusicProvider.cs','Providers\ProviderBuild.cs','ProviderSelection.cs','/resource:Providers\browser-eq.js,browser-eq.js')
if($Provider -in 'All','Yandex'){
    $defines+=',PROVIDER_YANDEX'
    $features+='Providers\Yandex\YandexAdapter.cs','Providers\Yandex\YandexTest.cs','/resource:Providers\Yandex\player.js,yandex.js'
    $features+='Providers\Yandex\YandexLibrary.cs','/resource:Providers\Yandex\catalog.js,yandex-catalog.js'
}
if($Provider -in 'All','Zvuk'){
    $defines+=',PROVIDER_ZVUK'
    $features+='Providers\Zvuk\ZvukAdapter.cs','Providers\Zvuk\ZvukPlayback.cs'
    foreach($scriptName in 'controls.js','queue.js','bridge.js','consent.js','catalog.js','wave.js','audio.js'){
        $features+="/resource:Providers\Zvuk\$scriptName,$scriptName"
    }
}
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /target:winexe /platform:x64 /codepage:65001 /optimize+ $defines "/out:$output" /r:bin\Microsoft.Web.WebView2.Core.dll /r:bin\Microsoft.Web.WebView2.WinForms.dll /r:System.Web.Extensions.dll @resources @refs native\Program.cs Player.cs Skin.cs Extras.cs Karaoke.cs Layout.cs DockWindow.cs ToolPane.cs ListSurface.cs WebTest.cs @features
if($LASTEXITCODE){throw 'Build failed'}


if($TestBuild){Get-Item -LiteralPath $output | Select-Object FullName,Length;return}
if($ApiBuild -or $Provider -ne 'All'){
  Move-Item -LiteralPath $output -Destination "dist\$app.exe" -Force
  Get-Item -LiteralPath "dist\$app.exe" | Select-Object FullName,Length
  return
}
Copy-Item -LiteralPath dist\SoundAmp.test.exe -Destination bin\SoundAmp.new.exe
if(Test-Path bin\SoundAmp.exe){
  $old="SoundAmp-$([DateTime]::Now.Ticks).bak"
  Rename-Item -LiteralPath bin\SoundAmp.exe -NewName $old
}
Rename-Item -LiteralPath bin\SoundAmp.new.exe -NewName SoundAmp.exe
Move-Item -LiteralPath dist\SoundAmp.test.exe -Destination dist\SoundAmp.exe -Force
Get-Item -LiteralPath dist\SoundAmp.exe | Select-Object FullName,Length


