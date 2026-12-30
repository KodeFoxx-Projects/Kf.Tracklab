# TrackLab checks

The hidden `.tools/` directory holds local software such as the .NET SDK and Godot, installer archives and sometimes old test copies. It is ignored by Git. Keep reusable scripts in this tracked `tools/` folder. Use `godot_project` to check the engine and assembly or `.\.tools\dotnet\dotnet.exe --list-sdks` on Windows to check the local SDK.

Run from the checkout with Python 3. Use `python3` on macOS. No Python packages or MCP server are required.

### Package an already tested Windows preview

On Windows, run `python -B tools/package_windows.py Builds/QA07/Windows130AE Builds/Release-0.7/Preview-130AE-Windows` with a clean export from this checkout and a new destination. This needs Node and Windows PowerShell. It verifies the executable version, bundles the notices, film and manifest, inspects the ZIP and compares every extracted game file with the export. Keep the tested commit and ZIP checksum with the handoff. Several previews can share one version stamp.

Run `python -B tools/verify.py --player "<extracted TrackLab.exe>" session director-replay autosave` against the extracted player. The preview helper never publishes a release. Use the paired Windows and Mac archive checks for release candidates.

### Zolder GT frame pacing

Run one command at a time from the repository. Use a visible desktop, leave the player in focus and keep other GPU jobs idle. Each command launches three isolated 62-second drives with Dummy audio. Replace `GAME` with the extracted executable.

```text
node tools/track-benchmark.mjs GAME 1280x800 native 62 1 --zolder-recovery --stop-on-invalid
node tools/track-benchmark.mjs GAME 1280x800 native 62 1 --zolder-rear --stop-on-invalid
```

The recovery route plays the opening, checks the first garage return in heavy rain, repeats it, then changes to dry. Rear starts directly in the TV benchmark and compares wet, preloaded wet and dry. Local shader and driver caches can survive a launch. Compare runs within the same route. Append `--disable-vsync` for a separate display control.

In the private benchmark folder, inspect `summary.json` for `valid`, `venueDrawMs`, `firstRear`, `peak`, `over50`, `meanMet` and `p95Met`. The recovery startup clock includes the movie. Only compare valid rows. A successful process can still miss a frame target. If the opening times out, the runner reports focus suspensions and resumes when available. Exclude that launch. Keep raw logs private. Without either Zolder option the [three-venue matrix](../docs/Rendering-review.md) is unchanged.

### Choose a check

If a session check fails, the archive verifier looks up the fixed assertion text in the local `Editor/SessionVerification.cs`. A unique match gives a line number in this checkout. Use the same commit as the player. Dynamic messages and the driving context stay private.

| What changed | Smallest useful command |
|---|---|
| Inspect per-wheel grip, pin a road sample and verify rain transitions | `python -B tools/verify.py scene-lab` (see [live controls](../logging.md)) |
| Locate available checks | `python -B tools/verify.py --list` |
| Braking, steering or assists | `python -B tools/verify.py wheel-patches matched-controls pad-grip` |
| Road profile, pits or barriers | `python -B tools/verify.py geometry banks barriers pit-bays` |
| Saving a circuit or editing terrain | `python -B tools/verify.py storage landscape layouts` |
| Changing rain, pit tyre override and simulated pad return to Auto | `python -B tools/verify.py surface` |
| Circuit thumbnails and library | `python -B tools/verify.py cards` |
| Check audio changes through the Dummy mixer. Use the affected probe alone for faster feedback. | `python -B tools/verify.py tyre engine incident-audio` |
| Editor and race saves, failed writes, retry and safe shutdown | `python -B tools/verify.py autosave` |
| AI playback, takeovers, 20 crash recoveries, ghost and telemetry | `python -B tools/verify.py timing-hud session` |
| Session records, service and pit wall | `python -B tools/verify.py development engineer` |
| Radio timing and mix levels without saving recordings | `python -B tools/verify.py radio-stint` (Dummy audio, listening still required) |
| Setup, flyovers or menus | `python -B tools/verify.py hotlap-setup flyover keyboard gamepad` |

