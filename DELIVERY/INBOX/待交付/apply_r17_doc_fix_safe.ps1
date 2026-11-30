<#
.SYNOPSIS
    TASK-0001-R17-DOC-FIX 安全补正脚本（严格非破坏、先提取校验、再核验分支、不无条件覆盖）
.DESCRIPTION
    1. 先检查当前目录为 Git 仓库且工作区绝对洁净；
    2. 在不切换分支前，使用 git show 从指定补正提交 (cb22ac56...) 提取材料至独立临时目录并校验存在性与 SHA-256；
    3. 检出 delivery/TASK-0001-R17 并严格断言分支名与 HEAD == 2d780f3a6a57c4160ed51e6b963a5b09ee135cce；
    4. 写入任何目标文件前先做存在性检查与内容比对，禁止无条件覆盖或 Expand-Archive -Force；
    5. 任何失败立即终止并输出原因，绝不自动回滚用户已有文件。
#>

[CmdletBinding()]
param(
    [string]$SourceMainCommit = "cb22ac56db651922b6907dea9b4ad53b2a99668c",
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

$RepoRoot = (Get-Location).Path
if (-not (Test-Path -LiteralPath (Join-Path $RepoRoot ".git"))) {
    throw "当前目录不是 Git 仓库根目录：$RepoRoot"
}

# 1. 核验工作区绝对洁净
$dirty = git status --porcelain
Assert-GitSuccess "git status --porcelain"
if (-not [string]::IsNullOrWhiteSpace(($dirty | Out-String))) {
    throw "工作区不洁净，存在未提交变更，拒绝切换分支或修改文件：`n$($dirty -join "`n")"
}
Write-StepLog "PASS" "工作区洁净检查通过。"

# 2. 核验指定提交均真实存在于对象库中
git cat-file -e "$SourceMainCommit^{commit}" 2>$null
Assert-GitSuccess "核验源补正提交 $SourceMainCommit"
git cat-file -e "$ExpectedR17Commit^{commit}" 2>$null
Assert-GitSuccess "核验目标 R17 提交 $ExpectedR17Commit"
Write-StepLog "PASS" "源提交 ($SourceMainCommit) 与目标 R17 提交 ($ExpectedR17Commit) 均存在。"

# 3. 先从指定提交用 git show 提取材料到独立临时目录并计算 SHA-256（切分支前完成）
$TempStage = Join-Path ([System.IO.Path]::GetTempPath()) ("wdi_r17_fix_" + [Guid]::NewGuid().ToString("N").Substring(0, 8))
New-Item -ItemType Directory -Path $TempStage -Force | Out-Null
Write-StepLog "INFO" "已创建独立临时提取目录：$TempStage"

$ExtractSpecs = @(
    @{ GitPath = "docs/tasks/TASK-0001_阶段A_R17_返修任务书_实现细则增强版.md"; LocalName = "enhanced_brief.md" },
    @{ GitPath = "DELIVERY/INBOX/待交付/R17_回执补正追加块.md"; LocalName = "receipt_patch.md" }
)

$ExtractedHashes = @{}
foreach ($spec in $ExtractSpecs) {
    $gitObj = "{0}:{1}" -f $SourceMainCommit, $spec.GitPath
    $outFile = Join-Path $TempStage $spec.LocalName
    $rawBytes = $null
    # 使用 git show 检查对象存在性并提取 UTF-8 文本
    git cat-file -e $gitObj 2>$null
    if ($LASTEXITCODE -ne 0) {
        throw "指定提交 $SourceMainCommit 中不存在文件：$($spec.GitPath)。已停止，未切换分支。"
    }
    $content = git show $gitObj
    Assert-GitSuccess "git show $gitObj"
    $joined = ($content -join "`n")
    if ([string]::IsNullOrWhiteSpace($joined)) {
        throw "提取文件为空：$gitObj"
    }
    [System.IO.File]::WriteAllText($outFile, $joined + "`n", [System.Text.UTF8Encoding]::new($false))
    if (-not (Test-Path -LiteralPath $outFile)) {
        throw "临时文件写入失败：$outFile"
    }
    $sha = (Get-FileHash -LiteralPath $outFile -Algorithm SHA256).Hash.ToLowerInvariant()
    $ExtractedHashes[$spec.LocalName] = $sha
    Write-StepLog "PASS" "提取并校验 $($spec.GitPath) -> $($spec.LocalName) (SHA256: $sha)"
}

# 如提供了原始标准版压缩包，仅安全解压到临时目录比对（禁止 Expand-Archive -Force 覆盖目标路径）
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
    Write-StepLog "PASS" "原始标准版任务书已解压至临时目录并校验 (SHA256: $origSha)"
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

# 5. 目标文件写入前检查：已存在文件先逐字节/内容比对，禁止无条件覆盖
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
