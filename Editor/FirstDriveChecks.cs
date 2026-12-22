using Godot;
using System;
using System.Linq;
using System.Threading.Tasks;

namespace TrackLab;

public partial class Studio
{
    async Task VerifyFirstDrive(Action<bool,string> check,Func<Task> frame,Func<string,Task> capture)
    {
        check(isolated && recordTelemetry && telemetry is {Available:true},"private first drive profile");
        void KeyPress(Key code)
        {
            using var e=new InputEventKey{Keycode=code,Pressed=true};
            _Input(e);
        }
        void Pad(JoyButton code)
        {
            using var press=new InputEventJoypadButton{Device=selectedPad,ButtonIndex=code,Pressed=true};
            using var release=new InputEventJoypadButton{Device=selectedPad,ButtonIndex=code,Pressed=false};
            check(HandlePad(press),"first drive pad dispatch "+code);
            HandlePad(release);
        }
        void Choose(Vector2 point)
        {
            using var e=new InputEventMouseButton{Position=point,ButtonIndex=MouseButton.Left,Pressed=true};
            _GuiInput(e);
        }
        void Click(string hint)=>Choose(targets.First(t=>t.Hint==hint).Area.GetCenter());
        async Task Baseline()
        {
            check(view==View.Race && firstDrive!=null && multiplier==4 && race.AutoDrive,"AI release");
            if(trials!=null) await trials;
            await telemetry!.Runs();
            for(int i=0;i<800 && dialog!=Dialog.FirstDrive;i++) { TickSession(.1); CheckFirstDrive(); }
            check(dialog==Dialog.FirstDrive && racePaused && multiplier==1 && firstDrive is {Baseline:>0} &&
                firstDrive.Targets.ContainsKey(1),"clean AI baseline and extended exit");
        }
        int originalPad=selectedPad;
        selectedPad=933;
        carClass=CarClass.Formula;
        Switch(examples.Single(t=>t.Name=="Circuit Zolder").Copy());
        var source=track;
        conditions=3;
        selectedTyres=TyreCompound.Wet;
        program=RunPlan.LongRun;
        autopilot=false;
        FlushSession();
        int runs=(await telemetry!.Runs()).Length;
        Welcome();
        await capture("First-Menu");
        Pad(JoyButton.DpadUp); Pad(JoyButton.DpadUp); Pad(JoyButton.A);
        await frame();
        check(dialog==Dialog.FirstDrive,"pad first drive entry");
        KeyPress(Key.Escape);
        await frame();
        check(dialog==Dialog.None && home && track==source,"keyboard cancel");
        Click("Try a copy of Meadow Club");
        await frame();
        var radii=(Size-new Vector2(740,504))*.5f+new Vector2(28,354);
        Choose(radii+new Vector2(575,0));
        check(firstLayout.Conflict==null && firstCopy.Points[1].Radius==72,"open radius");
        await frame();
        Choose(radii+new Vector2(102,0));
        check(firstLayout.Conflict==null && firstCopy.Points[1].Radius==30,"tighter radius");
        await capture("First-Shape");
        Click("Compare lines without teaching");
        check(practice?.Lesson!=null && runId=="" && coach==null,"private warmup");
        for(int i=0;i<500 && !practice!.Finished;i++) TickSession(.1);
        check(practice!.Lesson!.Reference!=null,"reference drill");
        KeyPress(Key.Escape);
        await frame();
        check(home && track==source && dialog==Dialog.FirstDrive && (await telemetry.Runs()).Length==runs,
            "practice returned without recording");
        Click("First drive recording");
        await Baseline();
        await capture("First-Baseline");
        Pad(JoyButton.A);
        check(!racePaused && !race.AutoDrive && dialog==Dialog.None,"deliberate handover");
        Pad(padButtons[3]);
        check(race.AutoDrive,"mapped return to AI");
        KeyPress(Key.Tab);
        check(!race.AutoDrive,"keyboard takeover");
        // Feed an isolated, distance-aligned manual comparison through the
        // production recorder. These samples are scripted, not hardware data.
        var state=firstDrive!;
        var ai=state.Targets[1].Pass;
        float reach=LineCoach.Reach(layout,1),apex=Array.Find(layout.Road,s=>s.Segment==1).Distance;
        void Demonstrate(float factor,bool interrupted)
        {
            coach!.Break();
            for(float d=-reach-35;d<reach+82;)
            {
                float t=Math.Clamp((d/reach+1)*.5f,0,1);
                float index=t*CornerPass.Steps;
                int j=Math.Min((int)index,CornerPass.Steps-1);
                float speed=float.Lerp(ai.Speeds[j],ai.Speeds[j+1],index-j)*(1+factor*t);
                float offset=float.Lerp(ai.Offsets[j],ai.Offsets[j+1],index-j);
                coach.Sample(apex+d,offset,speed,false,StepTime);
                if(interrupted && d>0) { coach.Break(reason:"Track limits");break; }
                d+=speed*StepTime;
            }
        }
        Demonstrate(0,true);
        check(state.Interrupted==1 && state.Attempt==null,"invalid corner excluded");
        Demonstrate(-.08f,false);
        check(state.Knot==1 && state.Through>state.Targets[1].Through && !coach!.Learned(1),"slower pass retained for review");
        KeyPress(Key.Escape);
        await frame();
        Click("Review your corner");
        await capture("First-Retained");
        Demonstrate(.12f,false);
        check(state.Through<state.Targets[1].Through && coach!.Learned(1),"faster full exit adopted");
        state.Crossing(true,3,0,state.Attempt!.SourceLap!.Value);
        check(state.LapStatus.StartsWith("Shared"),"shared lap separate");
        state.Crossing(false,2,0,state.Attempt.SourceLap.Value);
        check(state.LapStatus.StartsWith("Invalid") && state.Knot==1,"usable corner on invalid lap");
        await capture("First-Adopted");
        Click("Compare taught lines");
        check(sessionMap!.ShowLesson && dialog==Dialog.None,"compare lines");
        await capture("First-Compare");
        Click("Review your corner");
        await frame();
        Click("Retry first drive");
        await Baseline();
        check(race.DemonstrationCount>0,"retry reloads the same saved line");
        await capture("First-Retry");
        Click("Leave first drive");
        check(firstDrive==null && home && track==source && store.LoadSession()?.Name==source.Name &&
            program==RunPlan.LongRun && conditions==3 && selectedTyres==TyreCompound.Wet && !autopilot,
            "saved design and setup preserved");
        selectedPad=originalPad;
        GD.Print("First drive passed · edited copy, private warmup, baseline, handover, exclusions, comparison, retry and restore");
    }
}
