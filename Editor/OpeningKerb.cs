using Godot;
using System;
using V = System.Numerics.Vector2;

namespace TrackLab;

public partial class Studio
{
    const float KerbApex=1.2f;
    float kerbSide,kerbSplash;

    void StageKerb()
    {
        // The first sample of a section is its apex. Follow the inside
        // ribbon even if the opening is restaged on a right-hand bend.
        var apex=OnTrack(shot,shotOrigin);
        var right=SurfaceMap.Right(apex-OnTrack(shot,shotOrigin-8));
        kerbSide=V.Dot(right,OnTrack(shot,shotOrigin+8)-apex)<0 ? -1 : 1;
        kerbSplash=0;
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
        car.Animate(dt*cue.Speed*chord.Length()/3.2f,steer,false);
        car.PoseDriver(steer*6,steer*23,.24f,dt);

        // Look ahead over the bend, dropping quickly at altitude and
        // levelling out at the apex. Leave a lateral offset even at the
        // highest point so the camera never flips through vertical.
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
        Shot(eye,aim,Mathf.RadToDeg(2*MathF.Atan(frame*MathF.Tan(.5f*angle))));
        camera.RotateObjectLocal(Vector3.Back,kerbSide*(.15f-.28f*u+.13f*high+.1f*exit));

        FilmShower(dt);
        kerbSplash=1-Mathf.SmoothStep(.16f,.45f,Math.Abs(age-KerbApex));
        KerbSpray(car.GlobalTransform,age);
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
