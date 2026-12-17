using Godot;
using System;
using V = System.Numerics.Vector2;

namespace TrackLab;

public partial class Studio
{
    // Both trackside cameras look at the same pair on the straight.
    // Use the race materials without constructing a race or advancing
    // its weather, timing or spray history.
    void FilmRain(RaceCar[] cars,float dt)
    {
        drops!.Show();
        rainPaint.SetShaderParameter(rainClockParam,opening);
        rainPaint.SetShaderParameter(rainRushParam,0f);
        rainPaint.SetShaderParameter(rainAspectParam,Math.Max(1f,Size.Y)/Math.Max(1f,Size.X));
        UpdateLensRain(dt,0,true);

        int count=Math.Min(2,cars.Length);
        int pairs=SprayPairs/count;
        int n=0;
        for(int i=0;i<count;i++)
        {
            var pose=cars[i].GlobalTransform;
            for(int j=0;j<pairs;j++)
            {
                // Start behind the rear axle, fanning out into a fine mist.
                float age=(j+Mathf.PosMod(opening*24+i*.47f,1))/pairs;
                float size=.76f+3.7f*age;
                for(int sign=-1;sign<=1;sign+=2)
                {
                    var p=pose*new Vector3(sign*(.82f+.96f*age),.2f+1.18f*age,2+13*age);
                    sprayBuffer[n]=size;
                    sprayBuffer[n+3]=p.X;
                    sprayBuffer[n+5]=size*.65f;
                    sprayBuffer[n+7]=p.Y;
                    sprayBuffer[n+10]=rainLevel*(1-age*age);
                    sprayBuffer[n+11]=p.Z;
                    n+=12;
                }
            }
        }
        spray.Multimesh.Buffer=sprayBuffer;
        spray.Multimesh.VisibleInstanceCount=n/12;
        spray.Show();
    }

    void RaceMontage(FilmShot cue,float age,float duration,Vector3 centre,V forward)
    {
        float u=Mathf.SmoothStep(0,duration,age);
        var side=SurfaceMap.Right(forward);
        if(cue.Camera==FilmCamera.Overhead)
        {
            // Chase across the bend from above with a shallow bank. The
            // horizontal offset keeps the view direction clear of vertical.
            var eye=centre+World(-forward*13+side*(14-20*u),63-22*u);
            Shot(eye,centre+World(forward*3,0),45-7*u);
            camera.RotateObjectLocal(Vector3.Back,.14f-.26f*u);
            return;
        }

        bool pass=cue.Camera==FilmCamera.TracksidePass;
        float station=pass?shotOrigin+cue.Speed*.68f:shotOrigin+179;
        var axis=V.Normalize(OnTrack(shot,station+1)-OnTrack(shot,station-1));
        var spot=OnTrack(shot,station)+SurfaceMap.Right(axis)*(pass?7.95f:6.62f);
        var lens=World(spot,world.HeightAt(spot)+(pass?.72f:2.48f));
        var aim=centre+World(forward*(pass?.26f:1.75f)-side*(pass?.45f:1.15f),pass?.69f:.91f);
        var range=lens.DistanceTo(aim);
        float frame=pass ? 4.25f+.15f*range : Mathf.Lerp(13.9f,5.75f,u);
        frame*=Math.Max(1f,1.52f*Size.Y/Math.Max(1,Size.X));
        Shot(lens,aim,Mathf.RadToDeg(2*MathF.Atan(frame*.5f/range)));
        camera.RotateObjectLocal(Vector3.Back,pass?.034f*(1-2*u):.008f);
    }

