using Godot;

namespace TrackLab;

public partial class Studio
{
    const string CrashApproachNotice="AI driving to the next suitable turn  ·  Timing stopped";
    enum RecoveryPrompt { None, Crash, Tow }
    RecoveryPrompt recoveryPrompt;
    bool ConfirmingRecovery => recoveryPrompt!=RecoveryPrompt.None;
    bool TowAvailable => practice==null && !inRecovery && race.CanRequestFlatbed;
    bool CanCallTow => racePaused && TowAvailable;
    bool CanStageCrash => practice==null && racePaused && !inRecovery && !race.NeedsRecovery && !race.StagingCrash;

    void AskCrash()
    {
        if (!CanStageCrash) return;
        recoveryPrompt = RecoveryPrompt.Crash;
        targets.Clear();
        QueueRedraw();
    }

    void AskTow()
    {
        if(!CanCallTow) return;
        recoveryPrompt = RecoveryPrompt.Tow;
        targets.Clear();
        QueueRedraw();
    }

    void TowShortcut()
    {
        if(racePaused || deskOpen || sceneLab!=null || !focused && !isolated) return;
        if(!TowAvailable)
        {
            Notify("Flatbed available on track during a Hotlap.");
            return;
        }
        PauseRace(true);
        AskTow();
        keyboardFocus=!usingPad;
    }

    void ConfirmTow()
    {
        if(recoveryPrompt!=RecoveryPrompt.Tow || !CanCallTow || !race.RequestFlatbed()) return;
        DismissRecoveryPrompt();
        stamping=pitCalled=false;
        PauseRace(false);
        DriverTowRadio();
        playtest?.Write("recovery","Driver confirmed flatbed · "+DrivingContext());
    }

    void DismissRecoveryPrompt()
    {
        recoveryPrompt = RecoveryPrompt.None;
        targets.Clear();
        QueueRedraw();
    }

    void DrawRecoveryPrompt()
    {
        targets.Clear();
        float cx = Size.X / 2, cy = Size.Y / 2;
        var body = new Rect2(cx-251, cy-128, 502, 256);
        Box(new Rect2(Vector2.Zero, Size), new Color("080b11bf"));
        FloatBox(body, 16);
        Box(body, Panel, 16);
        bool tow=recoveryPrompt==RecoveryPrompt.Tow;
        Label(tow?"PIT WALL  /  RECOVERY":"STUNT  /  IMPACT REPLAY", cx, cy-95, 13, Warning, bold, .5f);
        Label(tow?"Call a flatbed?":"Force a crash?", cx, cy-58, 25, Text, bold, .5f);
        Label(tow ? "This ends your current lap and stops the car." :
            race.CanApproachCrash ? "The AI will drive on and miss a turn ahead." :
            "Start a rolling crash demo at a suitable barrier.", cx, cy-19, 15, Text, medium, .5f);
        Label(tow?"The flatbed will take you back to the garage.":
            "Watch the impact replay and tow back to the garage.", cx, cy+5, 15, Text, medium, .5f);
        Label("Your lap records and circuit stay safe.", cx, cy+33, 14, Dim, medium, .5f);
        // The pause button is on the right. A double-click cannot confirm.
        Button(new(cx-219, cy+60, 211, 44), tow?"Call flatbed":"Force crash", tow?ConfirmTow:ConfirmCrash, primary:true);
        Button(new(cx+8, cy+60, 211, 44), usingPad?"Cancel   B":"Cancel   Esc", DismissRecoveryPrompt,padDefault:true);
        MouseDefaultCursorShape = Hit(pointer)?.Click != null ? CursorShape.PointingHand : CursorShape.Arrow;
    }

    void ConfirmCrash()
    {
        if (recoveryPrompt!=RecoveryPrompt.Crash || !CanStageCrash) return;
        DismissRecoveryPrompt();
        if (!race.TryStageCrash())
        {
            Notify("No clear run to a barrier on this circuit. Your lap is still paused.");
            return;
        }

        // Keep a demonstration separate from the driver's actual lap.
        ResetTelemetryLap();
        ClearRecovery();
        ResetRadio();
        model.Repair();
        stamping = pitCalled = false;
        damage = lamps = 0;
        previewTime = latG = longG = 0;
        pendingTicks=0;
        lastFlag = TrackFlag.None;
        phaseBefore = race.Phase;
        wasValid = false;
        multiplier = 1;
        facing = race.Forward;
        UpdateVehicle(0);
        CameraMode(Chase.Chase);
        playtest?.Write("stunt", $"Force crash confirmed · seed={race.CrashSeed} · " + DrivingContext());
        PauseRace(false);
        if(race.ApproachingCrash) Notify(CrashApproachNotice);
    }

    void StepCrashDemo()
    {
        bool approach=race.ApproachingCrash;
        race.StepCrash(StepTime);
        // The simulation can reach the impact before the wall-clock banner expires.
        if(approach && !race.ApproachingCrash && toast==CrashApproachNotice) toastTime=0;
        if(race.NeedsRecovery) return;
        if(!race.StagingCrash)
        {
            playtest?.Write("stunt", "No suitable impact · " + DrivingContext());
            pendingTicks=1;
            PauseRace(true);
            Notify("No clear barrier ahead. Demo stopped and lap paused.");
        }
        else if(approach && !race.ApproachingCrash)
            playtest?.Write("stunt", "Missed turn · " + DrivingContext());
    }
}
