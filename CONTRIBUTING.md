# Contributing to WinDevice Inspector

The project is maintaining its product baseline and technical plan. Implementation contributions must follow the current owner-approved task and must not begin from an old task brief alone.

## Before making changes
1. Read `README.md`.
2. Read the [current product requirements](docs/完整设备诊断与报告导出需求.md).
3. Open the Chinese [task center](docs/任务中心/README.md) and check [the current task](docs/任务中心/当前任务.md).
4. Read [Project Overview](docs/PROJECT_OVERVIEW.md), [Product Requirements Summary](docs/PRODUCT_REQUIREMENTS.md), and [Technical Architecture](docs/TECHNICAL_ARCHITECTURE.md).
5. Read [AI Collaboration](docs/AI_COLLABORATION.md) and the active authorized task brief.
6. Inspect the current repository state before editing.

## Non-negotiable behavior
- A scan must never run automatically; every scan requires explicit user action and confirmation.
- Collection is read-only and offline-first.
- Default to requesting administrator permission; if declined, continue with normal-permission collection where possible and report limitations.
- No automatic repair, driver modification, registry cleanup, configuration changes, telemetry or automatic upload.
- Device/PnP enumeration should be comprehensive; other modules should collect targeted, relevant information.
- Preserve source, raw system names, timestamps, errors and collection state. Never fabricate missing values or infer unsupported root causes.
- First-release report is bilingual TXT with fixed sections and Ctrl+F-friendly fields.

## Code and test placement
- Production code belongs in `src/`.
- Automated tests and synthetic fixtures belong in `tests/`.
- Product/engineering documentation belongs in `docs/`.
- Task definitions belong in `docs/tasks/`; new task brief filenames should be Chinese and retain a stable task ID.
- Architecture decisions belong in `docs/decisions/`.
- Current work and review state are indexed in `docs/任务中心/`.

## Change discipline
- Keep changes focused on the active authorized task.
- Explain new dependencies and permission requirements.
- Do not change public data contracts or architecture without documenting the reason and updating the relevant decision/task documents.
- Do not commit real scan data, secrets, credentials, tokens, private keys, or user-specific logs.
- Report exact build/test commands and results. Mark anything not executed as Not run.

## AI-assisted work
Gemini web/App is used for research and task planning; Antigravity performs implementation and local Windows validation when explicitly authorized; ChatGPT provides independent review and documentation maintenance. The project owner controls authorization, repository handoff and final acceptance. Follow `AI_AGENT_GUIDE.md` and the current task linked from the Chinese task center.
