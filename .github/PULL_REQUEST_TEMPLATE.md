## Summary

- What changed and why?
- Related task / issue (if any):

## Checklist

- [ ] Targets `main` via PR (no direct push or force-push to `main`).
- [ ] **Original raw reports stay 100% unredacted** (real IPv4/IPv6/hardware data preserved for owner inspection); redaction applies only to user-initiated shareable exports.
- [ ] No new PII, tokens, private keys, or unredacted device logs committed to Git (CI logs/TRX belong in GitHub Actions Artifacts, not Git).
- [ ] Both CI workflows pass (`build-and-test` and `build-audit-test` when `legacy/` is touched).
- [ ] Honest `NOT VERIFIED` boundaries listed explicitly (e.g., physical XP/Win7, multi-DPI live UI, interactive UAC).
