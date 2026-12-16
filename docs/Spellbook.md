# TrackLab 0.3 · Ideas from the xQc Spellbook

[The spells](https://github.com/alucardiox/xqc-spellbook#the-spells) are an informal collection of prompts. The useful part for TrackLab is the experiment behind each phrase. These are optional examples. They require no plugin, agent configuration or extra repository.

| When | Idea to borrow | Try it in TrackLab |
| --- | --- | --- |
| A playtester says the car suddenly takes off | `yap-to-spec` | Ask which pad was selected, whether a trigger was held and when control changed. Turn the report into a sequence with expected and observed speed, driver and throttle. See [controller handoff](Controller-test.md). |
| Someone proposes a physics fix | `heckler-alert` | Reproduce one [CircuitDesigner failure case](CircuitDesigner.md) on the baseline. Change one variable, such as banking sign, and compare the same corner and car. |
| Two line planners look plausible | `five-prototypes`, `youre-fired` | Label the traces A and B. Compare valid runs through Zolder Corner 06 with identical entry conditions. Include the following straight so an early apex cannot win by ending the test at the apex. |
| A new player misses a control | `is-it-fun`, `dont-overcook` | Watch a [first drive](First-drive-test.md) without coaching. If the player misses AI handoff, try a single cue and repeat with another player before redesigning the HUD. |
| A Windows build looks ready | `make-no-mistakes`, `show-proof` | Record the build ID, command and result for the [release checks](Release.md). Separate editor and packaged runs, headless and windowed results, and simulated inputs and physical pads. Share only reviewed log excerpts. |

For example, turn “make no mistakes” into “Run the packaged game on Windows, toggle fullscreen with F11, switch back with Alt+Enter, and check that the graphics panel stays open.” The existing `--smoke --display-probe` covers that sequence. A passing result says nothing about a physical controller.
