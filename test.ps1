param([switch]$Installed,[ValidateSet('All','Zvuk')][string]$Provider='All')
$ErrorActionPreference='Stop'
Push-Location -LiteralPath $PSScriptRoot
try {
    $app=if($Provider -eq 'Zvuk'){'SoundAmp.Zvuk'}else{'SoundAmp.API'}
    if($Installed){
        $exe="dist\$app.exe"
    }else{
        & .\build.ps1 -TestBuild -Provider $Provider
        $exe="dist\$app.test.exe"
    }
    $path=(Resolve-Path -LiteralPath $exe).Path
    foreach($arguments in @('--test','--test --save-layout','--test --read-layout')){
        $process=Start-Process -FilePath $path -WorkingDirectory $PSScriptRoot -ArgumentList $arguments -WindowStyle Hidden -Wait -PassThru
        if($process.ExitCode -ne 0){
            if(Test-Path -LiteralPath 'native-test.log'){Get-Content -LiteralPath 'native-test.log' -Encoding UTF8 -Tail 10}
            throw "SoundAmp $arguments failed (exit $($process.ExitCode))"
        }
    }
    $report=Get-Content -LiteralPath 'native-test.log' -Encoding UTF8 -Raw
    if(!$report.StartsWith('OK windows=') -or !$report.Contains('OK restart /')){throw 'Missing test results'}
    $report
}finally{
    Pop-Location
}
