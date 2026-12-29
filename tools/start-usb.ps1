param([int]$TestSeconds=[int]$env:SUIXIN_TEST_SECONDS,[ValidateSet("base","fast","hd","hd60")][string]$Profile="base",[int]$PanelPid=0,[switch]$Touch,[string]$Tablet,[switch]$Pair)
$env:SUIXIN_TOUCH=if($Touch){"1"}else{"0"}
[Console]::OutputEncoding=[Text.UTF8Encoding]::new($false)
function Send-PanelStatus([string]$Text){if($PanelPid){Write-Output "SU USB $Text"}}
function Test-PanelStop {
    if(!$PanelPid){return $false}
    return ((Test-Path ".driver-review/panel-$PanelPid.stop") -or !(Get-Process -Id $PanelPid -ErrorAction SilentlyContinue))
}
Send-PanelStatus "checking"
$env:SUIXIN_PROFILE=$Profile
$supervisor=if($Profile -like "hd*"){"high-vdd.ps1"}else{"cycle-vdd.ps1"}
$ErrorActionPreference='Stop'
trap { if($PanelPid){Send-PanelStatus ("error " + $_.Exception.Message)}else{Write-Host $_.Exception.Message -ForegroundColor Red}; exit 1 }
Set-Location (Split-Path $PSScriptRoot)
$dll='windows/DisplayProbe/bin/Release/net10.0-windows/DisplayProbe.dll'
$dir='.driver-review'
$base="$dir/live-before.json"
if($Tablet){
    if($Tablet -ne 'auto' -and ($Tablet -notmatch '^(192\.168\.|10\.|172\.(1[6-9]|2[0-9]|3[01])\.)' -or ([ipaddress]$Tablet).ToString() -ne $Tablet)){throw '请输入平板显示的局域网 IPv4 地址'}
    $env:SUIXIN_TABLET=$Tablet
}
if(!$Tablet -or $Pair){
$env:PROBE_ADB=(Get-ChildItem "$env:LOCALAPPDATA\Microsoft\WinGet\Packages\Google.PlatformTools*" -Recurse -Filter adb.exe | Select-Object -First 1).FullName
if(!(Test-Path $dll)){throw "未找到 Windows 投屏程序，请重新构建 Release"}
if(!$env:PROBE_ADB){throw '未找到本机 ADB'}
$adb=$env:PROBE_ADB
if((& $adb -d shell getprop ro.product.model) -ne '22081281AC'){throw '请连接并解锁小米平板，确认 USB 调试授权'}
if(!(& $adb -d shell pm path cn.suixin.probe)){throw '未安装平板客户端'}
}
try{$lock=[IO.File]::Open("$pwd\$dir\live.lock",'OpenOrCreate','ReadWrite','None')}catch{throw '已有投屏会话，请先断开'}
try{
    if($Pair){
        Add-Type -AssemblyName System.Security
        $key=New-Object byte[] 32
        [Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($key)
        $encrypted=[Security.Cryptography.ProtectedData]::Protect($key,$null,'CurrentUser')
        & $adb -d shell am force-stop cn.suixin.probe
        & $adb -d shell run-as cn.suixin.probe rm -f files/wifi.accepted files/wifi.pending
        [Convert]::ToBase64String($key) | & $adb -d exec-in "run-as cn.suixin.probe sh -c 'mkdir -p files && cat > files/wifi.pending'"
        if($LASTEXITCODE){throw '配对失败'}
        Send-PanelStatus "pairing"
        try{
            & $adb -d shell am start -n cn.suixin.probe/.MainActivity
            $pairClock=[Diagnostics.Stopwatch]::StartNew()
            while($true){
                $files=@(& $adb -d shell run-as cn.suixin.probe ls files)
                if($files -contains 'wifi.accepted'){
                    [IO.File]::WriteAllBytes("$pwd\$dir\wifi.dpapi",$encrypted)
                    break
                }
                if(Test-PanelStop){return}
                if($files -notcontains 'wifi.pending' -or $pairClock.Elapsed.TotalSeconds -gt 35){throw '配对已取消或超时，未开始投屏'}
                Start-Sleep -Milliseconds 400
            }
        }finally{
            & $adb -d shell run-as cn.suixin.probe rm -f files/wifi.pending files/wifi.accepted
        }
        if(!$Tablet){return}
    }
    foreach($name in 'wifi-approved','live-before.json','done-1','live-heartbeat','stop-live'){
        if(Test-Path "$dir/$name"){Remove-Item -LiteralPath "$dir/$name"}
    }
    dotnet $dll --baseline $base
    if($LASTEXITCODE){throw '原始布局无法验证'}
    $b=Get-Content $base -Raw | ConvertFrom-Json
    if($b.Count -lt 1 -or @($b | Where-Object Primary).Count -ne 1){throw '本机双屏布局已变化，请重新验证'}
    # A reboot during a session can bring the stale virtual screen back into the desktop.
    # Disable it (elevated) and take the baseline again, or ExtensionRoute rejects the layout.
    $foreign=@($b | Where-Object { $_.Gpu -ne ($b | Where-Object Primary).Gpu })
    if($foreign.Count){
        $prep=Start-Process -FilePath "$PSHOME\powershell.exe" -ArgumentList "-NoProfile -ExecutionPolicy Bypass -File ""$PSScriptRoot\cycle-vdd.ps1"" -Prepare" -Verb RunAs -WindowStyle Hidden -PassThru
        $prep.WaitForExit()
        if($prep.ExitCode -or (Get-PnpDevice -InstanceId 'ROOT\DISPLAY\0001').Problem -ne 'CM_PROB_DISABLED'){throw '上次会话残留的虚拟屏未能禁用，请在设备管理器中禁用 Virtual Display Driver 后重试'}
        Remove-Item -LiteralPath $base
        dotnet $dll --baseline $base
        if($LASTEXITCODE){throw '原始布局无法验证'}
        $b=Get-Content $base -Raw | ConvertFrom-Json
    }
    $log="$dir/cycle.log"
    Set-Content $log 'begin'
    Write-Host '即将启用本机专用虚拟屏，请在管理员提示中确认。'
    Add-Content "$dir/usb.log" "$(Get-Date -Format s) 开始启动" -Encoding UTF8
    if(Test-PanelStop){return}
    if($Tablet){
        if(!(Test-Path "$dir/wifi.dpapi")){throw "请连接 USB 并勾选首次配对"}
        Send-PanelStatus "waiting"
        $sender=Start-Process dotnet.exe -ArgumentList "$dll --wifi $base" -NoNewWindow -PassThru
        $null=$sender.Handle
        $wait=[Diagnostics.Stopwatch]::StartNew()
        while(!(Test-Path "$dir/wifi-approved")){
            if(Test-PanelStop){return}
            if($sender.HasExited -or $wait.Elapsed.TotalSeconds -gt 50){throw '请打开平板上的随心副屏，确认已配对。若网络限制自动发现，请改为手动填写 IP。'}
            Start-Sleep -Milliseconds 200
        }
    }
    Send-PanelStatus "permission"
    $guard=Start-Process -FilePath "$PSHOME\powershell.exe" -ArgumentList "-NoProfile -File ""$PSScriptRoot\$supervisor"" -Live" -Verb RunAs -WindowStyle Hidden -PassThru
    while((Get-Content $log -Tail 1) -ne 'enabled 1'){
        if($guard.HasExited){Get-Content $log;throw '启用失败'}
        Start-Sleep -Milliseconds 300
    }
    try{
        Send-PanelStatus "starting"
        if(!$Tablet){Start-Sleep -Seconds 4}
        if(Test-PanelStop){return}
        $notified=$false
        if(!$Tablet){$sender=Start-Process dotnet.exe -ArgumentList "$dll --live $base" -NoNewWindow -PassThru}
        $null=$sender.Handle
        $clock=[Diagnostics.Stopwatch]::StartNew()
        while(!$sender.WaitForExit(400)){
            if(!$notified -and (Test-Path "$dir/live-heartbeat")){
                $notified=$true
                if($Tablet){$clock.Restart()}
                Send-PanelStatus "connected"
            }
            if(Test-PanelStop){Set-Content "$dir/stop-live" "stop"}
            if((!$Tablet -or $notified) -and $TestSeconds -gt 0 -and $clock.Elapsed.TotalSeconds -ge $TestSeconds){Set-Content "$dir/stop-live" 'stop'}
            if($guard.HasExited){[void]$sender.WaitForExit(5000);break}
        }
        if(($null -ne $sender.ExitCode -and $sender.ExitCode -ne 0) -or !(Test-Path "$dir/live-heartbeat")){throw "未能维持投屏连接。请查看 .driver-review\usb.log"}
        if(Test-Path "$dir/live-heartbeat"){Write-Host "最近平板应答帧号 $(Get-Content $dir/live-heartbeat)"}
    } finally {
        Send-PanelStatus "restoring"
        Set-Content "$dir/done-1" 'done'
        $guard.WaitForExit()
        Start-Sleep -Seconds 2
        dotnet $dll --compare $base
        if($LASTEXITCODE){throw '请检查显示设置，原双屏布局存在差异'}
        Send-PanelStatus "restored"
    }
}finally{
    if($PanelPid -and (Test-Path "$dir/panel-$PanelPid.stop")){Remove-Item -LiteralPath "$dir/panel-$PanelPid.stop" -ErrorAction SilentlyContinue}
    if($Tablet -and $sender -and !$sender.HasExited){
        Set-Content "$dir/done-1" 'done'
        [void]$sender.WaitForExit(6000)
    }
    $lock.Dispose()
}
