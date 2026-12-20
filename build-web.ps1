param([switch]$TestBuild,[switch]$ApiBuild)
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
$output=if($ApiBuild){'dist\SoundAmp.API.test.exe'}else{'dist\SoundAmp.test.exe'}
$defines=if($ApiBuild){'/define:WEB,API_BUILD'}else{'/define:WEB'}
$fx="$env:windir\Microsoft.NET\Framework64\v4.0.30319"
$win="$env:windir\System32\WinMetadata"
$runtime=(Get-ChildItem "$env:windir\Microsoft.NET\assembly\GAC_MSIL\System.Runtime\*\System.Runtime.dll" | Select-Object -First 1).FullName
$refs=@("/r:$runtime","/r:$fx\System.Runtime.WindowsRuntime.dll","/r:$win\Windows.Foundation.winmd","/r:$win\Windows.Media.winmd","/r:$win\Windows.Storage.winmd","/r:$win\Windows.System.winmd","/r:$win\Windows.Devices.winmd","/r:$win\Windows.Networking.winmd")
foreach($lib in 'System.Runtime.InteropServices.WindowsRuntime','System.Threading.Tasks','System.Collections'){
 $dll=(Get-ChildItem "$env:windir\Microsoft.NET\assembly\GAC_MSIL\$lib\*\$lib.dll" | Select-Object -First 1).FullName
 $refs+="/r:$dll"
}
$features=@('LocalAudio.cs','AudioPlayback.cs','WindowStateStore.cs','PlaybackQueue.cs','Equalizer.cs','/resource:wave.js,wave.js','/resource:audio.js,audio.js','/resource:browser-eq.js,browser-eq.js')
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /target:winexe /platform:x64 /codepage:65001 /optimize+ $defines "/out:$output" /r:bin\Microsoft.Web.WebView2.Core.dll /r:bin\Microsoft.Web.WebView2.WinForms.dll /r:System.Web.Extensions.dll @resources @refs /resource:controls.js,controls.js /resource:queue.js,queue.js /resource:bridge.js,bridge.js /resource:consent.js,consent.js /resource:catalog.js,catalog.js native\Program.cs Player.cs Skin.cs Extras.cs Karaoke.cs Layout.cs DockWindow.cs ToolPane.cs ListSurface.cs WebTest.cs @features
if($LASTEXITCODE){throw 'Build failed'}


if($TestBuild){Get-Item -LiteralPath $output | Select-Object FullName,Length;return}
if($ApiBuild){
  Move-Item -LiteralPath $output -Destination dist\SoundAmp.API.exe -Force
  Get-Item -LiteralPath dist\SoundAmp.API.exe | Select-Object FullName,Length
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


