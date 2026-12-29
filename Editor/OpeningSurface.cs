using System;
using V=System.Numerics.Vector2;

namespace TrackLab;

public partial class Studio
{
    HotLap? filmSurface;
    int filmTyreTick,filmPaintBeat;

    void PrepareFilmSurface()
    {
        if(film!.Name!=OpeningShots[0].Circuit) return;
        // The two spans meet at the apex. Keep the same private finish through
        // every Briarfall cut, including a seek that skips the last edit frame.
        int bend=OpeningShots[0].Section!.Value;
        film.PatchSeed=7;
        for(int i=bend-1;i<=bend;i++)
            film.Points[i]=film.Points[i] with {Paving=RoadFinish.Patched};
        if(filmSurface!=null) return;
        var road=miniatures[film.Name];
        filmSurface=new HotLap(film.Copy(),road,new RaceLine(film,road),CarClass.M2CS,RunPlan.Push);
        filmSurface.StartRubber(false);
        filmTyreTick=filmPaintBeat=0;
    }

    void FilmGroove(float distance)
    {
        // Three paints, one car. Integrate the same length of contact even if
        // playback drops frames, without touching the player's session.
        var cue=OpeningShots[filmIndex];
        float step=cue.Speed*StepTime;
        int target=(int)MathF.Round((distance-shotOrigin)/step);
        if(filmTyreTick>0 && target<=filmTyreTick) return;
        // A paint cut compresses five passes through the visible corner.
        // Sample these earlier laps at 40 Hz, still eight contacts per
        // five-metre grid cell. The on-camera pass stays at physics rate.
        int beat=PaintBeat(opening-cue.At);
        while(filmPaintBeat<beat)
        {
            filmPaintBeat++;
            float span=OpeningShots[filmIndex+1].At-cue.At;
            for(int lap=0;lap<5;lap++)
                for(float t=0;t<span;t+=3*StepTime)
                    filmSurface!.FilmCornerTyres(shotOrigin+cue.Speed*t,cue.Speed,3*StepTime);
        }
        while(filmTyreTick<target)
            filmSurface!.FilmCornerTyres(shotOrigin+step*++filmTyreTick,cue.Speed,StepTime);
        world.UpdateTrackWater(filmSurface!);
    }

    void EndFilmSurface()
    {
        filmSurface=null;
        world.ClearTrackWater();
    }
}

public sealed partial class HotLap
{
    // The orbit follows a prescribed centreline pass. Feed its curvature and
    // steady cornering forces to the live four contact patches on Green.
    internal void FilmCornerTyres(float station,float speed,float dt)
    {
        var road=_layout.Road;
        Position=SurfaceMap.AtDistance(road,station);
        _road=SurfaceMap.Project(road,Position,SurfaceMap.Interval(road,station));
        Forward=V.Normalize(SurfaceMap.AtDistance(road,station+1.6f)-SurfaceMap.AtDistance(road,station-1.6f));
        float bend=V.Dot(SurfaceMap.AtDistance(road,station+4)+SurfaceMap.AtDistance(road,station-4)
            -2*Position,SurfaceMap.Right(Forward))/16;
        _state=State.Running;
        _velocity=speed;
        YawRate=bend*speed;
        Surface=Surface.Asphalt;
        var (front,height,_)=Vehicle.Balance(_class);
        FrontLoadShare=front;
        float lateral=YawRate*speed,grip=_car.GripAt(speed);
        UpdateWheelPatches(dt,_car.Mass,Gravity,height,lateral,bend,0,lateral*front,0,lateral*(1-front),
            grip*front,grip*(1-front),_car.Patch(Surface.Asphalt).grip);
    }
}
