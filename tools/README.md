# TrackLab checks

Run from the checkout with Python 3. Use `python3` on macOS. No Python packages or MCP server are required.

| What changed | Smallest useful command |
|---|---|
| Locate available checks | `python -B tools/verify.py --list` |
| Braking, steering or assists | `python -B tools/verify.py wheel-patches matched-controls pad-grip` |
| Road profile, pits or barriers | `python -B tools/verify.py geometry banks barriers pit-bays` |
| Saving a circuit or editing terrain | `python -B tools/verify.py storage landscape layouts` |
| Changing rain, pit tyre override and simulated pad return to Auto | `python -B tools/verify.py surface` |
| Circuit thumbnails and library | `python -B tools/verify.py cards` |
| Session records, service and pit wall | `python -B tools/verify.py development engineer` |
| Radio timing and mix levels without saving recordings | `python -B tools/verify.py radio-stint` (Dummy audio, listening still required) |
| Setup, flyovers or menus | `python -B tools/verify.py hotlap-setup flyover keyboard gamepad` |

Simulation checks build their .NET Debug project once per invocation. Run `racing` for the default racing suite. It does not include every optional matrix. Headless checks use [the Godot runner](../docs/Godot-MCP.md). Build the game in Debug and import changed assets first. Each probe checks the build stamp, expected marker, diagnostics and clean shutdown in a disposable profile. A headless gamepad or audio pass covers simulated input or mixer logic only.

The runner validates all names before starting. It stops on the first failure unless you pass `--keep-going`. Combine checks in the order you want, including repeats. Exit 0 means every requested check passed, 1 means a failure and 2 means invalid arguments. On simulation failure, inspect the named private log in `Builds/checks`. Success deletes the verbose output. For full measurements run the individual suite directly, for example `dotnet run --project Tests/Racing/RacingTests.csproj -- --barriers`.

For an exported player, run `python -B tools/verify.py --player Builds/TrackLab.exe flyover timing-hud director-replay`. Supply the actual executable path. On macOS use the executable inside the app bundle. This mode reports the player's own build stamp and rejects source-only suites. It runs headlessly with dummy audio. Test display, focus and physical sound separately.

For AI changes use `python -B tools/verify.py --player Builds/TrackLab.exe line-adoption`. The two-circuit, five-class dry and wet check reopens saved choices at 8× and independently re-drives rejected plans. Allow up to 15 minutes for this slow probe, especially in Debug. Use the CLI if your MCP client has a shorter timeout. Other headless probes retain their 150-second limit.

Use `--jsonl` for one record per check. In PowerShell, filter results while retaining the process status.

```powershell
python -B tools/verify.py --jsonl --keep-going geometry storage gamepad |
    ForEach-Object { ConvertFrom-Json -InputObject $_ } |
    Where-Object { !$_.ok }
if ($LASTEXITCODE) { throw 'TrackLab checks failed' }
```

Add a headless check to `PROBES` in `godot_mcp.py` with its exact success marker. Both runners use that registry. Racing options declared as `if (args.Contains("--name"))` in `Tests/Racing/Program.cs` are discovered automatically. Keep raw logs private. Post the commit, conditions, matched measurements and limitations on the issue, with a fixed-commit player screenshot for visual work.
