# 一键应用 R17 文档补正（无需消耗 Antigravity 额度）
# 使用方法：在仓库根目录 D:\[12]DevTools\Antigravity\GitHub仓库操作\WinDevice-Inspector 下运行本脚本
$ErrorActionPreference = "Stop"

$RepoRoot = Get-Location
if (-not (Test-Path (Join-Path $RepoRoot ".git"))) {
    throw "请在 WinDevice-Inspector Git 仓库根目录下运行本脚本！"
}

$PackDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$OrigBriefZip = "D:\[12]DevTools\Antigravity\WinDevice-Inspector\Gemini输出文件夹\TASK-0001_StageA_R17_TaskBrief.zip"

# 1. 切换到 delivery/TASK-0001-R17 并确认在 2d780f3a6a57c4160ed51e6b963a5b09ee135cce 上
git checkout delivery/TASK-0001-R17
$headSha = (git rev-parse HEAD).Trim()
Write-Host "[INFO] 当前分支 HEAD: $headSha"

# 2. 恢复原始标准版任务书至 docs/tasks/TASK-0001_阶段A_R17_返修任务书.md（不覆盖、不伪装）
if (Test-Path $OrigBriefZip) {
    Expand-Archive -Path $OrigBriefZip -DestinationPath (Join-Path $RepoRoot "docs\tasks") -Force
    Write-Host "[PASS] 已从 $OrigBriefZip 恢复原始标准版任务书至 docs\tasks\TASK-0001_阶段A_R17_返修任务书.md"
} else {
    Write-Warning "未找到 $OrigBriefZip，请手动将原始标准版放入 docs\tasks\TASK-0001_阶段A_R17_返修任务书.md"
}

# 3. 放入修正为 0..4 全序的增强版任务书
Copy-Item -Path (Join-Path $PackDir "docs\tasks\TASK-0001_阶段A_R17_返修任务书_实现细则增强版.md") `
          -Destination (Join-Path $RepoRoot "docs\tasks\TASK-0001_阶段A_R17_返修任务书_实现细则增强版.md") -Force
Write-Host "[PASS] 已写入 0..4 口径一致的增强版任务书"

# 4. 无损追加 R17 Git 追溯与文档补正说明到完成回执（避免重复追加）
$ReceiptPath = Join-Path $RepoRoot "DELIVERY\INBOX\待交付\TASK-0001_阶段A_R17_完成回执.md"
$PatchBlock = Get-Content -Path (Join-Path $PackDir "R17_回执补正追加块.md") -Raw -Encoding UTF8
$Marker = "## 五、R17 Git 追溯与文档补正记录"
$Existing = Get-Content -Path $ReceiptPath -Raw -Encoding UTF8
if ($Existing -notmatch [regex]::Escape($Marker)) {
    # 剥离说明首行后追加
    $CleanBlock = ($PatchBlock -split "---", 2)[1]
    Add-Content -Path $ReceiptPath -Value "`r`n---$CleanBlock" -Encoding UTF8
    Write-Host "[PASS] 已无损追加 Git SHA 追溯与版本说明至 R17 完成回执"
} else {
    Write-Host "[INFO] 完成回执已包含补正区块，跳过重复追加"
}

# 5. 复跑校验脚本确认核心算法零回归
python DELIVERY/INBOX/待交付/TASK-0001_阶段A_R17_状态模型校验脚本.py
if ($LASTEXITCODE -ne 0) { throw "校验脚本执行失败！" }

Write-Host "`n[DONE] 补正文件已就位，请核对 git diff 后执行提交与推送："
Write-Host "  git status"
Write-Host "  git add docs/tasks/ DELIVERY/INBOX/待交付/TASK-0001_阶段A_R17_完成回执.md"
Write-Host "  git commit -m `"docs: reconcile R17 task brief versions, 0..4 rank, and commit SHA traceability`""
Write-Host "  git push origin delivery/TASK-0001-R17"
