# Release Checklist & Dual-Track Footprint (`T11`)

## Pre-Release Alignment Checklist
- [ ] `src/WinDeviceInspector.App/WinDeviceInspector.App.csproj` `<Version>` / `<AssemblyVersion>` / `<FileVersion>` updated and matches Git tag `vX.Y.Z`.
- [ ] `legacy/WinDeviceInspector-XP/src/wdi_model.h` (`WDI_LEGACY_VERSION`) and `res/app.rc` match the Legacy XP release anchor.
- [ ] `CHANGELOG.md` `[Unreleased]` promoted to release date with commit anchor.
- [ ] All GitHub Actions workflows pass on the exact release commit (`dotnet-flagship-ci.yml`, `legacy-xp-ci.yml`, `release.yml`).
- [ ] `SHA256SUMS.txt` generated in CI and accompanied by GitHub Build Provenance attestation (`actions/attest-build-provenance`).
- [ ] Commercial code signing status honestly declared (currently deferred pending owner decision).
- [ ] Public README screenshots recaptured and version-labeled (do not reuse outdated `v1.2.1`/`rc3` screenshots silently).
- [ ] `docs/PII_EXCEPTIONS.md` reviewed; `python scripts/validate_docs.py` reports `PII_HITS: 0` (aside from documented immutable exceptions).
- [ ] Auto-update explicitly documented as **not implemented** (offline portable design).
- [ ] Real-host verification matrix rows marked honestly (`PASS` only with evidence; otherwise `NOT VERIFIED`).

## Dual-Track Publish Footprint Evaluation
| Packaging Track | Measured Size | Status / Notes |
| :--- | :---: | :--- |
| Self-contained single-file (`win-x64`, `EnableCompressionInSingleFile=true`) | `65,614,121 bytes` (~62.6 MiB) | Verified in PR #29 CI run `53262208767` (zero external .NET install required) |
| Framework-dependent (`--self-contained false`, `win-x64`) | `2,289,901 bytes` (~2.18 MiB total; `WinDeviceInspector.exe` `242,688 bytes`) | Measured locally (`dotnet publish -c Release -r win-x64 --self-contained false`); requires .NET 10 Desktop Runtime pre-installed on host |
| Trimmed single-file (`PublishTrimmed=true`) | `NOT RECOMMENDED YET` | High risk with WPF, `System.Management` WMI, COM interop, and JSON reflection |
| Legacy XP native Win32 C11 (`PE32 i386`) | `399,360 bytes` (~390 KiB) | Verified in PR #29 CI run `53262208730` |
