using Godot;
using System;
using V = System.Numerics.Vector2;

namespace TrackLab;

public partial class Studio
{
    enum TvShot { None, Pit, Tracking, LongLens, Kerb, Terrace, Establishing, Aerial, Rear }

    TvShot tvShot;
    Vector3 tvStand;
    V tvHeading, tvFlight;
    float tvAge, tvDuration, tvPass, tvLast, tvSide, tvHeight;
    float tvFocusPhase, tvEntrySpeed, tvTightenTime, tvExit;
    int tvSequence, tvStation, tvMoving;
    bool tvInPit,quayView;
    int tvLap=-1,nextStationCue;

    static bool OnTripod(TvShot shot) => shot is TvShot.LongLens or TvShot.Kerb or TvShot.Terrace;

    readonly record struct Station(int Index,int Side,TvShot Shot,float Priority,Vector3 Lens);
    readonly System.Collections.Generic.List<Station> stands=new();
    Layout? standsFor;
    int standId;
    readonly System.Collections.Generic.HashSet<int> preferredStands=new();
    float tvYaw,tvPan,tvFov,tvTravel;
    bool tvRail;
    Vector3 tvPair;
    const float MaxPan=280,MaxAccel=1500,MaxZoom=80;
    int tvCutNumber;

    void BuildStands()
    {
        // Road sample identity changes on an edit. Recompute stands once per
        // new layout, then verify the live view during approach and exit.
        if(standsFor==layout) return;
        standsFor=layout;
        stands.Clear();
        float next=35;
        int n=layout.Road.Length-1;
        for(int i=0;i<n;++i)
        {
            var a=layout.Road[i];
            bool corner=layout.TurnNumber(a.Segment)>0 && a.Segment!=layout.Road[(i+n-1)%n].Segment;
            bool approach=false;
            if(!corner)
                foreach(var b in details.Boards)
                    if(b.Metres==100 && b.Distance>=a.Distance && b.Distance<layout.Road[i+1].Distance) {approach=true;break;}
            if(!corner && !approach && a.Distance<next) continue;
            next=a.Distance+45;
            var kind=corner?TvShot.Terrace:approach?TvShot.LongLens:Tripods[(int)(a.Distance/85)%Tripods.Length];
            for(int side=1;side>=-1;side-=2)
            {
                if(a.Segment==layout.PitSegment && side==layout.PitSide) continue;
                var edge=world.Clearance.Edge(i,side);
                float offset=track.Width*.5f+(kind==TvShot.Kerb?5.15f:kind==TvShot.Terrace?9.8f:6.55f);
                if(edge.Material!=BarrierMaterial.Open && (edge.Fence || kind!=TvShot.Terrace)) offset=Math.Min(offset,edge.Offset-.85f);
                var pos=a.Position+SurfaceMap.Right(a.Tangent)*(side*offset);
                var h=kind switch {TvShot.Kerb=>1.25f,TvShot.Terrace=>15.2f,_=>4.15f};
                var lens=World(pos,Math.Max(a.Height,world.HeightAt(pos))+h);
                stands.Add(new(i,side,kind,corner?150:approach?90:0,lens));
            }
        }
    }

