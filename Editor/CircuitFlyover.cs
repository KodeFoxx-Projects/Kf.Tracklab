using Godot;
using System;
using System.Threading.Tasks;
using V=System.Numerics.Vector2;

namespace TrackLab;

public partial class Studio
{
    bool flyoverCorner;
    float flyoverSiteAt,flyoverApex,flyoverPit,flyoverEnd;
    readonly AudioStreamPlayer flyoverScore=new();
    Vector2[] flyoverMap=[];
    Vector2 flyoverStart;
    Color flyoverPaint;
    (string Name,Vector3 Target,float Height)? flyoverSite;
    float orbitStart;
    Vector3 pitArrival;

    // Most saved circuits get three shots. Only add the fourth when a
    // real object survived clearance checks on this exact edited layout.
    // The final accent in CircuitArrival lands at eight seconds, during
    // the descent to the pit lane. Keep one second for the tail.
    const float FlightDuration=9;

    void PlanFlight()
    {
        flyoverSite=world.FlyoverSite;
        if(flyoverSite.HasValue && !PlanOrbit()) flyoverSite=null;
        pitArrival=flyoverChase.Origin;
        foreach(float back in new[]{6.5f,0f})
        {
            var start=flyoverChase.Origin+Vector3.Up*8.6f-World(race.Forward)*back;
            if(!world.InSight(start,flyoverChase.Origin)) continue;
            bool clear=true;
            for(int i=0;i<12 && clear;i++)
            {
                var eye=start.Lerp(flyoverChase.Origin,i/12f);
                clear=world.ClearLens(eye) && world.InSight(eye,model.Position+Vector3.Up*.6f);
            }
            if(clear) { pitArrival=start; break; }
        }
        flyoverEnd=FlightDuration;
        float siteSeconds=flyoverSite.HasValue?flyoverEnd*.262f:0;
        float remainder=flyoverEnd-siteSeconds;
        flyoverSiteAt=remainder*.35f;
        flyoverApex=flyoverSiteAt+siteSeconds;
        flyoverPit=flyoverApex+remainder*.35f;
        flyoverPaint=KerbColour(track.KerbStripe??Circuit.DefaultStripe);
        if(flyoverPaint.Luminance<.16f) flyoverPaint=flyoverPaint.Lerp(White,.36f);
        var (lo,hi)=Bounds(layout);
        float scale=Math.Min(119/Math.Max(1,hi.X-lo.X),64/Math.Max(1,hi.Y-lo.Y));
        int count=Math.Min(420,layout.Road.Length);
        flyoverMap=new Vector2[count+1];
        for(int i=0;i<count;i++)
            flyoverMap[i]=Screen(layout.Road[i*layout.Road.Length/count].Position-(lo+hi)*.5f)*scale;
        flyoverMap[count]=flyoverMap[0];
        flyoverStart=Screen(SurfaceMap.AtDistance(layout.Road,layout.StartDistance)-(lo+hi)*.5f)*scale;
    }

    Vector3 SiteEye(float a)
    {
        var site=flyoverSite!.Value;
        float reach=Math.Clamp(75+site.Height*.98f,90,225);
        float angle=orbitStart+.55f*a;
        return site.Target+new Vector3(Mathf.Sin(angle),.47f-.17f*a,Mathf.Cos(angle))*reach;
    }

    // A landmark's centre can be inside the building. Sweep the actual
    // flight path and the foreground, without rejecting the facade itself.
    bool PlanOrbit()
    {
        for(int view=0;view<8;view++)
        {
            orbitStart=-.95f+view*Mathf.Tau/8;
            var previous=SiteEye(0);
            bool clear=true;
            for(int i=0;i<=24;i++)
            {
                var eye=SiteEye(i/24f);
                if(!world.ClearLens(eye,1) || !world.InSight(previous,eye) ||
                    !world.InSight(eye,eye.Lerp(flyoverSite!.Value.Target,.35f)))
                { clear=false; break; }
                previous=eye;
            }
            if(clear) return true;
        }
        return false;
    }

