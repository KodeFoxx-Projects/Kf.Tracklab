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

    static bool OnTripod(TvShot shot) => shot is TvShot.LongLens or TvShot.Kerb or TvShot.Terrace;

    void ResetDirector()
    {
        tvShot=TvShot.None;
        tvSequence=tvStation=tvMoving=0;
        tvInPit=false;
        tvFocusPhase=0;
    }

    void DirectCar(float dt)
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
        if (tvShot==TvShot.None || jump || (pit && !tvInPit) || (!pit && tvShot==TvShot.Pit) || cut)
            SelectTvShot(distance,toBridge,nearBridge,pit);
        tvInPit=pit;

        bool truck=carClass==CarClass.Truck;
        float size=truck?1.32f:1;
        // The tripod stays planted. Follow the vehicle horizontally without
        // lag, damping only the pan lead and the vertical judder over kerbs.
        float damping=tvAge==0?1:1-MathF.Exp(-11*dt);
        V heading=V.Lerp(tvHeading,race.Forward,damping);
        tvHeading=heading.LengthSquared()<.001f?race.Forward:V.Normalize(heading);
        tvHeight=Mathf.Lerp(tvHeight,model.Position.Y,damping);
        tvHeight=Math.Clamp(tvHeight,model.Position.Y-.22f,model.Position.Y+.22f);
        var target=model.Position+Vector3.Up*(tvHeight-model.Position.Y+(truck?1.35f:carClass==CarClass.Formula?.55f:.67f));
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
                float limit=track.Width*.5f+1;
                spot+=normal*(Math.Clamp(side,-limit,limit)-side);
            }
            eye=World(spot,world.HeightAt(spot)+(box?2.7f:rear?3.7f:1.85f)+u*.7f+(truck?.75f:0));
            // A short push towards the driver, then ease out as the rail
            // pulls ahead. The pit camera settles once, even during service.
            float travel=tvAge/tvDuration;
            tvFocusPhase=Mathf.SmoothStep(0,.37f,travel)*(1-Mathf.SmoothStep(.57f,1,travel));
            frame=((box?8.2f:rear?14.8f-2*u:11.2f+1.5f*u)-.55f*tvFocusPhase)*size;
        }
        // Frame in world metres so close-ups keep the same composition at every focal length.
        float rangeToCar=Math.Max(1,eye.DistanceTo(target));
        float leadRoom=Mathf.SmoothStep(1,14,race.Speed)*frame*(.075f+.06f*Mathf.SmoothStep(12,65,race.Speed));
        var aim=target+World(tvHeading*leadRoom,frame*.035f);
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
    }

    // Alternate a fixed camera with a moving view. Offset both sequences
    // on each lap and advance them only when we can use the shot.
    static readonly TvShot[] Tripods =
        [TvShot.LongLens,TvShot.Terrace,TvShot.Kerb,TvShot.Terrace,TvShot.LongLens];
    static readonly TvShot[] Moving =
        [TvShot.Establishing,TvShot.Rear,TvShot.Aerial,TvShot.Establishing,TvShot.Tracking,TvShot.Aerial,TvShot.Establishing];

    void SelectTvShot(float distance,float toBridge,bool nearBridge,bool pit)
    {
        quayView=false;
        sound.BroadcastCut();
        tvAge=0;
        tvHeading=race.Forward;
        TvShot previous=tvShot;
        if (pit && (!tvInPit || race.Speed<6))
        {
            tvShot=TvShot.Pit;
            tvDuration=8.6f;
            return;
        }
        int lap=race.Lap;
        tvSide=(tvSequence++/2+lap)%2==0?1:-1;
        if (!pit && !OnTripod(previous) && multiplier==1 && !nearBridge && race.Speed>=8)
        {
            tvShot=Tripods[(tvStation+lap*2)%Tripods.Length];
            // A high platform can see over a crest that hides the verge.
            bool placed=PlaceTvStand(distance,toBridge);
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

        if(pit) tvShot=previous==TvShot.Aerial?TvShot.Establishing:TvShot.Aerial;
        else if(nearBridge) tvShot=previous==TvShot.Tracking?TvShot.Rear:TvShot.Tracking;
        else
        {
            do
            {
                tvShot=Moving[(tvMoving+lap*3)%Moving.Length];
                tvMoving++;
            } while(tvShot==previous);
        }
        tvDuration=tvShot switch
        {
            TvShot.Aerial=>10.2f, TvShot.Establishing=>10.9f,
            TvShot.Rear=>7.4f, _=>6.8f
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
            if (Math.Abs(lateral)>1.5f) tvSide=-Math.Sign(lateral);
        }
    }

    // Recheck the sightline during the pan. A corner after the pass can
    // put trees or grandstands in the way long before the car crests a hill.
    bool CrestInView()
    {
        V stand=new(tvStand.X,tvStand.Z);
        for (int i=1;i<=3;i++)
        {
            float t=i*.25f;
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
                if (EquipmentInView(stand,sign,lead)) continue;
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
                if (!clear) continue;
                tvStand=World(stand,h);
                tvPass=lead-(d-sample.Distance);
                tvSide=sign;
                return true;
            }
        }
        return false;
    }

    bool EquipmentInView(V stand,float side,float lead)
    {
        foreach (var board in details.Boards)
        {
            if (board.Side!=side) continue;
            if (tvShot==TvShot.Kerb && V.DistanceSquared(board.Position,stand)<Math.Min(78,lead)*Math.Min(78,lead))
                return true;
            if (board.Metres==100 && V.DistanceSquared(board.Position+board.Forward*43,stand)<24*24)
                return true;
        }
        return false;
    }
}
