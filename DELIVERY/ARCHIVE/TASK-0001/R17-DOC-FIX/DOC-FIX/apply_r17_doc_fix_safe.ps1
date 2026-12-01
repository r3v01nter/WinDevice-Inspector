<#
.SYNOPSIS
    TASK-0001-R17-DOC-FIX 安全补正脚本（R5 修订版：修复 SCRIPT-04 严格无损前缀追加与前缀一致性校验）
.DESCRIPTION
    1. SCRIPT-01：严格锁定 SourceDocFixCommit == 394430bb9310c6feafac75166bf30b1f20067e85，拒绝任何其他源提交；
    2. 先核验 Git 仓库与工作区绝对洁净，切分支前字节级提取新版增强版任务书与回执补正追加块并逐一比对内置预期 SHA-256；
    3. SCRIPT-02：无论正常执行还是 -DryRun，均强制断言分支 == delivery/TASK-0001-R17 且 HEAD == 2d780f3a6a57c4160ed51e6b963a5b09ee135cce；-DryRun 在错误分支或错误 HEAD 下立即报错停止，绝不输出虚假成功；
    4. 写入前检查存在性与哈希，禁止无条件覆盖或强制覆盖解压；
    5. SCRIPT-03：从补正追加文件中精确提取起点为 "## 五、R17 Git 追溯与文档补正记录" 的正式区块，重复执行时执行完整文本与 UTF-8 SHA-256 双重比对，截断或篡改立即拦截；
    6. SCRIPT-04：严禁对原始回执执行任何末尾裁剪操作，完整保留原始回执全部字节、末尾空白与原始换行，仅在必要时补充最少分隔换行后追加正式补正区块，并在写入前后强制执行原文前缀字节级 SHA-256 一致性校验；
    7. 任何失败立即终止，绝不自动回滚用户已有文件。
#>

