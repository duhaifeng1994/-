# Run both modes against the same color-loop scene. Use a fresh PowerShell process.
param([switch]$Gpu,[switch]$GpuOnly,[switch]$Capture,[switch]$Gdi,[ValidateSet("base","fast","hd","hd60")][string]$Profile="fast")
$rounds=if($Capture){3}elseif($GpuOnly){1}else{2}
$ErrorActionPreference='Stop'
Set-Location (Split-Path $PSScriptRoot)
$env:PROBE_ADB=(Get-ChildItem "$env:LOCALAPPDATA\Microsoft\WinGet\Packages\Google.PlatformTools*" -Recurse -Filter adb.exe|Select-Object -First 1).FullName
if(!$Gdi -and !$Capture -and (!$env:PROBE_ADB -or (& $env:PROBE_ADB -d shell getprop ro.product.model) -ne '22081281AC')){throw '请连接测试平板'}
$env:SUIXIN_PROFILE=$Profile
$high=$Profile -like "hd*"
if($high){$rounds=1}
$env:SUIXIN_STATS='1'
$env:SUIXIN_MEASURE='1'
$dll='windows/DisplayProbe/bin/Release/net10.0-windows/DisplayProbe.dll'
$dir='.driver-review'
$base="$dir/perf-$([guid]::NewGuid()).json"
$lock=[IO.File]::Open("$pwd\$dir\live.lock",'OpenOrCreate','ReadWrite','None')
try{
    dotnet $dll --baseline $base
    if($LASTEXITCODE){throw '无法验证桌面'}
    foreach($name in 'done-1','done-2','next-1','done-3','next-2'){
        if(Test-Path "$dir/$name"){Remove-Item -LiteralPath "$dir/$name"}
    }
    $log="$dir/cycle.log"
    Set-Content $log 'begin'
    $argsGuard=if($high){"-NoProfile -File ""$PSScriptRoot\high-vdd.ps1"""}else{"-NoProfile -File ""$PSScriptRoot\cycle-vdd.ps1"" -Rounds $rounds"}
    $guard=Start-Process -FilePath "$PSHOME\powershell.exe" -ArgumentList $argsGuard -Verb RunAs -WindowStyle Hidden -PassThru
    function Wait-Phase([string]$state){
        while((Get-Content $log) -notcontains $state){
            if($guard.HasExited){throw "显示器监护已退出 $state"}
            Start-Sleep -Milliseconds 250
        }
    }
    for($n=1;$n -le $rounds;$n++){
        $env:SUIXIN_PACING=@('immediate','balanced')[$n-1]
        if($GpuOnly){$env:SUIXIN_GPU='1'}
        elseif($Gpu){
            $env:SUIXIN_PACING='immediate'
            $env:SUIXIN_GPU=if($n -eq 2){'1'}else{'0'}
        }
        Wait-Phase "enabled $n"
        try{
            Start-Sleep 4
            if($Gdi){dotnet $dll --capture-test $base "gdi$n"}
            elseif($Capture){
                $scene=@('static','motion','desktop')[$n-1]
                dotnet $dll --capture-test $base $scene
            }else{dotnet $dll --usb $base}
            $result=$LASTEXITCODE
        }finally{Set-Content "$dir/done-$n" 'done'}
        Wait-Phase "disabled $n"
        if($high){$guard.WaitForExit();Wait-Phase "Original config restored True"}
        Start-Sleep 2
        dotnet $dll --compare $base
        if($LASTEXITCODE -or $result){throw "第 $n 轮画面或布局未通过"}
        if($n -lt $rounds){Set-Content "$dir/next-$n" 'go'}
    }
}finally{
    if($guard -and !$guard.HasExited){$guard.WaitForExit()}
    $lock.Dispose()
}
