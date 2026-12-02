$ErrorActionPreference = 'Stop'

Write-Host "=== Read-Only Driver & HidHide Check ===" -ForegroundColor Cyan

$vigemSvc = Get-Service -Name "vigembus" -ErrorAction SilentlyContinue
if ($vigemSvc) {
    Write-Host "ViGEmBus Service: $($vigemSvc.Status) ($($vigemSvc.DisplayName))"
} else {
    Write-Warning "ViGEmBus service ('vigembus') not installed."
}

$hidHideSvc = Get-Service -Name "HidHide" -ErrorAction SilentlyContinue
if ($hidHideSvc) {
    Write-Host "HidHide Service: $($hidHideSvc.Status) ($($hidHideSvc.DisplayName))"
} else {
    Write-Host "HidHide service: Not installed (optional)."
}

Get-PnpDevice |
    Where-Object { $_.FriendlyName -match 'ViGEm|HidHide|Stadia|DualShock|Wireless Controller' -or $_.InstanceId -match 'VIGEM|HIDHIDE|VID_18D1|VID_054C' } |
    Format-Table Status, Class, FriendlyName, InstanceId -AutoSize
