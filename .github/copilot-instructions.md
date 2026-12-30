# TrackLab Copilot Instructions

Follow [`AGENTS.md`](../AGENTS.md) and [`docs/Release-and-QA-Lifecycle.md`](../docs/Release-and-QA-Lifecycle.md) for all changes in this repository.

- **Single source of truth:** Read `tools/release.json` (or run `python3 -B tools/release_cut.py info`) for the active version, `release/<version>` branch, `qa/<version>` + `qa/main` branches, and manual QA issue. Support 2-, 3- and 4-part versions (`0.7`, `0.8`, `0.7.1`, `1.2.0.1`).
- **Session handovers:** Read `python3 -B tools/qa_sync.py handover-show --all-branches` before starting a ticket, and write an updated handover via `python3 -B tools/qa_sync.py handover --issue <N> ...` before finishing or switching contexts.
- **Privacy & verification:** Never commit private tracks, raw logs, local paths, player names or credentials (`tools/privacy_gate.py`). Keep `release/<version>` and `main` synced, update `CHANGELOG.md`, and separate headless/CI checks from hands-on Windows/Mac hardware verification.
- **Desktop only:** Target Windows x64 and universal macOS with full keyboard, gamepad, mouse and trackpad menu support (`docs/Desktop-UX.md`).
