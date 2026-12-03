# Project Status — WinDevice Inspector

- Repository: https://github.com/r3v01nter/WinDevice-Inspector
- Default branch: `main`
- Status snapshot: 2026-12-04
- Product direction: complete Windows device and system reliability diagnostics with user-controlled, local-first report export.
- Current work: TASK-0001 Stage B planning baseline R4 passed independent static review.
- Implementation authorization: **Not granted**.
- Application source accepted: None.
- Build/test and Windows device validation: Not run.

For the authoritative live task state, use the Chinese [任务中心](任务中心/README.md), especially [当前任务](任务中心/当前任务.md), [任务索引](任务中心/任务索引.md), and [审查索引](任务中心/审查索引.md).

## Confirmed product baseline

WinDevice Inspector is intended to collect Windows-recognized devices, hardware inventory/state, drivers, interfaces/buses, supported sensors/storage-health information, and OS reliability evidence. It must preserve collection sources, uncertainty, failures, and completeness accounting.

The target report package is a ZIP containing:
- Canonical JSON evidence.
- XLSX device and diagnostic workbook.
- HTML human-readable overview.
- Self-contained AI analysis instructions.

All scans require explicit user initiation and confirmation. Collection is read-only. No automatic upload, telemetry, repair, driver modification, background scan, or unsupported-value guessing is allowed.

## Confirmed engineering decisions

- C# / .NET 10 LTS / WPF; Windows 11 x64 first.
- Root-level `WinDeviceInspector.sln`.
- Separate `WinDeviceInspector.Persistence` project, depending only on Core.
- Core owns stable domain contracts and state rules.
- Collectors use controlled read-only PowerShell child processes; PowerShell 7 and Windows PowerShell 5.1 compatibility must be tested.
- Schema v1 and the R17 status/completeness rules are frozen unless a formal re-review is authorized.

## TASK-0001 status

| Gate | Status |
|---|---|
| R17 core technical static review | Passed |
| R17-DOC-FIX R6 document correction gate | Passed |
| Stage B-Plan R4 planning baseline | Passed |
| Persistence project boundary | Owner-approved |
| Root solution location | Owner-approved |
| Gemini pre-code ZIP | Not generated; owner authorization required |
| `dotnet build/test` | Not run |
| PowerShell 5.1 / 7 runtime checks | Not run |
| WPF Windows 11 validation | Not run |
| Final owner acceptance | Not started |

## Next gate

The owner may explicitly authorize Gemini to prepare `TASK-0001_StageB_PreCode_Draft_NotRun.zip`. This package must be clearly marked not run and include source/project files, file placement manifest, per-file size and SHA-256, and honest validation status. ChatGPT performs independent static review. Only after that review passes may the owner separately authorize Antigravity to build, test, and run the application on Windows 11.

## Historical records

Older R1–R17 and Stage B planning rounds remain preserved in delivery archives, review folders, and historical branches. Their prior conclusions are not rewritten. Current status is maintained in the task center.
