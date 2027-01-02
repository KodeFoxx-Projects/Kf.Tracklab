# TrackLab driving preview • Windows x64

Extract the entire ZIP into a new folder. Keep the Engine and TrackLab folders next to **TrackLab.exe** and start that launcher. This is an unsigned Unreal Engine development preview for a DirectX 12 system. The game runs locally. No Epic, Fab or editor login is needed to play.

The tested graphics target is DirectX 12 with Shader Model 6. If Windows reports that the Visual C++ runtime is missing, the x64 installer is included at `Engine/Extras/Redist/en-us/vc_redist.x64.exe`. Check the Microsoft publisher signature before installation.

## Paint the kerbs

Open **Kerbs → Kerb paint**. The shortcuts are **Shift + K** or **LT + Y** outside Road tools. Choose Classic, Tricolour or Grouped. The sample shows the repeat at a larger scale. Choose the stripe and band, then an accent for a three-colour pattern. Pick an emblem or leave it off.

Use the arrows or D-pad to move between rows and choices. Enter or A advances to the next row. **Apply to circuit** changes every painted kerb. **Undo** reverses the whole edit. **Cancel** or B restores the saved appearance without changing the layout. **Reset paint** previews factory colours until you apply. Save a copy to keep your design.

The paint does not change tyre grip. On the banked Monza layouts the white edge moves inward on flatter sections. The bank itself keeps its full width.

## Set protection on a section

Open **Road → Barriers**. Move between points to choose the section that starts at that point. Set the left and right sides separately. **Auto** uses the circuit planner, **Open** leaves space, and **Tyres** or **Modular** add protection where it fits. The lengths show the effect of gaps such as pit entrances. A choice saved for an imported wall stays in the file until you replace it. Apply changes together and undo them in one step.

## Test a Workshop copy

Open **Silver Basin** in the Workshop and take a test drive. The divider separates the pit lane from the racing surface. If a bridge blocks the chase camera, the obstructing section hides until you pass. Look for protection outside eligible bends. The barriers leave gaps for pit access. The wall can turn the car and cause damage, but individual tyres stay attached. **R** restarts the drive.

A click confirms a successful change to the road. Drag a corner and release it to hear one click. Selecting it or dragging back to the same position stays quiet. Undo and cancelling a drag have a different sound.

## Find a circuit

In **Quick drive**, choose **Track** and press **Enter** or **A**, or click the track name. Browse 21 venues with the arrows or D-pad. Open a venue to compare its configurations. Use **Page Up / Page Down** or the shoulder buttons for more layouts. Open a preview card for a larger map. **Esc** or **B** backs out one level.

Brands Hatch Indy and GP are playable. The other 39 entries show the original track previews, including the untimed test pad. Browsing them leaves your current selection intact. Use the small arrows on the Track row to switch directly between playable locations and the crash range.

## Take your first lap

Choose **Fun Cup 1.8**, **Brands Hatch Indy** and **Sunshine**. Select **Watch a lap** to learn the downhill turns, or **Start driving** to go straight to the grid. During a guided lap, press **gamepad X** or **keyboard T** to take control in place. Centre the stick and release held pedals and buttons before driving with a controller. Press the same button again to give the AI control of the moving car. Both changes preserve lap timing, damage and camera. To restart, press **Y** or **R** for manual driving or pause and select **Finish or restart → Restart guided lap**. The GP layout uses the same venue. Changing car or layout starts a new run.

| Action | Xbox layout | Keyboard |
| --- | --- | --- |
| Select and adjust | Left stick or D-pad | Arrow keys |
| Confirm or go back | A or B | Enter or Esc |
| Drive and steer | RT and left stick | W and A / D |
| Brake | LT | S |
| Reverse | Hold B | Hold S |
| Handbrake | A | Space |
| Take control or hand back to the AI on a circuit | X | T |
| Reset and drive | Y | R |
| Change view | RB | C |
| Switch car | LB | Tab |
| Switch Indy / GP and restart | D-pad down | L |
| Toggle rain | D-pad up | V |
| Cycle tyres at a service stop (Preview 5 and later) | Press and release L3 alone | U or mouse wheel |
| Start service when stopped by the garages | D-pad right | P |
| Request recovery while driving a circuit manually | Menu → Call flatbed | G |
| Skip recovery once the car stops | A | Space |
| Pause | Menu | Esc |
| Circuit workshop | View | F4 |
| Start or end a workshop test | Menu | F5 |
| Diagnostics | Press both sticks | F6 |
| Switch diagnostics between overview and impact data | Press and release R3 alone | I |

