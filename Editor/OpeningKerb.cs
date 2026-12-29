using Godot;
using System;
using V = System.Numerics.Vector2;

namespace TrackLab;

public partial class Studio
{
    const float KerbApex=1.2f, KerbCabin=.75f;
    float kerbRpm;
    int kerbGear;
    float kerbSide,kerbSplash;

    void StageKerb()
    {
        // The first sample of a section is its apex. Follow the inside
        // ribbon even if the opening is restaged on a right-hand bend.
        var apex=OnTrack(shot,shotOrigin);
        var right=SurfaceMap.Right(apex-OnTrack(shot,shotOrigin-8));
        kerbSide=V.Dot(right,OnTrack(shot,shotOrigin+8)-apex)<0 ? -1 : 1;
        kerbSplash=0;
        kerbGear=0;
    }

    V KerbPath(float metres)
    {
        float s=shotOrigin+metres;
        var tangent=V.Normalize(OnTrack(shot,s+2)-OnTrack(shot,s-2));
        // Carry the two inside tyres 60 cm over the edge at the apex.
        float lane=film!.Width*.5f-.23f-.0038f*metres*metres;
        return OnTrack(shot,s)+SurfaceMap.Right(tangent)*(kerbSide*lane);
    }

    void FilmKerb(FilmShot cue,float age,float duration,float dt)
    {
        var car=filmCars[filmIndex][0];
        float d=(age-KerbApex)*cue.Speed;
        var centre=KerbPath(d);
        var chord=KerbPath(d+1.6f)-KerbPath(d-1.6f);
        var forward=V.Normalize(chord);
        // The raised strip is 85 mm high. Tilt about the outside tyres
        // as each axle mounts the kerb, then settle back onto the road.
        float Lift(float z)=>.085f*(1-Mathf.SmoothStep(10,14,Math.Abs(d+z)));
        float front=Lift(1.41f),rear=Lift(-1.38f);
        float lift=(front+rear)*.5f;
        PlaceCar(car,centre,forward,lift*.5f);
        car.RotateObjectLocal(Vector3.Back,kerbSide*MathF.Atan2(lift,1.66f));
        car.RotateObjectLocal(Vector3.Right,MathF.Atan2((front-rear)*.5f,2.79f));
        float steer=V.Dot(V.Normalize(KerbPath(d+5)-centre),SurfaceMap.Right(forward));
        // The inside line shortens the distance travelled per metre of centreline.
        // Match the vehicle's downshift margin so the lamps and sound shift once.
        float speed=cue.Speed*chord.Length()/3.2f;
        var engine=Vehicle.For(cue.Cars[0].Class);
        float shift=engine.TopSpeed/(engine.Gears+1);
        int gear=Math.Clamp((int)(speed/shift),1,engine.Gears);
        if(gear!=kerbGear-1 || speed<kerbGear*shift-.5f) kerbGear=gear;
        kerbRpm=Math.Clamp(speed/(shift*(kerbGear+1)),.14f,1);
        float sinceShift=opening-FilmShiftAt;
        float loaded=.79f+.20f*Mathf.SmoothStep(-.72f,0,sinceShift)-.2f*Mathf.SmoothStep(0,.068f,sinceShift);
        kerbRpm=Mathf.Lerp(loaded,kerbRpm,Mathf.SmoothStep(.15f,.76f,sinceShift));
        car.FilmExhaust(world,sinceShift,FilmShiftVariant,kerbSide>0?1:0);
        car.SetRevLights(RaceCar.LightCount(kerbRpm));
        car.Animate(dt*speed,steer,false);
        car.PoseDriver(steer*6,steer*23,.24f,dt);

        bool onboard=age<KerbCabin;
        car.CabinView(onboard);
        if(onboard) car.MountLens(camera);
        else KerbExterior(car,age,duration);

        FilmShower(dt,onboard ? Mathf.SmoothStep(4,74,speed) : 0);
        kerbSplash=1-Mathf.SmoothStep(.16f,.45f,Math.Abs(age-KerbApex));
        KerbSpray(car.GlobalTransform,age);
    }

