using Godot;
using System;

namespace TrackLab;
public partial class Studio
{
    // Use the active driving bindings, including swaps. Menu and View are
    // the Xbox names for the buttons Godot calls Start and Back.
    static string PadHint(JoyButton button) => button switch {
        JoyButton.Start=>"Menu", JoyButton.Back=>"View",
        JoyButton.LeftStick=>"LS", JoyButton.RightStick=>"RS",
        JoyButton.DpadUp=>"D ↑", JoyButton.DpadDown=>"D ↓",
        JoyButton.DpadLeft=>"D ←", JoyButton.DpadRight=>"D →",
        JoyButton.Paddle1=>"P1", JoyButton.Paddle2=>"P2",
        JoyButton.Paddle3=>"P3", JoyButton.Paddle4=>"P4",
        _=>PadButtonName(button)
    };

    string DrivingHint(string title,int action,float width,string? keyboard=null)
    {
        if(!usingPad) return keyboard??title;
        string text=title+"   "+PadHint(padButtons[action]);
        return Measure(text,13,bold)<=width-8?text:title;
    }

    static Rect2 AboveOverlay(Rect2 box,Rect2 obstacle)
    {
        if(box.Intersects(obstacle))
            box.Position=new(box.Position.X,obstacle.Position.Y-box.Size.Y-8);
        return box;
    }

    string LapNotice => race.StagingCrash ? "Crash demo  ·  Untimed" :
        race.DriverRequestedTow ? "Flatbed  ·  Lap cancelled" :
        !race.LapValid && race.FlyingLap && !race.PitRequested ? "Lap invalid  ·  Track limits" : "";

    void RaceHud()
    {
        float w=Size.X,h=Size.Y,cx=w/2;
        radioBounds=ghostBounds=default;
        if(race.FreeDrive) { TestGroundHud(); return; }
        if(practice!=null && !racePaused) { PracticeHud(); return; }
        if (inRecovery && !racePaused) { RecoveryHud(); if(backInPit) MenuNavigation(); return; }
        if(!racePaused && !hudHidden)
        {
            // Timing is stopped in the box. Leave both sides clear for the
            // marshal as the pit camera pans across left and right garages.
            if(race.ServiceRemaining<=0)
            {
                Tower(24,22);
                Locator();
            }
            Dash(cx,h-77);
            Instruments(w,h-119);
            SignalHud(); GhostHud();
            if(race.ServiceRemaining>0 || releaseTick>=0 && runTick-releaseTick is >=0 and <150)
            {
                bool stopped=race.ServiceRemaining>0;
                var work=race.LastService;
                string clock=stopped?$"{work.Duration-race.ServiceRemaining:F2} / {work.Duration:F2} s":$"{work.Duration:F2} s";
                string set=stopped?$"{work.OldSet} → {work.NewSet}":$"{race.Compound} fitted";
                Glass(cx-165,108,330,32,.92f,.86f,6);
                Label(stopped?"HOLD":"DONE",cx-152,124,13,stopped?CoastColor:High,bold);
                Label(clock,cx-84,124,14,White,bold);
                Label(set,cx+153,124,13,White,bold,1);
            }
            else if(LapNotice.Length>0)
            {
                Glass(cx-109,108,218,32);
                Label(LapNotice,cx,124,14,CoastColor,bold,.5f);
            }
        }
        else if(!racePaused) DrawCleanCaptions();
        // Controls fade with inactivity. Relying on opacity instead of moving the
        // controls keeps the hit targets steady when a spectator moves the mouse.
        if(!racePaused && controlsTime>0 && !race.NeedsRecovery && !race.StagingCrash) RaceControls();
        const float actionY=66;
        const string crashTitle="Force crash…", crashHint="Asks for confirmation first.";
        if(!racePaused && !hudHidden && !race.NeedsRecovery && !race.StagingCrash)
        {
            float start=w/2-186;
            void ActionPlate(float left,float width,string text,Action action,string hint="")
            {
                var rect=new Rect2(left,actionY,width,32);
                Glass(left,actionY,width,32,.89f,.69f);
                Center(text,rect,13,Hot(rect)?High:White,bold);
                Register(rect,action,hint);
            }
            ActionPlate(start,112,DrivingHint("Pause",2,112,"Pause   Esc"),()=>PauseRace(true));
            if(PitTyreChoice)
                ActionPlate(start+117,124,race.Phase=="PIT BOX"?"Fit now":"Choose tyres",PitAction,"Choose tyres on the pit wall");
            else ActionPlate(start+117,124,usingPad?"Pit wall":"Pit wall   E",TogglePitPanel);
            ActionPlate(start+246,125,crashTitle,()=>{PauseRace(true);AskCrash();},crashHint);
        }
        if (racePaused)
        {
            if(pitPanel) { PitWallPanel(); return; }
            targets.Clear();
            if(ConfirmingRecovery) { DrawRecoveryPrompt(); return; }
            PauseDashboard();
        }
        var hovered=Hit(pointer);
        if (!racePaused && !usingPad && hovered is { Hint.Length: >0 } tip && still>=.48 && controlsTime>.38f)
        {
            float width=Measure(tip.Hint,13)+24;
            // Share the space beside the actions with camera hints. Leave
            // the start lights, radio subtitles and G meter readable.
            var bounds=tip.Area.Position.Y<=actionY
                ? new Rect2(cx+193,actionY,width,32)
                : GtOnboard || FormulaOnboard ? new Rect2(cx-width*.5f,h*.62f,width,29)
                // Keep the inspection hint beside the car diagram, clear of all four tyre readings.
                : tip.Click==TogglePitPanel && tip.Area.Position.X>cx
                    ? new Rect2(tip.Area.Position.X-width-8,h-208,width,29)
                : new Rect2(Math.Clamp(pointer.X-width*.5f,6,w-width-6),h-208,width,29);
            if(!hudHidden) bounds=AboveOverlay(bounds,new(w-232,h-253,208,80));
            bounds=AboveOverlay(AboveOverlay(bounds,radioBounds),ghostBounds);
            Glass(bounds.Position.X,bounds.Position.Y,width,bounds.Size.Y,.92f,.84f,4);
            Center(tip.Hint,bounds,13,White);
        }
        MouseDefaultCursorShape=hovered?.Click!=null?CursorShape.PointingHand:CursorShape.Arrow;
    }