## Cameras, rain and pit service

In **Windows Preview 4 (`2791931`) and later**, start in chase view at Brands Hatch. Press **C** or **RB** to cycle through front three-quarter, trackside TV, bonnet and aerial views. Choose **Sunshine** or **Rain** before starting. During a drive, **V** or **D-pad up** starts or stops the rain. The road takes time to dry.

Under **Settings → Cameras**, choose a TV look and adjust tape strength for 80s TV. Reduced motion removes driving blur and TV grain and steadies the bonnet view. With full motion the bonnet camera tilts with the car, keeping the vents steady in the frame.

On Indy or GP, enter the pit lane to the right of the start straight. Stop parallel to the track beside the garages near the timing line. Press **P** or **D-pad right** for a seven-second tyre change. The stop interrupts the current lap. Wait for your driving view to return before switching camera or weather. For a missing wheel or broken suspension, call the flatbed instead.

In **Preview 5 and later**, press **C** or **RB** once more after aerial for the sixth view, **cockpit**. Under **Settings → Cameras → Drops**, each driver can turn lens beads on or off. Low effects quality, aerial view and pit service hide the beads. Neither setting changes road water, spray or automatic wipers. Open cars without a windscreen have no wiper. On enclosed cars the same physical blade clears droplets in cockpit view and moves in exterior views. In the cockpit, listen for a soft stroke that slows as it changes direction. Choose **Reduced** motion to disable speed blur.

Before requesting service, look for the tyre choice on the right. With diagnostics open, look in the lower left instead. Press **U**, scroll the wheel or press and release **L3** alone to cycle the available compounds. The crew fits the selected compound even if **Suggested** lists a different one. Check your choice before pressing **P** or **D-pad right**. Moving out of the service area cancels the selection.

## Read the driving display

In source builds after Preview 6, switch to cockpit in the GT, Fun Cup, Kessel, Ironvale or Boreal. Read speed on the left, gear in the middle and RPM on the right. The red strip shows braking, green shows throttle and the lenses above the numbers light up as you approach the rev limit. The regular dial remains available in chase view.

The upper left shows the live lap and sector, last time, session best and splits. **YOU** tracks your own driving. **AI** tracks guided laps in your car. A driver change marks the lap assisted. A second car has its own timing and position gap. Its orange marker can sit behind your red marker when running nose to tail.

The right side shows acceleration and each tyre’s remaining life and temperature. The central dial shows revs, gear, speed and pedal input. Press **H** for a clear view, **F6** for diagnostic detail or **F7** for frame-rate options. The map makes room for diagnostics. A black flag asks you to return to the pits.

## Finish and review

On Indy or GP, pause and choose **Finish or restart**. **Finish this lap** waits for the next valid lap. You can also press **X** on the keyboard to arm or cancel it. **End now** keeps only completed laps. Look for last and best sectors and your fastest full lap.

Select **Review** to watch the last 20 seconds of driving, or the available portion of a shorter run. **A** or **Space** pauses or resumes. Left and right step two seconds and pause. **RB** or **C** switches between the recorded view, chase and overhead. **B** or **Esc** returns to results. Retry starts a fresh session. Review reconstructs rain and tyre spray from recorded conditions. Source builds after Preview 5 also record up to twelve falling drops from the player car per frame and leave space above the controls for truck tail lamps. Review omits loose debris and clears when the run resets.

