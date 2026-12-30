# Active Model Handovers (`qa/0.7`)

Read the latest note for your ticket before starting work, and post an updated
handover via `tools/qa_sync.py handover` before ending a session or switching machines.

| Issue | Status | Version | Commit | Agent | Updated (UTC) | Next Step |
| --- | --- | --- | --- | --- | --- | --- |
| [#195](handovers/issue-195/LATEST.md) | `active` | `0.7` | `eb198a0423` | `antigravity-mac` | `20261230T074815Z` | Fetch latest verified preview ZIP with python3 -B tools/fetch_preview.py --latest |
| [#313](handovers/issue-313/LATEST.md) | `ready-for-qa` | `0.7` | `eb198a0423` | `antigravity-mac` | `20261230T074215Z` | Verify GitHub Actions C# checks run on commit eb198a0 passes across windows-latest, macos-26, and macos-26-intel (including Node version/media/radio/review-run tests and native ZIP smoke) |