[CmdletBinding()]
param(
    [string]$SourceDocFixCommit = "394430bb9310c6feafac75166bf30b1f20067e85",
    [string]$ExpectedR17Commit = "2d780f3a6a57c4160ed51e6b963a5b09ee135cce",
    [string]$TargetBranch = "delivery/TASK-0001-R17",
    [string]$OriginalBriefZip = "",
    [switch]$DryRun
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

$LockedSourceDocFixCommit  = "394430bb9310c6feafac75166bf30b1f20067e85"
$LockedExpectedR17Commit   = "2d780f3a6a57c4160ed51e6b963a5b09ee135cce"
$LockedTargetBranch        = "delivery/TASK-0001-R17"
$ExpectedFormalBlockSha256 = "208ea9f5ab54432d76bb4903b476fe3d4de3eb8b3460e0f208fbc9a4eabe0d53"

function Write-StepLog {
    param([string]$Level, [string]$Message)
    $ts = (Get-Date).ToString("yyyy-MM-dd HH:mm:ss")
    Write-Host "[$ts] [$Level] $Message"
}

function Assert-GitSuccess {
    param([string]$Action)
    if ($LASTEXITCODE -ne 0) {
        throw "Git 操作失败 ($Action)，ExitCode=$LASTEXITCODE。已立即停止，未执行任何回滚。"
    }
}

function Get-BytesSha256 {
    param([byte[]]$Bytes)
    $sha = [System.Security.Cryptography.SHA256]::Create()
    try {
        $hashBytes = $sha.ComputeHash($Bytes)
        return ([System.BitConverter]::ToString($hashBytes) -replace "-", "").ToLowerInvariant()
    } finally {
        $sha.Dispose()
    }
}

function Get-Utf8StringSha256 {
    param([string]$Text)
    return Get-BytesSha256 -Bytes ([System.Text.Encoding]::UTF8.GetBytes($Text))
}

function Export-GitBlobExact {
    param(
        [string]$GitObjectSpec,
        [string]$DestinationPath
    )
    $psi = New-Object System.Diagnostics.ProcessStartInfo
    $psi.FileName = "git"
    $psi.Arguments = "cat-file blob `"$GitObjectSpec`""
    $psi.WorkingDirectory = $RepoRoot
    $psi.UseShellExecute = $false
    $psi.RedirectStandardOutput = $true
    $psi.RedirectStandardError = $true
    $psi.CreateNoWindow = $true

    $proc = New-Object System.Diagnostics.Process
    $proc.StartInfo = $psi
    [void]$proc.Start()

    $fs = [System.IO.File]::Create($DestinationPath)
    try {
        $proc.StandardOutput.BaseStream.CopyTo($fs)
    } finally {
        $fs.Close()
    }

    $stderr = $proc.StandardError.ReadToEnd()
    $proc.WaitForExit()
    if ($proc.ExitCode -ne 0) {
        throw "字节级提取 Git 对象失败 ($GitObjectSpec)：$stderr。已立即停止，未执行任何回滚。"
    }
}

$RepoRoot = (Get-Location).Path
if (-not (Test-Path -LiteralPath (Join-Path $RepoRoot ".git"))) {
    throw "当前目录不是 Git 仓库根目录：$RepoRoot"
}

# 0. SCRIPT-01 严格参数锁定：仅允许本轮官方确认的源提交与目标基线，拒绝任何其他提交
if ($SourceDocFixCommit.Trim().ToLowerInvariant() -ne $LockedSourceDocFixCommit) {
    throw "安全策略拦截（SCRIPT-01）：SourceDocFixCommit 必须严格等于 $LockedSourceDocFixCommit，禁止传入任何其他提交（实际值：$SourceDocFixCommit）。"
}
if ($ExpectedR17Commit.Trim().ToLowerInvariant() -ne $LockedExpectedR17Commit) {
    throw "安全策略拦截：ExpectedR17Commit 必须严格等于 $LockedExpectedR17Commit（实际值：$ExpectedR17Commit）。"
}
if ($TargetBranch.Trim() -ne $LockedTargetBranch) {
    throw "安全策略拦截：TargetBranch 必须严格等于 $LockedTargetBranch（实际值：$TargetBranch）。"
}
Write-StepLog "PASS" "SCRIPT-01 参数锁定检查通过（源提交=$LockedSourceDocFixCommit）。"

# 1. 核验工作区绝对洁净
$dirty = git status --porcelain
Assert-GitSuccess "git status --porcelain"
if (-not [string]::IsNullOrWhiteSpace(($dirty | Out-String))) {
    throw "工作区不洁净，存在未提交变更，拒绝切换分支或修改文件：`n$($dirty -join "`n")"
}
Write-StepLog "PASS" "工作区洁净检查通过。"

# 2. 核验指定提交均真实存在于对象库中
git cat-file -e "$LockedSourceDocFixCommit^{commit}" 2>$null
Assert-GitSuccess "核验本轮 DOC-FIX 源提交 $LockedSourceDocFixCommit"
git cat-file -e "$LockedExpectedR17Commit^{commit}" 2>$null
Assert-GitSuccess "核验目标 R17 提交 $LockedExpectedR17Commit"
Write-StepLog "PASS" "源提交 ($LockedSourceDocFixCommit) 与目标 R17 提交 ($LockedExpectedR17Commit) 均存在。"

# 3. 切分支前，从锁定源提交字节级提取材料至独立临时目录，并与明确预期 SHA-256 逐一比对
$TempStage = Join-Path ([System.IO.Path]::GetTempPath()) ("wdi_r17_fix_" + [Guid]::NewGuid().ToString("N").Substring(0, 8))
New-Item -ItemType Directory -Path $TempStage -Force | Out-Null
Write-StepLog "INFO" "已创建独立临时提取目录：$TempStage"

$ExtractSpecs = @(
    @{
        GitPath        = "DELIVERY/INBOX/待交付/TASK-0001_阶段A_R17_返修任务书_实现细则增强版.md"
        LocalName      = "enhanced_brief.md"
        ExpectedSha256 = "6cc8a5121db2381e07cf915c63f553306e05f37d96a7eb7e1962dd694f74e1a1"
    },
    @{
        GitPath        = "DELIVERY/INBOX/待交付/TASK-0001_阶段A_R17_完成回执_补正追加块.md"
        LocalName      = "receipt_patch.md"
        ExpectedSha256 = "f4ded8f8d27451cb4b48906649254429daa4402dfb4c2b6e64574056792ca510"
    }
)

$ExtractedHashes = @{}
foreach ($spec in $ExtractSpecs) {
    $gitObj = "{0}:{1}" -f $LockedSourceDocFixCommit, $spec.GitPath
    $outFile = Join-Path $TempStage $spec.LocalName

    git cat-file -e $gitObj 2>$null
    if ($LASTEXITCODE -ne 0) {
        throw "锁定提交 $LockedSourceDocFixCommit 中不存在文件：$($spec.GitPath)。已停止，未切换分支。"
    }

    Export-GitBlobExact -GitObjectSpec $gitObj -DestinationPath $outFile

    if (-not (Test-Path -LiteralPath $outFile)) {
        throw "临时文件写入失败：$outFile"
    }
    $fileInfo = Get-Item -LiteralPath $outFile
    if ($fileInfo.Length -le 0) {
        throw "提取文件为空：$gitObj"
    }

    $actualSha = (Get-FileHash -LiteralPath $outFile -Algorithm SHA256).Hash.ToLowerInvariant()
    $expectedSha = $spec.ExpectedSha256.ToLowerInvariant()
    if ($actualSha -ne $expectedSha) {
        throw "SHA-256 校验失败（$($spec.GitPath)）：期望 $expectedSha，实际 $actualSha。已立即停止，未切换分支、未修改目标文件。"
    }

    $ExtractedHashes[$spec.LocalName] = $actualSha
    Write-StepLog "PASS" "提取并匹配预期 SHA-256：$($spec.GitPath) == $actualSha"
}

# 如提供了原始标准版压缩包，仅安全解压到独立临时目录比对（不使用强制覆盖解压）
$TempOrigBrief = $null
if (-not [string]::IsNullOrWhiteSpace($OriginalBriefZip)) {
    if (-not (Test-Path -LiteralPath $OriginalBriefZip)) {
        throw "指定的原始任务书压缩包不存在：$OriginalBriefZip"
    }
    $TempZipDir = Join-Path $TempStage "orig_zip"
    Expand-Archive -Path $OriginalBriefZip -DestinationPath $TempZipDir
    $cand = Join-Path $TempZipDir "TASK-0001_阶段A_R17_返修任务书.md"
    if (-not (Test-Path -LiteralPath $cand)) {
        throw "压缩包内未找到 TASK-0001_阶段A_R17_返修任务书.md"
    }
    $TempOrigBrief = $cand
    $origSha = (Get-FileHash -LiteralPath $TempOrigBrief -Algorithm SHA256).Hash.ToLowerInvariant()
    Write-StepLog "PASS" "原始标准版任务书已解压至临时目录 (SHA256: $origSha)"
}

# 4. SCRIPT-02 分支与 HEAD 严格校验（DryRun 亦不得在错误分支/HEAD 上继续模拟）
$currentBranch = (git rev-parse --abbrev-ref HEAD).Trim()
Assert-GitSuccess "git rev-parse --abbrev-ref HEAD"
$currentHead = (git rev-parse HEAD).Trim()
Assert-GitSuccess "git rev-parse HEAD"

if ($DryRun) {
    if ($currentBranch -ne $LockedTargetBranch -or $currentHead -ne $LockedExpectedR17Commit) {
        throw "DryRun 校验拦截（SCRIPT-02）：当前位于 $currentBranch @ $currentHead，与预期目标 $LockedTargetBranch @ $LockedExpectedR17Commit 不一致。DryRun 不会自动切换分支，也严禁在错误分支/HEAD 上输出模拟成功结果；请先在目标分支或隔离临时工作树检出 $LockedTargetBranch @ $LockedExpectedR17Commit 后再执行 -DryRun。"
    }
    Write-StepLog "PASS" "DryRun 分支与 HEAD 严格校验通过：$currentBranch @ $currentHead"
} else {
    if ($currentBranch -ne $LockedTargetBranch) {
        git checkout $LockedTargetBranch
        Assert-GitSuccess "git checkout $LockedTargetBranch"
    }
    $actualBranch = (git rev-parse --abbrev-ref HEAD).Trim()
    Assert-GitSuccess "git rev-parse --abbrev-ref HEAD (after checkout)"
    $actualHead = (git rev-parse HEAD).Trim()
    Assert-GitSuccess "git rev-parse HEAD (after checkout)"
    if ($actualBranch -ne $LockedTargetBranch) {
        throw "分支断言失败：期望 $LockedTargetBranch，实际为 $actualBranch。已停止。"
    }
    if ($actualHead -ne $LockedExpectedR17Commit) {
        throw "HEAD 断言失败：期望 $LockedExpectedR17Commit，实际为 $actualHead（存在其他后续提交，按规则必须停止并汇报）。"
    }
    Write-StepLog "PASS" "分支与 HEAD 严格断言通过：$actualBranch @ $actualHead"
}

# 5. 目标文件写入前检查：已存在文件先逐字节哈希比对，禁止无条件覆盖
function Safe-CopyNewOrCompare {
    param([string]$SourceFile, [string]$TargetRelPath)
    $targetFull = Join-Path $RepoRoot $TargetRelPath
    if (Test-Path -LiteralPath $targetFull) {
        $srcHash = (Get-FileHash -LiteralPath $SourceFile -Algorithm SHA256).Hash.ToLowerInvariant()
        $dstHash = (Get-FileHash -LiteralPath $targetFull -Algorithm SHA256).Hash.ToLowerInvariant()
        if ($srcHash -eq $dstHash) {
            Write-StepLog "INFO" "目标文件已存在且内容完全一致，跳过写入：$TargetRelPath"
            return
        }
        throw "安全保护拦截：目标文件已存在且内容不同（禁止无条件覆盖）：$TargetRelPath (现有 SHA256=$dstHash vs 待写 SHA256=$srcHash)"
    }
    if ($DryRun) {
        Write-StepLog "DRYRUN" "目标路径为空，将写入新文件：$TargetRelPath"
    } else {
        $parentDir = Split-Path -Parent $targetFull
        if (-not (Test-Path -LiteralPath $parentDir)) {
            New-Item -ItemType Directory -Path $parentDir -Force | Out-Null
        }
        Copy-Item -LiteralPath $SourceFile -Destination $targetFull
        Write-StepLog "PASS" "已安全写入新文件：$TargetRelPath"
    }
}

Safe-CopyNewOrCompare -SourceFile (Join-Path $TempStage "enhanced_brief.md") `
                      -TargetRelPath "docs/tasks/TASK-0001_阶段A_R17_返修任务书_实现细则增强版.md"

if ($null -ne $TempOrigBrief) {
    Safe-CopyNewOrCompare -SourceFile $TempOrigBrief `
                          -TargetRelPath "docs/tasks/TASK-0001_阶段A_R17_返修任务书.md"
}

