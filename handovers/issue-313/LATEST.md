# Handover · Issue #313

- **Status:** `ready-for-qa`
- **Version / Branch:** `0.7` (`release/0.7`)
- **Commit:** `eb198a0423f0` (`eb198a0423f07e0a5c0f79c3aec8d0b6ab5ca3fa5e55120e59a3f61177330ce6`)
- **Last updated by:** `antigravity-mac` on `macos` at `20261230T074215Z`

## What is done
Shipped Phases 0-4 (GPU/shader/HUD/sim optimizations, QOA radio -184 MB, complete editor logging + F9 Editor tab, Windows-first build/CI/export, cross-PC sync) plus single-source tools/release.json, 2/3/4-part version support (0.7, 0.8, 0.7.1, 1.2.0.1), qa/main + qa/<version> sync, model handovers, and cross-IDE rules (AGENTS.md, .cursor/rules, CLAUDE.md, copilot-instructions.md).

## Next steps for the incoming model
- [ ] Verify GitHub Actions C# checks run on commit eb198a0 passes across windows-latest, macos-26, and macos-26-intel (including Node version/media/radio/review-run tests and native ZIP smoke)
- [ ] On Windows x64 and macOS GPU machines, run matched before/after track-benchmark.mjs sessions on Zolder/Kyalami/Woodland and compare via tools/compare_benchmarks.mjs, then upload via tools/qa_sync.py push-bench
- [ ] Listen to QOA radio banks (--radio-stint-probe and live drive) on Windows and macOS speakers/headphones
- [ ] Transfer remaining hands-on GPU benchmark and QOA listening checks to #195, check final #313 box, post CI+benchmark evidence, and close #313

## Verified checks
- macOS arm64: Kf.TrackLab.sln Debug+Release 0 warnings/0 errors; GeometryTests/StorageTests/RacingTests PASS; 17/17 headless Godot probes PASS; release_cut_test 5/5, check_archives_test 24/24, privacy_gate_test 8/8 PASS; .godot/imported 311 MB -> 127 MB (-59.2%, 53.42 dB PSNR)

## Key files & links
- `tools/release.json`
- `docs/Release-and-QA-Lifecycle.md`
- `tools/release_cut.py`
- `tools/qa_sync.py`
