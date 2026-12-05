<#
.SYNOPSIS
  Independent read-only E05 USB topology & parent-child 1-to-1 verification script (TASK-0003-AUDIT-R3).
  Compares DEVPKEY_Device_Parent for sampled USB devices against the sanitized Stage E report.
#>
param(
    [string]$SanitizedReportPath = "",
    [int]$SampleSize = 8,
    [string]$RawOutPath = "",
    [string]$SanitizedOutPath = ""
)
$ErrorActionPreference = 'Continue'

function Redact-InstanceId([string]$id) {
    if ([string]::IsNullOrWhiteSpace($id)) { return "<UNKNOWN>" }
    $parts = $id.Split('\')
    if ($parts.Length -ge 3) {
        return ($parts[0] + "\" + $parts[1] + "\<REDACTED_INSTANCE>")
    }
    return $id
}

$ctrls = @(Get-CimInstance Win32_USBController)
$hubs  = @(Get-CimInstance Win32_USBHub)
$usbPnp = @(Get-CimInstance Win32_PnPEntity | Where-Object { $_.DeviceID -like 'USB\*' })
$knownIds = [System.Collections.Generic.HashSet[string]]::new([System.StringComparer]::OrdinalIgnoreCase)
foreach ($c in $ctrls) { [void]$knownIds.Add($c.DeviceID) }
foreach ($h in $hubs)  { [void]$knownIds.Add($h.DeviceID) }
$usbDevs = @($usbPnp | Where-Object { -not $knownIds.Contains($_.DeviceID) })

$reportText = ""
if ($SanitizedReportPath) {
    $resolvedReportPath = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($SanitizedReportPath)
    if ([System.IO.File]::Exists($resolvedReportPath)) {
        $reportText = [System.IO.File]::ReadAllText($resolvedReportPath, [System.Text.Encoding]::UTF8)
    }
}

$sampledRaw = @()
$sampledSan = @()
$matchedCount = 0

foreach ($dev in ($usbDevs | Select-Object -First $SampleSize)) {
    $parentProp = Get-PnpDeviceProperty -InstanceId $dev.DeviceID -KeyName 'DEVPKEY_Device_Parent' -ErrorAction SilentlyContinue
    $parentId = if ($parentProp) { [string]$parentProp.Data } else { "" }
    $parentRole = if ($parentId -like 'USB\ROOT_HUB*') { 'RootHub' }
                  elseif ($parentId -like 'USB\*') { 'UsbHubOrComposite' }
                  elseif ($parentId -like 'PCI\*') { 'HostController' }
                  else { 'Unknown' }

    $sanDevId = Redact-InstanceId $dev.DeviceID
    $sanParentId = Redact-InstanceId $parentId

    # Check if sanitized report contains the exact Parent=<sanParentId> pair for this device
    $reportMatched = $false
    if ($reportText) {
        $escapedDev = [regex]::Escape($sanDevId)
        $escapedParent = [regex]::Escape("Parent=" + $sanParentId)
        if ($reportText -match $escapedDev -and $reportText -match $escapedParent) {
            $reportMatched = $true
            $matchedCount++
        }
    }

    $sampledRaw += [ordered]@{
        DeviceName = $dev.Name
        DeviceInstanceId = $dev.DeviceID
        ParentDeviceId = $parentId
        ParentRole = $parentRole
        Source = "Get-PnpDeviceProperty(DEVPKEY_Device_Parent)"
        ReportPairMatched = $reportMatched
    }
    $sampledSan += [ordered]@{
        DeviceName = $dev.Name
        SanitizedDeviceId = $sanDevId
        SanitizedParentId = $sanParentId
        ParentRole = $parentRole
        Source = "Get-PnpDeviceProperty(DEVPKEY_Device_Parent)"
        ReportPairMatched = $reportMatched
    }
}

$unsampledCount = [Math]::Max(0, $usbDevs.Count - $sampledSan.Count)
$summary = [ordered]@{
    usb_controllers_count = $ctrls.Count
    usb_hubs_count = $hubs.Count
    usb_devices_excl_hubs_count = $usbDevs.Count
    sampled_devices_count = $sampledSan.Count
    sampled_parent_present_count = @($sampledSan | Where-Object { $_.SanitizedParentId -ne '<UNKNOWN>' }).Count
    sampled_report_pair_matched_count = $matchedCount
    unsampled_devices_count = $unsampledCount
    unsampled_verdict = if ($unsampledCount -gt 0) { "NOT VERIFIED (unsampled nodes not independently checked)" } else { "All USB devices sampled" }
}

$sanPayload = [ordered]@{ summary = $summary; sampled_topology = $sampledSan }
$rawPayload = [ordered]@{ summary = $summary; sampled_topology = $sampledRaw }

$sanJson = $sanPayload | ConvertTo-Json -Depth 5
Write-Output $sanJson

$utf8NoBom = New-Object System.Text.UTF8Encoding($false)
if ($RawOutPath) {
    $resolvedRaw = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($RawOutPath)
    [System.IO.File]::WriteAllText($resolvedRaw, ($rawPayload | ConvertTo-Json -Depth 5), $utf8NoBom)
}
if ($SanitizedOutPath) {
    $resolvedSan = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($SanitizedOutPath)
    [System.IO.File]::WriteAllText($resolvedSan, $sanJson, $utf8NoBom)
}