Preview 5 plays Review silently. Source builds after Preview 5 reconstruct the player car's engine, tyres, rain and impacts during playback. **M** toggles mute and **[** / **]** adjust the driving volume. Seeking skips the sounds between positions. Radio calls, the rival and loose-part bounces stay silent.

Your manual best is separate from session times. A valid lap must be under your control from line to line in stable dry or wet conditions. Changing control or going through the pits breaks that attempt. Records are separate for each driver, vehicle, layout revision, weather and traffic setting. The game saves improvements when you pause, reset or exit normally. If you see **Unsaved**, check the driver folder is writable before changing cars or exiting.

## Drivers and paint

From **Start driving**, press Up or click the driver beside **Quick drive**. Choose one of eight local drivers and confirm **Switch**. Save or revert an unfinished track first. The last confirmed driver returns at startup. There are no passwords or access controls.

Close the game before backing up the whole `UserData` folder beside `TrackLab.exe`. It includes `Active.txt` and separate driver folders such as `Driver-1` with `Preferences.ini`, `Tracks` and `Benchmarks`. If the game cannot write there, it uses a separate set of drivers under `%LOCALAPPDATA%\TrackLab\Saved\UserData`. Check the folder shown in **Local drivers**. If it says **Read only**, changes may be lost.

In **Local drivers**, highlight a slot and press **F2** or gamepad **X**. With the mouse, pick a slot and click **Rename**. Type a name or use the on-screen keys. Press **F2** or the gamepad **Menu** button to save, or use **Esc** or **B** to cancel. A blank name restores the numbered label. Each slot stores its name in a separate UTF-8 `Name.txt` file. Renaming a driver leaves the numbered folder and all of its contents in place.

Open **Paint** beside **Design track**. Use PgUp/PgDn or LB/RB to browse 24 collections of nine designs. Preview a design and press C or X to customize it. **Original** keeps the factory finish and allows number and sponsor changes. Select a design to edit the pattern and three colours. On the number or sponsor row, PgUp/PgDn or LB/RB jumps by ten. Esc or B returns from customization to the grid. Choose **Review paint**, then **Apply** to save for this car and driver. **Cancel** on the grid discards the preview.

## Call a flatbed

While driving Indy or GP yourself, press **G** or pause and choose **Call flatbed**. You can ask for help even if the car is undamaged. If a wheel comes off or the suspension breaks, the engineer advises you to pull over. You decide whether to call.

**Cancel** is selected first. Click **Call flatbed**, or press Left and confirm with Enter or A. The crew stops your car and ends the current lap. Completed lap times stay on record. To skip the pickup, press Space or A. The car must stop before it can return to the pits. Release the controls before driving away.

## Sound and controller

While driving, **M** toggles mute and `[` and `]` change the volume in five-point steps. **Settings** keeps **Volume** and **Sound** separate. Raising the volume leaves mute engaged. The active driver keeps these settings across cars.

Select **Settings** to change the theme or FPS counter. Choose **Controller** to set **Rumble** (off by default), then choose **Axis** to tune steering, LT or RT. **Dead zone** ignores movement near rest. **Full at** sets the travel needed for maximum input. A **Curve** above 1 softens small inputs. Use **Measure drift** with the control released for two seconds, then review and apply the suggestion or press Back. **Reset this axis** leaves the other two controls alone. This local profile applies across pads.

If the controller disconnects while driving, reconnect it, centre the stick and release the triggers and buttons before resuming. The keyboard can take over.

## Workshop

Choose **Track**, enlarge a layout, then press **E** or gamepad **X** to open a copy. Editing a factory circuit leaves the original intact. All three Daytona layouts support **Edit copy**, including the banked road and the pit lane across the lap seam. If the editor has unfinished changes, **Resume draft** takes you back to them. Save or revert before opening another road.

**Surface** or **S** opens a draft. Pick a section on the diagram or step with PgUp/PgDn or LB/RB. Choose a circuit finish, then leave each section on Inherit or choose a separate finish. Change the full width or just the left, centre or right strip in the direction of travel. Shuffle repairs to change repair positions. Shuffle look to vary the dressing. **Apply** makes one undoable change. Esc or B cancels the draft.

