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
    FilmLocation? filmAirport,filmCity,filmHighveld,activeFilmVenue;
    Godot.Environment? beforeSunset;

    FilmLocation? FilmVenue(string name)=>
        name==filmAirport?.Course.Name ? filmAirport : name==filmCity?.Course.Name ? filmCity :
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
        filmAirport=Build(airfield[0]);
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
        var venue=id==Heathrow.Id?filmAirport:id==Kyalami.Id?filmHighveld:filmCity;
        SelectFilmVenue(venue);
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
            if(id==Heathrow.Id) camera.LookAtFromPosition(new(210,3,331),new(187,1,321));
            else camera.LookAtFromPosition(new(109,2,305),new(118,1,277));
            return;
        }
        camera.LookAtFromPosition(site.Target+new Vector3(163,78,180),site.Target);
    }

    void CloseFilmVenues()
    {
        SelectFilmVenue(null);
        filmAirport?.World.RetireFilmVenue();
        filmCity?.World.RetireFilmVenue();
        filmHighveld?.World.RetireFilmVenue();
        filmAirport=filmCity=filmHighveld=null;
        runwayEditShot=null;
        runwayEditTime=-1;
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
        if(cue.Camera==FilmCamera.RunwayDive)
        {
            // Cross the terminal and tilt down into a matched plan view.
            // The projected designer then hands off to the real racing pair.
            float a=Mathf.SmoothStep(.21f,1.35f,age);
            float exit=Mathf.SmoothStep(1.35f,1.82f,age);
            Vector3 tower=activeFilmVenue!.World.FlyoverSite!.Value.Target;
            var pair=(car.Position+cars[1].Position)*.5f;
            var bend=World(OnTrack(shot,shotOrigin-AirportOffset));
            var target=bend.Lerp(pair,.95f*exit);
            var eye=target+new Vector3(157-153*a,180-84*a-27*exit,114-110*a);
            var start=tower.Lerp(bend,.25f);
            var sight=(start-eye).Normalized().Slerp((target-eye).Normalized(),a);
            Shot(eye,eye+sight*100,47+6*a-8*exit);
            camera.RotateObjectLocal(Vector3.Back,-.135f+.18f*u);
            UpdateRunwayEdit(age);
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
        if(cue.Camera is FilmCamera.RunwayPan or FilmCamera.StreetPass)
        {
            // Fixed head on the outside of the road. Pan through the pass,
            // holding a little space ahead of the lead car as it accelerates.
            bool runway=cue.Camera==FilmCamera.RunwayPan;
            float anchor=shotOrigin+cue.Speed*duration*.58f;
            var at=OnTrack(shot,anchor);
            var axis=V.Normalize(OnTrack(shot,anchor+2)-OnTrack(shot,anchor-2));
            var eye=World(at+SurfaceMap.Right(axis)*(runway?11.2f:8.2f),runway?2.45f:1.75f);
            var aim=car.Position;
            if(runway) aim=aim.Lerp(cars[1].Position,.42f+.18f*u);
            aim+=World(f*(1.15f-.78f*u),runway?.79f:1.41f);
            float range=aim.DistanceTo(eye);
            float span=(runway?6.6f:5.9f)+range*.092f;
            Shot(eye,aim,Mathf.RadToDeg(2*MathF.Atan(span*.5f/range)));
            return;
        }

    }
}
