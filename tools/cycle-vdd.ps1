param([ValidateRange(1,10)][int]$Rounds=1,[switch]$Live,[switch]$Prepare)
$ErrorActionPreference='Stop'
$dir=Join-Path (Split-Path $PSScriptRoot) '.driver-review'
$id='ROOT\DISPLAY\0001'
function Assert-Target {
    $hw=(Get-PnpDeviceProperty -InstanceId $id -KeyName DEVPKEY_Device_HardwareIds).Data
    $ver=(Get-PnpDeviceProperty -InstanceId $id -KeyName DEVPKEY_Device_DriverVersion).Data
    if(!(@($hw) -contains 'Root\MttVDD') -or $ver -ne '26.12.3.103'){throw 'Wrong device'}
}
# A reboot or kill during a session skips the finally below and leaves the device
# enabled. It is dedicated to this tool: disable it so it can be enabled afresh.
function Recover {
    if((Get-PnpDevice -InstanceId $id).Problem -eq 'CM_PROB_DISABLED'){return $false}
    & "$env:windir\System32\pnputil.exe" /disable-device $id | Out-Null
    if($LASTEXITCODE -eq 1167){Disable-PnpDevice -InstanceId $id -Confirm:$false -ErrorAction Stop}
    elseif($LASTEXITCODE){throw "Disable $LASTEXITCODE"}
    $settle=[DateTime]::UtcNow.AddSeconds(10)
    while([DateTime]::UtcNow -lt $settle -and (Get-PnpDevice -InstanceId $id).Problem -ne 'CM_PROB_DISABLED'){Start-Sleep -Milliseconds 250}
    if((Get-PnpDevice -InstanceId $id).Problem -ne 'CM_PROB_DISABLED'){throw 'Expected disabled device'}
    Start-Sleep -Seconds 2
    return $true
}
function Signal($s){Add-Content "$dir\cycle.log" -Value $s}
try{
    Assert-Target
    # -Prepare: only clear a stale enabled device so the caller can take a clean baseline.
    if($Prepare){$null=Recover;exit 0}
    for($n=1;$n -le $Rounds;$n++){
        Assert-Target
        if(Recover){Signal "recovered $n"}
        $activated=$false
        try{
            & "$env:windir\System32\pnputil.exe" /enable-device $id
            if($LASTEXITCODE -eq 1167){
                Assert-Target
                Enable-PnpDevice -InstanceId $id -Confirm:$false -ErrorAction Stop
            }elseif($LASTEXITCODE){throw "Enable $LASTEXITCODE"}
            $activated=$true
            Signal "enabled $n"
            $end=[DateTime]::UtcNow.AddSeconds(30)
            while([DateTime]::UtcNow -lt $end -and !(Test-Path "$dir\done-$n")){
                if($Live -and (Test-Path "$dir\live-heartbeat")){
                    $last=(Get-Item "$dir\live-heartbeat").LastWriteTimeUtc
                    if($last -le [DateTime]::UtcNow){$end=$last.AddSeconds(10)}
                }
                Start-Sleep -Milliseconds 250
            }
        } finally {
            if($activated -or (Get-PnpDevice -InstanceId $id).Problem -ne 'CM_PROB_DISABLED'){
            Assert-Target
            & "$env:windir\System32\pnputil.exe" /disable-device $id
            if($LASTEXITCODE -eq 1167){Disable-PnpDevice -InstanceId $id -Confirm:$false -ErrorAction Stop}
            elseif($LASTEXITCODE){throw "Disable $LASTEXITCODE"}
            Signal "disabled $n"
            }
        }
        if($n -eq $Rounds){break}
        $end=[DateTime]::UtcNow.AddSeconds(15)
        while(!(Test-Path "$dir\next-$n")){
            if([DateTime]::UtcNow -gt $end){return}
            Start-Sleep -Milliseconds 250
        }
    }
} catch {Signal $_.Exception.Message;exit 1}