On a highlighted approach to an underpass, a **Runoff** row lets you leave the outside edge on **Auto**, keep it paved or place a gravel trap where there is room. For example, try point 10 at Suzuka. Apply the change and use **F5** for a test drive. The paved shoulder next to the road stays clear. Gravel slows the car and puts dirt on the tyres. **Undo** restores the previous choice.

In Preview 6 and later, **Road** shows both **Default width** and **Width at point**. Changing the default leaves custom widths in place. Use LB or RB to select a point, then adjust with the D-pad. Hold LT or Shift for 1 cm steps. On **Width at point**, press Y or Delete to follow the default again. On **Banking**, the same buttons level the corner. B returns to Design before leaving the editor. In Preview 5, avoid X and Y in Road outside Timing because they can remove or add corners.

In Preview 7 and later, open **Road → Pit lane** or press **J** on a closed circuit. Choose Entry or Exit. Use Left/Right for 10 m steps or hold Shift or LT for 1 m. Click on the circuit to move the selected end. PgUp/PgDn or LB/RB selects a control point. Space or X moves the selected end to that point. Set the side relative to travel. **Apply** saves both ends as one undoable edit. Esc or B cancels. Use Delete or Y to reset both ends to automatic, then apply.

Leave 72 m between manual anchors and 144 m for the rest of the circuit. On small layouts, automatic placement can shorten nearby bends to make space. Switching to manual previews the resulting change in lap length. Try the lane with F5. It has its own tyre contact and grip. Crossing it invalidates a timed lap. Workshop lanes do not provide Brands Hatch tyre service. Before saving a speedway copy, fix any warnings about lane clearance, banking or width transitions.

Open **Road** and focus **Timing line** on a closed layout with a grid. Click the road or use Left/Right for 10 m steps. Hold Shift or LT for 1 m. Space or X sets the line at the selected point. Delete or Y returns to automatic placement. Turn numbers start after the line. Straight control points remain selectable.

In Preview 5 and later, look for the pond in Silver Basin and the lakes at Briarfall Park and Kestrel Ridge. Both Kestrel layouts share one lake. A road edit that encroaches on a bank hides the water until you clear it again. The decorative Silver Basin pond in a saved copy needs at least three original corners within one metre of their original positions. New open roads start far enough along the tarmac for the vehicle to sit level with the road. Apply throttle or reverse to leave the start.

Preview 4 workshop tests are dry. In Preview 5 and later, **V** or **D-pad up** switches the test road between dry and a fixed water film. Changing the surface restarts timing. Use **N** or **D-pad down** for a local shower. It changes the paint, glass, wipers, pond ripples and sound without changing test grip or timing. Returning to the race restores its own weather. Complete a warm-up before the first timed crossing. A reverse or shortcut invalidates the run. Test times stay in the current drive.

The corner markers select the control points of the current design. Use **Draw** to place new points. Click the first point to close a loop. Right-drag to pan and use the wheel to zoom. **Fit** or **Home** brings the whole circuit back. **Position** edits the coordinates, **Road** edits the shared width and **Move** offers radius, elevation, banking and local width. Hold **Shift** or **LT** for fine adjustment.

Use **Grid** for spacing and **Pins** to hide or restore the map labels. On suitable closed layouts the chequered marker shows where the test drive begins. The numbered boards give distances in metres to turn-in. **Preview lap** or **L** flies the camera along the road. Press **Space** or **A** to pause, left or right to seek 50 metres, and **Esc** or **B** to return. Previewing leaves the car parked.

Use Q/E or LB/RB to choose a corner. Adjust **Kerb side** relative to the driving direction. Choose auto, none, left, right or both. **Auto kerbs** affects only corners set to auto. Use V to switch between plan and 3D views, then F5 or Menu to drive the design. Press F5 or Menu again to return. During the test, B is reverse.

**Save copy** writes a new file under the active driver's `Tracks` folder. Use Ctrl+S to save a copy or Ctrl+O to open one. Esc or B cancels a large track load. Earlier saves are not imported automatically.

