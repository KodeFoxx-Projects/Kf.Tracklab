using Godot;
using System;
using System.Linq;
using System.Threading.Tasks;
using V=System.Numerics.Vector2;

namespace TrackLab;

public partial class Studio
{
    async Task CaptureCarrierMotion(string id,int fleet,Func<string,Task> capture,bool render)
    {
        for(int tick=0;tick<15*120 && (race.Flag!=TrackFlag.Red || race.Speed>.15f);tick++)
        {
            race.Step(StepTime,0,0,1);
            model.TickDebris(StepTime);
            UpdateVehicle(StepTime);
        }
        if(race.Flag!=TrackFlag.Red || race.Speed>.15f)
            throw new InvalidOperationException("Wreck still moving "+id);
        BeginRecovery();
        // Select all five liveries deterministically, keeping the normal shot selection.
        recoveryFleet=fleet;
        reel=TruckCut;
        TowShot(0);
        if(!carrierPath.Available || pitApproach<=0 || rig==null || rig.Fleet!=fleet)
            throw new InvalidOperationException("No clear recovery path "+id);
        for(int frame=0;frame<70;frame++)
        {
            if(frame>0)
                for(int tick=0;tick<12;tick++)
                {
                    TickRecovery(1f/60);
                    UpdateWeather(1f/60);
                }
            if(!model.Visible || !rig.Visible || !camera.Transform.IsFinite() ||
                reel>=DriveCut && reel<UnloadCut && (!rig.Secured || model.Position.DistanceTo(OnDeck().Origin)>.02f) ||
                (frame==24 || frame==62) && !rig.SlingsAttached)
                throw new InvalidOperationException($"Carrier pose {id} frame {frame}");
            if(!render) continue;
            inRecovery=false;
            await capture($"Carrier-{id}-{frame:D2}");
            inRecovery=true;
        }
        FinishTow(false);
        if(!backInPit) throw new InvalidOperationException("Failed to unload "+id);
        GD.Print($"Carrier {id} fleet={fleet} shot={recoveryShot}");
    }

    // Keep ordinary controls distinct from the seeded demo. The evidence
    // replay below also photographs driveable damage without ending a lap.
    async Task VerifyIncidentMotion(Func<string,Task> capture)
    {
        int cases=0;
        bool render=DisplayServer.GetName()!="headless";
        bool carrier=OS.GetCmdlineUserArgs().Contains("--carrier-motion");
        muted=true;
        captionMode=0;
        foreach(var (venue,course,turn,rain) in new[]{
            ("Antwerp",city[0],.75f,0),("Heathrow",airfield[0],-.35f,0),
            ("Zolder",examples.Single(t=>t.Name=="Circuit Zolder"),0f,3)})
        foreach(bool demo in new[]{false,true})
        foreach(var type in new[]{CarClass.Formula,CarClass.GT})
        {
            if(carrier && !demo) continue;
            Switch(course.Copy());
            carClass=type;
            conditions=rain;
            selectedTyres=rain==3?TyreCompound.Wet:null;
            program=RunPlan.Push;
            PrepareRace();
            StartSession();
            CancelCircuitFlyover();
            SetWeather(rain==3?1:0);
            race=new HotLap(track,layout,new RaceLine(track,layout),type,RunPlan.Push){ExternalRecovery=true};
            if(rain==3) race.ConfigureTyres(TyreCompound.Wet,1);
            model.SetCompound(race.Compound);
            ResetRadio();
            hudHidden=true;
            controlsTime=0;
            route.Hide();
            fpsText.Hide();
            SetBroadcast(0);
            SetCinematicFocus(0,0,0);
            int seed=211+cases+(carrier?2*(1+cases/2):0);
            string id=$"{venue}-{(demo?"Demo":"Input")}-{type}";
            if(demo && !race.TryStageCrash(seed)) throw new InvalidOperationException("Stunt launch "+id);
            int manual=0;
            for(int tick=0;tick<90*120 && race.ImpactCount==0;tick++)
            {
                if(!demo && race.AutoDrive && race.LapTime>3 && race.Speed>30) race.AutoDrive=false;
                float steering=type==CarClass.GT && turn>0?-turn:turn;
                if(!race.AutoDrive && ++manual>120) steering=0;
                UpdateVehicle(StepTime);
                SampleReplay();
                if(demo) race.StepCrash(StepTime);
                else race.Step(StepTime,steering,1,0);
            }
            if(race.ImpactCount!=1 || !demo && (race.AutoDrive || race.CrashSeed!=null) ||
                race.Damage==0 || race.Flag!=TrackFlag.DoubleYellow)
                throw new InvalidOperationException($"Missing first impact {id} · {race.ImpactCount} · {race.Flag}");
            var hit=race.LastBarrierHit;
            var contact=race.Position;
            UpdateVehicle(0);
            DamageBody(model);
            CaptureCoast();
            for(int tick=1;tick<CoastFrames;tick++)
            {
                race.Step(StepTime,0,1,0);
                model.RollWheels(StepTime);
                UpdateVehicle(StepTime);
                CaptureCoast();
            }
            if(race.ImpactCount!=1 || coastCount!=CoastFrames || historyCount==0)
                throw new InvalidOperationException("Unexpected repeat or truncated incident "+id);
            if(carrier)
            {
                await CaptureCarrierMotion(id,cases%RecoveryRig.FleetCount,capture,render);
                EndSession();
                await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
                cases++;
                continue;
            }
            int prior=recoveryShot;
            BeginRecovery();
            if(doubleCar==null || recoveryShot==prior) throw new InvalidOperationException("Replay cut "+id);
            float first=ContactCut*Math.Max(0,historyCount-72)/historyCount;
            for(int frame=0;frame<32;frame++)
            {
                float previous=reel;
                reel=frame<=12?Mathf.Lerp(first,ContactCut,frame/12f):
                    Mathf.Lerp(ContactCut,TruckCut-.01f,(frame-12)/19f);
                ReplayShot(reel-previous);
                UpdateWeather(reel-previous);
                if(!render) continue;
                // A driveable scrape has no red-flag overlay in the game.
                // Keep the frame clear for comparing the body and wheels.
                inRecovery=false;
                await capture($"Incident-{id}-{frame:D2}");
                inRecovery=true;
            }
            if(!replayedHit || !doubleCar.Transform.IsFinite() ||
               doubleCar.DetachedWheelCount!=model.DetachedWheelCount)
                throw new InvalidOperationException("Replay damage "+id);
            GD.Print(FormattableString.Invariant(
                $"Incident {id} seed={race.CrashSeed?.ToString()??"none"} angle={recoveryShot} corner={hit.Corner} closing={hit.ClosingSpeed:F2} speed={hit.Incoming.Length():F2} normal={hit.Normal} wet={race.LocalWetness:F2} displacement={V.Distance(contact,race.Position):F2} wheel={race.Wheel(hit.Corner)} panels={model.DetachedPartCount} tow={race.NeedsRecovery}"));
            EndSession();
            await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
            cases++;
        }
        GD.Print(carrier?$"Carrier motion passed · {cases} recoveries":
            $"Incident motion passed · {cases} manual-input and staged replays");
    }
}