    void KerbExterior(RaceCar car,float age,float duration)
    {
        // Look ahead over the bend, dropping quickly at altitude and
        // levelling out at the apex. Leave a lateral offset even at the
        // highest point so the camera never flips through vertical.
        // The GT has side exits. Track the loaded pipe low across the wet
        // road before opening out to the full car as the suspension settles.
        float u=Mathf.SmoothStep(0,duration,age);
        float dive=MathF.Sin(Mathf.Pi*u);
        float high=MathF.Pow(1-Math.Clamp(age/KerbApex,0,1),2.4f);
        float exit=Mathf.SmoothStep(KerbApex+.16f,duration,age);
        var eye=car.ToGlobal(new(kerbSide*(6.4f-.53f*dive+5*high-3.1f*exit),
            2.85f+.85f*u-2.14f*dive+54*high+1.1f*exit,
            -7+14*u-9*high+4.8f*exit));
        var aim=car.ToGlobal(new(kerbSide*(.53f*dive+3*high),
            .69f-.22f*dive,.3f-.6f*u-10*high-2.2f*exit));
        // Hold both bumpers in frame at the splash, then let the GT
        // pull away beneath the camera as the exit opens up ahead.
        float frame=Math.Max(1f,1.6f*Size.Y/Math.Max(1,Size.X));
        float angle=Mathf.DegToRad(30+11*dive+19*high);
        float widen=Mathf.SmoothStep(.96f,1.34f,age);
        var low=car.ToGlobal(new(kerbSide*(2.45f+.55f*age),.38f,2.52f-.54f*age));
        var pipe=car.ToGlobal(new(kerbSide,.25f,.91f));
        eye=low.Lerp(eye,widen);
        aim=pipe.Lerp(aim,widen);
        Shot(eye,aim,Mathf.RadToDeg(2*MathF.Atan(frame*MathF.Tan(.5f*angle))));
        camera.RotateObjectLocal(Vector3.Back,kerbSide*(.15f-.28f*u+.13f*high+.1f*exit));
    }

    void KerbSpray(Transform3D pose,float age)
    {
        // Keep the normal twin wake, reserving the remaining billboards
        // for two short fans of displaced water on the kerb side.
        const int wake=8;
        int n=0;
        for(int i=0;i<SprayPairs;i++)
        {
            bool trail=i<wake;
            float t=Mathf.PosMod(i*.618034f+age*(trail?2.45f:4.7f),1);
            float reach=(i%4)*.19f+.58f;
            for(int j=0;j<2;j++)
            {
                float side=trail ? 2*j-1 : kerbSide;
                float spread=trail ? 1.15f : .32f+.78f*reach;
                float height=trail ? 1.15f*t : reach*t*(2.85f-1.85f*t);
                float z=trail ? 1.64f+12*t : (j==0?-1.23f:1.56f)+(2.45f-reach)*t;
                var p=pose*new Vector3(side*((trail?.83f:1.01f)+t*spread),.09f+height,z);
                float size=trail ? .72f+3.9f*t : (.36f+.74f*t)*(.73f+.4f*reach);
                // Negative strength selects the close-up water shader. Every
                // rain pass writes this channel anew for all visible instances.
                float strength=trail ? 1.1f : -2.35f*kerbSplash;
                sprayBuffer[n]=size;
                sprayBuffer[n+3]=p.X;
                sprayBuffer[n+5]=size*(trail?.71f:.86f);
                sprayBuffer[n+7]=p.Y;
                sprayBuffer[n+10]=rainLevel*strength*(1-t*t);
                sprayBuffer[n+11]=p.Z;
                n+=12;
            }
        }
        spray.Multimesh.Buffer=sprayBuffer;
        spray.Multimesh.VisibleInstanceCount=n/12;
        spray.Show();
    }
}
