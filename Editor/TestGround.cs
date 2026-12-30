using Godot;
using System;

namespace TrackLab;

public partial class Studio
{
    bool groundRoute;
    VenueRoute[]? groundRoutes;
    bool groundHome,groundHotlap;
    CarClass groundSelection;

    void DrawTestGroundCard(Rect2 card)
    {
        float x=card.Position.X+15,y=card.Position.Y;
        Vector2 centre=new(x+123,y+57);
        Box(new(x-11,y+4,268,106),new Color("1d3043"),8);
        Dot(centre,47,new Color("50616e"));
        DrawArc(centre,43,0,Mathf.Tau,64,Text,2,true);
        DrawArc(centre,27,0,Mathf.Tau,48,Dim,1,true);
        DrawLine(centre,centre+new Vector2(0,43),High,2,true);
        Label("FREE DRIVE",x,y+20,12,High,bold);
        Label(Lommel.Pad,x,y+133,20,Text,bold);
        Label("330 m  ·  Untimed  ·  Dry asphalt",x,y+158,14,Dim);
        void Change(int step)
        {
            int n=ClassOrder.Length;
            groundSelection=ClassOrder[(Array.IndexOf(ClassOrder,groundSelection)+step+n)%n];
            QueueRedraw();
        }
        int id=(int)groundSelection;
        IconButton(new(x,y+185,38,38),"back",()=>Change(-1),"Previous test car");
        Center(CarNames[id],new(x+40,y+181,166,24),16,Text,bold);
        Center(ModelNames[id][garage.Variant(id)],new(x+40,y+205,166,22),13,Dim);
        IconButton(new(x+208,y+185,38,38),"next",()=>Change(1),"Next test car");
        Rect2 drive=new(x,y+244,246,40);
        circuitChoices.Add((card,drive));
        Button(drive,"Drive",StartTestGround,primary:true,hint:"Drive Lommel test ground");
    }

    void StartTestGround()
    {
        if(view==View.Race) return;
        if(dialog==Dialog.Layouts && Array.Exists(venueRoutes,r=>Lommel.IsTestGround(r.Design)))
        {
            groundRoutes=venueRoutes;
            groundHome=home;
            groundHotlap=choosingHotlap;
            EnterStudio();
            if(carClass!=groundSelection) SelectEstimateCar(groundSelection);
            sound.Prepare(carClass);
        }
        else if(dialog!=Dialog.Setup || track.VenueId!=Lommel.Id) return;
        // Swap only the scene. The editor, undo stack and autosave keep the
        // original circuit and its prepared layout throughout the drive.
        var pad=Lommel.TestGround();
        var surface=Geometry.Build(pad);
        race=new HotLap(pad,surface,new RaceLine(pad,surface),carClass,RunPlan.Push,SessionMode.Hotlap)
            {Assist=driveAssist};
        returnView=view;
        groundRoute=route.Visible;
        Open(Dialog.None);
        pendingScene=false;
        world.Rebuild(pad,surface);
        details.Build(pad,surface,world);
        route.Hide();
        view=View.Race;
        angle=Chase.Chase;
        serviceView=null;
        beforeService=null;
        activeStop=releaseTick=-1;
        multiplier=1;
        hudHidden=false;
        toastTime=0;
        model=new RaceCar();
        AddChild(model);
        model.SetDriver(DriverIdentity);
        model.Setup(carClass,Variant);
        model.SetCompound(race.Compound);
        ApplyPaint(model);
        sound.Start(carClass);
        PauseRace(false);
        GroundPosition();
    }

    void LeaveTestGround()
    {
        model.StopExhaust();
        model.QueueFree();
        sound.Stop();
        racePaused=false;
        view=returnView;
        route.Visible=groundRoute;
        world.Rebuild(track,layout);
        details.Build(track,layout,world);
        UpdateCamera();
        if(groundRoutes!=null)
        {
            if(groundHome) Welcome();
            choosingHotlap=groundHotlap;
            venueRoutes=groundRoutes;
            groundRoutes=null;
            Open(Dialog.Layouts);
            ShowRoutePage(venuePage);
            return;
        }
        Open(Dialog.Setup);
        ShowCar(carClass);
    }

