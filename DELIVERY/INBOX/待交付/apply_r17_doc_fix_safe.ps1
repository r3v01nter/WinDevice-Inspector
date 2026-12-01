<#
.SYNOPSIS
    TASK-0001-R17-DOC-FIX 安全补正脚本（R2 修订版：仅从本轮 DOC-FIX 提交提取并强制比对预期 SHA-256）
.DESCRIPTION
    1. 先检查当前目录为 Git 仓库且工作区绝对洁净；
    2. 严禁从历史误提交 cb22ac56... 提取文件，仅从本轮 DOC-FIX 交付提交 (394430bb9310c6feafac75166bf30b1f20067e85) 以字节级原样提取增强版任务书与回执补正追加块至独立临时目录；
    3. 对每个提取文件执行 SHA-256 计算并与脚本内置的明确预期值逐一比对，任一不匹配立即终止；
    4. 检出 delivery/TASK-0001-R17 并严格断言分支名与 HEAD == 2d780f3a6a57c4160ed51e6b963a5b09ee135cce；
    5. 写入任何目标文件前先做存在性检查与内容哈希比对，禁止无条件覆盖或强制覆盖解压；
    6. 任何失败立即终止并输出原因，绝不自动回滚用户已有文件。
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

# 0. 硬拦截：禁止将历史误提交作为正式补正来源
if ($SourceDocFixCommit.Trim().ToLowerInvariant().StartsWith("cb22ac56")) {
    throw "安全策略拦截：禁止从历史 main 误提交 ($SourceDocFixCommit) 提取补正材料，必须使用本轮 DOC-FIX 专用分支交付提交。"
}

# 1. 核验工作区绝对洁净
$dirty = git status --porcelain
Assert-GitSuccess "git status --porcelain"
if (-not [string]::IsNullOrWhiteSpace(($dirty | Out-String))) {
    throw "工作区不洁净，存在未提交变更，拒绝切换分支或修改文件：`n$($dirty -join "`n")"
}
Write-StepLog "PASS" "工作区洁净检查通过。"

# 2. 核验指定提交均真实存在于对象库中
git cat-file -e "$SourceDocFixCommit^{commit}" 2>$null
Assert-GitSuccess "核验本轮 DOC-FIX 源提交 $SourceDocFixCommit"
git cat-file -e "$ExpectedR17Commit^{commit}" 2>$null
Assert-GitSuccess "核验目标 R17 提交 $ExpectedR17Commit"
Write-StepLog "PASS" "源提交 ($SourceDocFixCommit) 与目标 R17 提交 ($ExpectedR17Commit) 均存在。"

# 3. 切分支前，从本轮 DOC-FIX 提交字节级提取材料至独立临时目录，并与明确预期 SHA-256 逐一比对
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
    $gitObj = "{0}:{1}" -f $SourceDocFixCommit, $spec.GitPath
    $outFile = Join-Path $TempStage $spec.LocalName

    git cat-file -e $gitObj 2>$null
    if ($LASTEXITCODE -ne 0) {
        throw "指定 DOC-FIX 提交 $SourceDocFixCommit 中不存在文件：$($spec.GitPath)。已停止，未切换分支。"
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

# 4. 切换至目标分支并严格断言分支名与 HEAD
$currentBranch = (git rev-parse --abbrev-ref HEAD).Trim()
if ($currentBranch -ne $TargetBranch) {
    if ($DryRun) {
        Write-StepLog "DRYRUN" "将执行 git checkout $TargetBranch"
    } else {
        git checkout $TargetBranch
        Assert-GitSuccess "git checkout $TargetBranch"
    }
}

$actualBranch = (git rev-parse --abbrev-ref HEAD).Trim()
$actualHead = (git rev-parse HEAD).Trim()
if (-not $DryRun) {
    if ($actualBranch -ne $TargetBranch) {
        throw "分支断言失败：期望 $TargetBranch，实际为 $actualBranch。已停止。"
    }
    if ($actualHead -ne $ExpectedR17Commit) {
        throw "HEAD 断言失败：期望 $ExpectedR17Commit，实际为 $actualHead（存在其他后续提交，按规则必须停止并汇报）。"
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

# 6. 完成回执存在性检查与受控追加（仅当目标存在且不含标记时追加，不覆盖原文）
$ReceiptRel = "DELIVERY/INBOX/待交付/TASK-0001_阶段A_R17_完成回执.md"
$ReceiptFull = Join-Path $RepoRoot $ReceiptRel
if (-not (Test-Path -LiteralPath $ReceiptFull)) {
    throw "未找到目标完成回执文件：$ReceiptRel，已停止。"
}
$receiptText = [System.IO.File]::ReadAllText($ReceiptFull, [System.Text.UTF8Encoding]::new($false))
$marker = "## 五、R17 Git 追溯与文档补正记录"
if ($receiptText.Contains($marker)) {
    Write-StepLog "INFO" "完成回执已包含追溯补正区块，跳过修改。"
} else {
    $patchText = [System.IO.File]::ReadAllText((Join-Path $TempStage "receipt_patch.md"), [System.Text.UTF8Encoding]::new($false))
    if ($DryRun) {
        Write-StepLog "DRYRUN" "将向 $ReceiptRel 末尾无损追加补正区块（保留全部原文）。"
    } else {
        $updated = $receiptText.TrimEnd() + "`r`n`r`n" + $patchText.Trim() + "`r`n"
        [System.IO.File]::WriteAllText($ReceiptFull, $updated, [System.Text.UTF8Encoding]::new($false))
        Write-StepLog "PASS" "已向 $ReceiptRel 无损追加补正区块（保留原 9 项证据与 stdout）。"
    }
}

Write-StepLog "DONE" "安全补正脚本执行完毕。临时目录保留供核验：$TempStage"
