using Godot;
using System;
using V=System.Numerics.Vector2;

namespace TrackLab;

public partial class Studio
{
    void CupPass(FilmShot cue,RaceCar[] cars,float age,float linear)
    {
        // Drop in behind the pair at Paddock Hill. Reverse the view at
        // Craner Curves and cross the road as the outside car draws ahead.
        bool brands=cue.Camera==FilmCamera.Brands;
        float u=Mathf.SmoothStep(0,1,linear);
        float station=shotOrigin+age*cue.Speed+(brands?-10.5f+3.95f*u:10.1f-1.6f*u);
        float lane=brands?2.45f-4.1f*u:-3.6f+6.6f*u;
        float height=brands?1.95f-1.43f*u:.48f+.46f*u;
        // The Brands descent reaches 18%. Take the lens height at its
        // own station and keep the horizon level through both bends.
        var f=V.Normalize(OnTrack(shot,station+2)-OnTrack(shot,station-2));
        var eye=World(OnTrack(shot,station)+SurfaceMap.Right(f)*lane,Geometry.HeightAt(shot,station)+height);
        var aim=(cars[0].Position+cars[1].Position)*.5f+Vector3.Up*.34f;
        float fov=brands?34+7*u:34+5*u;
        float widen=1.5f*Size.Y/Math.Max(1,Size.X);
        if(widen>1) fov=Mathf.RadToDeg(2*MathF.Atan(widen*MathF.Tan(Mathf.DegToRad(fov*.5f))));
        Shot(eye,aim,fov);
    }
}