    bool PickStand(float distance,float toBridge)
    {
        BuildStands();
        float maximum=Math.Min(Math.Min(layout.Length*.29f,toBridge-27),Math.Clamp(race.Speed*5.2f,60,302));
        float minimum=Math.Max(30,Math.Min(96,race.Speed*1.95f));
        float best=float.NegativeInfinity;
        for(int i=0;i<stands.Count;i++)
        {
            var station=stands[i];
            var anchor=layout.Road[station.Index];
            float lead=Mathf.PosMod(anchor.Distance-distance,layout.Length);
            if(lead<minimum || lead>maximum) continue;
            V spot=new(station.Lens.X,station.Lens.Z);
            var view=V.Normalize(race.Position-spot);
            float projected=V.Dot(race.Forward,SurfaceMap.Right(view));
            if(tvTravel*projected<0 && Math.Abs(tvTravel)>.18f && Math.Abs(projected)>.18f) continue;
            float score=lead*.7f+station.Priority+(station.Side==1?7:0)+(preferredStands.Contains(i)?400:0);
            if(score<=best) continue;
            if(EquipmentInView(spot,station.Side,lead,station.Shot)) continue;
            bool clear=true;
            for(int k=1;k<16;k++)
            {
                float t=k/16f;
                V ray=V.Lerp(race.Position,spot,t);
                float limit=track.Width*.5f+(station.Shot==TvShot.Terrace?11.8f:6.85f);
                if(V.DistanceSquared(ray,OnLap(distance+t*lead))>limit*limit ||
                    world.HeightAt(ray)+.28f>Mathf.Lerp(model.Position.Y+.5f,station.Lens.Y,t))
                {clear=false;break;}
            }
            if(!clear || !world.ClearLens(station.Lens) || !world.InSight(station.Lens,model.Position+Vector3.Up*.75f)) continue;
            for(int p=1;p<=6;p++)
            {
                float d=distance+Math.Min(lead,MathF.Max(12,race.Speed))*p/6;
                if(!world.InSight(station.Lens,FlyoverPoint(d,.62f))) {clear=false;break;}
            }
            if(!clear) continue;
            standId=i;
            best=score;
            tvSide=station.Side;
            tvStand=station.Lens;
            tvPass=lead;
            tvShot=station.Shot;
        }
        return standId>=0;
    }

    bool LimitMotion(float dt)
    {
        var axis=-camera.Basis.Z;
        float yaw=Mathf.RadToDeg(MathF.Atan2(axis.X,axis.Z));
        if(tvAge<=0 || dt<=0 || multiplier!=1)
        {
            tvPan=0;
            tvYaw=yaw;
            tvFov=camera.Fov;
        }
        else
        {
            // Yaw is integrated in degrees per viewer second. Release the shot
            // while there is still room to see the car, before the cap crops it.
            float desired=Mathf.Wrap(yaw-tvYaw,-180,180)/dt;
            float speed=Mathf.MoveToward(tvPan,Math.Clamp(desired,-MaxPan,MaxPan),MaxAccel*dt);
            float correction=(speed-desired)*dt;
            float fov=Mathf.MoveToward(tvFov,camera.Fov,MaxZoom*dt);
            if(Math.Abs(correction)>.19f*fov || camera.Fov-fov>fov*.15f) return false;
            camera.Basis=new Basis(Vector3.Up,Mathf.DegToRad(correction))*camera.Basis;
            tvYaw=yaw+correction;
            tvPan=speed;
            tvFov=camera.Fov=fov;
        }
        tvTravel=tvRail || tvShot is TvShot.Establishing or TvShot.Aerial?0:camera.Basis.X.Dot(World(race.Forward,0));
        return true;
    }

    void ResetDirector()
    {
        tvShot=TvShot.None; tvLap=-1; tvAge=0;
        preferredStands.Clear();
        tvSequence=tvStation=tvMoving=0; tvTravel=0;
        tvInPit=false;
        tvFocusPhase=0;
    }

