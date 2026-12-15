using Godot;
using System;
using V = System.Numerics.Vector2;

namespace TrackLab;

public partial class Studio
{
    enum TvShot { None, Pit, Tracking, LongLens, Kerb, Cable }

    TvShot tvShot;
    Vector3 tvStand;
    V tvHeading;
    float tvAge, tvDuration, tvPass, tvLast, tvSide;
    int tvSequence;

    void ResetDirector()
    {
        tvShot=TvShot.None;
        tvSequence=0;
    }

    void DirectCar(float dt)
    {
        float distance=layout.StartDistance+race.Progress;
        float advance=Mathf.PosMod(distance-tvLast+layout.Length*.5f,layout.Length)-layout.Length*.5f;
        tvLast=distance;
        tvAge+=dt;
        bool pit=race.Surface==Surface.Pit || race.Phase is "PIT BOX" or "SERVICE";
        bool mounted=tvShot is TvShot.LongLens or TvShot.Kerb;
        if (mounted) tvPass-=advance;
        // Never pan through the starting gantry. The tracking camera runs below its beam.
        float toBridge=Mathf.PosMod(24-race.Progress,layout.Length);
        bool nearBridge=toBridge<26 || toBridge>layout.Length-18;
        bool jump=Math.Abs(advance)>Math.Max(12,dt*140);
        bool passed=mounted && (tvPass < -Math.Clamp(.42f*race.Speed,10,24) || advance < -1);
        bool blocked=mounted && (tvStand.DistanceSquaredTo(model.Position)<36 ||
            tvShot==TvShot.Kerb && CrestInView());
        bool cut=tvAge>=tvDuration || nearBridge && tvShot!=TvShot.Tracking || passed || blocked;
        if (tvShot==TvShot.None || jump || pit!=(tvShot==TvShot.Pit) || (!pit && cut))
            SelectTvShot(distance,toBridge,nearBridge,pit);

        bool truck=carClass==CarClass.Truck;
        float size=truck?1.32f:1;
        var target=model.Position+Vector3.Up*(truck?1.35f:carClass==CarClass.GT?.67f:.55f);
        float u=Mathf.SmoothStep(0,1,tvAge/(pit?3.7f:tvDuration));
        Vector3 eye;
        float frame;
        if (tvShot==TvShot.Cable)
        {
            // Hold the horizon through the bend and let the car turn beneath the wire.
            V arm=SurfaceMap.Right(tvHeading)*tvSide*16+tvHeading*(12-28*u);
            eye=target+World(arm,32+11*u);
            frame=19+9*u;
        }
        else if (tvShot is TvShot.LongLens or TvShot.Kerb)
        {
            eye=tvStand;
            // Widen the lens as the driver sweeps past the tripod.
            float range=eye.DistanceTo(target);
            frame=(tvShot==TvShot.LongLens ? 8.5f+.049f*range : 5.6f+.035f*range)*size;
        }
        else
        {
            V heading=V.Lerp(tvHeading,race.Forward,1-MathF.Exp(-12*dt));
            tvHeading=heading.LengthSquared()<.001f?race.Forward:V.Normalize(heading);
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
            frame=(4.8f+u*1.1f)*size;
        }
        // Frame in world metres so close-ups keep the same composition at every focal length.
        float rangeToCar=Math.Max(1,eye.DistanceTo(target));
        float fov=Mathf.RadToDeg(2*MathF.Atan(frame*.5f/rangeToCar));
        var aim=target+World(race.Forward*(frame*.052f),frame*.028f);
        camera.SetPerspective(Math.Clamp(fov,3,80),.24f,4500);
        camera.LookAtFromPosition(eye,aim);
    }

    void SelectTvShot(float distance,float toBridge,bool nearBridge,bool pit)
    {
        tvAge=0;
        tvHeading=race.Forward;
        if (pit) { tvShot=TvShot.Pit; return; }
        tvSide=tvSequence%8<4 ? 1 : -1;
        tvShot=(tvSequence++%4) switch
        {
            0=>TvShot.Tracking,
            1=>TvShot.LongLens,
            2=>TvShot.Kerb,
            _=>TvShot.Cable
        };
        // A fast-forwarded trackside pass can take less than a quarter of a second.
        if (multiplier>=4) tvShot=tvSequence%2==0?TvShot.Cable:TvShot.Tracking;
        if (nearBridge) tvShot=TvShot.Tracking;
        if ((tvShot is TvShot.LongLens or TvShot.Kerb) && !PlaceTvStand(distance,toBridge))
            tvShot=TvShot.Cable;
        if (tvShot==TvShot.Tracking)
        {
            // Pick the side with room for a three-quarter view on corner exits.
            float lateral=V.Dot(race.Position+tvHeading*7-OnLap(distance+7),SurfaceMap.Right(tvHeading));
            if (Math.Abs(lateral)>1.5f) tvSide=-Math.Sign(lateral);
        }
        tvDuration=tvShot switch { TvShot.Tracking=>3.2f, TvShot.Cable=>4.25f, _=>5 };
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
        float lead=Math.Min(Math.Min(layout.Length*.29f,toBridge-27),
            Math.Clamp(race.Speed*(low?1.85f:2.55f),32,low?105:158));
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
                V stand=sample.Position+normal*sign*(half+(low?4.5f:5.7f));
                float h=Math.Max(sample.Height,world.HeightAt(stand))+(low?1.65f:8.6f);
                bool clear=true;
                for (int k=1;k<12;k++)
                {
                    float t=k/12f;
                    V ray=V.Lerp(race.Position,stand,t);
                    float limit=half+5.9f;
                    if (V.DistanceSquared(ray,OnLap(distance+t*lead))>limit*limit ||
                        world.HeightAt(ray)+.28f>Mathf.Lerp(model.Position.Y+.5f,h,t))
                    {
                        clear=false;
                        break;
                    }
                }
                if (!clear) continue;
                tvStand=World(stand,h);
                tvPass=lead;
                tvSide=sign;
                return true;
            }
        }
        return false;
    }
}