    void StartFlightScore()
    {
        if(muted || MusicGain<=0) return;
        flyoverScore.Stream??=GD.Load<AudioStream>("res://Assets/CircuitArrival.wav");
        flyoverScore.StreamPaused=false;
        flyoverScore.VolumeDb=-80;
        flyoverScore.Play();
    }
    bool requestFlyover,circuitFlyover,flyoverProbe;
    int? firstChaseDraw;
    bool flyoverGuide;
    float flyoverClock,flyoverFov,flyoverNear,flyoverFar,flyoverDistance;
    int flyoverTurn;
    Transform3D flyoverChase;

    // Only the garage's Start hotlap action requests the establishing shots.
    // Session restarts, practice, recovery, capture and benchmarks go straight in.
    bool CanFlyOver => (!isolated || flyoverProbe) && dialog is Dialog.Setup or Dialog.StartReview &&
        practice==null && !recordRace && !tvTest && !benchmarking && captureLeft<=0;

    void StartHotlap()
    {
        if (HotLap.CanJump(carClass) && track.Points.Exists(p=>p.JumpBar) && Geometry.ProfileError(track,layout) is { } advice)
        {
            Notify(advice);
            return;
        }
        PrepareDrivingRoad();
        if(CanFlyOver && ShowVenueLoad(track,true)) return;
        LaunchHotlap();
    }

    void LaunchHotlap()
    {
        requestFlyover=CanFlyOver;
        try { StartSession(); }
        finally { requestFlyover=false; }
    }

    bool BeginCircuitFlyover()
    {
        if(!requestFlyover) return false;
        circuitFlyover=true;
        flyoverClock=0;
        flyoverChase=camera.Transform;
        flyoverFov=camera.Fov;
        flyoverNear=camera.Near;
        flyoverFar=camera.Far;
        flyoverGuide=route.Visible;
        route.Visible=false;
        BeginFlightAudio();
        sound.Silence(true);
        targets.Clear();
        padArea=default;
        PlanFlight();
        PrepareOverview();
        StartFlightScore();
        FrameFlyover();
        UpdateLensFlares();
        QueueRedraw();
        return true;
    }

    Vector3 FlyoverPoint(float distance,float height=0)
    {
        float d=Mathf.PosMod(distance,layout.Length);
        return World(SurfaceMap.AtDistance(layout.Road,d),Geometry.HeightAt(layout,d)+height);
    }

    void FindFlyoverTurn()
    {
        // Use the same turn numbers as the engineer. Prefer a visible change of
        // direction with elevation or banking, away from the pit straight.
        flyoverTurn=0;
        flyoverCorner=false;
        flyoverDistance=layout.StartDistance+layout.Length*.4f;
        float best=float.NegativeInfinity;
        foreach(var turn in Gates(layout))
        {
            float d=layout.StartDistance+turn.Apex;
            Vector3 apex=FlyoverPoint(d),entry=apex-FlyoverPoint(d-36),exit=FlyoverPoint(d+36)-apex;
            float bend=1-entry.Normalized().Dot(exit.Normalized());
            float score=Math.Min(1.3f,bend)+Math.Min(.5f,Math.Abs(entry.Y+exit.Y)*.06f)+
                Math.Min(.28f,Math.Abs(Geometry.BankingAt(layout,Mathf.PosMod(d,layout.Length)))*.02f);
            if(Math.Min(turn.Apex,layout.Length-turn.Apex)<110) score-=.75f;
            // Do not descend through an upper deck to showcase the road below.
            if(score<=best || !ClearFlight(d)) continue;
            flyoverCorner=true;
            best=score;
            flyoverTurn=turn.Number;
            flyoverDistance=d;
        }
    }

    // Reject a whole sweep instead of snapping to a different height mid-shot.
    bool ClearFlight(float distance)
    {
        var previous=FlyoverPoint(distance-55,28);
        for(int i=0;i<=12;i++)
        {
            float a=i/12f;
            float eyeAt=distance-55+45*a,aimAt=distance-4+20*a;
            var eye=FlyoverPoint(eyeAt,28-21*a);
            var aim=FlyoverPoint(aimAt,.75f);
            if(!world.ClearLens(eye,1) || !world.InSight(previous,eye) || !world.InSight(eye,aim)) return false;
            previous=eye;
            for(float d=eyeAt-6;d<aimAt+8;d+=2)
                if(layout.Road[SurfaceMap.Interval(layout.Road,Mathf.PosMod(d,layout.Length))].UnderBridge)
                    return false;
        }
        return true;
    }