    void DirectCar(float dt,bool release=false,string? cause=null,TvShot? original=null,float prior=0)
    {
        float distance=layout.StartDistance+race.Progress;
        float advance=Mathf.PosMod(distance-tvLast+layout.Length*.5f,layout.Length)-layout.Length*.5f;
        tvLast=distance;
        // Time the edit and lens in viewer seconds, even during fast-forward.
        float elapsed=dt/multiplier;
        tvAge+=elapsed;
        bool pit=race.Surface==Surface.Pit || race.Phase is "PIT BOX" or "SERVICE";
        bool mounted=OnTripod(tvShot);
        if (mounted) tvPass-=advance;
        float toBridge=Mathf.PosMod(TrackEquipment.Gantry(layout).Distance-distance,layout.Length);
        bool nearBridge=toBridge<26 || toBridge>layout.Length-18;
        bool jump=Math.Abs(advance)>Math.Max(12,dt*140);
        bool passed=mounted && (tvPass < -tvExit || advance < -1 || multiplier>1);
        bool blocked=mounted && (nearBridge || tvStand.DistanceSquaredTo(model.Position)<25 || CrestInView());
        bool cut=tvAge>=tvDuration || passed || blocked;
        if (race.NeedsRecovery && !blocked) cut=false;
        if (pit && race.Speed<6 && tvShot==TvShot.Pit) cut=false;
        if(tvLap!=race.Lap && multiplier==1 && !pit && !race.NeedsRecovery)
        {
            tvMoving=tvStation=0;
            tvTravel=0;
            tvLap=race.Lap; nextStationCue=0;
            release=race.Lap>0 && (tvAge>=2.3f || tvShot==TvShot.None);
        }
        bool stationCue=false;
        if(!pit && !jump && multiplier==1 && !race.NeedsRecovery)
        {
            // The cue distance is fixed per layout. Leave room for a moving
            // shot after each close pass and a clear view over the stripe.
            int steps=Math.Max(1,(int)MathF.Round(layout.Length/875));
            float cue=(nextStationCue+.35f)*layout.Length/steps;
            if(race.Progress>=cue)
            {
                nextStationCue=Math.Max(nextStationCue+1,(int)MathF.Floor(race.Progress*steps/layout.Length-.35f)+1);
                stationCue=!mounted && tvAge>=2.3f;
            }
            if(!mounted && (Math.Abs(cue-race.Progress)<race.Speed*2.2f || layout.Length-race.Progress<race.Speed*2.2f)) cut=false;
            if(stationCue) cut=true;

        }
        var from=original??tvShot; float hold=original.HasValue?prior:tvAge;
        bool changed=release || tvShot==TvShot.None || jump || (pit && !tvInPit) || (!pit && tvShot==TvShot.Pit) || cut;
        if(changed) SelectTvShot(distance,toBridge,nearBridge,pit,release,stationCue);
        tvInPit=pit;

        bool truck=carClass is CarClass.Truck or CarClass.MonsterTruck;
        var (size,centre)=carClass switch {
            CarClass.MonsterTruck=>(1.52f,1.78f),
            CarClass.StadiumTruck=>(1.16f,1.06f),
            CarClass.Truck=>(1.32f,1.35f),
            CarClass.Formula=>(1f,.55f),_=>(1f,.67f)
        };
        // The tripod stays planted. Follow the vehicle horizontally without
        // lag, damping only the pan lead and the vertical judder over kerbs.
        float damping=tvAge==0?1:1-MathF.Exp(-11*dt);
        V heading=V.Lerp(tvHeading,race.Forward,damping);
        tvHeading=heading.LengthSquared()<.001f?race.Forward:V.Normalize(heading);
        tvHeight=Mathf.Lerp(tvHeight,model.Position.Y,damping);
        tvHeight=Math.Clamp(tvHeight,model.Position.Y-.22f,model.Position.Y+.22f);
        var target=model.Position+Vector3.Up*(tvHeight-model.Position.Y+centre);
        float u=Mathf.SmoothStep(0,tvDuration,tvAge);
        Vector3 eye;
        float frame;
        if (OnTripod(tvShot))
        {
            eye=tvStand;
            // Tighten on approach, hold the car, then start opening the lens
            // just before it passes. Keep the timing independent of braking.
            float widen=Mathf.SmoothStep(-.145f*tvEntrySpeed,Math.Clamp(tvEntrySpeed,34,78),-tvPass);
            tvFocusPhase=Mathf.SmoothStep(0,tvTightenTime,tvAge)*(1-widen);
            // Round off the change in subject size at the closest point of
            // a fast pass. The actual pan and perspective still use true range.
            float cushion=.22f*tvEntrySpeed;
            float range=MathF.Sqrt(eye.DistanceSquaredTo(target)+cushion*cushion);
            // Hold a wider piece of the road on approach. Let the car grow in
            // the frame and move past the tripod instead of chasing its size.
            float opening=tvShot switch
            {
                TvShot.Kerb=>8.7f+.082f*range,
                TvShot.LongLens=>10.4f+.074f*range,
                _=>16.2f+.098f*range
            };
            frame=(opening*(1.025f-.058f*tvFocusPhase)+1.5f*widen)*size;
        }
        else if(tvShot is TvShot.Establishing or TvShot.Aerial)
        {
            // Hold a compass bearing across a whole sequence of corners for
            // the establishing view. The helicopter instead anticipates the
            // racing line and banks gently across the back of the car.
            bool aerial=tvShot==TvShot.Aerial;
            if(aerial)
            {
                V ahead=OnLap(distance+43)-OnLap(distance-12);
                float angle=MathF.Atan2(V.Dot(ahead,SurfaceMap.Right(tvFlight)),V.Dot(ahead,tvFlight));
                float turn=Math.Clamp(angle*(1-MathF.Exp(-2.3f*elapsed)),-elapsed,elapsed);
                tvFlight=V.Normalize(tvFlight*MathF.Cos(turn)+SurfaceMap.Right(tvFlight)*MathF.Sin(turn));
            }
            float along=aerial ? -18-12*u : 26-54*u;
            float across=aerial ? 15-26*u : 51-18*u;
            float height=aerial ? 65-20*u : 78-14*u;
            eye=target+World(tvFlight*along+SurfaceMap.Right(tvFlight)*(across*tvSide),height);
            tvFocusPhase=Mathf.SmoothStep(0,.52f,u)*(1-Mathf.SmoothStep(.71f,1,u));
            frame=aerial ? 44-10*u-2*tvFocusPhase : 56-10*u-3*tvFocusPhase;
            if(quayView)
            {
                // Look towards the river from above the old town. Keep the
                // framing continuous through this cut even as the car turns.
                eye=target+new Vector3(88-27*u,80-10*u,40-48*u);
                frame=86-28*u;
            }
        }
        else
        {
            V right=SurfaceMap.Right(tvHeading);
            V spot;
            float deck;
            bool box=tvShot==TvShot.Pit, rear=tvShot==TvShot.Rear;
            if (box)
            {
                // Look from the wall towards the service bay. Keep the lens on the pit apron.
                V axis=layout.Pit[0].Tangent, outwards=SurfaceMap.Right(axis)*layout.PitSide;
                spot=race.Position+tvHeading*(7.8f+3.1f*u)*size-right*layout.PitSide*(4.6f-1.6f*u);
                // Pit samples are uniform along the straight, including both merge ramps.
                V origin=layout.Pit[0].Position, span=layout.Pit[^1].Position-origin;
                float index=Math.Clamp(V.Dot(spot-origin,span)/span.LengthSquared(),0,1)*(layout.Pit.Length-1);
                int k=Math.Min((int)index,layout.Pit.Length-2);
                V lane=V.Lerp(layout.Pit[k].Position,layout.Pit[k+1].Position,index-k);
                float side=V.Dot(spot-lane,outwards);
                spot+=outwards*(Math.Clamp(side,-5,5)-side);
                deck=world.HeightAt(spot);
            }
            else
            {
                // The rail either pulls away in front or catches up behind.
                // Keep both ends inside the gantry uprights on the exit kerb.
                float lead=(rear ? -21+5*u : 12.5f+4*u)*size;
                spot=race.Position+tvHeading*lead+right*(rear ? 3.2f+3*u : 6-2*u)*tvSide;
                float d=Mathf.PosMod(distance+lead,layout.Length);
                int i=SurfaceMap.Interval(layout.Road,d);
                var a=layout.Road[i]; var b=layout.Road[i+1];
                float t=(d-a.Distance)/Math.Max(.0001f,b.Distance-a.Distance);
                V normal=SurfaceMap.Right(V.Lerp(a.Tangent,b.Tangent,t));
                float side=V.Dot(spot-V.Lerp(a.Position,b.Position,t),normal);
                float limit=Mathf.Lerp(a.Width,b.Width,t)*.5f+1;
                float offset=Math.Clamp(side,-limit,limit);
                spot+=normal*(offset-side);
                // Resolve the camera against its own road station at a crossover.
                deck=Mathf.Lerp(a.Height,b.Height,t)+offset*Mathf.Lerp(
                    CircuitWorld.BankGrade(a),CircuitWorld.BankGrade(b),t);
            }
            eye=World(spot,deck+(box?2.7f:rear?3.7f:1.85f)+u*.7f+(truck?.75f:0));
            // A short push towards the driver, then ease out as the rail
            // pulls ahead. The pit camera settles once, even during service.
            float travel=tvAge/tvDuration;
            tvFocusPhase=Mathf.SmoothStep(0,.37f,travel)*(1-Mathf.SmoothStep(.57f,1,travel));
            frame=((box?8.2f:rear?14.8f-2*u:11.2f+1.5f*u)-.55f*tvFocusPhase)*size;
        }
        if(tvRail || !world.ClearLens(eye) || !world.InSight(eye,target) || release && cause=="structure" ||
            changed && !pit && (toBridge<100 || toBridge>layout.Length-18) && !OnTripod(tvShot))
        {
            if(!release && !tvRail && !changed) { DirectCar(0,true,"structure",from,hold); return; }
            tvRail=true;
            tvShot=TvShot.Rear;
            standId=-1;
            // The fallback must stay on the same road as the car. A fixed
            // world-space lift can miss a rising deck or hit the underside.
            eye=target+World(-tvHeading*12+SurfaceMap.Right(tvHeading)*2,3.8f);
            if(!pit && layout.HasBridge)
            {
                var behind=FlyoverPoint(distance-12,truck?3.5f:2.9f);
                eye.Y=behind.Y;
            }
            frame=10.4f*size;
            if(!world.ClearLens(eye) || !world.InSight(eye,target))
            {
                eye=target+World(-tvHeading*7,2.1f);
                if(!world.ClearLens(eye) || !world.InSight(eye,target))
                    eye=target+Vector3.Up*(truck?2.45f:2.05f)-World(tvHeading*2);
            }
        }
        // Frame in world metres so close-ups keep the same composition at every focal length.
        float rangeToCar=Math.Max(1,eye.DistanceTo(target));
        if(!pit) frame*=.91f;
        float leadRoom=Mathf.SmoothStep(1,14,race.Speed)*frame*(.075f+.06f*Mathf.SmoothStep(12,65,race.Speed));
        var aim=target+World(tvHeading*leadRoom,frame*.035f);
        // Widen for a visible, nearby timed ghost. The live car keeps priority
        // if the other subject runs behind the lens or falls away.
        Vector3 pair=Vector3.Zero;
        if(!pit && ghostCar is {Visible:true} rival)
        {
            Vector3 separation=rival.Position-model.Position;
            float metres=separation.Length();
            if(metres<22 && (rival.Position-eye).Dot((target-eye).Normalized())>6)
                pair=separation*(1-Mathf.SmoothStep(13,22,metres));
        }
        tvPair=changed?pair:tvPair.Lerp(pair,1-MathF.Exp(-8*elapsed));
        if(tvPair.LengthSquared()>.005f)
        {
            float near=Math.Max(4,rangeToCar+Math.Min(0,tvPair.Dot((target-eye).Normalized())));
            aim+=tvPair*.5f;
            frame=Math.Max(frame,(9+tvPair.Length())*rangeToCar/near);
        }
        frame*=Math.Max(1,1.35f*Size.Y/Math.Max(1,Size.X));
        float fov=Mathf.RadToDeg(2*MathF.Atan(frame*.5f/rangeToCar));
        camera.SetPerspective(Math.Clamp(fov,2.1f,80),.24f,4500);
        camera.LookAtFromPosition(eye,aim);
        if(tvShot==TvShot.Aerial) camera.RotateObjectLocal(Vector3.Back,tvSide*(.043f-.079f*u));

        // Small deliberate corrections in the operator's own time. Use a
        // fraction of the frame so a long lens never amplifies the motion.
        float gain=Math.Min(.00135f,.0033f*frame/rangeToCar)*(pit?.58f:tvShot==TvShot.Tracking?.77f:1);
        float clock=tvAge, phase=(tvSequence%13)*1.71f;
        float pan=.72f*MathF.Sin(1.86f*clock+phase)+.28f*MathF.Sin(4.72f*clock-phase);
        float tilt=.56f*MathF.Sin(2.34f*clock-phase)+.19f*MathF.Sin(5.41f*clock+phase);
        camera.RotateObjectLocal(Vector3.Up,gain*pan);
        camera.RotateObjectLocal(Vector3.Right,gain*tilt);
        if(changed && !tvRail && Math.Abs(tvTravel)>.18f && tvShot is not (TvShot.Aerial or TvShot.Establishing) &&
            tvTravel*camera.Basis.X.Dot(World(race.Forward,0))<-.018f)
            DirectCar(0,true,"direction",from,hold);
        else if(!LimitMotion(elapsed)) DirectCar(0,true,"motion",from,hold);
        else if(changed)
        {
            if(standId>=0) preferredStands.Add(standId);
            tvCutNumber++;
            sound.BroadcastCut();
            string reason=cause??(from==TvShot.None?"start":stationCue?"station":jump?"position":
                blocked?"sight":passed?"exit":release?"stripe":pit?"pit":"hold");
            playtest?.Write("tv-cut",FormattableString.Invariant($"id={tvCutNumber} station={standId} cause={reason} hold={hold:F2} {from}>{tvShot}"));
        }
    }

