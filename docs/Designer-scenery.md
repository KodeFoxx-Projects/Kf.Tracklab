# Designer scenery

Open **Design → Map → Objects**. From the plan, press **O** or **D-pad Up** to focus the object tools. Use arrows or the D-pad to choose a control, then Enter or A to activate it. Escape or B returns to the map. Press O or Y to return to the tools while editing.

## Place and resize

Choose a brush, move over the map, then click or press Enter or A. Arrows or the D-pad move the map cursor and pan at the edge. A two-finger pan moves the map and a pinch zooms. Orange shows a possible overlap. The object stays where placed, even where a driving surface clips its appearance. Click again or press X to select another object underneath. **Next object** visits all placements.

Drag the centre to move, **W** for width, **L** for length or **R** to rotate. Escape cancels a drag. **Move** or M starts a move without dragging. Press Q or R or use the shoulder buttons for 15° rotation steps. Change either dimension by 1 m or 10 m in the panel. **Lock ratio** links the two dimensions. **Reset size** restores the original footprint. Each completed drag is one undo step.

## Paint a river

Choose **River**. Drag to paint or add individual points with a click, Enter or A. Change brush width with Q and R, the shoulders or the width buttons. Undo removes one stroke or point. **Finish** or X commits the river. Escape or B discards the draft.

Choose **Edit points**, then select a marker or use **Next point**. Drag a marker or use **Move** to reposition it. Adjust width to reshape the banks. **Erase point** keeps at least two points. **Erase river** removes the whole path. Undo and redo apply to finished edits too.

Each design supports 64 objects, with custom dimensions from 2 to 512 m. Up to 16 rivers can share 1,024 points and 24 km of centreline. Keep points at least 1 m apart and widths between 2 and 120 m. Reference images remain local.

See [Designer rendering](Designer-rendering.md) for crossings and terrain. To exercise the controls, use `-- --smoke --scenery-editor-probe` on a test build. This automated check uses synthetic input and a disposable profile. Physical devices and display scaling still need hands-on verification.
