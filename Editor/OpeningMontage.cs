using Godot;
using System;
using V = System.Numerics.Vector2;

namespace TrackLab;

public partial class Studio
{
    // Both trackside cameras look at the same pair on the straight.
    // Use the race materials without constructing a race or advancing
    // its weather, timing or spray history.
    void FilmShower(float dt)
    {
        drops!.Show();
        rainPaint.SetShaderParameter(rainClockParam,opening);
        rainPaint.SetShaderParameter(rainRushParam,0f);
        rainPaint.SetShaderParameter(rainAspectParam,Math.Max(1f,Size.Y)/Math.Max(1f,Size.X));
        UpdateLensRain(dt,0,true);
    }

    void FilmRain(RaceCar[] cars,float dt)
    {
        FilmShower(dt);

        int count=Math.Min(2,cars.Length);
        int pairs=SprayPairs/count;
        float plume=rainLevel*Mathf.SmoothStep(15.70f,RainPeak,opening);
        if(primingGraphics) plume=rainLevel;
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
                    sprayBuffer[n+10]=plume*(1-age*age);
                    sprayBuffer[n+11]=p.Z;
                    n+=12;
                }
            }
        }
        spray.Multimesh.Buffer=sprayBuffer;
        spray.Multimesh.VisibleInstanceCount=n/12;
        spray.Show();
    }

    int stormPaintBeat=-1;
    static int StormPaint(float clock)=>clock<14.56f?0:clock<15.11f?1:clock<15.65f?2:3;

    void StormLivery()
    {
        int next=StormPaint(opening);
        if(stormPaintBeat==next) return;
        var lead=filmCars[filmIndex][0];
        // The driver, wheel phase and vehicle motion continue through each
        // colour accent. The second car stays in its own racing colours.
        if(next is 1 or 2)
        {
            var design=RaceDesigns.All[next==1?4:8];
            lead.SetLivery(design.Scheme,new(design.Main),new(design.Second),new(design.Accent));
        }
        else
        {
            var spec=OpeningShots[filmIndex].Cars[0];
            Color Paint(int i)=>new(garage.Colour((int)spec.Class,spec.Variant,spec.Pattern,i));
            lead.SetLivery(spec.Pattern,Paint(0),Paint(1),Paint(2));
        }
        stormPaintBeat=next;
    }

    void RaceMontage(Vector3 centre,V forward)
    {
        var side=SurfaceMap.Right(forward);

        // The warm sky and long shadows close over before the first drops.
        // Preserve the lens beads, spray timeline and camera across the pass.
        float rain=.88f*Mathf.SmoothStep(RainIn,RainPeak,opening);
        float cloud=Mathf.SmoothStep(StormStart,RainPeak,opening);
        float wetness=.88f*Mathf.SmoothStep(15.45f,RainPeak,opening);
        SetRainIntensity(rain);
        world.FilmWeather(wetness,cloud);
        StormLivery();

        // Start almost square to the low sun. Pull ahead as the shower arrives,
        // settle to a long lens, then pan through the pass at the gantry.
        details.UpdateEquipment(0,0,true,"green");
        float t=opening-StormPass;
        float rear=Mathf.SmoothStep(0,.57f,t);
        float arc=Mathf.SmoothStep(StormStart,16.64f,opening);
        float pull=Mathf.Lerp(6.6f,45,arc);
        float flyby=-31*t+(t<0 ? 23:11)*t*t;
        float offset=Mathf.Lerp(pull,flyby,Mathf.SmoothStep(-1.23f,-.58f,t));
        var midpoint=(centre+filmCars[filmIndex][1].Position)*.5f;
        var focus=centre.Lerp(midpoint,.55f*arc+.45f*rear);
        var lens=focus+World(forward*offset+side*(8.1f*(1-rear)),.74f+.34f*arc+1.25f*rear);
        var aim=focus+Vector3.Up*(1.54f-.80f*arc+2.42f*rear);
        float range=lens.DistanceTo(aim);
        float frame=(4.86f+1.85f*(1-arc)+.061f*range+5.52f*rear)*Math.Max(1f,1.52f*Size.Y/Math.Max(1,Size.X));
        Shot(lens,aim,Mathf.RadToDeg(2*MathF.Atan(frame*.5f/range)));
        camera.RotateObjectLocal(Vector3.Back,.068f*MathF.Sin(3.2f*t)*(1-rear));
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
    const float FilmHit=1.90f;
    V filmWall,filmTangent,filmOut,slideStart,slideAxis;
    bool filmStruck;
    void StageContact()
    {
        filmStruck=false;
        var car=filmCars[filmIndex][0];
        car.DebrisHeight=world.HeightAt;
        var edges=new ClearanceMap();
        edges.Build(shot,film!.Width*.5f,film.Forest);
        float best=0,station=shotOrigin;
        for(int i=1;i<shot.Road.Length-1;i++)
        {
            var sample=shot.Road[i];
            for(int side=-1;side<=1;side+=2)
            {
                float stop=edges.Gravel(i,side).stop;
                float score=stop-.035f*Math.Abs(sample.Distance-shotOrigin);
                if(stop<film.Width*.5f+9 || score<=best) continue;
                best=score;
                station=sample.Distance;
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
        // Start on asphalt, following the bend. Break traction gradually
        // rather than spawning on the gravel already aimed at the wall.
        slideStart=OnTrack(shot,station-43);
        slideAxis=V.Normalize(OnTrack(shot,station-41)-OnTrack(shot,station-45));
    }

    V SlidePath(float u,V hit,V inbound)
    {
        // Cubic Hermite tangents in metres per shot. Gravel scrubs speed
        // from 38 m/s on entry down to 21 m/s at the barrier.
        float v=1-u;
        return slideStart*(v*v*(1+2*u))+hit*(u*u*(1+2*v))
            +FilmHit*u*v*(slideAxis*(38*v)-inbound*(21*u));
    }

    void FilmContact(float age,float delta)
    {
        var car=filmCars[filmIndex][0];
        float t=age-FilmHit, after=Math.Max(0,t);
        var inbound=V.Normalize(filmTangent*.78f+filmOut*.625f);
        var hit=filmWall-filmOut*2.18f;
        float skid=1-MathF.Exp(-3.6f*after);
        float rebound=MathF.Sin(Math.Min(1,after/.44f)*Mathf.Pi);
        float spin=1-MathF.Exp(-3.1f*after);
        float u=Math.Min(1,age/FilmHit);
        var p=SlidePath(u,hit,inbound)+filmTangent*(5.6f*skid)-filmOut*(3.25f*skid);
        // The rear steps out first. The driver catches some of the yaw
        // with opposite lock but the centre of mass continues outwards.
        var travel=(SlidePath(u+.001f,hit,inbound)-SlidePath(u-.001f,hit,inbound))/(.002f*FilmHit);
        float sideSign=V.Dot(SurfaceMap.Right(inbound),filmOut)>0?1:-1;
        float loose=Mathf.SmoothStep(.13f,.61f,u)*(1-Mathf.SmoothStep(.61f,1,u));
        float correction=Mathf.SmoothStep(.39f,.68f,u)*(1-Mathf.SmoothStep(.75f,1,u));
        var nose=V.Normalize(travel-SurfaceMap.Right(travel)*(sideSign*(1.18f*loose-.23f*correction)));
        // The front corner catches first. A broadside rebound carries the
        // damaged chassis clear of the wall as the rear swings around.
        float yaw=2.28f*spin;
        var heading=nose*MathF.Cos(yaw)-sideSign*SurfaceMap.Right(nose)*MathF.Sin(yaw);
        if(t>=0 && !filmStruck)
        {
            filmStruck=true;
            PlaceCar(car,hit,inbound);
            int side=V.Dot(SurfaceMap.Right(inbound),filmOut)>0?1:-1;
            car.BreakParts(0,56);
            car.Crush(side,56,side>0?1:0);
            car.DamageWheel(side>0?1:0,true,46,World(filmOut,0));
        }
        PlaceCar(car,p,heading,.34f*rebound);
        car.RotateObjectLocal(Vector3.Back,-sideSign*.245f*rebound);
        car.RotateObjectLocal(Vector3.Right,.112f*rebound);
        FilmDust(car,age,delta);
        float steer=sideSign*(.34f*correction-.13f*loose);
        float speed=t<0?travel.Length():14*(1-skid);
        car.Animate(delta*speed*(1-.48f*loose),steer,true);
        car.BrakeHeat(delta,t<0?Mathf.SmoothStep(0,.35f,u):0,speed);
        car.PoseDriver(steer*3,sideSign*(skid*2-loose),-2.3f*(1-skid),delta);
        if(filmStruck)
        {
            // Debris and the trackside response share the slow-motion clock.
            float step=Math.Min(after,delta)*.57f;
            car.TickDebris(step);
            details.UpdateEquipment(step,0,false,"double yellow");
        }

        if(age<CockpitDuration)
        {
            // Just ahead of the animated visor. Looking down the nose makes
            // the first loss of rear grip visible before we cut to the wall.
            var head=car.ToGlobal(car.DriverHead+new Vector3(.033f,-.036f,-.10f));
            var road=head+car.GlobalBasis*new Vector3(sideSign*loose*.7f,-1.05f,-7);
            Shot(head,road,70+5*loose);
            camera.RotateObjectLocal(Vector3.Back,sideSign*.073f*loose);
            return;
        }

        // Stay inside the run-off and follow the crumpled car in slow motion.
        var aim=car.Position+Vector3.Up*.75f;
        float approach=Mathf.SmoothStep(0,FilmHit,age);
        float shock=MathF.Sin(45*after)*MathF.Exp(-9*after);
        var eye=aim+World(filmTangent*(11-7.4f*approach-8*skid)-filmOut*(6.4f+1.6f*approach+2*skid),
            1.65f+1.7f*approach+4.5f*skid+.52f*shock);
        Shot(eye,aim,32+3*approach+7*skid);
        camera.RotateObjectLocal(Vector3.Back,sideSign*(.11f-.155f*approach+.19f*skid+.085f*shock));
    }
}