For a wet/dry driving comparison, run `dotnet run -c Release --project Tests/Racing/RacingTests.csproj -- --bot-survey "Lommel High Speed" ClioCup`. Omit the car for every class or both filters for all built-in layouts. The name filter matches part of a circuit name. Use `Formula`, `GT`, `Truck`, `ClioCup`, `M2CS`, `FunCup`, `MonsterTruck` or `StadiumTruck`. The full survey covers 1,280 combinations across 40 layouts, eight classes, two session modes and dry or wet conditions. This is an opt-in tool outside ordinary CI.

Each JSON line reports one independent 120 Hz AI Push drive on the default compound in the dry or Wet in full water, with random mechanical trouble off. Compare `BestLap` in seconds by layout, car and mode. Both modes need two timed laps. Hotlap keeps fuel and wear fixed. Practice Day requests service and checks departure. Inspect failed rows for excursions, limit violations or damage. The summary goes to stderr and a failed drive sets a nonzero exit code. This tests the simulation without rendering or player saves.

For a quick driving comparison run `python -B tools/verify.py --keep-going --jobs 3 timing banks matched-controls wheel-patches practice oval-lines`. [sim_checks.py](sim_checks.py) builds once and runs the first check for each project alone. Later checks for that project share the compiled DLL and use separate processes, logs and temporary directories. Choose 1–4 workers. Parallel runs require `--keep-going` so every started check is reported in request order. Keep Godot, player probes and timing benchmarks serial. Avoid starting multiple builds in the same checkout.

To investigate first-use delays without launching the game, use `node tools/review-run.mjs <run.jsonl>` with a private run file. It reports the first and slowest repeat for startup, session setup and pit launch, including the largest phase. Pit launch includes session setup. Never add nested totals. The first launch in a log can still use a warm shader cache.

Simulation checks build their .NET Debug project once per invocation. Run `racing` for the default racing suite. It does not include every optional matrix. Headless checks use [the Godot runner](../docs/Godot-MCP.md). Build the game in Debug and import changed assets first. Each probe checks the build stamp, expected marker, diagnostics and clean shutdown in a disposable profile. A headless gamepad or audio pass covers simulated input or mixer logic only.

The runner validates all names before starting. It stops on the first failure unless you pass `--keep-going`. Combine checks in the order you want, including repeats. Exit 0 means every requested check passed, 1 means a failure and 2 means invalid arguments. On simulation failure, inspect the named private log in `Builds/checks`. Success deletes the verbose output. For full measurements run the individual suite directly, for example `dotnet run --project Tests/Racing/RacingTests.csproj -- --barriers`.

For an exported player, run `python -B tools/verify.py --player Builds/TrackLab.exe flyover timing-hud director-replay`. Supply the actual executable path. On macOS use the executable inside the app bundle. This mode reports the player's own build stamp and rejects source-only suites. It runs headlessly with dummy audio. Test display, focus and physical sound separately.

For AI changes use `python -B tools/verify.py --player Builds/TrackLab.exe line-adoption`. The probe checks 28 combinations across two circuits, seven classes and dry or wet conditions. It saves line choices at 1×, reopens them at 8× and independently re-drives rejected plans. Allow up to 15 minutes for this slow probe, especially in Debug. Use the CLI if your MCP client has a shorter timeout. Other headless probes retain their 150-second limit.

Use `--jsonl` for one record per check. In PowerShell, filter results while retaining the process status.

```powershell
python -B tools/verify.py --jsonl --keep-going geometry storage gamepad |
    ForEach-Object { ConvertFrom-Json -InputObject $_ } |
    Where-Object { !$_.ok }
if ($LASTEXITCODE) { throw 'TrackLab checks failed' }
```

On GitHub-hosted Mac package jobs for `release/0.7`, [check_mac_profile.py](check_mac_profile.py) verifies the signed app’s first launch and two restarts before smoke tests redirect storage. It checks default settings, a saved design, the engine log and untouched legacy and sibling profiles. It refuses to run on a developer machine. Read the native launch step separately from the archive and display checks.

Add a headless check to `PROBES` in `godot_mcp.py` with its exact success marker. Both runners use that registry. Racing options declared as `if (args.Contains("--name"))` in `Tests/Racing/Program.cs` are discovered automatically. Keep raw logs private. Post the commit, conditions, matched measurements and limitations on the issue, with a fixed-commit player screenshot for visual work.
