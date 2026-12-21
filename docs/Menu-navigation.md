# TrackLab 0.4 menu controls

Press **Tab** to reveal the focus outline. Use **Shift+Tab** to go back through controls. Arrows move to a nearby button, **Enter** selects it and **Esc** backs out. On a controller use the D-pad or left stick, **A** to select and **B** to go back. When you move the mouse or click, the outline gives way to the pointer.

| Screen | Keyboard | Gamepad | Mouse or trackpad |
|---|---|---|---|
| Circuit library, saved layouts and autosaves | Page Up / Page Down | LB / RB | Scroll over the list, or use its page arrows |
| Garage voices | Left / right switches roles, up / down chooses a voice, Enter confirms | X opens voices, D-pad chooses, A confirms | Click a voice or click outside to dismiss |
| Designs, sponsors & helmet | Tab or arrows select a tile, Page Up / Page Down changes groups, Q / E rotates | X switches body and helmet, LB / RB changes groups, right stick rotates | Click a tile, scroll through groups or drag the model |
| Colour mixer | Q / E changes hue, arrows adjust saturation and brightness, hold Shift for fine steps | LB / RB changes hue, D-pad adjusts colour, hold X for fine steps | Drag the hue and colour controls |
| Run history | Page Up / Page Down changes run, Tab changes review, up / down focuses buttons | LB / RB changes review, use Newer or Older to change run | Scroll over the run title or click Newer or Older |
| Lap review | Page Up / Page Down scrolls laps, left / right scrubs the trace | LB / RB pages the focused list or steps through turns | Scroll over the lap list |
| Session log | F9 opens the log, Page Up / Page Down scrolls by one page when driving is paused | LB / RB scrolls the log on menus or during pause | Scroll within the log, including while spectating |

**Back closes one layer.** Dismiss a voice list to return to its voice field. Back out of a design group to return to its selector. From a private report, go back to the log. From wind or low-power options, go back to Graphics. At the end of recovery, focus **Start again**, **Hotlap setup** or **Exit to editor**.

The designer keeps its Tab view switch, and the circuit name field keeps normal text editing. During a live lap, Tab hands over control and arrow keys drive. Pause before navigating a log with the D-pad or keyboard. The mixer, timing graphs and lap review keep their own shortcuts.

## What the automated checks cover

The 960 × 600 minimum window uses a 1280 × 800 logical canvas. During development on Godot 4.8, the rendered check visited **609 control positions across 29 menu states**. Counts include controls repeated on different screens and can change with available log entries and device state. For each page the check builds forward and reverse paths through the actual arrow-key targets and verifies that all enabled targets fit on the canvas. A voice list uses its two vertical directions because horizontal movement changes the role.

Coverage includes the start screen, library, autosaves, venue layouts, themes, help, About, test tracks, kerb paint, garage, voices, design tiles, group dropdown, sponsors, number, helmet, tyres, all four settings pages, controller, log, private report, flags and exit confirmation. Simulated input also checks fractional trackpad motion, a partial last page, changing input devices and cancellation. The other probes exercise controller mappings, workshop persistence, weather, the mixer, timing and live driving handoff.

Run this PowerShell loop in the Windows build folder. Each check creates a disposable profile and writes its own output log.

```powershell
foreach ($name in 'keyboard','workshop','development','gamepad','logbook') {
    $log = Join-Path $PWD "menu-$name.log"
    $options = '--headless --resolution 960x600 --audio-driver Dummy --log-file "{0}" -- --smoke --{1}-probe' -f $log,$name
    $run = Start-Process -FilePath .\TrackLab.exe -ArgumentList $options -Wait -PassThru
    Get-Content $log
    if ($run.ExitCode -ne 0) { throw "$name probe failed" }
}
```

The separate `--smoke --navigation-probe` requires a visible, rendered window. To verify [#182](https://github.com/KodeFoxx-Projects/Kf.Tracklab/issues/182) on Windows, record the results on [#170](https://github.com/KodeFoxx-Projects/Kf.Tracklab/issues/170).

1. Start in fullscreen, use F11 to return to a 960 × 600 window and repeat at native resolution. Check text clipping, overlap and the focus outline with Windows scaling enabled.
2. Select a helmet design and sponsor without the mouse. Cancel an open dropdown, return to the garage and reopen it. Check that the selected design and sponsor remain on the correct surface.
3. Use a physical controller, mouse wheel and precision trackpad to change pages, reverse direction and stop over a partial last page. Verify that controls behind a dropdown remain inactive.
4. Edit a circuit name, then drive a lap and return to the paused session log. Confirm that controller inputs stay with the active menu and driving resumes only when requested.
