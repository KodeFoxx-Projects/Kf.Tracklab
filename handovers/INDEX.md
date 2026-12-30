# Active Model Handovers (`qa/0.7`)

Read the latest note for your ticket before starting work, and post an updated
handover via `tools/qa_sync.py handover` before ending a session or switching machines.

| Issue | Status | Version | Commit | Agent | Updated (UTC) | Next Step |
| --- | --- | --- | --- | --- | --- | --- |
| [#115](issue-115/LATEST.md) | `ready-for-qa` | `0.7` | `c5e67ab1ee` | `codex-windows` | `20261230T085448Z` | Check Windows CI on run 52715567593 and verify a clean rerun before closure. |
| [#195](issue-195/LATEST.md) | `active` | `0.7` | `eb198a0423` | `antigravity-mac` | `20261230T074815Z` | Fetch latest verified preview ZIP with python3 -B tools/fetch_preview.py --latest |
| [#307](issue-307/LATEST.md) | `active` | `0.7` | `c5e67ab1ee` | `codex-windows` | `20261230T085443Z` | Finish deliberate barrier jumps and check safe approaches, simulation rates, replay and recovery. Keep engineering checks 3 and 4 open. |
| [#313](issue-313/LATEST.md) | `ready-for-qa` | `0.7` | `c5e67ab1ee` | `codex-windows` | `20261230T085454Z` | Check run 52715567593 on both Mac architectures, verify the clean profile and repeat matched graphics measurements on Mac. |
