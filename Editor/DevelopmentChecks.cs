using Godot;
using System;
using System.Linq;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Text.Json;

namespace TrackLab;
public partial class Studio
{
    async Task VerifyDevelopment(Func<Task> frame,Func<string,Task> capture)
    {
        if(!isolated) throw new InvalidOperationException("Run the 0.2 checks only in a test profile");
        void Check(bool success,string label)
        {
            if(!success) throw new InvalidOperationException("0.2 · "+label);
        }
        Task Shot(string name)=>DisplayServer.GetName()=="headless"?frame():capture("Dev-"+name);
        void KeyPress(Key key)=>_Input(new InputEventKey{Keycode=key,Pressed=true});
        Switch(examples.Single(t=>t.Name=="Circuit Zolder").Copy());
        carClass=CarClass.Formula;
        selected=5;
        StartCornerPractice();
        Check(practice!=null && race.IsPractice,"drill entered");
        string key=lineKey;
        for(int i=0;i<120 && pendingLines!=null;i++) await frame();
        void Complete()
        {
            for(int i=0;i<1200 && !practice!.Finished;i++) TickSession(.1);
            Check(practice!.Finished && practice.Valid,"valid rolling attempt");
        }
        Complete();
        Check(practice!.HasReference && race.BestLap==0,"reference stays outside leaderboard");
        SetDrill(LineChoice.Compromise); Complete();
        KeyPress(Key.R); Complete();
        await Shot("Practice");
        Check(practice.ExportEvidence().Any(e=>e.Choice==LineChoice.Compromise&&e.Runs>=2),"duplicate attempt evidence");
        var expected=practice.LearnedLine;
        EndSession();
        Check(!System.IO.File.Exists(timingFile),"practice did not write lap records");
        var results=await telemetry!.Lines(key);
        Check(results.ContainsKey(5),"saved lines");
        Check(JsonSerializer.Deserialize<LineMemory>(results[5])?.Winner==expected,"winner mismatch");
        GD.Print($"Practice persistence passed · {expected}");
        StartSession();
        for(int i=0;i<120 && pendingLines!=null;i++) await frame();
        Check(expected==LineChoice.Reference || learnedLines.GetValueOrDefault(5)==expected,"recalled line");
        CameraMode(Chase.Director);
        KeyPress(Key.E);
        Check(pitPanel && racePaused,"pit wall visible");
        await Shot("PitWall");
        planType=0; planLaps=2; ScheduleStint();
        Check(race.Order==PaceOrder.Qualifying && remainingLaps==2 && !racePaused,"qualifying order");
        multiplier=8;
        for(int i=0;i<1200&&race.Phase!="SERVICE";i++) TickSession(.1);
        Check(race.Phase=="SERVICE"&&race.BestLap>0&&remainingLaps==0,"automatic box after two laps");
        Check(times.ByOwner![1][0]>0 && times.ByOwner[2][0]==0,"AI record isolated");
        for(int i=0;i<20&&race.Phase=="SERVICE";i++) TickSession(.1);
        Check(race.Wear<.01f && race.Fuel>.5f,"tyres and fuel restored");
        multiplier=1;
        PauseRace(true); AskCrash();
        Check(confirmCrash,"force crash visible");
        CancelCrash(); Check(!confirmCrash && racePaused,"force crash cancelled");
        GoHome(); Check(returnToStart && confirmExit,"start confirmation");
        CancelExit(); Check(view==View.Race && racePaused,"cancel preserves paused run");
        GoHome(); KeyPress(Key.Enter);
        Check(!closing && home && opening>=Sting && !confirmExit,"start without replay or exit");
        await Shot("Home");
        OpenHistory();
        for(int i=0;i<180&&loadingHistory;i++) await frame();
        Check(detail!=null && detail.Samples.Length>500 && detail.Laps.Count(l=>l.Valid)==2 &&
            detail.Briefings.Length>0,"recorded trace, timed laps and engineering notes");
        lapIndex=detail!.Laps.First(l=>l.Valid).Number;
        await Shot("History");
        int count=runHistory.Length;
        ToggleRecording();
        CancelDialog();
        EnterStudio();
        StartSession();
        VerifyControllerMappings(Check);
        EndSession();
        Check((await telemetry.Runs()).Length==count,"recording off");
        foreach(var type in Enum.GetValues<CarClass>())
        {
            PrepareRace();
            ShowCar(type);
            SelectRunPlan(RunPlan.Qualifying);
            var expectedSet=type==CarClass.Truck?TyreCompound.Standard:TyreCompound.Soft;
            Check(SelectedCompound==expectedSet && previewCar!.Compound==expectedSet,"qualifying default "+type);
            OpenTyreSetup();
            conditions=3; ChooseRubber(null);
            Check(SelectedCompound==expectedSet && SuggestedCompound==TyreCompound.Wet,"rain warning "+type);
            ChooseRubber(TyreCompound.Wet);
            if(type==CarClass.Formula) await Shot("Tyres");
            KeyPress(Key.Escape);
            Check(dialog==Dialog.Setup && SelectedCompound==TyreCompound.Wet,"garage return");
            if(type==CarClass.Formula) await Shot("Garage");
            StartSession();
            Check(rainLevel==1 && race.Wetness==1 && race.Compound==TyreCompound.Wet && model.Compound==race.Compound &&
                lineKey.EndsWith("100",StringComparison.Ordinal),"wet launch "+type);
            EndSession();
            Check(rainLevel==0,"dry editor");
            conditions=0;
        }
        ToggleRecording();
        GD.Print("Garage selection, rain and qualifying defaults passed");
        GD.Print("Telemetry storage, service, AI records, navigation and pit wall passed");
        GD.Print("TRACKLAB_RUN_LOG="+playtest?.FilePath);
        BeginShutdown();
    }

