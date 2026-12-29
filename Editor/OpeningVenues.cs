using Godot;
using System;
using V=System.Numerics.Vector2;

namespace TrackLab;

public partial class Studio
{
    // Prepare guest venues behind the opaque studio slate. Only Kyalami
    // needs a separate sunset sky. Work from private circuit copies and
    // keep the geometry builds off the playback clock.
    sealed record FilmLocation(Circuit Course,Layout Layout,CircuitWorld World);
    FilmLocation? filmMonza,filmCity,filmHighveld,activeFilmVenue;
    Godot.Environment? beforeSunset;

    FilmLocation? FilmVenue(string name)=>
        name==filmMonza?.Course.Name ? filmMonza : name==filmCity?.Course.Name ? filmCity :
        name==Kyalami.Venue ? filmHighveld : null;

    void PrepareFilmVenues()
    {
        FilmLocation Build(Circuit original)
        {
            var c=original.Copy();
            var l=Geometry.Build(c);
            var set=new CircuitWorld { Visible=false,ShareFilmSky=true,ProcessMode=ProcessModeEnum.Disabled,Imports=world.Imports };
            AddChild(set);
            var sun=new DirectionalLight3D();
            set.AddChild(sun);
            set.SetTrackSun(sun);
            set.SetLightingQuality(2);
            set.SetCrowdLevel(3);
            set.Shadows(true);
            set.Rebuild(c,l);
            return new(c,l,set);
        }
        filmMonza=Build(monza[1]);
        filmCity=Build(city[0]);
        filmHighveld=Build(kyalami);
        filmHighveld.World.SetTimeOfDay(TrackTime.Sunset);
    }

    void SelectFilmVenue(FilmLocation? set)
    {
        if(set==activeFilmVenue) return;
        if(activeFilmVenue is {} previous)
        {
            if(previous==filmHighveld)
            {
                camera.Environment=beforeSunset;
                beforeSunset=null;
            }
            previous.World.Visible=false;
            previous.World.ProcessMode=ProcessModeEnum.Disabled;
        }
        if((activeFilmVenue==null)!=(set==null)) world.SetFlatHorizon(set!=null);
        world.Visible=details.Visible=set==null;
        activeFilmVenue=set;
        if(set==null) return;
        if(set==filmHighveld)
        {
            beforeSunset=camera.Environment;
            camera.Environment=set.World.FilmEnvironment;
        }
        set.World.ProcessMode=ProcessModeEnum.Inherit;
        set.World.Show();
    }

    void PrimeFilmVenue(string id,bool trackside=false)
    {
        var venue=id==Monza.Id?filmMonza:id==Kyalami.Id?filmHighveld:filmCity;
        SelectFilmVenue(venue);
        if(venue!=null && venue==filmMonza)
        {
            // Warm both the concrete and the underside of the deck on the slate.
            var road=venue.Layout.Road;
            var s=trackside ? Array.Find(road,p=>p.Covered) : Array.Find(road,p=>p.Segment==9);
            Shot(World(s.Position-s.Tangent*25,s.Height+2),World(s.Position,s.Height+2),59);
            return;
        }
        if(venue!=null && venue==filmHighveld)
        {
            // Draw the same pit facade, floodlights, horizon and sky behind
            // the slate. An aerial view alone can miss the street-level glass.
            var cue=Array.Find(OpeningShots,s=>s.Camera==FilmCamera.Kyalami)!;
            float d=venue.Layout.StartDistance+cue.Offset;
            var f=V.Normalize(OnTrack(venue.Layout,d+2)-OnTrack(venue.Layout,d-2));
            var p=OnTrack(venue.Layout,d)+SurfaceMap.Right(f)*cue.Cars[0].Lane;
            HighveldPass(World(p,venue.World.HeightAt(p)),f,0);
            return;
        }
        if(venue?.World.FlyoverSite is not {} site) return;
        camera.SetPerspective(50,.25f,4500);
        if(trackside)
        {
            camera.LookAtFromPosition(new(109,2,305),new(118,1,277));
            return;
        }
        camera.LookAtFromPosition(site.Target+new Vector3(163,78,180),site.Target);
    }

    void CloseFilmVenues()
    {
        SelectFilmVenue(null);
        filmMonza?.World.RetireFilmVenue();
        filmCity?.World.RetireFilmVenue();
        filmHighveld?.World.RetireFilmVenue();
        filmMonza=filmCity=filmHighveld=null;
    }

    void PlaceMonzaCar(RaceCar car,float distance,float lane)
    {
        // Follow the racing surface by station. The terrain at the crossing
        // can only represent one deck and the banking changes along the lane.
        var road=shot.Road;
        int i=SurfaceMap.Interval(road,distance);
        var a=road[i];
        var b=road[i+1];
        float u=(distance-a.Distance)/(b.Distance-a.Distance);
        var f=V.Normalize(V.Lerp(a.Tangent,b.Tangent,u));
        float bankA=CircuitWorld.BankGrade(a),bankB=CircuitWorld.BankGrade(b);
        float slope=Mathf.Lerp(bankA,bankB,u);
        float rise=Mathf.Lerp(a.Grade,b.Grade,u)+lane*(bankB-bankA)/(b.Distance-a.Distance);
        car.Position=World(V.Lerp(a.Position,b.Position,u)+SurfaceMap.Right(f)*lane,
            Mathf.Lerp(a.Height,b.Height,u)+lane*slope);
        car.Rotation=new(MathF.Atan(rise),MathF.Atan2(-f.X,-f.Y),MathF.Atan(slope));
    }