    Vector3 overviewCentre,overviewTarget;
    float overviewHeight;

    void PrepareOverview()
    {
        FindFlyoverTurn();
        var (lo,hi)=Bounds(layout);
        float rise=0;
        foreach(var p in layout.Road) rise=Math.Max(rise,p.Height);
        overviewCentre=World((lo+hi)*.5f,rise);
        float span=Math.Max(hi.Y-lo.Y,(hi.X-lo.X)/Math.Max(1f,Size.Aspect()));
        overviewHeight=Math.Clamp(span*1.14f+60,190,2400);
        overviewTarget=flyoverSite?.Target??FlyoverPoint(flyoverDistance);
    }

    void PitOverview(float a)
    {
        // Start wide enough to recognise the route. Fly in an arc towards
        // the next shot's subject, even when the circuit has no named sites.
        float u=a*a*(3-2*a);
        float height=Mathf.Lerp(overviewHeight,Math.Min(290,overviewHeight*.52f),u);
        var focus=overviewCentre.Lerp(overviewTarget,u);
        var eye=focus+new Vector3(height*(.055f-.29f*a),height,height*(.14f+.32f*u));
        camera.SetPerspective(56-7*u,.7f,Math.Max(5000,3*height));
        camera.LookAtFromPosition(eye,focus);
        world.AerialHaze(height);
    }

    void FrameFlyover()
    {
        float t=flyoverClock;
        if(t<flyoverSiteAt)
        {
            PitOverview(t/flyoverSiteAt);
        }
        else if(t<flyoverApex && flyoverSite is {} site)
        {
            world.AerialHaze(0);
            float a=(t-flyoverSiteAt)/(flyoverApex-flyoverSiteAt);
            camera.SetPerspective(47-3*a,.45f,4500);
            camera.LookAtFromPosition(SiteEye(a),site.Target);
        }
        else if(t<flyoverPit)
        {
            world.AerialHaze(0);
            float u=(t-flyoverApex)/(flyoverPit-flyoverApex);
            // A compact custom course may have no unobstructed descent.
            if(!flyoverCorner) { PitOverview(.3f+.7f*u); return; }
            float a=u*(1.38f-.38f*u);
            // Both the camera and its target travel on this track's real
            // centreline, keeping trees, pit buildings and barriers to the side.
            var eye=FlyoverPoint(flyoverDistance-55+45*a,28-21*a);
            var aim=FlyoverPoint(flyoverDistance-4+20*a,.75f);
            camera.SetPerspective(53-5*a,.35f,4500);
            camera.LookAtFromPosition(eye,aim);
        }
        else
        {
            // Descend inside the pit lane. Finish at the exact lens and pose
            // FollowCar already calculated for this car, including truck height.
            float a=1-Mathf.SmoothStep(flyoverPit,flyoverEnd,t);
            var high=new Transform3D(Basis.Identity,pitArrival).LookingAt(model.Position+Vector3.Up*.6f);
            camera.SetPerspective(Mathf.Lerp(flyoverFov,43,a),flyoverNear,flyoverFar);
            camera.Transform=flyoverChase.InterpolateWith(high,a);
        }
    }

    void TickCircuitFlyover(double delta)
    {
        flyoverClock+=Math.Max(0,(float)delta);
        if(flyoverClock>=flyoverEnd) { FinishCircuitFlyover(false); return; }
        float gain=Mathf.SmoothStep(0,.27f,flyoverClock)*(1-Mathf.SmoothStep(flyoverEnd-.52f,flyoverEnd,flyoverClock));
        if(flyoverScore.Playing) flyoverScore.VolumeLinear=muted?0:.46f*MusicGain*gain;
        FrameFlyover();
        UpdateWeather(Math.Min(.1f,(float)delta));
        UpdateLensFlares();
        QueueRedraw();
    }

    void CancelCircuitFlyover()
    {
        firstChaseDraw=null;
        if(!circuitFlyover) return;
        circuitFlyover=false;
        world.AerialHaze(0);
        flyoverScore.Stop();
        EndFlightAudio();
        camera.SetPerspective(flyoverFov,flyoverNear,flyoverFar);
        camera.Transform=flyoverChase;
        route.Visible=flyoverGuide;
        targets.Clear();
        QueueRedraw();
    }

