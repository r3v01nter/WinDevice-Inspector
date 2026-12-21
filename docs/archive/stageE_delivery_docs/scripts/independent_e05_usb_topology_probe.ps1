<#
.SYNOPSIS
  Independent read-only E05 USB topology & record-level 1-to-1 parent-child verification script (TASK-0003-AUDIT-R4).
  Parses Ch06.2 [USB 设备] / [USB Devices] record-by-record (never using two separate full-text regexes!)
  and executes 3 built-in positive/negative verification tests.
#>
param(
    [string]$SanitizedReportPath = "",
    [int]$SampleSize = 8,
    [string]$RawOutPath = "",
    [string]$SanitizedOutPath = ""
)
$ErrorActionPreference = 'Continue'

function Resolve-SafePath([string]$p) {
    if ([string]::IsNullOrWhiteSpace($p)) { return "" }
    return $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($p)
}

function Redact-InstanceId([string]$id) {
    if ([string]::IsNullOrWhiteSpace($id)) { return "<UNKNOWN>" }
    $parts = $id.Split('\')
    if ($parts.Length -ge 3) {
        return ($parts[0] + "\" + $parts[1] + "\<REDACTED_INSTANCE>")
    }
    return $id
}

function Parse-ReportUsbRecords([string]$text) {
    $records = @()
    if ([string]::IsNullOrWhiteSpace($text)) { return $records }
    $lines = $text -split "`r?`n"
    $inUsbDevices = $false
    $current = $null

    foreach ($line in $lines) {
        if ($line -match '^\s*\[(?:USB 设备|USB Devices)\]') {
            $inUsbDevices = $true
            continue
        }
        if ($inUsbDevices -and ($line -match '^={10,}' -or $line -match '^--- \[')) {
            if ($current) { $records += $current; $current = $null }
            $inUsbDevices = $false
            continue
        }
        if (-not $inUsbDevices) { continue }

        if ($line -match '^\s*-\s*\[UsbDevice\]\s*(.+?)\s*\|') {
            if ($current) { $records += $current }
            $current = [ordered]@{
                DeviceName = $Matches[1].Trim()
                InstanceId = ""
                ParentId   = ""
            }
        }
        elseif ($current) {
            if ($line -match 'InstanceId=([^\s|]+)') {
                $current.InstanceId = $Matches[1].Trim()
            }
            if ($line -match 'Parent=([^\s|]+)') {
                $current.ParentId = $Matches[1].Trim()
            }
        }
    }
    if ($current) { $records += $current }
    return $records
}

function Match-SingleUsbRecord([string]$devName, [string]$sanDevId, [string]$indepSanParentId, [object[]]$parsedRecords) {
    if ([string]::IsNullOrWhiteSpace($indepSanParentId) -or $indepSanParentId -eq '<UNKNOWN>') {
        return [ordered]@{ Result = 'UNKNOWN_OR_MISMATCH'; ReportParentId = '<MISSING_INDEPENDENT_PARENT>'; MatchedRecordFound = $false }
    }

    # Find exact candidate records matching BOTH DeviceName AND SanitizedDeviceId (never global text search!)
    $candidates = @($parsedRecords | Where-Object {
        $_.InstanceId -ieq $sanDevId -and $_.DeviceName -ieq $devName
    })
    if ($candidates.Count -eq 0) {
        $candidates = @($parsedRecords | Where-Object { $_.InstanceId -ieq $sanDevId })
    }
    if ($candidates.Count -eq 0) {
        return [ordered]@{ Result = 'MISMATCH'; ReportParentId = '<DEVICE_NOT_FOUND_IN_REPORT>'; MatchedRecordFound = $false }
    }

    foreach ($c in $candidates) {
        $repParent = $c.ParentId
        if ([string]::IsNullOrWhiteSpace($repParent) -or $repParent -eq '[未获取到]' -or $repParent -eq '[NotAvailable]') {
            continue
        }
        if ($repParent -ieq $indepSanParentId) {
            return [ordered]@{ Result = 'MATCH'; ReportParentId = $repParent; MatchedRecordFound = $true }
        }
    }

    $firstParent = $candidates[0].ParentId
    if ([string]::IsNullOrWhiteSpace($firstParent) -or $firstParent -eq '[未获取到]' -or $firstParent -eq '[NotAvailable]') {
        return [ordered]@{ Result = 'UNKNOWN_OR_MISMATCH'; ReportParentId = $firstParent; MatchedRecordFound = $true }
    }
    return [ordered]@{ Result = 'MISMATCH'; ReportParentId = $firstParent; MatchedRecordFound = $true }
}

# Built-in 3-case positive & negative self-tests (required by TASK-0003-AUDIT-R4 Section III.5)
$syntheticReport = @"
  [USB 设备] (3)
    - [UsbDevice] DevA | 连接状态=Connected | 状态=OK | ProblemCode=0
        InstanceId=USB\VID_1111&PID_AAAA\<REDACTED_INSTANCE> | VID=1111 PID=AAAA Serial=[未获取到]
        Manufacturer=Test | Parent=USB\VID_1111&PID_0001\<REDACTED_INSTANCE> | 协议/速度=[未获取到]
    - [UsbDevice] DevB | 连接状态=Connected | 状态=OK | ProblemCode=0
        InstanceId=USB\VID_2222&PID_BBBB\<REDACTED_INSTANCE> | VID=2222 PID=BBBB Serial=[未获取到]
        Manufacturer=Test | Parent=USB\ROOT_HUB30\<REDACTED_INSTANCE> | 协议/速度=[未获取到]
    - [UsbDevice] DevC | 连接状态=Connected | 状态=OK | ProblemCode=0
        InstanceId=USB\VID_3333&PID_CCCC\<REDACTED_INSTANCE> | VID=3333 PID=CCCC Serial=[未获取到]
        Manufacturer=Test | Parent=[未获取到] | 协议/速度=[未获取到]
"@
$synParsed = Parse-ReportUsbRecords $syntheticReport
$t1 = Match-SingleUsbRecord "DevA" "USB\VID_1111&PID_AAAA\<REDACTED_INSTANCE>" "USB\VID_1111&PID_0001\<REDACTED_INSTANCE>" $synParsed
$t2 = Match-SingleUsbRecord "DevA" "USB\VID_1111&PID_AAAA\<REDACTED_INSTANCE>" "USB\ROOT_HUB30\<REDACTED_INSTANCE>" $synParsed
$t3 = Match-SingleUsbRecord "DevC" "USB\VID_3333&PID_CCCC\<REDACTED_INSTANCE>" "USB\ROOT_HUB30\<REDACTED_INSTANCE>" $synParsed

$selfTests = [ordered]@{
    case1_correct_pair_matches               = ($t1.Result -eq 'MATCH')
    case2_cross_record_parent_is_mismatch    = ($t2.Result -eq 'MISMATCH')
    case3_missing_parent_is_unknown_mismatch = ($t3.Result -eq 'UNKNOWN_OR_MISMATCH')
    all_self_tests_passed                    = ($t1.Result -eq 'MATCH' -and $t2.Result -eq 'MISMATCH' -and $t3.Result -eq 'UNKNOWN_OR_MISMATCH')
}

$ctrls = @(Get-CimInstance Win32_USBController)
$hubs  = @(Get-CimInstance Win32_USBHub)
$usbPnp = @(Get-CimInstance Win32_PnPEntity | Where-Object { $_.DeviceID -like 'USB\*' })
$knownIds = [System.Collections.Generic.HashSet[string]]::new([System.StringComparer]::OrdinalIgnoreCase)
foreach ($c in $ctrls) { [void]$knownIds.Add($c.DeviceID) }
foreach ($h in $hubs)  { [void]$knownIds.Add($h.DeviceID) }
$usbDevs = @($usbPnp | Where-Object { -not $knownIds.Contains($_.DeviceID) })

$reportText = ""
$resolvedReportPath = Resolve-SafePath $SanitizedReportPath
if ($resolvedReportPath -and [System.IO.File]::Exists($resolvedReportPath)) {
    $reportText = [System.IO.File]::ReadAllText($resolvedReportPath, [System.Text.Encoding]::UTF8)
}
$parsedReportRecords = Parse-ReportUsbRecords $reportText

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
    $matchObj = Match-SingleUsbRecord $dev.Name $sanDevId $sanParentId $parsedReportRecords
    if ($matchObj.Result -eq 'MATCH') { $matchedCount++ }

    $sampledRaw += [ordered]@{
        DeviceName                   = $dev.Name
        DeviceInstanceId             = $dev.DeviceID
        IndependentParentId          = $parentId
        ReportSanitizedParentId      = $matchObj.ReportParentId
        ParentRole                   = $parentRole
        Source                       = "Get-PnpDeviceProperty(DEVPKEY_Device_Parent)"
        PairMatchResult              = $matchObj.Result
    }
    $sampledSan += [ordered]@{
        DeviceName                   = $dev.Name
        SanitizedDeviceId            = $sanDevId
        IndependentSanitizedParentId = $sanParentId
        ReportSanitizedParentId      = $matchObj.ReportParentId
        ParentRole                   = $parentRole
        Source                       = "Get-PnpDeviceProperty(DEVPKEY_Device_Parent)"
        PairMatchResult              = $matchObj.Result
    }
}

$unsampledCount = [Math]::Max(0, $usbDevs.Count - $sampledSan.Count)
$summary = [ordered]@{
    usb_controllers_count             = $ctrls.Count
    usb_hubs_count                    = $hubs.Count
    usb_devices_excl_hubs_count       = $usbDevs.Count
    parsed_report_usb_records_count   = $parsedReportRecords.Count
    sampled_devices_count             = $sampledSan.Count
    sampled_parent_present_count      = @($sampledSan | Where-Object { $_.IndependentSanitizedParentId -ne '<UNKNOWN>' }).Count
    sampled_record_pair_matched_count = $matchedCount
    unsampled_devices_count           = $unsampledCount
    hub_count_verdict                 = "NOT VERIFIED (independent 13 vs report 14)"
    unsampled_verdict                 = if ($unsampledCount -gt 0) { "NOT VERIFIED (unsampled nodes not independently checked)" } else { "All USB devices sampled" }
}

$sanPayload = [ordered]@{ self_tests = $selfTests; summary = $summary; sampled_topology = $sampledSan }
$rawPayload = [ordered]@{ self_tests = $selfTests; summary = $summary; sampled_topology = $sampledRaw }

$sanJson = $sanPayload | ConvertTo-Json -Depth 5
Write-Output $sanJson

$utf8NoBom = New-Object System.Text.UTF8Encoding($false)
$resolvedRawOut = Resolve-SafePath $RawOutPath
$resolvedSanOut = Resolve-SafePath $SanitizedOutPath
if ($resolvedRawOut) {
    [System.IO.File]::WriteAllText($resolvedRawOut, ($rawPayload | ConvertTo-Json -Depth 5), $utf8NoBom)
}
if ($resolvedSanOut) {
    [System.IO.File]::WriteAllText($resolvedSanOut, $sanJson, $utf8NoBom)
}