    void HighveldPass(Vector3 car,V f,float linear,Vector3 hub=default)
    {
        // Hold the lit bays over the rear wing, then follow the sidepod
        // to the front axle. The right edge of the road is 6 m out.
        var right=SurfaceMap.Right(f);
        float u=Mathf.SmoothStep(0,.83f,linear);
        var eye=car+World(right*4.45f-f*(18-14.2f*u),5.8f-4.7f*u);
        var target=car+World(f*(6-5.45f*u)-right*(7.4f-6.9f*u),1.5f-.82f*u);
        // Centre the hub before arriving at the pit shot's opening
        // distance and field of view. Leave the wipe a steady target.
        float sweep=Mathf.SmoothStep(.59f,.93f,linear);
        eye=eye.Lerp(hub+World(right*.76f-f*.69f,.31f),sweep);
        target=target.Lerp(hub+World(right*.19f),Mathf.SmoothStep(.59f,.84f,linear));
        Shot(eye,target,45-3*u+sweep);
    }

    void FrameFilmAction(FilmShot cue,RaceCar[] cars,float age,float duration,V f)
    {
        var car=cars[0];
        float linear=Math.Clamp(age/duration,0,1);
        float u=Mathf.SmoothStep(0,1,linear);
        if(cue.Camera==FilmCamera.Kyalami)
        {
            HighveldPass(car.Position,f,linear,car.ToGlobal(car.ServiceWheel(1)));
            return;
        }
        if(cue.Camera==FilmCamera.Helmet)
        {
            // Arc across the visor while the driver's head reacts to load.
            var head=car.ToGlobal(car.DriverHead);
            var lens=head+car.GlobalBasis*new Vector3(1.34f-.54f*u,.62f-.34f*u,-.34f-.39f*u);
            Shot(lens,head+car.GlobalBasis*new Vector3(0,-.04f,-.08f),32-5*u);
            camera.RotateObjectLocal(Vector3.Back,.12f-.20f*u);
            return;
        }
        if(cue.Camera==FilmCamera.Banking)
        {
            // Pull back from the right-front hub as the 18° bank rises
            // across the frame. A level horizon keeps the slope legible.
            var hub=car.ServiceWheel(1);
            var eye=(hub+new Vector3(1.64f,.21f,.31f)).Lerp(new(2.06f,2.14f,6.42f),u);
            var target=hub.Lerp(new(-.86f,.71f,-2.36f),u);
            Shot(car.ToGlobal(eye),car.ToGlobal(target),32+20*u);
            return;
        }
        if(cue.Camera==FilmCamera.Underpass)
        {
            // Tip the lens up to keep the 15 m deck and cockpit in the
            // same frame until the car crosses the centre of the span.
            float span=Mathf.SmoothStep(0,.57f,linear)*(1-Mathf.SmoothStep(.61f,1,linear));
            var eye=car.ToGlobal(new(2.17f-1.42f*u,1.03f+.49f*u,5.21f+.55f*u));
            var target=car.ToGlobal(new(-.82f,2.1f-.98f*u+2.55f*span,-5.7f));
            Shot(eye,target,61+6*u+18*span);
            return;
        }
        if(cue.Camera==FilmCamera.CityOrbit)
        {
            // A lateral move across the west face of Antwerp cathedral. The
            // approaching truck is a second subject as the camera drops.
            Vector3 tower=activeFilmVenue!.World.FlyoverSite!.Value.Target+new Vector3(-51,-4,-16);
            float a=linear*.64f+u*.36f;
            var target=tower.Lerp(car.Position,.09f+.91f*a);
            var eye=tower+new Vector3(-176+104*a,61-54*a,144-72*a);
            eye=eye.Lerp(target+new Vector3(-2,73,4),Mathf.SmoothStep(.42f,1,a));
            Shot(eye,target,52-6*a);
            camera.RotateObjectLocal(Vector3.Back,.095f-.17f*u);
            return;
        }
        if(cue.Camera==FilmCamera.StreetPass)
        {
            // Fixed head on the outside of the road. Pan through the pass,
            // holding a little space ahead of the lead car as it accelerates.
            float anchor=shotOrigin+cue.Speed*duration*.58f;
            var at=OnTrack(shot,anchor);
            var axis=V.Normalize(OnTrack(shot,anchor+2)-OnTrack(shot,anchor-2));
            var eye=World(at+SurfaceMap.Right(axis)*8.2f,1.75f);
            var aim=car.Position+World(f*(1.15f-.78f*u),1.41f);
            float range=aim.DistanceTo(eye);
            float span=5.9f+range*.092f;
            Shot(eye,aim,Mathf.RadToDeg(2*MathF.Atan(span*.5f/range)));
            return;
        }

    }
}
