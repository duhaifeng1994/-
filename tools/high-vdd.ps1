param([switch]$Live)
$ErrorActionPreference='Stop'
$dir=Join-Path (Split-Path $PSScriptRoot) '.driver-review'
$file='C:\VirtualDisplayDriver\vdd_settings.xml'
$original='7CE03AF45C68283DDA56D66C69253391C8F84B5BC2B76888AB822F8396E4E808'
try{
    if((Get-FileHash $file).Hash -ne $original){throw 'Unexpected config'}
    # Device state (including a stale enabled one) is validated and recovered by cycle-vdd.ps1.
    if(!(Get-PnpDevice -InstanceId 'ROOT\DISPLAY\0001')){throw 'Device missing'}
    $bytes=[IO.File]::ReadAllBytes($file)
    $xml=[xml](Get-Content $file -Raw)
    $xml.vdd_settings.resolutions.resolution.width='2560'
    $xml.vdd_settings.resolutions.resolution.height='1600'
    $xml.Save($file)
    $temporary=(Get-FileHash $file).Hash
    try { & "$PSScriptRoot\cycle-vdd.ps1" -Rounds 1 -Live:$Live }
    finally {
        if((Get-FileHash $file).Hash -eq $temporary){[IO.File]::WriteAllBytes($file,$bytes)}
        Add-Content "$dir\cycle.log" "Original config restored $(((Get-FileHash $file).Hash) -eq $original)"
    }
} catch {Add-Content "$dir\cycle.log" $_.Exception.Message;exit 1}