    void FinishCircuitFlyover(bool skipped,bool prepareChase=false)
    {
        if(!circuitFlyover) return;
        CancelCircuitFlyover();
        if(skipped) { StopLoadingVisual(); SkipCue(); }
        waitForNeutral=selectedPad>=0;
        // A skip queued on the cover can restore Chase before the race
        // scene has drawn once. Keep the radio quiet until that draw lands.
        if(prepareChase) firstChaseDraw=Engine.GetFramesDrawn();
        else StartDriving();
        playtest?.Write("flyover",FormattableString.Invariant(
            $"elapsed={flyoverClock:F2} duration={flyoverEnd:F2} landmark={flyoverSite.HasValue} skipped={skipped} turn={flyoverTurn} car={carClass}"));
    }

    void StartDriving()
    {
        sound.Silence(muted || racePaused);
        StartControl();
    }

    bool FlyoverSkipPressed(InputEvent e) =>
        e is InputEventKey { Pressed:true,Echo:false,Keycode:Key.Space or Key.Enter or Key.KpEnter or Key.Escape }
            or InputEventMouseButton { Pressed:true,ButtonIndex:MouseButton.Left }
            or InputEventScreenTouch { Pressed:true } ||
            e is InputEventJoypadButton { Pressed:true,ButtonIndex:JoyButton.A or JoyButton.B or JoyButton.Start } pad &&
                (selectedPad<0 || pad.Device==selectedPad);

    void CircuitFlyoverInput(InputEvent e)
    {
        if(FlyoverSkipPressed(e)) FinishCircuitFlyover(true);
    }

    (string Title,string Detail,bool ShowMap) FlyoverCaption(Circuit course,float t)
    {
        if(course.PrivatePreview)
            return ("Private circuit",t<flyoverPit?"Circuit preview":"Pit lane",false);
        string info=t<flyoverSiteAt?$"{layout.Length*.001f:0.00} km    /    {layout.Corners} turns":
            t<flyoverApex?flyoverSite!.Value.Name:
            t<flyoverPit?(flyoverTurn>0?$"Turn {flyoverTurn}":"Circuit preview"):"Pit lane";
        return (course.DisplayTitle,info,true);
    }

    void DrawCircuitFlyover()
    {
        float t=flyoverClock;
        float shot=t<flyoverSiteAt?0:t<flyoverApex?flyoverSiteAt:t<flyoverPit?flyoverApex:flyoverPit;
        float cut=Math.Min(Math.Abs(t-flyoverSiteAt),Math.Min(Math.Abs(t-flyoverApex),Math.Abs(t-flyoverPit)));
        float fade=1-Mathf.SmoothStep(flyoverEnd-.38f,flyoverEnd,t);
        float enter=Mathf.SmoothStep(0,.35f,t);
        float w=Size.X,h=Size.Y,y=h-103+108*(1-fade*enter);
        if(cut<.09f) Box(new(Vector2.Zero,Size),new Color(Colors.Black,.76f*(1-Mathf.SmoothStep(0,.09f,cut))));
        Box(new(0,0,w,25*fade),new Color("060913e6"));
        Box(new(0,y,w,104),new Color("060913eb"));
        Box(new(0,y,w*t/flyoverEnd,3),flyoverPaint);
        Box(new(161,y+21,3,62),flyoverPaint);
        var (title,info,showMap)=FlyoverCaption(track,t);
        if(showMap)
        {
            DrawSetTransform(new Vector2(83,y+52),0,Vector2.One*(.8f+.2f*enter));
            DrawPolyline(flyoverMap,White,4.6f,true);
            DrawPolyline(flyoverMap,flyoverPaint,2.6f,true);
            Dot(flyoverStart,3.2f,White);
            DrawSetTransform(Vector2.Zero);
        }
        else Icon("mark",new(83,y+52),SignalRed,52);
        float slide=1-Mathf.SmoothStep(0,.29f,t-shot);
        Label(title,184-28*(1-enter),y+37,28,White,bold,0,w-357);
        Label(info,184+slide*58,y+73,17,new Color(new Color("d0dae6"),1-slide),medium,0,w-415);
        Label(usingPad?"A   /   Skip":"Space   /   Skip",w-36,y+52,15,White,bold,1);
    }

