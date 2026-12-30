using Godot;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace TrackLab;

public partial class Studio
{

    // Repeat the same venues at two display rates. Include both flying laps
    // and measure changes only within one continuous shot, never across a cut.
    async Task VerifyStations()
    {
        SetProcess(false);
        muted=hudHidden=true;
        captionMode=0;
        var crest=Array.Find(examples,c=>c.Name=="Silver Basin")!.Copy();
        crest.Points[2]=crest.Points[2] with{Elevation=24};
        crest.Name="Silver crest";
        foreach(var circuit in new[]{Heathrow.Create()[0],Antwerp.Create()[0],crest})
        foreach(int hz in new[]{30,60})
        {
            Switch(circuit.Copy()); carClass=CarClass.Formula; program=RunPlan.Qualifying; StartSession();
            SetBroadcast(0); camera.Current=true; controlsTime=0; angle=Chase.Director; ResetDirector();
            var widths=new List<float>(); int blocked=0,streak=0,occlusion=0; ulong rayTime=0;
            int shots=0,same=0,trip=0,again=0,off=0,cropped=0,terrain=0,longest=0,seq=0,flips=0,directional=0,frames=0;
            float peakZoom=0,peakPan=0,peakAccel=0,lastYaw=0,pan=0,lastFov=0,priorDir=0,shortest=float.PositiveInfinity,prevAge=0;
            var stations=new HashSet<Vector3>();
            var rect=GetViewport().GetVisibleRect();
            float dt=1f/hz;
            var prev=TvShot.None;
            int steady=0,counted=tvCutNumber,fixedShots=0;
            for(int step=0;step<900*hz && race.Lap<3;step++)
            {
                for(int i=0;i<120/hz;i++) race.Step(StepTime,0,0,0);
                UpdateVehicle(dt);
                if(race.Lap<1) continue;
                FollowCar(dt);
                var pose=model.GlobalTransform;
                var anchor=pose*new Vector3(0,.78f,0);
                float dir=camera.Basis.X.Dot(World(race.Forward,0));
                var axis=-camera.Basis.Z;
                float yaw=MathF.Atan2(axis.X,axis.Z);
                if(tvAge==0)
                {
                    shots++;
                    if(standId>=0) fixedShots++;
                    if(tvCutNumber!=counted+1 || tvFocusPhase!=0 || !CountCameraChange() || CountCameraChange())
                        throw new InvalidOperationException("Director cut stamp, focus or benchmark count");
                    counted=tvCutNumber;
                    if(prev==tvShot) same++;
                    if(shots>1) shortest=Math.Min(prevAge+dt,shortest);
                    if(prev is not (TvShot.None or TvShot.Aerial or TvShot.Establishing) && tvShot is not (TvShot.Aerial or TvShot.Establishing)
                        && Math.Abs(priorDir)>.18f && Math.Abs(dir)>.18f)
                    {
                        directional++;
                        if(priorDir*dir<0) flips++;
                    }
                    if(OnTripod(tvShot))
                    {
                        if(race.Lap==1) stations.Add(tvStand);
                        else { trip++; if(stations.Contains(tvStand)) again++; }
                    }
                    steady=0;
                }
                else
                {
                    peakZoom=Math.Max(peakZoom,Math.Abs(camera.Fov-lastFov)/dt);
                    float newPan=Mathf.RadToDeg(Mathf.Wrap(yaw-lastYaw,-Mathf.Pi,Mathf.Pi))/dt;
                    peakPan=Math.Max(peakPan,Math.Abs(newPan));
                    if(steady>0) peakAccel=Math.Max(peakAccel,Math.Abs(newPan-pan)/dt);
                    pan=newPan; steady++;
                }
                priorDir=dir; prev=tvShot; lastYaw=yaw; lastFov=camera.Fov; prevAge=tvAge;
                if(camera.IsPositionBehind(anchor) || !camera.IsPositionInFrustum(anchor)) off++;
                float low=100000,high=-100000;
                for(int k=0;k<8;k++)
                {
                    var p=camera.UnprojectPosition(pose*new Vector3((k&1)==0?-carHalfWidth:carHalfWidth,(k&2)==0?0:1.15f,(k&4)==0?-carHalfLength:carHalfLength));
                    low=Math.Min(low,p.X);high=Math.Max(high,p.X);
                    if(!rect.HasPoint(p)) {cropped++;break;}
                }
                widths.Add(100*(high-low)/rect.Size.X);
                ulong start=Time.GetTicksUsec();
                if(!world.InSight(camera.GlobalPosition,anchor)) {blocked++;occlusion=Math.Max(occlusion,++streak);} else streak=0;
                rayTime+=Time.GetTicksUsec()-start;
                bool obstructed=false;
                var eye=camera.GlobalPosition;
                int intervals=(int)Math.Ceiling(eye.DistanceTo(anchor)/3f);
                for(int j=1;j<intervals;j++)
                {
                    var p=anchor.Lerp(eye,(float)j/intervals);
                    if(world.HeightAt(new(p.X,p.Z))>=p.Y) {obstructed=true; break;}
                }
                if(obstructed) {terrain++; longest=Math.Max(longest,++seq);}else seq=0;
                frames++;
            }
            if(frames==0 || race.Lap<3 || shots==0) throw new InvalidOperationException("Incomplete director run");
            widths.Sort();
            GD.Print(FormattableString.Invariant($"DIRECT {track.Name} hz={hz} laps={race.Lap-1} f={frames} cuts={shots} fixed={fixedShots} same={same} repeat={again}/{trip} off={off} crops={cropped} terrain={terrain} longest={longest} flips={flips}/{directional} zoom={peakZoom:F1} yaw={peakPan:F1} accel={peakAccel:F1} holdS={frames*dt/shots:F2} shortest={shortest:F2} med={widths[frames/2]:F1} p95={widths[frames*95/100]:F1} structure={blocked} streak={occlusion} rayUs={rayTime/(double)frames:F2} buildUs={world.SightBuildTime}"));
            if(again==0 || off!=0 || cropped!=0 || terrain!=0 || occlusion>=hz*.2f ||
                peakZoom>MaxZoom+.1f || peakPan>MaxPan+.1f || peakAccel>MaxAccel+2 || flips!=0)
                throw new InvalidOperationException($"Director framing or transitions in {track.Name} at {hz} Hz");
            var gantry=TrackEquipment.Gantry(layout);
            var lowRay=World(gantry.Position,gantry.Height+1.6f);
            var highRay=lowRay+Vector3.Up*4.6f;
            var span=World(gantry.Tangent*3,0);
            if(!world.InSight(lowRay-span,lowRay+span) || world.InSight(highRay-span,highRay+span))
                throw new InvalidOperationException("Gantry beam and open road sightlines");
            // Stand in a real second model for a nearby visible ghost. Its
            // disappearance must remove the extra space from the next shot.
            ghostCar??=CreateGhost();
            ghostCar.Transform=model.Transform;
            ghostCar.Position+=World(SurfaceMap.Right(race.Forward)*7,0);
            ghostCar.Show();
            DirectCar(0,true);
            if(tvPair.Length()<6 || !camera.IsPositionInFrustum(model.Position+Vector3.Up*.78f) ||
               !camera.IsPositionInFrustum(ghostCar.Position+Vector3.Up*.78f))
                throw new InvalidOperationException("Visible ghost pair");
            ghostCar.Hide();
            DirectCar(0,true);
            int initial=tvCutNumber; var label=tvShot;
            CountCameraChange();
            DirectCar(0,true);
            if(initial+1!=tvCutNumber || tvShot!=label || !CountCameraChange() || CountCameraChange() || tvPair!=Vector3.Zero)
                throw new InvalidOperationException("Repeated shot transition or hidden ghost");
            EndSession();await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
        }
        SetProcess(true);
    }

    // Measure both cameras against identical transforms at 30 Hz. No extra
    // physics ticks, audio, playtest records or wall time enter either pass.
    async Task VerifyCameraGrid(Func<string,Task>? capture)
    {
        await VerifyStations();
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
            float height=type switch { CarClass.Formula=>1.15f,CarClass.Truck=>3.37f,
                CarClass.MonsterTruck=>3.76f,CarClass.StadiumTruck=>2.28f,_=>1.4f };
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
