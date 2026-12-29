# Windows PowerShell 5.1 / PowerShell 7. Inventory only.
$ErrorActionPreference = 'Stop'
function Show-InventoryItem {
    param([string]$Title, [scriptblock]$Query)
    Write-Output ("--- " + $Title)
    try {
        $values = @(& $Query)
        if ($values.Count) { $values } else { 'None detected' }
    } catch { Write-Output ("Unavailable: " + $_.Exception.Message) }
}
Show-InventoryItem 'Windows' {
    Get-CimInstance Win32_OperatingSystem | Select-Object Caption, BuildNumber, OSArchitecture | Format-List | Out-String
    [System.Runtime.InteropServices.RuntimeInformation]::OSArchitecture
}
Show-InventoryItem 'CPU' { (Get-CimInstance Win32_Processor).Name }
Show-InventoryItem 'Display adapters (encoding not tested)' {
    Get-CimInstance Win32_VideoController | Select-Object Name, DriverVersion, Status | Format-List | Out-String
}
Show-InventoryItem 'Connected monitors' {
    Get-PnpDevice -PresentOnly -Class Monitor | Select-Object FriendlyName, Status | Format-Table | Out-String
}
Show-InventoryItem '.NET SDK' { dotnet --list-sdks }
Show-InventoryItem 'Git' { git --version }
Show-InventoryItem 'Windows SDK headers' {
    Get-ChildItem "${env:ProgramFiles(x86)}\Windows Kits\10\Include" -Directory | Select-Object -ExpandProperty Name
}
Show-InventoryItem 'Android platform tools' {
    $sdk = $env:ANDROID_HOME
    if (!$sdk) { $sdk = "$env:LOCALAPPDATA\Android\Sdk" }
    $adb = Join-Path $sdk 'platform-tools\adb.exe'
    if (Test-Path -LiteralPath $adb) { & $adb version } else { adb version }
}
Show-InventoryItem 'TCP 38888 listeners' { Get-NetTCPConnection -State Listen | Where-Object { $_.LocalPort -eq 38888 } | Select-Object -ExpandProperty OwningProcess }
Show-InventoryItem 'UDP 38887 bindings' { Get-NetUDPEndpoint | Where-Object { $_.LocalPort -eq 38887 } | Select-Object -ExpandProperty OwningProcess }