    async Task VerifyCircuitFlyover(Func<Task> frame,Func<string,Task> capture)
    {
        if(!isolated) throw new InvalidOperationException("Flyover requires an isolated profile");
        static void Check(bool ok,string detail)
        {
            if(!ok) throw new InvalidOperationException("Circuit flyover · "+detail);
        }
        flyoverProbe=true;
        muted=true;
        bool rendered=DisplayServer.GetName()!="headless";
        async Task AwaitLoad(bool pit)
        {
            if(!rendered) return;
            Check(loadingVenue!=null && loadingPit==pit && !circuitFlyover,"pending venue frame");
            await frame();
            if(pit && loadingVenue!=null)
            {
                Check(!circuitFlyover && view!=View.Race,"race started during voice preparation");
                await frame(); // Up to two extra process frames for uncached speakers.
            }
            Check(loadingVenue==null && venueSubmitted,"venue handoff");
        }
        var custom=examples[7].Copy();
        custom.Name="Test circuit";
        custom.VenueId=null;
        var hidden=airfield[0].Copy();
        hidden.PreviewTitle="Private test title";
        Check(LoadingShotFor(hidden)==null && LoadingShotFor(airfield[0]) is {} airportShot &&
            LoadingReels[airportShot].Name==Heathrow.Venue,"private preview and venue match");

        foreach(var (course,type,weather) in new[]{(airfield[0],CarClass.Formula,0),
            (examples[4],CarClass.GT,3),(city[0],CarClass.Truck,0),
            (airfield[1],CarClass.GT,0),(airfield[2],CarClass.Truck,3),
            (city[1],CarClass.Formula,0),(city[2],CarClass.GT,2),(custom,CarClass.Formula,0)})
        {
            if(course==airfield[0] || course==city[0])
            {
                OpenVenueCircuit(course.Copy());
                await AwaitLoad(false);
                Check(track.Name==course.Name && dialog==Dialog.None,"loaded venue");
                if(rendered)
                {
                    loadingFade=Time.GetTicksMsec();
                    if(course==airfield[0]) _Input(new InputEventKey { Pressed=true,Keycode=Key.F5 });
                    else _GuiInput(new InputEventMouseButton { Pressed=true,ButtonIndex=MouseButton.Left });
                    Check(loadingFade==0 && dialog==Dialog.None,"opaque venue cover absorbed repeat press");
                }
            }
            else Switch(course.Copy());
            carClass=type;
            conditions=weather;
            ChooseRubber(null);
            PrepareRace();
            StartHotlap();
            await AwaitLoad(true);
            Check(circuitFlyover && flyoverTurn>0 && !route.Visible,"opening and numbered highlight");
            Check(FlyoverCaption(hidden,0)==("Private circuit","Circuit preview",false) &&
                FlyoverCaption(hidden,flyoverApex)==("Private circuit","Circuit preview",false) &&
                FlyoverCaption(hidden,flyoverPit)==("Private circuit","Pit lane",false) &&
                FlyoverCaption(track,0).ShowMap,"private flyover title, map and highlights");
            var state=(race.Position,race.Speed,race.LapTime,race.TyreTemp,race.Fuel,runTick);
            await frame();
            void At(float seconds)
            {
                while(circuitFlyover && flyoverClock<seconds) TickCircuitFlyover(.05);
                Check(camera.Transform.IsFinite() && camera.Projection==Camera3D.ProjectionType.Perspective,"finite shot");
            }
            bool featured=course==airfield[0] || course==city[0] || course==examples[4];
            Check(flyoverEnd is >=8 and <=10 && flyoverSite.HasValue==(course!=custom) &&
                flyoverSiteAt>0 && flyoverApex<flyoverPit && flyoverPit<flyoverEnd &&
                (flyoverSite.HasValue?flyoverApex-flyoverSiteAt is >=2 and <=4.17f:flyoverApex==flyoverSiteAt),
                "duration and placed subject "+course.Name);
            At(flyoverSiteAt*.52f);
            if(featured) await capture($"Flyover-{type}-Overview");
            if(flyoverSite.HasValue)
            {
                At((flyoverSiteAt+flyoverApex)*.5f);
                Check(FlyoverCaption(track,flyoverClock).Detail==flyoverSite.Value.Name &&
                    !camera.IsPositionBehind(flyoverSite.Value.Target),"named landmark on screen");
                if(featured) await capture($"Flyover-{type}-Landmark");
            }
            At((flyoverApex+flyoverPit)*.5f);
            if(featured) await capture($"Flyover-{type}-Apex");
            At((flyoverPit+flyoverEnd)*.5f);
            if(featured) await capture($"Flyover-{type}-Pits");
            Check(circuitFlyover && state==(race.Position,race.Speed,race.LapTime,race.TyreTemp,race.Fuel,runTick),
                "session held");
            Check((!menuTrack.Playing || menuTrack.StreamPaused) && (!fullSong.Playing || fullSong.StreamPaused),
                "both music sources are stopped or paused");
            CircuitFlyoverInput(new InputEventKey { Pressed=true,Echo=true,Keycode=Key.Space });
            Check(circuitFlyover,"held launch key does not skip");
            if(type==CarClass.Formula) At(flyoverEnd+.1f);
            else if(type==CarClass.GT)
                CircuitFlyoverInput(new InputEventKey { Pressed=true,Keycode=Key.Space });
            else CircuitFlyoverInput(new InputEventMouseButton { Pressed=true,ButtonIndex=MouseButton.Left });
            Check(!circuitFlyover && camera.Transform.IsEqualApprox(flyoverChase) && camera.Fov==flyoverFov &&
                route.Visible==flyoverGuide && state==(race.Position,race.Speed,race.LapTime,race.TyreTemp,race.Fuel,runTick),
                "handoff and input skip");
            GD.Print($"Flyover {course.Name} {flyoverEnd:F2}s {type} turn {flyoverTurn} held the car and restored chase, landmark {flyoverApex-flyoverSiteAt:F2}s");
            EndSession();
        }
        PrepareRace();
        muted=false;
        StartHotlap();
        await AwaitLoad(true);
        // The exported pack can remap the WAV to its imported sample.
        // Match the loaded resource, independent of how Godot names it.
        var score=GD.Load<AudioStream>("res://Assets/CircuitArrival.wav");
        Check(flyoverScore.Playing,"score playing after the venue cover");
        Check(score!=null && flyoverScore.Stream==score,"dedicated circuit score");
        Check(Math.Abs(flyoverScore.Stream.GetLength()-flyoverEnd)<.1,
            $"score length {flyoverScore.Stream.GetLength():F3} s for {flyoverEnd:F3} s flight");
        TickCircuitFlyover(.1);
        Check(flyoverScore.VolumeLinear>0,"score fades up");
        CircuitFlyoverInput(new InputEventJoypadButton { Pressed=true,ButtonIndex=JoyButton.A,Device=Math.Max(0,selectedPad) });
        Check(!circuitFlyover && !flyoverScore.Playing && camera.Transform.IsEqualApprox(flyoverChase),"controller skip and score stop");
        muted=true;
        EndSession();
        PrepareRace();
        StartHotlap();
        await AwaitLoad(true);
        CircuitFlyoverInput(new InputEventKey { Pressed=true,Keycode=Key.Escape });
        Check(!circuitFlyover && runTick==0 && camera.Transform.IsEqualApprox(flyoverChase),
            "first-frame skip without advancing the simulation");
        EndSession();
        PrepareRace();
        StartHotlap();
        await AwaitLoad(true);
        EndSession();
        Check(!circuitFlyover && view!=View.Race,"cancel clears the pending handoff");
        StartSession();
        Check(!circuitFlyover,"direct restart bypass");
        EndSession();
        if(rendered)
        {
            PrepareRace();
            StartHotlap();
            _Input(new InputEventKey { Pressed=true,Keycode=Key.Space,Echo=true });
            Check(!skipOnArrival,"held launch key skipped loading");
            _Input(new InputEventKey { Pressed=true,Keycode=Key.Space });
            Check(skipOnArrival,"skip during preparation was dropped");
            await AwaitLoad(true);
            Check(view==View.Race && !circuitFlyover,"early skip starts driving");
            EndSession();
        }
        flyoverProbe=false;
        GD.Print("Circuit flyover probe passed");
    }
}
