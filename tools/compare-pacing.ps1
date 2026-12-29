# Run both modes against the same color-loop scene. Use a fresh PowerShell process.
$ErrorActionPreference='Stop'
Set-Location (Split-Path $PSScriptRoot)
$env:PROBE_ADB=(Get-ChildItem "$env:LOCALAPPDATA\Microsoft\WinGet\Packages\Google.PlatformTools*" -Recurse -Filter adb.exe|Select-Object -First 1).FullName
if(!$env:PROBE_ADB -or (& $env:PROBE_ADB -d shell getprop ro.product.model) -ne '22081281AC'){throw '请连接测试平板'}
$env:SUIXIN_PROFILE='fast'
$env:SUIXIN_STATS='1'
$env:SUIXIN_MEASURE='1'
$dll='windows/DisplayProbe/bin/Release/net10.0-windows/DisplayProbe.dll'
$dir='.driver-review'
$base="$dir/perf-$([guid]::NewGuid()).json"
$lock=[IO.File]::Open("$pwd\$dir\live.lock",'OpenOrCreate','ReadWrite','None')
try{
    dotnet $dll --baseline $base
    if($LASTEXITCODE){throw '无法验证桌面'}
    foreach($name in 'done-1','done-2','next-1'){
        if(Test-Path "$dir/$name"){Remove-Item -LiteralPath "$dir/$name"}
    }
    $log="$dir/cycle.log"
    Set-Content $log 'begin'
    $guard=Start-Process -FilePath "$PSHOME\powershell.exe" -ArgumentList "-NoProfile -File ""$PSScriptRoot\cycle-vdd.ps1"" -Rounds 2" -Verb RunAs -WindowStyle Hidden -PassThru
    function Wait-Phase([string]$state){
        while((Get-Content $log -Tail 1) -ne $state){
            if($guard.HasExited){throw "显示器监护已退出 $state"}
            Start-Sleep -Milliseconds 250
        }
    }
    for($n=1;$n -le 2;$n++){
        $env:SUIXIN_PACING=@('immediate','balanced')[$n-1]
        Wait-Phase "enabled $n"
        try{
            Start-Sleep 4
            dotnet $dll --usb $base
            $result=$LASTEXITCODE
        }finally{Set-Content "$dir/done-$n" 'done'}
        Wait-Phase "disabled $n"
        Start-Sleep 2
        dotnet $dll --compare $base
        if($LASTEXITCODE -or $result){throw "第 $n 轮画面或布局未通过"}
        if($n -eq 1){Set-Content "$dir/next-1" 'go'}
    }
}finally{
    if($guard -and !$guard.HasExited){$guard.WaitForExit()}
    $lock.Dispose()
}
