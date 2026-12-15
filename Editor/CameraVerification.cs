using Godot;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace TrackLab;

public partial class Studio
{
    // Measure both cameras against identical transforms at 30 Hz. No extra
    // physics ticks, audio, playtest records or wall time enter either pass.
    async Task VerifyCameraGrid(Func<string,Task>? capture)
    {
        SetProcess(false);
        muted=hudHidden=true;
        captionMode=0;
        int failures=0;
        for(int circuit=0;circuit<examples.Length;circuit++)
        foreach(var type in Enum.GetValues<CarClass>())
        {
            Switch(examples[circuit].Copy());
            carClass=type;
            program=RunPlan.Qualifying;
            StartSession();
            SetBroadcast(0);
            camera.Current=true;
            controlsTime=0;
            int cuts=0,cropped=0,hidden=0,close=0,frames=0;
            float fastest=0,fastFov=0,slowFov=0,hardest=0,brakeFov=0;
            var lengths=new List<float>();
            var rect=GetViewport().GetVisibleRect();
            float height=type switch { CarClass.Formula=>1.15f,CarClass.Truck=>3.37f,_=>1.4f };
            const float dt=1f/30;
            for(int step=0;step<30*700 && race.Lap<2;step++)
            {
                for(int i=0;i<4;i++) race.Step(StepTime,0,0,0);
                UpdateVehicle(dt);
                angle=Chase.Chase;
                FollowCar(dt);
                if(race.Speed<1) slowFov=camera.Fov;
                if(race.Speed>fastest) {fastest=race.Speed;fastFov=camera.Fov;}
                if(race.Brake>hardest) {hardest=race.Brake;brakeFov=camera.Fov;}
                if(race.Lap<1) continue;

                angle=Chase.Director;
                FollowCar(dt);
                if(tvAge==0) cuts++;
                var pose=model.GlobalTransform;
                var anchor=pose*new Vector3(0,height*.68f,0);
                if(camera.IsPositionBehind(anchor) || !camera.IsPositionInFrustum(anchor))
                    throw new InvalidOperationException($"Camera lost {type} at {track.Name} in {tvShot}");
                // Project the whole vehicle envelope, not just its origin.
                Vector2 min=rect.End,max=rect.Position;
                for(int k=0;k<8;k++)
                {
                    var corner=new Vector3((k&1)==0?-carHalfWidth:carHalfWidth,(k&2)==0?0:height,
                        (k&4)==0?-carHalfLength:carHalfLength);
                    var point=camera.UnprojectPosition(pose*corner);
                    min=min.Min(point);
                    max=max.Max(point);
                }
                if(!rect.HasPoint(min) || !rect.HasPoint(max)) cropped++;
                float span=(max.X-min.X)/rect.Size.X;
                lengths.Add(span);
                if(span>.25f) close++;
                // Independent sightline check at three-metre intervals.
                var eye=camera.GlobalPosition;
                int intervals=(int)Math.Ceiling(eye.DistanceTo(anchor)/3f);
                for(int j=1;j<intervals;j++)
                {
                    var p=anchor.Lerp(eye,(float)j/intervals);
                    if(world.HeightAt(new(p.X,p.Z))<p.Y) continue;
                    if(++hidden==1) GD.Print($"Crest · {track.Name} {type} {tvShot} {race.Progress:F0} m");
                    break;
                }
                if(capture!=null && (frames==90 || circuit==4 && type==CarClass.Formula && frames%15==0 && frames<600))
                {
                    UpdateLensFlares();
                    await capture($"Frame-{circuit}-{type}-{frames:D4}");
                }
                ++frames;
            }
            if(race.Lap<2 || frames<1 || cuts==0) throw new InvalidOperationException("Incomplete camera run");
            lengths.Sort();
            GD.Print(FormattableString.Invariant($"FRAMING circuit={circuit} class={type} frames={frames} cuts={cuts} holdS={frames*dt/cuts:F2} medianPct={lengths[frames/2]*100:F2} p95Pct={lengths[frames*95/100]*100:F2} maxPct={lengths[^1]*100:F2} close={close} crop={cropped} terrain={hidden} topKmh={fastest*3.6f:F1} pitFov={slowFov:F1} topFov={fastFov:F1} brakeFov={brakeFov:F1}"));
            if(hidden!=0 || cropped!=0 || slowFov<=0 || fastFov<=slowFov || hardest<.1f) failures++;
            EndSession();
            await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
        }
        SetProcess(true);
        if(failures!=0) throw new InvalidOperationException($"Camera framing or chase response in {failures} runs");
    }
}
