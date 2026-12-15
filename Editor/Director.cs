using Godot;
using System;
using V = System.Numerics.Vector2;

namespace TrackLab;

public partial class Studio
{
    enum TvShot { None, Pit, Tracking, LongLens, Kerb, Terrace }

    TvShot tvShot;
    Vector3 tvStand;
    V tvHeading;
    float tvAge, tvDuration, tvPass, tvLast, tvSide, tvHeight;
    float tvFocusPhase, tvEntrySpeed, tvTightenTime, tvOperatorTime;
    int tvSequence;

    void ResetDirector()
    {
        tvShot=TvShot.None;
        tvSequence=0;
        tvFocusPhase=0;
    }

    void DirectCar(float dt)
    {
        float distance=layout.StartDistance+race.Progress;
        float advance=Mathf.PosMod(distance-tvLast+layout.Length*.5f,layout.Length)-layout.Length*.5f;
        tvLast=distance;
        tvAge+=dt;
        tvOperatorTime+=dt/multiplier;
        bool pit=race.Surface==Surface.Pit || race.Phase is "PIT BOX" or "SERVICE";
        bool mounted=tvShot is TvShot.LongLens or TvShot.Kerb or TvShot.Terrace;
        if (mounted) tvPass-=advance;
        // Never pan through the starting gantry. The tracking camera runs below its beam.
        float toBridge=Mathf.PosMod(24-race.Progress,layout.Length);
        bool nearBridge=toBridge<26 || toBridge>layout.Length-18;
        bool jump=Math.Abs(advance)>Math.Max(12,dt*140);
        float exit=Math.Clamp(race.Speed*(tvShot==TvShot.Kerb?.86f:1.14f),18,68);
        bool passed=mounted && (tvPass < -exit || advance < -1);
        bool blocked=mounted && (tvStand.DistanceSquaredTo(model.Position)<25 || CrestInView());
        bool cut=tvAge>=tvDuration || nearBridge && tvShot!=TvShot.Tracking || passed || blocked;
        if (race.NeedsRecovery && mounted && !blocked) cut=false;
        if (tvShot==TvShot.None || jump || pit!=(tvShot==TvShot.Pit) || (!pit && cut))
            SelectTvShot(distance,toBridge,nearBridge,pit);

        bool truck=carClass==CarClass.Truck;
        float size=truck?1.32f:1;
        // The tripod stays planted. Follow the vehicle horizontally without
        // lag, damping only the pan lead and the vertical judder over kerbs.
        float damping=tvAge==0?1:1-MathF.Exp(-11*dt);
        V heading=V.Lerp(tvHeading,race.Forward,damping);
        tvHeading=heading.LengthSquared()<.001f?race.Forward:V.Normalize(heading);
        tvHeight=Mathf.Lerp(tvHeight,model.Position.Y,damping);
        tvHeight=Math.Clamp(tvHeight,model.Position.Y-.22f,model.Position.Y+.22f);
        var target=model.Position+Vector3.Up*(tvHeight-model.Position.Y+(truck?1.35f:carClass==CarClass.GT?.67f:.55f));
        float u=Mathf.SmoothStep(0,tvDuration,tvAge);
        Vector3 eye;
        float frame;
        if (tvShot is TvShot.LongLens or TvShot.Kerb or TvShot.Terrace)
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
            float opening=tvShot switch
            {
                TvShot.Kerb=>3.95f+.043f*range,
                TvShot.LongLens=>4.65f+.035f*range,
                _=>6.65f+.054f*range
            };
            frame=(opening*(1.055f-.135f*tvFocusPhase)+.55f*widen)*size;
        }
        else
        {
            V right=SurfaceMap.Right(tvHeading);
            V spot;
            if (pit)
            {
                // Look from the wall towards the service bay. Keep the lens on the pit apron.
                V axis=layout.Pit[0].Tangent, outwards=SurfaceMap.Right(axis)*layout.PitSide;
                spot=race.Position+tvHeading*(5.6f+2.6f*u)*size-right*layout.PitSide*(4.6f-1.6f*u);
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
                // Pace the driver from a low front three-quarter angle. Keep the rig inside
                // the gantry uprights even when the driver uses all the exit kerb.
                float lead=(6.8f+3.1f*u)*size;
                spot=race.Position+tvHeading*lead+right*(5.4f-2*u)*tvSide;
                float d=Mathf.PosMod(distance+lead,layout.Length);
                int i=SurfaceMap.Interval(layout.Road,d);
                var a=layout.Road[i]; var b=layout.Road[i+1];
                float t=(d-a.Distance)/Math.Max(.0001f,b.Distance-a.Distance);
                V normal=SurfaceMap.Right(V.Lerp(a.Tangent,b.Tangent,t));
                float side=V.Dot(spot-V.Lerp(a.Position,b.Position,t),normal);
                float limit=track.Width*.5f+1;
                spot+=normal*(Math.Clamp(side,-limit,limit)-side);
            }
            eye=World(spot,world.HeightAt(spot)+(pit?2.45f:1.75f)+u*.8f+(truck?.85f:0));
            // A short push towards the driver, then ease out as the rail
            // pulls ahead. The pit camera settles once, even during service.
            float travel=tvAge/tvDuration;
            tvFocusPhase=Mathf.SmoothStep(0,.37f,travel)*(1-Mathf.SmoothStep(.57f,1,travel));
            frame=((pit?4.96f:5.03f)+u*1.1f-(pit?.55f:.76f)*tvFocusPhase)*size;
        }
        // Frame in world metres so close-ups keep the same composition at every focal length.
        float rangeToCar=Math.Max(1,eye.DistanceTo(target));
        float fov=Mathf.RadToDeg(2*MathF.Atan(frame*.5f/rangeToCar));
        float leadRoom=Mathf.SmoothStep(1,14,race.Speed)*frame*.095f;
        var aim=target+World(tvHeading*leadRoom,frame*.035f);
        camera.SetPerspective(Math.Clamp(fov,2.1f,80),.24f,4500);
        camera.LookAtFromPosition(eye,aim);

