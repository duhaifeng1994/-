[CmdletBinding()]
param([switch]$Arm,[switch]$Simulate)
$ErrorActionPreference='Stop'
function Get-VddCandidate {
    Get-CimInstance Win32_PnPSignedDriver -Filter "DeviceClass='DISPLAY'" |
        Where-Object { $_.DeviceName -eq 'Virtual Display Driver' -or $_.HardwareID -match '^(ROOT\\)?MttVDD$' }
}
function Test-VddIdentity($item) {
    return ($item.DeviceID -match '^ROOT\\(DISPLAY|MTTVDD)\\[0-9]+$' -and
        $item.DriverVersion -eq '26.12.3.103' -and $item.DriverProviderName -eq 'MikeTheTech' -and
        $item.IsSigned -eq $true -and $item.DeviceName -eq 'Virtual Display Driver')
}
if ($Simulate) {
    $mock=[pscustomobject]@{DeviceID='ROOT\DISPLAY\0001';DriverVersion='26.12.3.103';DriverProviderName='MikeTheTech';IsSigned=$true;DeviceName='Virtual Display Driver'}
    if (!(Test-VddIdentity $mock)) {throw 'Expected match'}
    $mock.DeviceName='OrayIddDriver Device'
    if (Test-VddIdentity $mock) {throw 'Unexpected match'}
    'PASS: isolated candidate, rejected unrelated display'
    return
}
if (!$Arm -or [Console]::IsInputRedirected) {throw '需要独立交互式控制台及显式 -Arm 参数'}
if (!([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {throw '需要管理员权限'}
$before=@(Get-PnpDevice -Class Display)
if (@(Get-VddCandidate).Count -or ($before.FriendlyName -contains 'Virtual Display Driver')) {throw '已有同类设备，拒绝接管'}
$end=[DateTime]::UtcNow.AddMinutes(5)
Write-Host '仅等待首次安装指定版本的虚拟显示器，五分钟后停止等待。'
do {
    Start-Sleep -Milliseconds 500
    $found=@(Get-VddCandidate)
    if ([DateTime]::UtcNow -gt $end) {throw '等待超时，请勿继续安装'}
} until ($found.Count)
$id=$found[0].DeviceID
if ($before.InstanceId -contains $id) {throw '设备已存在'}
function Assert-VddOwnership {
    $now=@(Get-VddCandidate)
    if ($now.Count -ne 1 -or $now[0].DeviceID -ne $id -or $now[0].InfName -ne $found[0].InfName -or !(Test-VddIdentity $now[0])) {throw '驱动身份不明确，停止操作'}
    $hw=(Get-PnpDeviceProperty -InstanceId $id -KeyName DEVPKEY_Device_HardwareIds).Data
    if (!(@($hw) -contains 'Root\MttVDD' -or @($hw) -contains 'MttVDD')) {throw '硬件 ID 不符'}
}
Assert-VddOwnership
while ([Console]::KeyAvailable) { [void][Console]::ReadKey($true) }
Write-Host '实体主屏正常请按 Y 保留，30 秒未确认将禁用本次新增设备。'
$timer=[Diagnostics.Stopwatch]::StartNew()
while ($timer.Elapsed.TotalSeconds -lt 30) {
    if ([Console]::KeyAvailable -and [Console]::ReadKey($true).Key -eq 'Y') {return}
    Start-Sleep -Milliseconds 150
}
Assert-VddOwnership
& "$env:SystemRoot\System32\pnputil.exe" /disable-device $id
if ($LASTEXITCODE -ne 0) {throw "禁用失败，错误码 $LASTEXITCODE"}
Write-Host '已请求禁用新增设备，请复核显示布局。驱动包仍保留。'
