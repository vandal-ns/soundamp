param([switch]$Installed,[ValidateSet('All','Zvuk','Yandex')][string]$Provider='All')
$ErrorActionPreference='Stop'
Push-Location -LiteralPath $PSScriptRoot
try {
    $app=if($Provider -eq 'Zvuk'){'SoundAmp.Zvuk'}elseif($Provider -eq 'Yandex'){'SoundAmp.Yandex'}else{'SoundAmp.API'}
    if($Installed){
        $exe="dist\$app.exe"
    }else{
        & .\build.ps1 -TestBuild -Provider $Provider
        $exe="dist\$app.test.exe"
    }
    $path=(Resolve-Path -LiteralPath $exe).Path
    $cases=@()
    if($Provider -ne 'Zvuk'){$cases+='--test --provider yandex'}
    if($Provider -eq 'All'){$cases+='--test --switch-test'}
    if($Provider -ne 'Yandex'){$cases+='--test','--test --save-layout','--test --read-layout'}
    foreach($arguments in $cases){
        $log=if($arguments -like '*yandex*'){'yandex-test.log'}elseif($arguments -like '*switch*'){'switch-test.log'}else{'native-test.log'}
        if($arguments -notlike '*layout*'){Set-Content -LiteralPath $log -Value 'Running' -Encoding UTF8}
        $process=Start-Process -FilePath $path -WorkingDirectory $PSScriptRoot -ArgumentList $arguments -WindowStyle Hidden -Wait -PassThru
        if($process.ExitCode -ne 0 -or (Get-Content -LiteralPath $log -Encoding UTF8 -First 1) -notlike 'OK *'){
            if(Test-Path -LiteralPath 'native-test.log'){Get-Content -LiteralPath 'native-test.log' -Encoding UTF8 -Tail 10}
            throw "SoundAmp $arguments failed (exit $($process.ExitCode))"
        }
        if($log -ne 'native-test.log'){Get-Content -LiteralPath $log -Encoding UTF8}
    }
    if($Provider -eq 'Yandex'){return}
    $report=Get-Content -LiteralPath 'native-test.log' -Encoding UTF8 -Raw
    if(!$report.StartsWith('OK windows=') -or !$report.Contains('OK restart /')){throw 'Missing test results'}
    $report
}finally{
    Pop-Location
}