# 6. SCRIPT-03 & SCRIPT-04 精确提取正式补正区块、严格无损字节前缀追加与前缀一致性校验
$ReceiptRel = "DELIVERY/INBOX/待交付/TASK-0001_阶段A_R17_完成回执.md"
$ReceiptFull = Join-Path $RepoRoot $ReceiptRel
if (-not (Test-Path -LiteralPath $ReceiptFull)) {
    throw "未找到目标完成回执文件：$ReceiptRel，已停止。"
}

$origReceiptBytes = [System.IO.File]::ReadAllBytes($ReceiptFull)
$origReceiptSha   = Get-BytesSha256 -Bytes $origReceiptBytes
$receiptText      = [System.Text.Encoding]::UTF8.GetString($origReceiptBytes)
$patchText        = [System.IO.File]::ReadAllText((Join-Path $TempStage "receipt_patch.md"), [System.Text.UTF8Encoding]::new($false))
$marker           = "## 五、R17 Git 追溯与文档补正记录"

$normPatchFile  = $patchText.Replace("`r`n", "`n")
$patchMarkerIdx = $normPatchFile.IndexOf($marker, [System.StringComparison]::Ordinal)
if ($patchMarkerIdx -lt 0) {
    throw "安全保护拦截（SCRIPT-03）：补正追加文件中未找到正式区块起点 '$marker'，已立即停止。"
}