    // A flush wheel-level tracking shot. Integrate the same deceleration for
    // both the chassis and wheel phase, then release the pedal near turn-in.
    void FilmBraking(FilmShot cue,float age,float duration,float dt)
    {
        var car=filmCars[filmIndex][0];
        const float deceleration=36, release=.66f;
        float phase=Math.Min(release,age);
        float speed=cue.Speed-deceleration*phase;
        float distance=shotOrigin+age*speed+.5f*deceleration*phase*phase;
        var f=V.Normalize(OnTrack(shot,distance+1.6f)-OnTrack(shot,distance-1.6f));
        var centre=OnTrack(shot,distance)+SurfaceMap.Right(f)*cue.Cars[0].Lane;
        PlaceCar(car,centre,f);
        float pressure=1-Mathf.SmoothStep(release-.08f,release+.09f,age);
        float u=Mathf.SmoothStep(0,duration,age);
        car.Animate(dt*(speed+.5f*deceleration*dt*pressure),-.02f*u,pressure>.1f);
        car.PoseDriver(-.07f*u,0,-3.6f*pressure,dt);
        car.BrakeHeat(dt,pressure,speed);
        var eye=car.ToGlobal(new(4.85f-1.83f*u,1.04f-.49f*u,-3.82f+1.98f*u));
        var aim=car.ToGlobal(new(.63f+.33f*u,.51f-.14f*u,-.83f-.74f*u));
        Shot(eye,aim,30-5*u);
        camera.RotateObjectLocal(Vector3.Back,-.058f+.085f*u);
    }

    // Stage a strike at an actual outer tyre wall. This shot uses its own
    // vehicle and debris physics, isolated from the player's race and records.
    const float FilmHit=.70f;
    V filmWall,filmTangent,filmOut;
    bool filmStruck;
    void StageContact()
    {
        filmStruck=false;
        var car=filmCars[filmIndex][0];
        car.DebrisHeight=world.HeightAt;
        var edges=new ClearanceMap();
        edges.Build(shot,film!.Width*.5f,film.Forest);
        float best=0;
        for(int i=1;i<shot.Road.Length-1;i++)
        {
            var sample=shot.Road[i];
            for(int side=-1;side<=1;side+=2)
            {
                float stop=edges.Gravel(i,side).stop;
                float score=stop-.035f*Math.Abs(sample.Distance-shotOrigin);
                if(stop<film.Width*.5f+9 || score<=best) continue;
                best=score;
                filmOut=SurfaceMap.Right(sample.Tangent)*side;
                filmTangent=sample.Tangent;
                filmWall=sample.Position+filmOut*(stop+2);
            }
        }
        // Future shot lists can also use a circuit with guardrails only.
        if(best==0)
        {
            filmTangent=V.Normalize(OnTrack(shot,shotOrigin+1)-OnTrack(shot,shotOrigin-1));
            filmOut=SurfaceMap.Right(filmTangent);
            filmWall=OnTrack(shot,shotOrigin)+filmOut*(film.Width*.5f+8);
        }
    }

    void FilmContact(float age,float delta)
    {
        var car=filmCars[filmIndex][0];
        float t=age-FilmHit, after=Math.Max(0,t);
        var inbound=V.Normalize(filmTangent*.78f+filmOut*.625f);
        var hit=filmWall-filmOut*2.18f;
        var skid=1-MathF.Exp(-3.3f*after);
        var p=hit+inbound*(Math.Min(0,t)*36)+filmTangent*(4.9f*skid)-filmOut*(1.9f*skid);
        var heading=V.Normalize(V.Lerp(inbound,filmTangent-filmOut*.48f,skid));
        if(t>=0 && !filmStruck)
        {
            filmStruck=true;
            PlaceCar(car,hit,inbound);
            int side=V.Dot(SurfaceMap.Right(inbound),filmOut)>0?1:-1;
            car.BreakParts(0,42);
            car.Crush(side,42,side>0?1:0);
            car.DamageWheel(side>0?1:0,true,36,World(filmOut,0));
        }
        PlaceCar(car,p,heading);
        car.Animate(delta*(t<0?36:14*(1-skid)),.21f*(1-skid),true);
        car.BrakeHeat(delta,t<0?1:0,t<0?36:0);
        car.PoseDriver(.34f,skid*2,-2.3f*(1-skid),delta);
        if(filmStruck)
        {
            // Debris and the trackside response share the slow-motion clock.
            float step=Math.Min(after,delta)*.57f;
            car.TickDebris(step);
            details.UpdateEquipment(step,0,false,"double yellow");
        }

        // Stay inside the run-off and follow the crumpled car in slow motion.
        var aim=car.Position+Vector3.Up*.75f;
        float approach=Mathf.SmoothStep(0,FilmHit,age);
        var eye=aim+World(filmTangent*(9.6f-6*approach-4*skid)-filmOut*(8+3*skid),3.35f+1.6f*skid);
        Shot(eye,aim,35+5*skid);
        camera.RotateObjectLocal(Vector3.Back,-.045f+.06f*skid);
    }
}
