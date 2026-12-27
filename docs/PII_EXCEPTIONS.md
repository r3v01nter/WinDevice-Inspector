# Historical PII Exceptions Ledger (`TASK-0010-S1`)

> **Important**: The files listed below are **NOT** sanitized, **NOT** cleaned, and **NOT** reported as "zero PII".
> They are retained **byte-for-byte unchanged** by explicit project-owner decision.
> This ledger grants **zero** exception for future uploads or modified copies.

## Exact Path + Exact Git Blob SHA Exceptions

An exception matches **only** when **both** the exact repository-relative POSIX path **and** the exact SHA-1 Git blob hash match the bytes on disk (computed directly via Git blob framing `blob <len>\0<bytes>`).

| Exact Repository-Relative Path | Exact Git Blob SHA | Owner Decision | Known Residual Content | Auto-Invalidation Condition |
| :--- | :--- | :--- | :--- | :--- |
| `DELIVERY/INBOX/待交付/TASK-0007/07_测试与构建证据/trx/full-tests.trx` | `1919c404d744c3e5212198b69c59928f0199b0fa` | Retain original bytes untouched (`TASK-0010-S1`) | Historical test-host default `DESKTOP-*` hostname and `runUser` XML attributes | Any 1-byte edit, newline/encoding change, rename, move, or replacement changes the Git blob SHA and immediately invalidates the exception |
| `DELIVERY/INBOX/待交付/TASK-0008/07_测试与构建证据/trx/full-tests.trx` | `ca03f6faf764d1249ac3710a28289193d97048b0` | Retain original bytes untouched (`TASK-0010-S1`) | Historical test-host default `DESKTOP-*` hostname and `runUser` XML attributes | Any 1-byte edit, newline/encoding change, rename, move, or replacement changes the Git blob SHA and immediately invalidates the exception |

## Non-Exception Guarantees

- **No directory, prefix, filename, or wildcard exemptions**: other `.trx` files anywhere in the repository (including under `TASK-0007/`, `TASK-0008/`, `DELIVERY/`, or `tests/`) are scanned strictly by default.
- **No future inheritance**: a newly generated `full-tests.trx` placed at the same path produces a different Git blob SHA and is immediately scanned and failed if it contains PII.
- **Immutable byte protection**: `.gitattributes` marks `*.trx -text` so Git line-ending normalization never mutates these blobs across Windows/Linux runners.
- **CI output separation**: automated test runs upload `.trx` outputs to ephemeral GitHub Actions Artifacts rather than committing new `.trx` files into Git.
- **Owner policy note**: The exceptions above apply strictly to historical repository artifacts. In the WinDevice-Inspector application itself, **live views and raw reports intentionally preserve 100% real data** (including public IPv4/IPv6 addresses) for owner diagnostics; redaction applies only when the user explicitly exports a shareable copy.
