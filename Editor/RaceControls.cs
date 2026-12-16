using Godot;
using System;

namespace TrackLab;
public partial class Studio
{
    void RaceHud()
    {
        float w=Size.X,h=Size.Y,cx=w/2;
        if(practice!=null && !racePaused) { PracticeHud(); return; }
        if (inRecovery && !racePaused) { RecoveryHud(); if(backInPit) MenuNavigation(); return; }
        if(!hudHidden)
        {
            Tower(24,22);
            Locator();
            Dash(cx,h-77);
            Instruments(w,h-119);
            SignalHud(); GhostHud();
            if(!race.LapValid && race.FlyingLap && !race.PitRequested)
            {
                Glass(cx-109,108,218,32);
                Label("Lap invalid  ·  Track limits",cx,124,14,CoastColor,bold,.5f);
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
            ActionPlate(start,112,"Pause   Esc",()=>PauseRace(true));
            ActionPlate(start+117,124,"Pit wall   E",TogglePitPanel);
            ActionPlate(start+246,125,crashTitle,()=>{PauseRace(true);AskCrash();},crashHint);
        }
        if (racePaused)
        {
            if(pitPanel) { PitWallPanel(); return; }
            targets.Clear();
            if(confirmCrash) { CrashPrompt(); return; }
            Box(new Rect2(Vector2.Zero,Size),new Color("080b11b5"));
            var b=new Rect2(Size/2-new Vector2(247,221),new(494,442));
            FloatBox(b,16); Box(b,Panel,16);
            MenuNavigation();
            Center("Hotlap paused",new Rect2(b.Position,new(494,71)),23,Text,bold);
            Label(usingPad?"Left stick   Steer       LT   Brake       RT   Accelerate":
                "Arrows or WASD to drive     ·     Down or Space to brake",cx,b.Position.Y+80,14,Dim,medium,.5f);
            Label(usingPad?$"{padButtons[3]}   Driver       {padButtons[0]}   Camera       {padButtons[1]}   Pit request":
                "Tab   Driver       C   Camera       V   Filter       H   HUD",cx,b.Position.Y+106,14,Dim,medium,.5f);
            Label(usingPad?"D-pad   Move       A   Select       B   Back":
                "P   Box this lap       F   Speed       B   Line       M   Sound",cx,b.Position.Y+132,14,Dim,medium,.5f);
            Button(new Rect2(cx-210,b.Position.Y+166,204,50),"Resume",()=>PauseRace(false),"play",true,padDefault:true);
            Button(new Rect2(cx+6,b.Position.Y+166,204,50),"Pit wall    E",practice==null?TogglePitPanel:null);
            Button(new Rect2(cx-210,b.Position.Y+230,204,48),"Return to pit box",practice==null?()=>{RecoverCar();PauseRace(false);}:null);
            var crashButton=new Rect2(cx+6,b.Position.Y+230,204,48);
            string hint=CanStageCrash?crashHint:practice!=null?"Forced crashes are unavailable in practice.":
                race.StagingCrash?"A crash is already in progress.":"Finish recovery before forcing a crash.";
            Button(crashButton,crashTitle,CanStageCrash?AskCrash:null,hint:hint);
            bool overCrash=Hot(crashButton);
            Label(overCrash?hint:comparison!=null?"1–4  AI pace     J  Compare lines     F11  Full screen     F8  Mark":
                "1–4   AI pace        F11   Full screen        F8   Mark",cx,b.Position.Y+416,13,overCrash?Text:Dim,medium,.5f);
            Button(new Rect2(cx-210,b.Position.Y+292,204,48),"Exit to editor",EndSession);
            Button(new Rect2(cx+6,b.Position.Y+292,204,48),"Exit game",RequestExit,"power");
            IconButton(new(cx-222,b.Position.Y+16,40,40),"settings",GraphicsOptions,"Graphics  ·  F10");
            IconButton(new(cx+182,b.Position.Y+16,40,40),DisplayIcon,ToggleFullScreen,DisplayHint);
            Button(new(cx-210,b.Position.Y+354,129,40),"Flag guide   F7",()=>Desk(1),"flag");
            Button(new(cx-74,b.Position.Y+354,154,40),"Log   F9",()=>Desk(0),"log");
            Button(new(cx+87,b.Position.Y+354,123,40),"Mix   F6",ToggleMix,"sound");
        }
        var hovered=Hit(pointer);
        if (!racePaused && hovered is { Hint.Length: >0 } tip && still>=.48 && controlsTime>.38f)
        {
            float width=Measure(tip.Hint,13)+24;
            // Keep the action hint beside the row, clear of the start lights below.
            var bounds=tip.Area.Position.Y==actionY
                ? new Rect2(tip.Area.End.X+8,actionY,width,32)
                : new Rect2(Math.Clamp(pointer.X-width*.5f,6,w-width-6),pointer.Y<80?69:h-208,width,29);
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
            DrawColoredPolygon(new Vector2[]{new(a.X+4,a.Y),new(b.X,a.Y),new(b.X,b.Y-4),new(b.X-4,b.Y),
                new(a.X,b.Y),new(a.X,a.Y+4)},fill);
            if(active || over) Line(a.X+2,b.Y-1,b.X-3,b.Y-1,Fade(Accent),2);
            if (icon!="") Icon(icon,title==""?center:new(a.X+19,center.Y),Fade(White),18);
            if(title!="") Label(title,center.X+(icon==""?0:11),center.Y,13,Fade(White),bold,.5f);
            Register(area,action,hint);
        }
        const float y=22;
        float x=w/2-214;
        for(int i=0;i<4;i++)
        {
            int n=i;
            int width=i switch {0=>70,1=>97,2=>72,_=>49};
            ControlPlate(new(x,y,width,35),CameraNames[i],()=>CameraMode((Chase)n),
                i==3?"Trackside director  ·  C":"Switch camera  ·  C",active:(int)angle==i);
            x+=width+3;
        }
        ControlPlate(new(x+7,y,119,35),BroadcastNames[broadcast],NextBroadcast,"Cycle camera filters  ·  V","palette");
        ControlPlate(new(w-191,y,37,35),"",ToggleHud,"Toggle timing and dash  ·  H","eye",hudHidden);
        ControlPlate(new(w-148,y,37,35),"",SoundToggle,"Toggle sound  ·  M",muted?"mute":"sound");
        ControlPlate(new(w-105,y,37,35),"",()=>PauseRace(true),"Pause  ·  Esc","pause");
        ControlPlate(new(w-62,y,38,35),"",GoHome,"Return to start screen","close");
        ControlPlate(new(w-276,y,37,35),"",()=>Desk(1),"Marshal flags  ·  F7","flag");
        ControlPlate(new(w-234,y,37,35),"",()=>Desk(0),"Session log  ·  F9","log");
        float top=h-163;
        ControlPlate(new(24,top,116,34),race.AutoDrive?"Take over":"AI drive",SwitchDriver,"Switch driver  ·  Tab");
        if(race.AutoDrive) ControlPlate(new(146,top,96,34),multiplier+"×",FastForward,"Simulation speed  ·  F","next");
        ControlPlate(new(w-232,top,104,34),race.PitRequested?"Pit call":"Box this lap",race.PitRequested?null:Box,"Pit service  ·  P",active:race.PitRequested);
        ControlPlate(new(w-122,top,98,34),CurrentGuide?"Hide line":"Show line",ToggleGuide,
            comparison==null?"Racing line  ·  B":"B   Racing line     J   Compare this run");
        if (CanGiveOrder)
        {
            float px=w/2-242;
            void OrderButton(float width,PaceOrder command,string title,string hint)
            {
                ControlPlate(new(px,h-177,width,34),title,()=>GiveOrder(command),hint,active:race.Order==command);
                px+=width+4;
            }
            OrderButton(102,PaceOrder.Plan,"1   Run plan","Pit wall  ·  Return to the garage run plan");
            OrderButton(113,PaceOrder.Conserve,"2   Conserve","Ease off and look after the tyres");
            OrderButton(130,PaceOrder.Push,"3   Push harder","Use more grip now. The driver may miss an apex.");
            OrderButton(127,PaceOrder.Qualifying,"4   Qualifying","Attack at qualifying pace. The next complete lap counts.");
        }
        if (!race.PitRequested && race.SectorStatus!=SplitStatus.Empty)
            ControlPlate(new(252,top,115,34),race.FinishRequested?"Final lap":"Finish lap",
                race.FinishRequested?null:FinishThisLap,"Finish at the next crossing  ·  X","flag",race.FinishRequested);
    }
}