    // Lenses for unplanned locations and moving shots between station cues.
    static readonly TvShot[] Tripods =
        [TvShot.LongLens,TvShot.Terrace,TvShot.Kerb,TvShot.Terrace,TvShot.LongLens];
    static readonly TvShot[] Moving =
        [TvShot.Establishing,TvShot.Rear,TvShot.Aerial,TvShot.Establishing,TvShot.Tracking,TvShot.Aerial,TvShot.Establishing];

    void SelectTvShot(float distance,float toBridge,bool nearBridge,bool pit,bool release,bool stationCue)
    {
        tvRail=quayView=false;
        standId=-1;
        tvFocusPhase=0;
        tvAge=0;
        tvHeading=race.Forward;
        TvShot previous=tvShot;
        if(!release && pit && (!tvInPit || race.Speed<6))
        {
            tvShot=TvShot.Pit;
            tvDuration=8.6f;
            return;
        }

        tvSequence++;tvSide=Math.Abs(tvTravel)>.18f?Math.Sign(tvTravel):1;
        if (stationCue && !release && !pit && !OnTripod(previous) && multiplier==1 && !nearBridge && race.Speed>=8)
        {
            tvShot=Tripods[tvStation%Tripods.Length];
            // A high platform can see over a crest that hides the verge.
            bool placed=PickStand(distance,toBridge) || PlaceTvStand(distance,toBridge);
            if(!placed && tvShot!=TvShot.Terrace)
            {
                tvShot=TvShot.Terrace;
                placed=PlaceTvStand(distance,toBridge);
            }
            if (placed)
            {
                tvStation++;
                tvEntrySpeed=race.Speed;
                tvTightenTime=Math.Clamp(.6f*tvPass/tvEntrySpeed,1.05f,2.4f);
                tvExit=Math.Clamp(tvEntrySpeed*(tvShot==TvShot.Kerb?1.85f:2.4f),38,156);
                tvDuration=10.4f;
                return;
            }
        }

        if(release) tvShot=TvShot.Establishing;
        else if(pit) tvShot=previous==TvShot.Aerial?TvShot.Establishing:TvShot.Aerial;
        else if(nearBridge) tvShot=previous==TvShot.Tracking?TvShot.Rear:TvShot.Tracking;
        else
        {
            do
            {
                tvShot=Moving[tvMoving%Moving.Length];
                tvMoving++;
            } while(tvShot==previous);
        }
        tvDuration=tvShot switch
        {
            TvShot.Aerial=>11.6f, TvShot.Establishing=>12.5f,
            TvShot.Rear=>9.2f, _=>8.9f
        };
        if(tvShot is TvShot.Establishing or TvShot.Aerial)
        {
            quayView=tvShot==TvShot.Establishing && track.VenueId==Antwerp.Id &&
                race.Position.X+race.Position.Y*.31f<195 && race.Position.Y is >-480 and <950;
            V heading=OnLap(distance+68)-OnLap(distance-14);
            tvFlight=heading.LengthSquared()<1?tvHeading:V.Normalize(heading);
        }
        else
        {
            // Pick the side with room for a three-quarter view on corner exits.
            float lead=tvShot==TvShot.Rear?-14:11;
            float lateral=V.Dot(race.Position+tvHeading*lead-OnLap(distance+lead),SurfaceMap.Right(tvHeading));
            if (Math.Abs(tvTravel)<=.18f && Math.Abs(lateral)>1.5f) tvSide=-Math.Sign(lateral);
        }
    }

