param([ValidateRange(1,10)][int]$Rounds=1,[switch]$Usb)
$ErrorActionPreference='Stop'
Set-Location (Split-Path $PSScriptRoot)
$dll='windows/DisplayProbe/bin/Release/net10.0-windows/DisplayProbe.dll'
$base='.driver-review/before.json'
dotnet $dll --compare $base
if($LASTEXITCODE){throw 'Layout changed'}
$log='.driver-review/cycle.log'
Set-Content $log 'begin'
for($i=1;$i -le 10;$i++){
    foreach($name in @("done-$i","next-$i")){
        if(Test-Path ".driver-review\$name"){Remove-Item -LiteralPath ".driver-review\$name"}
    }
}
$p=Start-Process -FilePath "$PSHOME\powershell.exe" -ArgumentList "-NoProfile -File ""$PSScriptRoot\cycle-vdd.ps1"" -Rounds $Rounds" -Verb RunAs -WindowStyle Hidden -PassThru
function Wait-State($s){
    while((Get-Content $log -Tail 1) -ne $s){
        if($p.HasExited){Get-Content $log;throw 'Supervisor ended'}
        Start-Sleep -Milliseconds 300
    }
}
for($n=1;$n -le $Rounds;$n++){
    Wait-State "enabled $n"
    Start-Sleep -Seconds 3
    if($Usb){dotnet $dll --usb $base}else{dotnet $dll --extension $base}
    $code=$LASTEXITCODE
    Set-Content ".driver-review\done-$n" 'done'
    Wait-State "disabled $n"
    Start-Sleep -Seconds 2
    dotnet $dll --compare $base
    "Round $n probe=$code restore=$LASTEXITCODE"
    if($LASTEXITCODE -or $code){break}
    if($n -lt $Rounds){Set-Content ".driver-review\next-$n" 'go'}
}

