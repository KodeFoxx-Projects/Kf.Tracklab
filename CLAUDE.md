# TrackLab Agent Instructions (Claude Code)

Read [`AGENTS.md`](AGENTS.md) and [`docs/Release-and-QA-Lifecycle.md`](docs/Release-and-QA-Lifecycle.md) before making changes.

## Quick Session Checklist
1. Check active release version, branches and manual QA issue:
   `python3 -B tools/release_cut.py info`
2. Read cross-PC model handovers and existing QA status before repeating runs:
   `python3 -B tools/qa_sync.py handover-show --all-branches`
   `python3 -B tools/qa_sync.py status HEAD --all-branches`
3. Never hardcode version numbers (`0.7`, etc.) or 2-part-only version regexes; read `tools/release.json` and support 2-, 3-, and 4-part versions (`0.7`, `0.8`, `0.7.1`, `1.2.0.1`).
4. Keep `CHANGELOG.md` in sync, push verified commits to `origin/release/<version>` and `origin/main`, and record promotions on `qa/main` (`python3 -B tools/qa_sync.py promote --sha HEAD`).
5. Before ending a session or handing off a ticket, update the handover note with `python3 -B tools/qa_sync.py handover --issue <N> ...` and post evidence on the GitHub issue.
