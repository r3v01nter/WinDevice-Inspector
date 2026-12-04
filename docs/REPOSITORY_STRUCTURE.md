# Repository Structure and File Placement

This document defines where project information, implementation source, tests and delivery records belong. Keep the repository predictable; do not scatter task notes or generated output in the root.

## 1. Maintained layout
- Root: `README.md`, `.gitignore`, and top-level project metadata.
- `src/`: production solution and application/library projects.
- `tests/`: automated test projects, synthetic fixtures and test utilities.
- `docs/`: maintained product and engineering documentation.
- `docs/decisions/`: numbered architecture decision records.
- `docs/tasks/`: task briefs and acceptance criteria.
- `docs/templates/`: reusable task, receipt, review and issue templates.
- `docs/任务中心/`: Chinese task navigation, current task, task index, review index and change record.
- `docs/reviews/`: independent review reports and owner-provided local verification records.
- `docs/issues/`: confirmed defects and retest records.
- `DELIVERY/INBOX/待交付/`: single flat repository delivery inbox, manually populated by the project owner.
- `DELIVERY/REVIEW/`: submitted material awaiting review, rework or historical classification.
- `DELIVERY/ARCHIVE/`: original delivery packages retained by task and round.
- `DELIVERY/TEMPLATES/`: delivery templates.

The `src/` and `tests/` directories currently contain placement notes only. Actual solution/project creation requires a separately authorized implementation task.

## 2. Naming rules
- Solution: `WinDeviceInspector.sln` (or another format only after an explicit tooling decision).
- Product projects: `WinDeviceInspector.<Area>`.
- Test projects: `WinDeviceInspector.<Area>.Tests`.
- New task briefs: `TASK-000X_中文任务名称.md`, retaining the stable task ID.
- Existing task briefs retain their established paths unless an explicit migration is planned.
- Review reports: `REV-任务编号-R轮次_审查报告.md`.
- Architecture decisions: `ADR-000X-short-description.md`.
- Synthetic fixtures: descriptive names with no real user/device identifiers.
- Avoid duplicate names such as final, final2, or latest-new.

## 3. Documentation ownership
- Product scope and user behavior: `完整设备诊断与报告导出需求.md` (authoritative); `PRODUCT_REQUIREMENTS.md` is its English summary.
- Technical boundaries and data flow: `TECHNICAL_ARCHITECTURE.md`, reconciled after current impact review.
- Why a major choice was made: ADR under `decisions/`.
- Work to be implemented: task brief under `tasks/`.
- Current task and lifecycle: `任务中心/`.
- Current verified project summary: `PROJECT_STATUS.md`.
- Future sequencing: `ROADMAP.md`.
- AI roles and handoff: `AI_AGENT_GUIDE.md`, `AI_COLLABORATION.md` and `AI_交付操作手册.md`.

If documents disagree, stop and report the conflict. Do not silently invent a third interpretation. Latest owner-confirmed product requirements take precedence over stale summaries; accepted architecture decisions and frozen contracts require explicit impact review before change.

## 4. Delivery handling
- The project owner downloads and checks Gemini-produced files, then manually uploads them to `DELIVERY/INBOX/待交付/` on the task/round-specific branch.
- Do not create a second inbox or restore obsolete `DELIVERY/INBOX/TASK-XXXX/` paths.
- Do not place real scan exports, credentials, tokens, private keys, browser profiles or personal files in the repository.
- Implementation changes remain on the authorized task branch until review and applicable owner approval gates are complete.
- Preserve original delivery rounds in task-specific archive paths; never overwrite earlier rounds.
- Keep README placeholders in inbox/archive; Git does not track empty directories.

## 5. Generated and local-only data
The following must not be committed:
- Actual scan results from a user's computer.
- Local application history or database files.
- Build output such as `bin/` and `obj/`.
- IDE/user-specific settings.
- Logs that may contain machine identifiers or personal paths.
- Credentials, tokens, certificates/private keys, browser profiles or local AI staging contents.

Update the root `.gitignore` when new build tooling is introduced.
