param([switch]$Offline)
$ErrorActionPreference = 'Stop'
Push-Location (Split-Path $PSScriptRoot)
try {
    $output = Join-Path $PWD '.driver-review\verify'
    $options = @('-c','Release')
    if ($Offline) { $options += '--no-restore' }
    foreach ($project in 'DisplayProbe','Desktop') {
        dotnet build "windows/$project" @options -o "$output\$project"
        if ($LASTEXITCODE) { throw "$project build failed" }
    }
    foreach ($test in '--stats-test','--ack-test') {
        dotnet "$output\DisplayProbe\DisplayProbe.dll" $test
        if ($LASTEXITCODE) { throw "$test failed" }
    }
    $gradle = @('-p','android','--console','plain','assembleDebug')
    if ($Offline) { $gradle += '--offline' }
    & .\android\gradlew.bat @gradle
    if ($LASTEXITCODE) { throw 'Android build failed' }
    Write-Output 'PASS: both Windows projects, protocol checks and Android debug APK'
} finally {
    Pop-Location
}
