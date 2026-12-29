param([string]$Watch)
$ErrorActionPreference='Stop'
$dir=Join-Path (Split-Path $PSScriptRoot) '.driver-review'
function Write-Result($msg){Add-Content -Path "$dir\install.log" -Encoding UTF8 -Value "$(Get-Date -Format HH:mm:ss) $msg"}
function Assert-Device($id){
    if($id -notmatch '^ROOT\\DISPLAY\\[0-9]+$'){throw 'Invalid instance'}
    $hw=(Get-PnpDeviceProperty -InstanceId $id -KeyName DEVPKEY_Device_HardwareIds).Data
    if(!(@($hw) -contains 'Root\MttVDD')){throw 'Unexpected hardware ID'}
}
try{
    if($Watch){
        Assert-Device $Watch
        Write-Result "Armed $Watch"
        Start-Sleep -Seconds 30
        Assert-Device $Watch
        $out=& "$env:windir\System32\pnputil.exe" /disable-device $Watch
        Write-Result "Disable $LASTEXITCODE $out"
        return
    }
    Write-Result 'Preflight'
    if(Test-Path 'C:\VirtualDisplayDriver'){throw 'Existing configuration'}
    if(Test-Path HKLM:\SOFTWARE\MikeTheTech\VirtualDisplayDriver){throw 'Existing registry settings'}
    if(Get-PnpDevice | Where-Object {$_.HardwareID -contains 'Root\MttVDD' -or $_.FriendlyName -eq 'Virtual Display Driver'}){throw 'Existing device'}
    $hashes=@{
        'MttVDD.cat'='EE3501E3120210E16CF198B57CAC55B23F4AD41A58F597199D99C47D6A5F5AC8'
        'MttVDD.dll'='B0E39E6EA01171F1DCA7B047D09100400F40883CE6A4FE1B37EB80AC095D7828'
        'MttVDD.inf'='2CB2BBF71A3174BC37E5E12BE245EB8B767B6B3AAC0AB2B36DA55CCC61F943B9'
        'vdd_settings.xml'='F2D9D56CB62AB7F406B47B0C351AEBE8B22486E7567953D591F69D439E03A535'
    }
    foreach($name in $hashes.Keys){
        $path="$dir\vdd\$name"
        if((Get-FileHash $path).Hash -ne $hashes[$name]){throw "Unexpected hash $name"}
        if($name -match '\.(dll|cat)$' -and (Get-AuthenticodeSignature $path).Status -ne 'Valid'){throw 'Signature invalid'}
    }
    Add-Type -Path "$PSScriptRoot\VddSetup.cs"
    $id=[VddSetup]::Register()
    Write-Result "Registered $id"
    try {
        Assert-Device $id
        $xml=[xml](Get-Content "$dir\vdd\vdd_settings.xml" -Raw)
        $xml.vdd_settings.global.InnerXml='<g_refresh_rate>60</g_refresh_rate>'
        $xml.vdd_settings.resolutions.InnerXml='<resolution><width>1920</width><height>1200</height><refresh_rate>60</refresh_rate></resolution>'
        New-Item -ItemType Directory -Path C:\VirtualDisplayDriver | Out-Null
        $xml.Save('C:\VirtualDisplayDriver\vdd_settings.xml')
        $guard=Start-Process -FilePath "$PSHOME\powershell.exe" -WindowStyle Hidden -ArgumentList "-NoProfile -File ""$PSCommandPath"" -Watch $id" -PassThru
        for($i=0;$i -lt 50;$i++){
            if((Get-Content "$dir\install.log" -Tail 1) -like "*Armed $id"){break}
            Start-Sleep -Milliseconds 200
        }
        if($i -eq 50 -or $guard.HasExited){throw 'Watchdog not ready'}
        $reboot=[VddSetup]::Bind("$dir\vdd\MttVDD.inf")
        Write-Result "Installed reboot=$reboot"
        $guard.WaitForExit()
    } catch {
        Write-Result $_.Exception.ToString()
        Assert-Device $id
        $out=& "$env:windir\System32\pnputil.exe" /remove-device $id
        Write-Result "Remove failed install $LASTEXITCODE $out"
        throw
    }
} catch { Write-Result $_.Exception.ToString(); exit 1 }
