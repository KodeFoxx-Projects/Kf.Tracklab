using Godot;
using System;
using System.Linq;
using System.Threading.Tasks;
using static System.FormattableString;

namespace TrackLab;

public partial class Studio
{
    // --smoke --scene-lab-probe. Step the normal gameplay dispatcher between
    // captures so two lighting choices can share the exact same moving shot.
    async Task VerifySceneLab(Func<Task> frame,Func<string,Task> capture)
    {
        static void Check(bool ok,string detail)
        {
            if(!ok) throw new InvalidOperationException("Scene lab · "+detail);
        }
        Check(isolated,"requires a disposable profile");
        bool rendered=DisplayServer.GetName()!="headless";
        void Press(Key key)=>_Input(new InputEventKey{Keycode=key,Pressed=true,CtrlPressed=key==Key.F3});
        async Task Click(string hint)
        {
            var button=targets.SingleOrDefault(t=>t.Hint==hint);
            Check(button.Click!=null,"missing action "+hint);
            foreach(bool down in new[]{true,false})
                _GuiInput(new InputEventMouseButton{Position=button.Area.GetCenter(),ButtonIndex=MouseButton.Left,Pressed=down});
            await frame();
        }
        void Drive(int frames)
        {
            for(int i=0;i<frames;i++) _Process(.05);
            Check(sceneLab is { Live:true } && !racePaused && changingWeather && !inRecovery &&
                race.Speed>0 && race.Compound==TyreCompound.Wet,"keep moving untimed on the same tyres");
        }

        muted=true;
        // Fixed steps are not a frame-rate benchmark. Keep the asphalt visible.
        showFps=raceGuide=mechanicalTrouble=false;
        fpsText.Hide();
        Switch(Kyalami.Create());
        carClass=CarClass.Formula;
        PrepareRace();
        conditions=3;
        SelectRunPlan(RunPlan.Push);
        StartSession(TrackTime.Sunset);
        SetBroadcast(0);
        SetCinematicFocus(0,0,0);
        // The downhill straight after Leeukop looks across Midrand.
        for(int i=0;i<3600 && race.Progress is not (>=2957 and <2970) && !race.NeedsRecovery;i++)
        {
            TickSession(.05);
            UpdateWeather(.05f);
        }
        Check(race.Progress is >=2957 and <2970 && race.AutoDrive && !changingWeather,"wet skyline approach");
        var position=race.Position;
        Press(Key.F3);
        await frame();
        Check(sceneLab is { Live:false } && racePaused,"Ctrl+F3 opens paused");
        await Click("Drive live");
        Check(sceneLab is { Live:true } && changingWeather && !racePaused && race.Position==position &&
            times.Best[0]==0 && coach==null && ghostBest==null,"retire timing without relocating");
        var lab=sceneLab!;
        await Click("Pin road");
        var station=lab.Station;
        Check(station.HasValue && lab.Metres==race.Progress,"pin the current road station");
        // Follow one tyre-cleared patch, independent of the moving contact readings.
        var offsets=Enumerable.Range(0,46).Select(i=>track.Width*((i+.5f)/46-.5f));
        float side=offsets.MaxBy(d=>race.SceneSurface(d,station).Cleared);
        (float Water,float Grip,float Cleared) Sample()
        {
            Check(lab.Station==station,"pin moved");
            var cell=race.SceneSurface(side,station);
            GD.Print(Invariant($"Scene lab · {race.TimeOfDay} {SkyNames[sky]} · car={race.Progress:F1}m speed={race.Speed*3.6:F0}km/h pin={lab.Metres:F1}m lateral={side:F2}m water={cell.Water:F3} cleared={cell.Cleared:F3} grip={cell.Grip:F3}x track={race.TrackTempC:F1}C"));
            return cell;
        }
        var first=Sample();
        float clock=rainTime;
        Drive(4);
        var wet=Sample();
        Check(race.Position!=position && rainTime>clock && rainLevel==1 && wet.Cleared>first.Cleared &&
            wet.Water<first.Water,"moving rain and tyre sweep at the pin");
        await Click("Mark sample");
        Check(lastLabMark.StartsWith("Queued",StringComparison.Ordinal),"record pinned sample");
        await capture("Scene-Live-Sunset-Rain");
        await Click("Time of day");
        Check(race.TimeOfDay==TrackTime.Night && world.Darkness==1,"night lighting");
        await capture("Scene-Live-Night-Rain");
        await Click("Weather");
        Check(race.Rainfall==0 && rainLevel==0 && race.TrackWetness==1 && sky==0,"clear air over wet road");
        await capture("Scene-Live-Night-Clear");
        var towers=world.GetNodeOrNull<MeshInstance3D>("Floodlights");
        await Click("Floodlights");
        Check(!lab.Lamps && towers?.Visible!=true,"poles off");
        await capture("Scene-Live-Night-Unlit");
        await Click("Floodlights");
        Check(lab.Lamps && (!rendered || towers?.Visible==true),"poles on");
        await Click("Time of day");
        await Click("Time of day");
        Check(race.TimeOfDay==TrackTime.Day && world.Darkness==0,"return to daylight");
        float cold=race.TrackTempC;
        Sample();
        await capture("Scene-Live-Day-Clear");
        var sun=world.GetChildren().OfType<DirectionalLight3D>().Single();
        var air=world.GetChildren().OfType<WorldEnvironment>().Single().Environment;
        for(int i=0;i<2;i++)
        {
            await Click("Shadows");
            Check(lab.Shadows==(i==1?useShadows:!useShadows) && sun.ShadowEnabled==lab.Shadows,"shadow control");
            if(LabIndirect) await Click("Indirect light");
            Check(air.SsilEnabled==lab.Indirect && air.SsaoEnabled==lab.Indirect,"renderer lighting control");
        }
        Drive(600);
        var drying=Sample();
        Check(race.TrackTempC>cold && drying.Water<wet.Water && drying.Cleared>.005f &&
            Math.Abs(drying.Grip-wet.Grip)>.001f && race.Rainfall==0,"warming, draining and grip at the same pin");
        Press(Key.F8);
        await capture("Scene-Live-Drying");

        // Feed the window and Godot's held-key state together. A shortcut alone
        // could switch drivers even if the pedals never reached the simulation.
        void Hold(Key key,bool down)
        {
            Input.ParseInputEvent(new InputEventKey{WindowId=GetWindow().GetWindowId(),Keycode=key,Pressed=down});
            Input.FlushBufferedEvents();
        }
        try
        {
            Hold(Key.W,true); Hold(Key.D,true);
            Drive(1);
            Check(!race.AutoDrive && race.Throttle>0 && race.RequestedSteering>0,"manual throttle and steering");
            Hold(Key.W,false); Hold(Key.D,false); Hold(Key.S,true);
            Drive(1);
            Check(race.Brake>0 && race.Throttle==0,"manual brake");
            await capture("Scene-Live-Manual");
        }
        finally { Hold(Key.W,false); Hold(Key.D,false); Hold(Key.S,false); }
        Press(Key.Tab);
        Drive(2);
        Check(race.AutoDrive,"hand back to AI");
        Press(Key.F3);
        position=race.Position;
        _Process(.05);
        Check(sceneLab==null && !racePaused && race.Position!=position && changingWeather &&
            times.Best[0]==0 && coach==null && ghostBest==null,"close into untimed driving");
        Press(Key.F3);
        await frame();
        await Click("Drive live");
        Drive(2);
        // A prior archive and radio-only filter must not hide this run's mark.
        logSource=1;
        logFilter=3;
        Press(Key.F8);
        var mark=playtest!.Snapshot().Last(e=>e.IsLabMark);
        Press(Key.F9);
        await frame();
        Check(sceneLab==null && deskOpen && deskTab==0 && logSource==0 && logFilter==MarksFilter &&
            logOffset==0 && filtered.Length>0 && filtered[0]==mark && filtered.All(e=>e.IsMark),
            "F9 opens the new live sample despite stale log filters");
        await capture("Scene-Live-Marks");
        Desk(0);
        EndSession();
        GD.Print("Scene lab passed · Kyalami · rain to clear · pinned road · manual controls and AI handback · F8/F9");
    }
}