    void VerifyControllerMappings(Action<bool,string> check)
    {
        // Isolated profiles suppress physical pad events. Feed the same handler
        // used by the setup panel and the live car with two synthetic devices.
        const int chosen=3,other=2;
        bool Send(JoyButton button,int device=chosen,bool pressed=true)
        {
            using var e=new InputEventJoypadButton {Device=device,ButtonIndex=button,Pressed=pressed};
            return HandlePad(e);
        }
        GraphicsOptions();
        ControllerOptions();
        selectedPad=chosen; padSlot=1;
        stickDead=.25f; triggerRest=new(.125f,.25f); triggerFull=new(.875f,1);
        bindAction=2; // Pause swaps with Camera.
        check(!Send(JoyButton.Y,other) && !Send(JoyButton.Y,pressed:false) && bindAction==2,
            "wrong controller or release consumed a binding");
        check(Send(JoyButton.Y) && bindAction==-1,"capture Pause");
        bindAction=1; // Pit request swaps with AI / manual.
        check(Send(JoyButton.Back) && bindAction==-1,"capture Pit request");
        ControllerOptions();
        GraphicsOptions();

        // Re-run the production loader with fresh defaults and a single listener.
        DefaultButtons.CopyTo(padButtons,0);
        selectedPad=padSlot=-1;
        stickDead=.14f; triggerRest=Vector2.Zero; triggerFull=Vector2.One;
        Input.JoyConnectionChanged-=PadConnection;
        InitController();
        check(padSlot==1 && stickDead==.25f && PadValues(.22f,new(.125f,.25f))==Vector3.Zero &&
            PadValues(1,new(.875f,1))==Vector3.One,"saved pad slot, dead zone and trigger endpoints");
        check(padButtons.SequenceEqual(new[]{JoyButton.Start,JoyButton.Back,JoyButton.Y,JoyButton.X}),
            "four remapped buttons after reloading");
        selectedPad=chosen;
        check(racePaused && Send(JoyButton.Y) && !racePaused,"remapped resume");
        FastForward(); FastForward(); FastForward();
        for(int i=0;i<100 && race.SectorStatus==SplitStatus.Empty;i++) TickSession(.1);
        check(race.SectorStatus!=SplitStatus.Empty && race.AutoDrive && multiplier==8 &&
            !race.PitRequested && angle==Chase.Chase,"AI on track for controller actions");
        foreach(var button in padButtons)
            check(!Send(button,other) && !Send(button,pressed:false),"ignore alternate pad and release "+button);
        check(Send(JoyButton.Start) && angle==Chase.Aerial && !racePaused,"remapped camera");
        check(Send(JoyButton.Y) && racePaused && !Send(JoyButton.Back) && !Send(JoyButton.X) &&
            race.AutoDrive && !race.PitRequested,"pause blocks pit request and driver change");
        check(Send(JoyButton.Y) && !racePaused && Send(JoyButton.X) && !race.AutoDrive && multiplier==1,
            "remapped takeover at 1×");
        check(Send(JoyButton.X) && race.AutoDrive && multiplier==1 && !race.PitRequested,
            "remapped return to AI");
        check(Send(JoyButton.Back) && race.PitRequested && pitCalled && race.AutoDrive,
            "remapped pit request leaves the AI driving");
        check(Send(JoyButton.X) && !race.AutoDrive,"manual control before disconnect");
        GoHome();
        check(confirmExit && racePaused,"return prompt pauses the car");
        PadConnection(chosen,false);
        CancelExit();
        check(!confirmExit && racePaused && selectedPad==-1,"cancel cannot undo disconnect pause");
        GD.Print("Simulated controller mappings passed · reload, camera, pause, handoff, pit request and disconnect");
    }
}
