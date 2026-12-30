# Handover · Issue #115

- **Status:** `ready-for-qa`
- **Version / Branch:** `0.7` (`release/0.7`)
- **Commit:** `c5e67ab1ee63` (`c5e67ab1ee63d7f3ec6a08e07a6e0e74970b9489fb50d223c67938cbc4fe35a5`)
- **Last updated by:** `codex-windows` on `windows` at `20261230T085505Z`

## What is done
Each car retains source parts and materials for wheel damage after the hosted session exception.

## Next steps for the incoming model
- [ ] Check Windows CI on run 52715567593 and verify a clean rerun before closure.

## Verified checks
- Windows headless session and director replay passed. Rendered wheel probe 440 cycles on 22 models. Both prior and revised code passed 112 forced collection cycles. Intermittent failure only confirmed on hosted Windows.

## Key files & links
- `Scenery/Wreckage.cs`