    void GroundPosition()
    {
        pendingTicks=0;
        padArmed=false;
        latG=longG=0;
        facing=race.Forward;
        UpdateVehicle(0);
        FollowCar(0);
        QueueRedraw();
    }

    void ResetTestGround()
    {
        race.ResetCar();
        GroundPosition();
        if(racePaused) PauseRace(false);
    }

    void DriveTestGround(float dt,float steer,bool gas,bool brake,float padGas,float padBrake)
    {
        int returns=race.PadReturns;
        while(pendingTicks>=1)
        {
            var pedals=race.Pedals(StepTime,gas,brake,padGas,padBrake);
            race.Step(StepTime,steer,pedals.Item1,pedals.Item2);
            pendingTicks--;
            if(returns==race.PadReturns) continue;
            GroundPosition();
            Notify("Edge of the pad   ·   Back at the start");
            break;
        }
        latG=race.LateralG;
        longG=race.LongitudinalG;
        UpdateVehicle(dt);
        FollowCar(dt);
        if(muted) sound.FollowMutedShift(race,dt,1);
        else sound.Follow(race,dt,0);
        model.FollowExhaust(race,dt,world,sound.ExhaustPulse,sound.ExhaustVariant);
        QueueRedraw();
    }

    void GroundCamera()=>CameraMode(angle switch
    {
        Chase.Chase=>Chase.Aerial, Chase.Aerial=>Chase.Onboard, _=>Chase.Chase
    });

    void TestGroundInput(Key key,bool fromPad)
    {
        switch(key)
        {
            case Key.Escape: PauseRace(!racePaused); break;
            case Key.P when fromPad:
            case Key.R: ResetTestGround(); break;
            case Key.C: GroundCamera(); break;
            case Key.H: ToggleHud(); break;
            case Key.M: SoundToggle(); break;
        }
    }

    void TestGroundHud()
    {
        float cx=Size.X/2;
        if(racePaused)
        {
            targets.Clear();
            float x=cx-164,y=Size.Y/2-132;
            Box(new(x-24,y-22,376,308),Panel,14);
            Label("Test ground paused",x,y+6,23,Text,bold);
            Label("Free drive   ·   No laps or recordings",x,y+38,15,Dim);
            Button(new(x,y+64,328,44),"Resume",()=>PauseRace(false),primary:true,padDefault:true);
            Button(new(x,y+116,328,44),"Return to start line",ResetTestGround);
            Button(new(x,y+168,328,44),"Change camera",GroundCamera);
            Button(new(x,y+220,328,44),groundRoutes==null?"Back to garage":"Back to layouts",EndSession);
            return;
        }
        if(hudHidden) return;
        Glass(24,22,384,74);
        Label("LOMMEL   /   FREE DRIVE",40,44,19,White,bold);
        Label("Dry pad   ·   Untimed   ·   No recording",40,74,15,Soft,medium);
        float r=Size.X-24;
        Button(new(r-406,24,132,40),DrivingHint("Camera",0,132,"Camera   C"),GroundCamera);
        Button(new(r-268,24,130,40),DrivingHint("Reset",1,130,"Reset   R"),ResetTestGround);
        Button(new(r-132,24,132,40),DrivingHint("Pause",2,132,"Pause   Esc"),()=>PauseRace(true));
        float yawRate=Math.Abs(race.YawRate);
        string radius=race.Speed>.5f && yawRate>.02f ? Number(race.Speed/yawRate,"0.0")+" m" : "—";
        Glass(24,Size.Y-105,224,70);
        Label("Steering",40,Size.Y-85,15,Soft);
        Label(Number(race.Steering,"+0%;-0%;0%"),232,Size.Y-85,16,White,bold,1);
        Label("Turn radius",40,Size.Y-56,15,Soft);
        Label(radius,232,Size.Y-56,16,White,bold,1);
        Dash(cx,Size.Y-77);
    }
}
