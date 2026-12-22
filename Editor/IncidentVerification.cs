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
            int missing=0,rims=0;
            void Contact()
            {
                LeaveMarks();
                for(int wheel=0;wheel<4;wheel++)
                {
                    if(race.Wheel(wheel) is WheelDamage.Detached or WheelDamage.Hanging) missing++;
                    else if(race.BareRim(wheel) && race.Patch(wheel).Surface is not (Surface.Grass or Surface.Gravel)) rims++;
                    else continue;
                    if((patchMask&(1<<wheel))!=0)
                        throw new InvalidOperationException($"Impossible tread {id} wheel {wheel}");
                }
            }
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
                if(race.ImpactCount==0) Contact();
            }
            if(race.ImpactCount!=1 || !demo && (race.AutoDrive || race.CrashSeed!=null) ||
                race.Damage==0 || race.Flag!=TrackFlag.DoubleYellow)
                throw new InvalidOperationException($"Missing first impact {id} · {race.ImpactCount} · {race.Flag}");
            var hit=race.LastBarrierHit;
            var contact=race.Position;
            int beforeContact=livePlume.Count;
            UpdateVehicle(0);
            DamageBody(model);
            CaptureCoast();
            Contact();
            int impactTick=markTick;
            for(int tick=1;tick<CoastFrames;tick++)
            {
                race.Step(StepTime,0,1,0);
                model.RollWheels(StepTime);
                UpdateVehicle(StepTime);
                CaptureCoast();
                Contact();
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
            var live=(race.Position,race.Forward,race.Damage,race.ImpactCount,race.Flag,race.AutoDrive,mark,markTick);
            int prior=recoveryShot;
            BeginRecovery();
            if(doubleCar==null || recoveryShot==prior) throw new InvalidOperationException("Replay cut "+id);
            float first=ContactCut*Math.Max(0,historyCount-72)/historyCount;
            for(int frame=0;frame<32;frame++)
            {
                int previousTick=incidentMarkTick;
                float previous=reel;
                reel=frame<=12?Mathf.Lerp(first,ContactCut,frame/12f):
                    Mathf.Lerp(ContactCut,TruckCut-.01f,(frame-12)/19f);
                ReplayShot(reel-previous);
                if(incidentMarkTick<previousTick || incidentMarkTick>markTick ||
                   frame<12 && incidentMarkTick>=impactTick || frame==12 && incidentMarkTick!=impactTick ||
                   frame>12 && incidentMarkTick<impactTick || replayedHit!=(frame>=12))
                    throw new InvalidOperationException($"Incident mark alignment {id} frame {frame}");
                var pos=doubleCar.Position;
                // The live body has a surface-specific height offset (including gravel).
                int index=Math.Clamp((int)ReplayFrame(reel),0,historyCount+coastCount-1);
                var pose=index<historyCount?Sample(index):afterContact[index-historyCount];
                if(doubleCar.RevLights!=pose.RevLights)
                    throw new InvalidOperationException($"Incident rev lamps {id} frame {frame}");
                var next=index<historyCount?Sample(index+1):afterContact[Math.Min(coastCount-1,index-historyCount+1)];
                float altitude=pos.Y-world.HeightAt(new(pos.X,pos.Z));
                if(!camera.Transform.IsFinite() || !doubleCar.Transform.IsFinite() ||
                   altitude<Math.Min(pose.Height,next.Height)-.001f || altitude>Math.Max(pose.Height,next.Height)+.001f)
                    throw new InvalidOperationException($"Replay height {id} frame {frame}");
                UpdateWeather(reel-previous);
                if(!render) continue;
                // A driveable scrape has no red-flag overlay in the game.
                // Keep the frame clear for comparing the body and wheels.
                inRecovery=false;
                await capture($"Incident-{id}-{frame:D2}");
                inRecovery=true;
            }
            if(live!=(race.Position,race.Forward,race.Damage,race.ImpactCount,race.Flag,race.AutoDrive,mark,markTick))
                throw new InvalidOperationException("Replay changed the live incident "+id);
            if(!replayedHit || !doubleCar.Transform.IsFinite() ||
               doubleCar.DetachedWheelCount!=model.DetachedWheelCount)
                throw new InvalidOperationException("Replay damage "+id);
            GD.Print(FormattableString.Invariant(
                $"Incident {id} seed={race.CrashSeed?.ToString()??"none"} angle={recoveryShot} corner={hit.Corner} closing={hit.ClosingSpeed:F2} speed={hit.Incoming.Length():F2} normal={hit.Normal} wet={race.LocalWetness:F2} displacement={V.Distance(contact,race.Position):F2} wheel={race.Wheel(hit.Corner)} panels={model.DetachedPartCount} tow={race.NeedsRecovery} noTreadTicks={missing}/{rims} plumeBeforeHit={beforeContact}"));
            EndSession();
            if(incidentMarkTick!=-1 || rubber.Multimesh.VisibleInstanceCount!=0 || livePlume.Count!=0)
                throw new InvalidOperationException("Incident marks survived session "+id);
            await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
            cases++;
        }
        GD.Print(carrier?$"Carrier motion passed · {cases} recoveries":
            $"Incident motion passed · {cases} manual-input and staged replays");
    }
}
