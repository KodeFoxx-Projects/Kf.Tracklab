# Handover · Issue #195

- **Status:** `active`
- **Version / Branch:** `0.7` (`release/0.7`)
- **Commit:** `eb198a0423f0` (`eb198a0423f07e0a5c0f79c3aec8d0b6ab5ca3fa5e55120e59a3f61177330ce6`)
- **Last updated by:** `antigravity-mac` on `macos` at `20261230T074815Z`

## What is done
Manual player testing checklist for 0.7 (Windows x64 primary + macOS). New 0.7 optimization & QOA radio builds at eb198a0 are ready for hands-on GPU benchmark and listening passes once CI stages the ZIPs.

## Next steps for the incoming model
- [ ] Fetch latest verified preview ZIP with python3 -B tools/fetch_preview.py --latest
- [ ] Run matched GPU track-benchmark.mjs sessions on Windows x64 and macOS, compare with tools/compare_benchmarks.mjs, and upload via python3 -B tools/qa_sync.py push-bench
- [ ] Verify QOA radio listening clarity on speakers/headphones (--radio-stint-probe and live drive) and record hardware results on #195

## Verified checks
- Local macOS arm64 headless verification green (17/17 probes); automated Windows/Mac ZIP checks running in CI

## Key files & links
- `tools/fetch_preview.py`
- `tools/qa_sync.py`
- `docs/Release-and-QA-Lifecycle.md`