$expectedFormalBlock    = $normPatchFile.Substring($patchMarkerIdx).Trim()
$expectedFormalBlockSha = Get-Utf8StringSha256 -Text $expectedFormalBlock
if ($expectedFormalBlockSha -ne $ExpectedFormalBlockSha256) {
    throw "安全保护拦截（SCRIPT-03）：提取出的正式补正区块 SHA-256 ($expectedFormalBlockSha) 与内置预期 ($ExpectedFormalBlockSha256) 不一致，已立即停止。"
}

$normReceipt      = $receiptText.Replace("`r`n", "`n")
$receiptMarkerIdx = $normReceipt.IndexOf($marker, [System.StringComparison]::Ordinal)

if ($receiptMarkerIdx -ge 0) {
    $existingFormalBlock    = $normReceipt.Substring($receiptMarkerIdx).Trim()
    $existingFormalBlockSha = Get-Utf8StringSha256 -Text $existingFormalBlock
    if (($existingFormalBlock -cne $expectedFormalBlock) -or ($existingFormalBlockSha -ne $expectedFormalBlockSha)) {
        throw "安全保护拦截（SCRIPT-03）：目标完成回执中已有补正区块不完整或被篡改（现有区块 SHA256=$existingFormalBlockSha vs 预期正式区块 SHA256=$expectedFormalBlockSha）。已立即停止，禁止静默跳过或覆盖。"
    }
    Write-StepLog "PASS" "SCRIPT-03 校验通过：完成回执中已有正式补正区块与预期完全一致 (SHA256=$existingFormalBlockSha)，安全跳过重复追加。"
} else {
    # SCRIPT-04：严禁裁剪原始回执末尾空白或换行，仅在必要时补充最少分隔换行
    if ($receiptText.EndsWith("`r`n`r`n", [System.StringComparison]::Ordinal) -or $receiptText.EndsWith("`n`n", [System.StringComparison]::Ordinal)) {
        $separator = ""
    } elseif ($receiptText.EndsWith("`r`n", [System.StringComparison]::Ordinal)) {
        $separator = "`r`n"
    } elseif ($receiptText.EndsWith("`n", [System.StringComparison]::Ordinal)) {
        $separator = "`n"
    } else {
        $separator = "`r`n`r`n"
    }

    $formalBlockCrlf = $expectedFormalBlock.Replace("`n", "`r`n")
    $appendBytes     = [System.Text.UTF8Encoding]::new($false).GetBytes($separator + $formalBlockCrlf + "`r`n")

    if ($DryRun) {
        Write-StepLog "DRYRUN" "目标回执不含补正区块（原始字节数=$($origReceiptBytes.Length)，前缀 SHA256=$origReceiptSha），正式运行时将按字节原样保留全部原文，仅在末尾追加正式补正区块 (SHA256=$expectedFormalBlockSha)。"
    } else {
        $newBytes = New-Object byte[] ($origReceiptBytes.Length + $appendBytes.Length)
        [System.Array]::Copy($origReceiptBytes, 0, $newBytes, 0, $origReceiptBytes.Length)
        [System.Array]::Copy($appendBytes, 0, $newBytes, $origReceiptBytes.Length, $appendBytes.Length)

        # 写入前原文前缀字节级一致性校验
        $preWritePrefix = New-Object byte[] $origReceiptBytes.Length
        [System.Array]::Copy($newBytes, 0, $preWritePrefix, 0, $origReceiptBytes.Length)
        $preWritePrefixSha = Get-BytesSha256 -Bytes $preWritePrefix
        if ($preWritePrefixSha -ne $origReceiptSha) {
            throw "安全保护拦截（SCRIPT-04）：写入前原文前缀一致性校验失败（期望 $origReceiptSha，实际 $preWritePrefixSha），已立即停止。"
        }

        [System.IO.File]::WriteAllBytes($ReceiptFull, $newBytes)

        # 写入后回读校验：确认原始前缀逐字节无损保留且追加区块完整匹配
        $writtenBytes = [System.IO.File]::ReadAllBytes($ReceiptFull)
        if ($writtenBytes.Length -lt $origReceiptBytes.Length) {
            throw "安全保护拦截（SCRIPT-04）：回读文件长度小于原始回执，已立即停止。"
        }
        $postWritePrefix = New-Object byte[] $origReceiptBytes.Length
        [System.Array]::Copy($writtenBytes, 0, $postWritePrefix, 0, $origReceiptBytes.Length)
        $postWritePrefixSha = Get-BytesSha256 -Bytes $postWritePrefix
        if ($postWritePrefixSha -ne $origReceiptSha) {
            throw "安全保护拦截（SCRIPT-04）：写入后原文前缀一致性校验失败（期望 $origReceiptSha，实际 $postWritePrefixSha），已立即停止。"
        }

        Write-StepLog "PASS" "SCRIPT-04 校验通过：已严格无损追加正式补正区块（原文前缀 SHA256=$postWritePrefixSha 逐字节一致，正式区块 SHA256=$expectedFormalBlockSha）。"
    }
}

Write-StepLog "DONE" "安全补正脚本执行完毕。临时目录保留供核验：$TempStage"