        // Small deliberate corrections in the operator's own time. Use a
        // fraction of the frame so a long lens never amplifies the motion.
        float gain=Math.Min(.00135f,.0033f*frame/rangeToCar)*(pit?.58f:tvShot==TvShot.Tracking?.77f:1);
        float clock=tvOperatorTime, phase=(tvSequence%13)*1.71f;
        float pan=.72f*MathF.Sin(1.86f*clock+phase)+.28f*MathF.Sin(4.72f*clock-phase);
        float tilt=.56f*MathF.Sin(2.34f*clock-phase)+.19f*MathF.Sin(5.41f*clock+phase);
        camera.RotateObjectLocal(Vector3.Up,gain*pan);
        camera.RotateObjectLocal(Vector3.Right,gain*tilt);
    }

    void SelectTvShot(float distance,float toBridge,bool nearBridge,bool pit)
    {
        sound.BroadcastCut();
        tvAge=tvOperatorTime=0;
        tvHeading=race.Forward;
        if (pit) { tvShot=TvShot.Pit; tvDuration=3.7f; return; }
        tvSide=tvSequence%2==0?1:-1;
        tvShot=(tvSequence++%5) switch
        {
            1 or 4=>TvShot.Kerb,
            2=>TvShot.Terrace,
            _=>TvShot.LongLens
        };
        // A fast-forwarded pass is too short to follow. Use the low rail rig
        // at high playback speed, at the gantry or when a crest blocks sight.
        if (multiplier>=4 || nearBridge || race.Speed<5 || !PlaceTvStand(distance,toBridge))
            tvShot=TvShot.Tracking;
        if (tvShot==TvShot.Tracking)
        {
            // Pick the side with room for a three-quarter view on corner exits.
            float lateral=V.Dot(race.Position+tvHeading*7-OnLap(distance+7),SurfaceMap.Right(tvHeading));
            if (Math.Abs(lateral)>1.5f) tvSide=-Math.Sign(lateral);
        }
        else
        {
            tvEntrySpeed=Math.Max(5,race.Speed);
            tvTightenTime=Math.Clamp(.6f*tvPass/tvEntrySpeed,.7f,1.6f);
        }
        tvDuration=tvShot==TvShot.Tracking ? 2.45f : 6.5f;
        tvDuration*=Math.Max(1,multiplier*.6f);
    }

    // A low camera can lose sight of a car that leaves the expected line on a crest.
    bool CrestInView()
    {
        V stand=new(tvStand.X,tvStand.Z);
        for (int i=1;i<=3;i++)
        {
            float t=i*.25f;
            if (world.HeightAt(V.Lerp(race.Position,stand,t))+.18f>
                Mathf.Lerp(model.Position.Y+.5f,tvStand.Y,t)) return true;
        }
        return false;
    }

    bool PlaceTvStand(float distance,float toBridge)
    {
        bool low=tvShot==TvShot.Kerb;
        float half=track.Width*.5f;
        float maximum=Math.Min(layout.Length*.29f,toBridge-27);
        float desired=Math.Min(maximum,Math.Clamp(race.Speed*(low?1.94f:2.65f),32,low?118:184));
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
        for (int attempt=0;attempt<4 && lead>=22;attempt++,lead*=.72f)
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
                V stand=sample.Position+normal*sign*(half+(low?4.55f:6.55f));
                if (EquipmentInView(stand,sign,lead)) continue;
                float height=tvShot switch { TvShot.Kerb=>1.5f,TvShot.Terrace=>7.1f,_=>3.55f };
                float h=Math.Max(sample.Height,world.HeightAt(stand))+height;
                bool clear=true;
                for (int k=1;k<12;k++)
                {
                    float t=k/12f;
                    V ray=V.Lerp(race.Position,stand,t);
                    float limit=half+6.85f;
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
