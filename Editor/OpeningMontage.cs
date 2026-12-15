using Godot;
using System;
using V = System.Numerics.Vector2;

namespace TrackLab;

public partial class Studio
{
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
            details.UpdateEquipment(0,0,false,"double yellow");
        }
        PlaceCar(car,p,heading);
        car.Animate(delta*(t<0?36:14*(1-skid)),.21f*(1-skid),true);
        car.PoseDriver(.34f,skid*2,-2.3f*(1-skid),delta);
        if(filmStruck) car.TickDebris(Math.Min(after,delta)*.57f);

        // Stay inside the run-off and follow the crumpled car in slow motion.
        var aim=car.Position+Vector3.Up*.75f;
        float approach=Mathf.SmoothStep(0,FilmHit,age);
        var eye=aim+World(filmTangent*(9.6f-6*approach-4*skid)-filmOut*(8+3*skid),3.35f+1.6f*skid);
        Shot(eye,aim,35+5*skid);
        camera.RotateObjectLocal(Vector3.Back,-.045f+.06f*skid);
    }
}