## Try a controlled collision

From the extracted folder in PowerShell, run `.\TrackLab.exe -TrackLabCar=GT -TrackLabTrial=offset -TrackLabCamera=2`. Watch the front corner and the car's path after the strike. Use **R** to drive again. **X** or **T** repeats the trial.

For a cracked lamp that stays attached, add `-TrackLabSpeed=6 -TrackLabStrike=left` and use the close view. For harder hits try `-TrackLabSpeed=9`, `-TrackLabSpeed=17` or `-TrackLabSpeed=43` (metres per second at launch). Use `-TrackLabCamera=1` for a closer view. For a glancing contact try `.\TrackLab.exe -TrackLabCar=GT -TrackLabTrial=rub -TrackLabSpeed=8 -TrackLabCamera=1 -TrackLabStrike=left`.

While driving, open diagnostics and switch to **Impact and suspension**. The four columns show the state at each corner. On a missing wheel, load and drag describe the exposed structure sliding on the ground. The bottom row separates energy lost normal to the barrier from energy lost sliding along it.

## Try the Brands Hatch crest

Run `.\TrackLab.exe -TrackLabCar=GT -TrackLabTrial=crest -TrackLabSpeed=46 -TrackLabCamera=1` for a low side view of the suspension over the GP crest. Repeat with `-TrackLabSpeed=36` for the grounded comparison. These speeds are in metres per second.

## Check performance

**Settings → Test graphics** measures the stationary view for five seconds after warmup and can retry a lower preset. Keep current or apply the suggestion for this session. Driving in rain or traffic can cost more.

From the extracted folder, run `.\TrackLab.exe -TrackLabCar=FunCup -TrackLabLayout=Indy -TrackLabTrial=lap -TrackLabBenchmark -TrackLabAuto -windowed -ResX=1920 -ResY=1080`. Keep the game in focus. After warm-up it measures five seconds at a time and retries at lower quality if necessary. The active driver's `Benchmarks` folder contains a CSV summary and a `.frames.json` file with individual frame times for each tested preset. This short solo sample leaves your settings unchanged. Traffic, rain and impacts need separate checks.

## Scope and known limits

In current source builds, Workshop bridge supports stop cars that run wide on the lower road at Suzuka or historic Monza. In a hard strike, watch for parts breaking away. Press **R** to restart with a clean track or **Esc** to return to the editor. The original driving session keeps its own damage. In Preview 8, avoid the underpass until you have a newer build.

This Windows x64 preview includes 23 vehicles, both Brands Hatch layouts, a crash range and the workshop. Cars share components and some shapes. Crashes use authored damage stages and physical loose parts, with fewer detachable pieces at the rear. Art, competition, saved replays, controller remapping, further venues and macOS support remain in development. The target is 60 FPS. Performance varies by hardware.

Use left or right on the first Quick drive row at Brands Hatch to choose **Solo** or **Rival**. The command-line flag locks the choice. To start with a second car from the command line, run `.\TrackLab.exe -TrackLabLayout=Indy -TrackLabCar=FunCup -TrackLabTrial=lap -TrackLabRival`. The two cars use the same model. The sound follows your car, including when the AI drives it. Listen for a second engine as the rival draws alongside. Review still follows the player car alone. Recovery radio shares your sound settings. Its captions remain visible when muted.

For a reproducible report, include the revision from BUILD.txt, car, layout, weather, input device and the last action. Use a game-only screenshot without private information.

## End-user terms and notices

The MIT licence in `LICENSE` covers TrackLab's own software. See `Unreal-Preview-Credits.md` for the separate engine, font and asset terms. The supplied brands-hatch.json contains the shared circuit data under the Open Database Licence.

You may use the included Unreal Engine technology only as incorporated in this game. To the extent allowed by applicable law, the licensed Unreal Engine technology is supplied as is. All warranties, conditions and representations relating to it are disclaimed, and Epic and its licensors have no liability relating to that technology.