    // Recheck the sightline during the pan. A corner after the pass can
    // put trees or grandstands in the way long before the car crests a hill.
    bool CrestInView()
    {
        V stand=new(tvStand.X,tvStand.Z);
        for (int i=1;i<8;i++)
        {
            float t=i*.125f;
            var ray=V.Lerp(race.Position,stand,t);
            if (world.HeightAt(ray)+.18f>Mathf.Lerp(model.Position.Y+.5f,tvStand.Y,t)) return true;
            float verge=track.Width*.5f+(tvShot==TvShot.Terrace?12:8);
            if(tvPass<0 && V.DistanceSquared(ray,OnLap(tvLast+tvPass*t))>verge*verge) return true;
        }
        return false;
    }

    bool PlaceTvStand(float distance,float toBridge)
    {
        bool low=tvShot==TvShot.Kerb, high=tvShot==TvShot.Terrace;
        float half=track.Width*.5f;
        float maximum=Math.Min(layout.Length*.29f,toBridge-27);
        float desired=Math.Min(maximum,Math.Clamp(race.Speed*(low?3.8f:4.8f),46,low?182:302));
        float lead=desired;
        // Prefer a bend within the natural shot length. Sample a fixed number
        // of candidates per cut, keeping the longest look down the approach.
        float best=0;
        for (int n=-4;n<=2;n++)
        {
            float ahead=desired*(1+n*.085f);
            if (ahead>maximum || ahead<24) continue;
            var before=layout.Road[SurfaceMap.Interval(layout.Road,Mathf.PosMod(distance+ahead-15,layout.Length))];
            var after=layout.Road[SurfaceMap.Interval(layout.Road,Mathf.PosMod(distance+ahead+15,layout.Length))];
            float turn=V.Distance(before.Tangent,after.Tangent)-Math.Abs(n)*.037f;
            if (turn>best) { best=turn; lead=ahead; }
        }
        // Try both sides, then bring the tripod closer on hairpins. The ray from the
        // car must stay inside the clear verge and above any crests along the way.
        float minimum=Math.Max(30,Math.Min(96,race.Speed*1.95f));
        for (int attempt=0;attempt<5 && lead>=minimum;attempt++,lead*=.79f)
        {
            float d=Mathf.PosMod(distance+lead,layout.Length);
            int index=SurfaceMap.Interval(layout.Road,d);
            var sample=layout.Road[index];
            V normal=SurfaceMap.Right(sample.Tangent);
            float preferred=tvSide;
            if (guide!=null)
            {
                float offset=V.Dot(guide.Positions[index]-sample.Position,normal);
                if (Math.Abs(offset)>2) preferred=-Math.Sign(offset);
            }
            for (int side=0;side<2;side++)
            {
                float sign=side==0?preferred:-preferred;
                if (sample.Segment==layout.PitSegment && sign==layout.PitSide) continue;
                float standOffset=half+(low?5.15f:high?9.8f:6.55f);
                var edge=world.Clearance.Edge(index,(int)sign);
                if(edge.Material!=BarrierMaterial.Open && (!high || edge.Fence))
                    standOffset=Math.Min(standOffset,edge.Offset-.85f);
                V stand=sample.Position+normal*sign*standOffset;
                if (EquipmentInView(stand,sign,lead,tvShot)) continue;
                float height=tvShot switch { TvShot.Kerb=>1.25f,TvShot.Terrace=>15.2f,_=>4.15f };
                float h=Math.Max(sample.Height,world.HeightAt(stand))+height;
                bool clear=true;
                for (int k=1;k<12;k++)
                {
                    float t=k/12f;
                    V ray=V.Lerp(race.Position,stand,t);
                    float limit=half+(high?11.8f:6.85f);
                    if (V.DistanceSquared(ray,OnLap(distance+t*lead))>limit*limit ||
                        world.HeightAt(ray)+.28f>Mathf.Lerp(model.Position.Y+.5f,h,t))
                    {
                        clear=false;
                        break;
                    }
                }
                if (!clear || !world.ClearLens(World(stand,h)) || !world.InSight(World(stand,h),model.Position+Vector3.Up*.75f)) continue;
                tvStand=World(stand,h);
                tvPass=lead-(d-sample.Distance);
                tvSide=sign;
                return true;
            }
        }
        return false;
    }

    bool EquipmentInView(V stand,float side,float lead,TvShot shot)
    {
        foreach (var board in details.Boards)
        {
            if (board.Side!=side) continue;
            if (shot==TvShot.Kerb && V.DistanceSquared(board.Position,stand)<Math.Min(78,lead)*Math.Min(78,lead))
                return true;
            if (board.Metres==100 && V.DistanceSquared(board.Position+board.Forward*43,stand)<24*24)
                return true;
        }
        return false;
    }
}
