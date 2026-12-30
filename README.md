# TrackLab Mainline QA Branch (`qa/main`)

Append-only, privacy-gated cross-PC QA records for `main` plus the
cross-version release catalog (`catalog/versions.json`), promotion receipts,
and model handover notes (`handovers/`).

- Managed exclusively by `tools/qa_sync.py` (every file passes `tools/privacy_gate.py`).
- Never commit raw logs, private circuits, player names, local paths or credentials.
- Per-version QA branches live at `qa/<version>` (e.g. `qa/0.7`, `qa/0.8`, `qa/1.2.0.1`).