    void RaceControls()
    {
        float w=Size.X,h=Size.Y;
        float alpha=Mathf.SmoothStep(0,.42f,controlsTime);
        Color Fade(Color color,float amount=1)=>new(color,alpha*amount);
        // Flat quads avoid generating a new StyleBox for every fade step.
        void ControlPlate(Rect2 area,string title,Action? action,string hint,string icon="",bool active=false)
        {
            bool over=Hot(area) && action!=null;
            var center=area.GetCenter();
            var a=area.Position; var b=area.End;
            var fill=Fade(Shade,over?.9f:.62f);
            platePoly[0]=new(a.X+4,a.Y);
            platePoly[1]=new(b.X,a.Y);
            platePoly[2]=new(b.X,b.Y-4);
            platePoly[3]=new(b.X-4,b.Y);
            platePoly[4]=new(a.X,b.Y);
            platePoly[5]=new(a.X,a.Y+4);
            DrawColoredPolygon(platePoly,fill);
            if(active || over) Line(a.X+2,b.Y-1,b.X-3,b.Y-1,Fade(Accent),2);
            if (icon!="") Icon(icon,title==""?center:new(a.X+19,center.Y),Fade(White),18);
            if(title!="") Label(title,center.X+(icon==""?0:11),center.Y,13,Fade(White),bold,.5f);
            Register(area,action,hint);
        }
        const float y=22;
        bool service=race.ServiceRemaining>0;
        bool compact=w<1180;
        float x=w/2-(compact?188:service?214:260);
        for(int i=0;i<RaceCameraCount;i++)
        {
            int n=i;
            int width=service?i switch {0=>59,1=>62,2=>84,_=>83}:
                compact?i switch {0=>54,1=>77,2=>56,3=>34,_=>71}:
                i switch {0=>70,1=>97,2=>72,3=>49,_=>89};
            string title=service?PitViews[i]:CameraNames[i];
            bool selected=i==ActiveRaceCamera;
            if(selected) title=DrivingHint(title,0,width);
            ControlPlate(new(x,y,width,35),title,()=>SelectRaceCamera(n),
                service?"Pit camera  ·  C":i==3?"Trackside director  ·  C":
                i==(int)Chase.Onboard?"Car-mounted camera  ·  C":"Switch camera  ·  C",active:selected);
            x+=width+3;
        }
        ControlPlate(new(x+5,y,compact?74:119,35),BroadcastNames[broadcast],NextBroadcast,"Cycle camera filters  ·  V",compact?"":"palette");
        if(CanReplay && angle==Chase.Director)
            ControlPlate(new(w/2+194,y+44,120,32),"Watch replay",WatchReplay,"Pause live driving and review this run");
        ControlPlate(new(w-191,y,37,35),"",ToggleHud,"Toggle timing and dash  ·  H","eye",hudHidden);
        ControlPlate(new(w-148,y,37,35),"",SoundToggle,"Toggle sound  ·  M",muted?"mute":"sound");
        ControlPlate(new(w-105,y,37,35),"",()=>PauseRace(true),"Pause  ·  Esc","pause");
        ControlPlate(new(w-62,y,38,35),"",GoHome,"Return to start screen","close");
        ControlPlate(new(w-276,y,37,35),"",()=>Desk(1),"Marshal flags  ·  F7","flag");
        ControlPlate(new(w-234,y,37,35),"",()=>Desk(0),"Session log  ·  F9","log");
        float top=h-163;
        string driver=ConfirmingTakeover?"Confirm drive":DrivingHint(race.AutoDrive?"Take over":"AI drive",3,116);
        ControlPlate(new(24,top,116,34),driver,ScreenDriver,"Switch driver  ·  Tab",active:ConfirmingTakeover);
        if(race.AutoDrive) ControlPlate(new(146,top,96,34),multiplier+"×",FastForward,"AI speed up to 20×  ·  F","next");
        string pitTitle=service?"Fitting tyres":PitTyreChoice?DrivingHint("Tyres",1,104,"Choose tyres"):DrivingHint("Box",1,104,"Box this lap");
        float rightY=h-45;
        ControlPlate(new(w-232,rightY,104,34),pitTitle,service?null:PitAction,
            service?"Service in progress":PitTyreChoice?"Choose tyres  ·  P":"Pit service  ·  P",active:race.PitRequested);
        ControlPlate(new(w-122,rightY,98,34),CurrentGuide?"Hide line":"Show line",ToggleGuide,
            comparison==null?"Racing line  ·  B":"B   Racing line     J   Compare this run");
        // Onboard the usual order row crosses the rev lights and mirrors.
        // Reserve one row below the start lights, even while controls fade.
        bool mounted=GtOnboard || FormulaOnboard;
        float ordersY=mounted?158:h-177;
        if (CanGiveOrder)
        {
            float px=w/2-(mounted?302:242);
            void OrderButton(float width,PaceOrder command,string title,string hint)
            {
                ControlPlate(new(px,ordersY,width,34),title,()=>GiveOrder(command),hint,active:race.Order==command);
                px+=width+4;
            }
            OrderButton(102,PaceOrder.Plan,"1   Run plan","Pit wall  ·  Return to the garage run plan");
            OrderButton(113,PaceOrder.Conserve,"2   Conserve","Ease off and look after the tyres");
            OrderButton(130,PaceOrder.Push,"3   Push harder","Use more grip now. The driver may miss an apex.");
            OrderButton(127,PaceOrder.Qualifying,"4   Qualifying","Attack at qualifying pace. The next complete lap counts.");
        }
        if (!race.PitRequested && race.SectorStatus!=SplitStatus.Empty)
            ControlPlate(new(mounted?w/2+186:252,mounted?ordersY:top,115,34),race.FinishRequested?"Final lap":"Finish lap",
                race.FinishRequested?null:FinishThisLap,"Finish at the next crossing  ·  X","flag",race.FinishRequested);
    }
}
