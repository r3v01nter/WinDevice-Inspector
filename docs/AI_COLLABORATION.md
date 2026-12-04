# AI Collaboration and Delivery Workflow

The repository-wide entry point is [AI_AGENT_GUIDE.md](../AI_AGENT_GUIDE.md). The current product baseline is [完整设备诊断与报告导出需求](完整设备诊断与报告导出需求.md). The Chinese [任务中心](任务中心/README.md) tracks the live task; [工作流规范](工作流/README.md) defines execution; [交付中心](../DELIVERY/README.md) manages submissions, reviews, and archives.

## 1. Roles and accountability

### Project owner
- Confirms product decisions and priorities.
- Reviews task briefs and explicitly authorizes execution.
- Uploads deliverables when required, triggers independent review, and makes final acceptance decisions.

### Gemini web / Gemini App — research and task planning
- Reads the current product baseline, task center and relevant history.
- Performs technical research, compares options, and creates self-contained task briefs.
- Does not assume access to Antigravity's local working tree, terminal or Git credentials.
- Does not concurrently modify the same implementation workspace while another agent is implementing.

### Antigravity — authorized implementation and Windows validation
- Reads AI_AGENT_GUIDE.md, product requirements, workflow rules, task center and the authorized task brief.
- Verifies the actual model, workspace, terminal, Git permissions, dependencies and test environment before work.
- Implements only the authorized scope; performs tests that can actually be run; records unrun tests honestly.
- Uses a task/round-specific branch and the single delivery inbox when remote Git operations are available.
- Must not push main, force-push, rewrite history, merge a PR, expand scope or self-approve.
- Model availability is session-dependent. If the requested model or capability is unavailable, report the limitation and wait for the owner's decision; no silent substitution.

### ChatGPT — independent reviewer and documentation/archive maintainer
- Reviews the exact branch/commit and actual files after the owner explicitly triggers review.
- Checks task compliance, privacy/security, tests and evidence independently.
- Produces review reports and precise rework requirements.
- Maintains documentation indexes and delivery archives within the authorized scope.
- Does not replace the owner's authorization or final acceptance.

## 2. Task brief requirements
Every task brief must include stable task ID and round, baseline SHA, objectives and non-goals, authorized file scope, constraints, ordered steps, acceptance criteria, test commands, delivery format, branch name, evidence requirements and stop conditions. Use [任务书模板](templates/任务书模板.md).

## 3. Capability and access limits
- A public repository link provides read context only; it does not prove local filesystem, terminal, Git or Windows test capability.
- The executing agent records each capability as Available / Unavailable / Unverified in [能力核验清单](工作流/能力核验清单.md).
- Tests not actually executed must be marked Not run, never Passed.
- If the baseline changes, permissions are missing or requirements conflict, stop and report instead of guessing.

## 4. Standard task cycle
1. Gemini web analyzes the product baseline and repository context, then writes or updates a standalone task brief.
2. The owner reviews and explicitly authorizes the task.
3. Antigravity verifies capabilities and independently implements the authorized scope.
4. The implementation agent performs available checks and writes a truthful completion receipt, file manifest and SHA-256.
5. The owner verifies the branch/commit or package and explicitly asks ChatGPT to review.
6. ChatGPT independently reviews the exact submission. If changes are needed, Gemini web prepares the next rework brief; the owner authorizes it.
7. After review, original delivery and review report are archived; indexes are updated; only processed inbox contents are cleared.
8. Final acceptance and task closure require the owner's explicit decision.

## 5. Required completion receipt
Task ID and round; actual model/tool used; baseline SHA; branch and commit SHA if pushed; ZIP SHA-256 if applicable; file manifest; repository changes; actual commands and exit codes; test results; unrun tests and reasons; deviations, risks and known limitations.

## 6. Status separation
Production complete, branch pushed, independent review passed, local verification passed, owner accepted and archived are distinct states. Never conflate them.
