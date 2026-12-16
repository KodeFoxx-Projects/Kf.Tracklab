# TrackLab 0.2 · First drive

## For the player

You’re watching the AI drive a live lap. You’d like a moment to study the scene. Can you freeze the action and then continue the same lap?

Now imagine you want to show a friend a staged crash. Find where you could start one. **Stop before committing to it.** Change your mind and let the AI continue its original run.

Tell us what you expect to happen as you go. If you get stuck, say where. You can stop at any time.

---

<details>
<summary><strong>Facilitator only · Read privately before setup and hide during the first attempt</strong></summary>

## First attempt

Use a spare test session on a built-in circuit. Start **Hotlap** with **AI driver** on at 1×. Wait for the car to leave the pits and the temporary controls to fade. Keep the HUD visible. Show the newcomer only the player section. Don’t point, suggest keys or demonstrate anything. Stop if they are about to confirm the crash.

Build ID ___ · OS ___ · circuit and car ___ · camera ___ · window size or full screen ___

| Goal | First action and route taken | Time to find | Unaided, helped or missed |
| --- | --- | --- | --- |
| Freeze and continue | | | |
| Reach the crash confirmation | | | |
| Back out and continue the lap | | | |

What did the player look for or misunderstand? ___

Any unintended action, intervention or help given? ___

## Facilitator checks after discovery

Keep repeat checks separate from the first attempt. Use **C** to cycle cameras and **F11** to toggle full screen. In each view, let the temporary controls fade again.

1. Click **Pause Esc**. Check that the lap clock stops. Click **Resume**. Try **Esc** to pause and **Esc** again to resume.
2. Click **Force crash** on the live HUD. At **Force a crash?**, click **Cancel**. The game should stay paused. Choose **Resume**.
3. Pause again and choose **Force crash** from the pause menu. Press **Esc** once to cancel. Check that the car and clock are still frozen. Press **Esc** again. The same AI lap should continue without a reset, impact or tow.

Never confirm the stunt. In each cell record pass, fail or untested, plus any clipped, overlapping or unresponsive control.

| Display | Chase | Top-down | Circuit | TV |
| --- | --- | --- | --- | --- |
| 960 × 600 window | | | | |
| Full screen at ___ | | | | |

After dismissing any prompt, press **F8** to mark a problem. In **F9 → All**, check for pause and resume events. Cancellation should produce no `stunt` event. Record marker number, time, expected and actual behavior ___

Keep names and raw logs private. Review any [marker report](../logging.md) before sharing.

</details>
