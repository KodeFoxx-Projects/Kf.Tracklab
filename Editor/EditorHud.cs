using Godot;
using System;
using System.Globalization;
using System.Linq;
using V = System.Numerics.Vector2;

namespace TrackLab;

public partial class Studio
{
    bool drawingDialog;
    static string Number(float v,string format = "0.#") => v.ToString(format,CultureInfo.InvariantCulture);
    public override void _Draw()
    {
        var start=Time.GetTicksUsec();
        long bytes=measureLogDraw?GC.GetAllocatedBytesForCurrentThread():0;
        DrawInterface();
        if(libraryOpen && !confirmExit) DrawReplayLibrary();
        else if(bootStep==0 && loadingVenue==null && (playback==null || confirmExit)) DrawPadFocus();
        DrawLoadingFade();
        ulong duration=Time.GetTicksUsec()-start;
        if(libraryOpened!=0 && libraryDrawn==0 && dialog==Dialog.Library)
        {
            libraryDrawn=Time.GetTicksUsec();
            libraryUi=duration;
            if(DisplayServer.GetName()!="headless")
            {
                int opening=libraryOpens;
                ulong drawn=libraryDrawn;
                // FramePostDraw can arrive after the next process callback.
                // This is the engine boundary, not a physical display timestamp.
                RenderingServer.Singleton.Connect(RenderingServer.SignalName.FramePostDraw,
                    Callable.From(()=>playtest?.Write("library",FormattableString.Invariant(
                        $"open={opening} postDrawMs={(Time.GetTicksUsec()-drawn)*.001:F2}"))),
                    (uint)GodotObject.ConnectFlags.OneShot);
            }
        }
        frameTimings.Current.Ui+=duration;
        if(!measureLogDraw) return;
        logDrawBytes=GC.GetAllocatedBytesForCurrentThread()-bytes;
        logDrawUs=(long)duration;
    }

    void DrawInterface()
    {
        if(bootStep!=0) { DrawBootStep(); return; }
        if (layout == null) return;
        targets.Clear();
        if(confirmExit) { DrawExitPrompt(); return; }
        if(sceneLab!=null) { DrawSceneLab(sceneLab); return; }
        if(playback is {} player) { DrawDirectorReplay(player); return; }
        if(loadingVenue!=null) { DrawVenueLoad(); return; }
        if(circuitFlyover) { DrawCircuitFlyover(); return; }
        if(showingLineup) return;
        if(tvInteractive) { DrawTVPass(); return; }
        if(benchmarking) { DrawBenchmark(); return; }
        if(dialog==Dialog.Graphics)
        {
            if(mixOpen) { DrawMix(); return; }
            Box(new Rect2(Vector2.Zero,Size),new Color("080b11b5"));
            Register(new Rect2(Vector2.Zero,Size),controllerOpen?ControllerOptions:GraphicsOptions);
            drawingDialog=true;
            if (controllerOpen) ControllerPanel();
            else GraphicsPanel();
            MenuNavigation();
            if (toastTime>0) Banner(toast,Text);
            drawingDialog=false;
            MouseDefaultCursorShape=Hit(pointer)?.Click!=null?CursorShape.PointingHand:CursorShape.Arrow;
            return;
        }
        if(view==View.Race) { RaceHud(); DrawDesk(); if (toastTime>0) Banner(toast,Text); DrawMix(); return; }
        if (home) DrawWelcome();
        else
        {
            if (Plan)
            {
                if(mode==Mode.Sculpt) DrawBrush();
                DrawReference();
                DrawMap();
                DrawLakeCrossingPreview();
                SectorPins();
                if (mode==Mode.Props) DrawPropMarkers();
                else if (mode is not (Mode.Align or Mode.Calibrate)) DrawDesignGuides();
                if(profile) DrawElevation();
            }
            if (view == View.Lap) DrawPlayback();
            else DrawTools();
            if (Plan) Inspector();
            TopBar();
            StatusBar();
        }
        if (dialog != Dialog.None)
        {
            targets.Clear();
            drawingDialog = true;
            DrawDialog();
            if(dialog is not (Dialog.Setup or Dialog.Telemetry or Dialog.ObjectTools)) MenuNavigation();
            drawingDialog = false;
        }
        DrawDesk();
        var hover = Hit(pointer);
        MouseDefaultCursorShape = drag is Drag.Graph or Drag.Elevation ? CursorShape.Move :
            hover?.Click != null ? CursorShape.PointingHand :
            hover != null || home || dialog != Dialog.None || view == View.Lap ? CursorShape.Arrow :
            drag == Drag.Pan || drag == Drag.Orbit || mode == Mode.Pan || view == View.Orbit ? CursorShape.Move :
            mode == Mode.Edit && drag==Drag.None && Handle(pointer)<0 ? CursorShape.Arrow : CursorShape.Cross;
        if (!usingPad && !keyboardFocus && hover is { Hint.Length: >0 } tip && still>=.48 && drag==Drag.None)
        {
            float w = Math.Min(Size.X-8,Measure(tip.Hint,13)+24);
            var r = new Rect2(Math.Clamp(pointer.X+14,4,Size.X-w-4),pointer.Y>Size.Y-70 ? pointer.Y-44:pointer.Y+22,w,32);
            FloatBox(r,6);
            Label(tip.Hint,r.GetCenter().X,r.GetCenter().Y,13,Text,medium,.5f,w-24);
        }
        if (toastTime > 0) Banner(toast,Text);
        else if (!home && dialog==Dialog.None && Plan)
        {
            if (drag == Drag.Chicane) ChicaneReadout();
            else if (layout.Conflict is { } problem) ConflictBanner(problem);
            else if (mode == Mode.Chicane) Banner("Drag sideways from a straight to shape a chicane",High);
            else if (mode == Mode.Draw && !track.Closed)
                Banner(TerrainPrompt(),High);
            else if (mode == Mode.Pit) Banner("Choose the start and pit straight",High);
            else if (mode == Mode.Kerbs) Banner("Click a road edge to place kerbs",Accent);
        }
        DrawMix();
    }
    Rect2 LiveNoticeArea(float width)
    {
        // Stay below the action row, pit lights and track-limit warning.
        // Practice moves the radio to the top of the screen.
        float right=deskOpen?DeskArea.Position.X-12:Size.X-336;
        width=Math.Min(width,right-336);
        float x=Math.Min((Size.X-width)/2,right-width);
        return new(x,practice==null?164:210,width,38);
    }

    void Banner(string message,Color color)
    {
        float w=Math.Min(Size.X-16,Measure(message,14,bold)+36);
        bool above=dialog is Dialog.Graphics or Dialog.Setup or Dialog.Tyres or Dialog.Telemetry ||
            view==View.Race && racePaused;
        float x=dialog==Dialog.None && !above?MapCentre.X:Size.X/2;
        // Keep disconnect and setup notices clear of voice selectors,
        // telemetry tabs and the paused session heading.
        Rect2 r = view==View.Race && !above?LiveNoticeArea(w):
            new(Math.Clamp(x-w/2,8,Size.X-w-8),above?8:Header+20,w,38);
        FloatBox(r);
        Center(r.Size.X<w?FitLabel(message,bold,14,r.Size.X-24):message,r,14,color,bold);
    }

    void TopBar()
    {
        float w=Size.X;
        Box(new Rect2(0,0,w,Header),Ink);
        Line(0,Header,w,Header,Divider);
        Icon("mark",new(39,showFps?37:34),Accent,showFps?32:36);
        Label("TRACKLAB",63,32,28,Text,display);
        Register(new Rect2(15,9,153,49),()=>Welcome(),"Start screen");
        Line(181,19,181,49,Divider);
        var library = new Rect2(196,13,252,42);
        if (Hot(library)) Box(library,Hover,7);
        Icon("open",new(216,34),Dim,20);
        float badge=TrackBadge(237,34);
        Label(track.DisplayTitle,237+badge,34,16,Text,bold,0,180-badge);
        Icon("chevron",new(Math.Min(424,251+badge+Measure(track.DisplayTitle,16,bold)),34),Dim,16);
        Register(library,()=>Open(Dialog.Library),"Open the circuit library");
        float center=w/2-52;
        Box(new Rect2(center-117,12,346,44),Dark,10);
        void ViewButton(View item,float x,string icon,string label)
        {
            Rect2 r=new(x,16,112,36);
            if (view==item || Hot(r)) Box(r,view==item?Hover:Panel,7);
            Color fg=view==item?Text:Dim;
            Icon(icon,new(x+21,34),view==item?High:Dim,18);
            Label(label,x+38,34,14,fg,bold);
            Register(r,item==View.Race?PrepareRace:()=>SetView(item),item==View.Race?"Hotlap setup  ·  F5":"Switch view  ·  Tab");
        }
        ViewButton(View.Plan,center-113,"plan","Design");
        ViewButton(View.Orbit,center+1,"cube","3D view");
        ViewButton(View.Race,center+115,"flag","Hotlap");
        Box(new Rect2(0,0,w,3),Accent);
        IconButton(new(w-326,15,38,38),"undo",history.CanUndo ? ()=>Undo():null,"Undo  ·  Ctrl / Cmd + Z");
        IconButton(new(w-284,15,38,38),"redo",history.CanRedo ? ()=>Undo(true):null,"Redo  ·  Ctrl / Cmd + Shift + Z");
        Line(w-231,20,w-231,48,Divider);
        Button(new(w-215,15,88,38),"New",BlankCircuit,"plus",false,"Start a blank circuit",true);
        Button(new(w-114,15,94,38),"Save",()=>Open(Dialog.Save),"save",true,"Save a copy to the library");
    }
    void StatusBar()
    {
        float y=Size.Y-Footer;
        Box(new Rect2(0,y,Size.X,Footer),Ink);
        Line(0,y,Size.X,y,Divider);
        float x=21;
        void Tip(string key,string action)
        {
            float w=Measure(key,12,bold)+14;
            if (x+w+Measure(action,13)+12>Size.X-648) return;
            Box(new Rect2(x,y+8,w,22),Hover,5);
            Label(key,x+w/2,y+19,12,Text,bold,.5f);
            x+=w+8;
            Label(action,x,y+19,13,Dim);
            x+=Measure(action,13)+22;
        }
        if (view==View.Lap) { Tip("Space","Play / pause"); Tip("Esc","Exit preview"); }
        else if (Plan && drag is Drag.Graph or Drag.Elevation)
        {
            Tip("Shift","Fine control");
            Tip("Esc","Cancel");
            if (Selected && x<Size.X-685) Label(PointReadout(selected),x,y+19,13,Text,medium,0,Size.X-x-660);
        }
        else if (Plan && mode==Mode.Chicane) { Tip("Drag","Add chicane"); Tip("Esc","Cancel"); }
        else if (Plan && profile && track.Points.Count>0)
        {
            Tip("Drag dot","Change height");
            Tip("← →","Select point");
            Tip("↑ ↓","Adjust 0.5 m");
            Tip("Shift","Fine control");
            Tip("E","Hide profile");
        }
        else
        {
            if (view==View.Orbit) Tip("Drag","Orbit");
            else if (mode==Mode.Draw) { Tip("Click",track.Closed?"Insert corner":"Place point"); if (!track.Closed) Tip("Enter","Close circuit"); }
            else if (mode==Mode.Sculpt) { Tip("Click","Shape land"); }
            else if (mode==Mode.Kerbs) { Tip("Click","Add / remove"); Tip("Shift + click","Restore auto"); }
            else if (mode==Mode.Pit) Tip("Click","Place pit lane");
            else if (mode==Mode.Pan) Tip("Drag","Move map");
            else { Tip("Drag","Move corner"); Tip("Double-click","Add point"); }
            Tip("Right-drag","Pan");
            Tip("Scroll","Zoom");
            if (Plan && mode!=Mode.Edit) Tip("Esc","Select tool");
        }
        DrawNavigation();
        IconButton(new(Size.X-454,y+3,34,32),DisplayIcon,ToggleFullScreen,DisplayHint);
        IconButton(new(Size.X-414,y+3,34,32),"sound",ToggleMix,"Mix desk  ·  F6");
        IconButton(new(Size.X-374,y+3,34,32),"settings",GraphicsOptions,"Settings  ·  F10");
        Button(new(Size.X-334,y+3,78,32),"Log F9",()=>Desk(0),"log",bare:true);
        Button(new(Size.X-252,y+3,87,32),"Theme",()=>Open(Dialog.Themes),"palette",bare:true);
        if (saveFailed) Label("Autosave failed",Size.X-66,y+19,13,Warning,bold,1);
        else
        {
            string status=saveDelay>=0 || sessionSave!=null || draggingChanged ? "Saving…" : "Autosave on";
            Icon("check",new(Size.X-81-Measure(status,13),y+19),Accent,16);
            Label(status,Size.X-66,y+19,13,Dim,null,1);
        }
        IconButton(new(Size.X-48,y+3,32,32),"help",()=>Open(Dialog.Help),"Controls and shortcuts");
    }
    void DrawTools()
    {
        if (Plan)
        {
            const int stride=40;
            FloatBox(new Rect2(20,Header+20,54,461));
            void Tool(int i,Mode m,string icon,string hint)
            {
                IconButton(new(27,Header+27+i*stride,40,38),icon,()=>SetMode(m),hint,m==mode,true);
            }
            Tool(0,Mode.Edit,"select","Select and move  ·  V");
            Tool(1,Mode.Draw,"draw","Draw or insert points  ·  D");
            Tool(2,Mode.Pan,"pan","Pan  ·  H");
            Tool(3,Mode.Kerbs,"kerb","Paint corner kerbs  ·  K");
            Tool(4,Mode.Pit,"pit","Set start and pit straight  ·  P");
            Tool(5,Mode.Chicane,"bend","Drag a chicane out of a straight  ·  C");
            Line(31,Header+270,63,Header+270,Divider);
            IconButton(new(27,Header+276,40,38),"grid",()=>grid=!grid,"Snap to 10 m grid  ·  G",grid);
            IconButton(new(27,Header+316,40,38),"eye",()=>hidePoints=!hidePoints,
                hidePoints?"Show control points  ·  I":"Hide control points  ·  I",hidePoints);
        }
        if (!Plan) FloatBox(new Rect2(20,Header+20,54,54));
        IconButton(new(27,Header+(Plan?356:27),40,38),"line",ToggleGuide,"Racing line, braking estimates and sectors  ·  B",showGuide,true);
        if (Plan) IconButton(new(27,Header+396,40,38),"forest",()=>{ bool on=!track.Forest; Change("Toggle forest",()=>track.Forest=on,$"forest={on}"); },"Forest scenery and guardrails",track.Forest,true);
        if (Plan) IconButton(new(27,Header+436,40,38),"height",ToggleElevation,"Edit elevation profile  ·  E",profile,true);
        float y=Size.Y-Footer-64;
        FloatBox(new Rect2(20,y,198,44));
        IconButton(new(24,y+4,36,36),"minus",()=>ZoomAt(.8f,MapCentre),"Zoom out");
        Label(Number(100*(Plan?zoom/fitScale:orbitScale/orbitFit),"0")+"%",94,y+22,14,Text,bold,.5f);
        IconButton(new(126,y+4,36,36),"plus",()=>ZoomAt(1.25f,MapCentre),"Zoom in");
        Line(169,y+10,169,y+34,Divider);
        IconButton(new(177,y+4,36,36),"fit",Fit,"Fit circuit  ·  F");
        if (Plan)
        {
            float unit=MathF.Pow(10,MathF.Floor(MathF.Log10(110/zoom)));
            float metres = unit * (unit*zoom<=22?5:unit*zoom<=55?2:1);
            float len=metres*zoom;
            float sx=242;
            DrawPolyline(new Vector2[]{new(sx,y+27),new(sx,y+32),new(sx+len,y+32),new(sx+len,y+27)},Ink,3,true);
            DrawPolyline(new Vector2[]{new(sx,y+27),new(sx,y+32),new(sx+len,y+32),new(sx+len,y+27)},Text,1.5f,true);
            string distance=Number(metres)+" m";
            Label(distance,sx+len/2+.5f,y+17,13,Ink,bold,.5f);
            Label(distance,sx+len/2,y+16,13,Text,bold,.5f);
        }
        if (!track.Closed && Plan)
        {
            Button(new(MapWidth-180,y,160,44),"Close circuit",track.Points.Count>=3?CloseLoop:null,"check",track.Points.Count>=3);
            return;
        }
        var preview=new Rect2(MapWidth-175,y,155,44);
        FloatBox(preview);
        if (Hot(preview)) Box(preview,Hover,10);
        Icon("play",preview.Position+new Vector2(26,22),Accent,18);
        Label("Preview lap",preview.Position.X+46,y+22,15,Text,bold);
        Register(preview,()=>SetView(View.Lap),"Follow the racing surface  ·  L");
        Button(new Rect2(MapWidth-318,y,132,44),"Hotlap",PrepareRace,"flag",true,"Start a hotlap  ·  F5");
    }

    void Inspector()
    {
        float x=MapWidth, l=x+22, r=Size.X-22, w=r-l, y=Header;
        Box(new Rect2(x,y,Dock,Size.Y-y),Panel);
        Line(x,y,x,Size.Y,Divider);
        void Rule(float at)=>Line(l,at,r,at,Divider);
        if (mode is Mode.Props or Mode.Align or Mode.Calibrate or Mode.Sculpt) { DrawMapPanel(l,y,w); return; }
        if(EditingRoad) { DrawRoadTools(l,y,w); return; }
        Button(new(l,y+17,w-160,36),"Map tools",()=>SetMode(Mode.Align),hint:"Trace a map or add objects  ·  M");
        Button(new(r-154,y+17,74,36),"Barriers",OpenBarriers,hint:"Inspect runoff and change barriers  ·  J / X");
        Button(new(r-74,y+17,74,36),"Surface",OpenPaving,hint:"Road finish and repairs  ·  S / D-pad down");
        bool closed=track.Closed;
        string badge=layout.Conflict!=null?"Check":closed?"Closed":"Open";
        Color state=layout.Conflict!=null?Warning:closed?High:Text;
        Box(new Rect2(l,y+68,w,90),Ink,9);
        Label("LENGTH",l+16,y+90,11,Dim,bold);
        Dot(new(l+77,y+90),3,state);
        Label(badge,l+86,y+90,12,state,bold);
        string length=Number(layout.Length/1000,"0.000");
        Label(length,l+15,y+126,36,Text,display);
        Label("km",l+21+Measure(length,36,display),y+132,14,Dim,bold);
        Line(l+145,y+85,l+145,y+141,Divider);
        Label("TURNS",l+164,y+90,11,Dim,bold);
        Label(layout.Corners.ToString(),l+163,y+126,36,Text,display);
        Slider(l,y+190,w,"Track width",track.Width,12,22,Drag.Width);
        Toggle(l,y+258,w-114,"Auto kerbs",track.AutoKerbs,()=>{ bool on=!track.AutoKerbs; Change("Toggle auto kerbs",()=>track.AutoKerbs=on,$"autoKerbs={on}"); });
        var paint=new Rect2(r-104,y+241,104,34);
        Box(paint,Hot(paint)?Hover:Ink,6);
        KerbSample(new(paint.Position+new Vector2(7,8),new(32,18)),KerbStyle.From(track),1);
        Label("Paint",r-55,y+258,13,Text,bold);
        Register(paint,OpenKerbPaint,"Kerb paint, emblem and circuit flag   ·   Shift + K   /   Y",pad:PadFocus.Item);
        Rule(y+284);
        Button(new(l,y+293,149,34),"Road & pit tools",ToggleRoadTools,hint:"Point width, banking and timing line  ·  R / RS");
        Label(layout.Pit.Length>0?Number(layout.Pit[^1].Distance,"0")+" m":"Pending",r,y+310,14,layout.Pit.Length>0?Dim:Warning,bold,1);

        float cy=y+333;
        {
            Label("Pit side",l,cy+17,14,Dim);
            Choice(new Rect2(r-148,cy,148,34),new[]{"Left","Right"},layout.PitSide<0?0:1,
                n=>{ int side=n==0?-1:1; Change("Set pit side",()=>{ track.PitSide=side; if(layout.PitSegment>=0) track.PitSegment=layout.PitSegment; },$"side={(side<0?"left":"right")}"); });
            string value=track.PitSegment<0?"Automatic":$"After {track.PitSegment+1:00}";
            Label("Start straight",l,cy+56,14,Dim);
            Rect2 select = new(r-126,cy+38,126,36);
            if (Hot(select)) Box(select,Hover,6);
            Label(value,r-24,cy+56,14,Text,bold,1);
            Icon(track.PitSegment<0?"draw":"close",new(r-9,cy+56),Dim,16);
            Register(select,()=>{ if(track.PitSegment<0) SetMode(Mode.Pit); else Change("Reset start straight",()=>track.PitSegment=-1); },
                track.PitSegment<0?"Choose a start straight":"Reset to longest straight");
            cy+=83;
        }
        Rule(cy);
        cy+=25;
        Icon("bend",new(l+10,cy),Selected?High:Dim,22);
        int turn=layout.TurnNumber(selected);
        bool drills=Selected && closed && turn>0 && layout.Conflict==null && layout.Pit.Length>1;
        Label(!Selected?"Point":drills?$"T{turn}":closed && turn>0?$"Turn {turn}":$"Point {selected+1}",l+26,cy,16,Text,bold);
        if (!Selected)
        {
            Label("Select a point on the circuit to",l,cy+42,14,Dim);
            Label("edit radius, height, bank and kerbs.",l,cy+61,14,Dim);
            return;
        }
        if(drills)
        {
            string hint="Practise the selected corner";
            var original=track.VenueId switch { Kyalami.Id=>kyalami,Suzuka.Id=>suzuka,_=>null };
            if(original!=null && track.PitSegment==original.PitSegment &&
                track.Points.SequenceEqual(original.Points) &&
                (original==suzuka?Suzuka.TurnName(turn):Kyalami.TurnName(turn)) is {} name)
                hint=$"Practise T{turn}  ·  {name}";
            Button(new(r-182,cy-16,72,32),"Practise",StartCornerPractice,hint:hint);
            Button(new(r-104,cy-16,66,32),"Lesson",StartGuidedCorner,hint:"Compare lines and drive a private drill  ·  U / A");
        }
        IconButton(new(r-30,cy-16,32,32),"trash",()=>Delete(selected),"Delete point  ·  Backspace");
        var k=track.Points[selected];
        float actual=layout.Radii[selected];
        Slider(l,cy+40,w,"Radius",k.Radius,12,300,Drag.Radius,actual+.1f<k.Radius && actual>0 ? actual : null);
        Slider(l,cy+94,w,"Elevation",k.Elevation,MinElevation,MaxElevation,Drag.Elevation);
        float bank=Geometry.BankingAt(layout,knotDistance[selected]);
        Slider(l,cy+148,w,"Banking",k.Banking,-Geometry.MaxBanking,Geometry.MaxBanking,Drag.Banking,
            Math.Abs(bank-k.Banking)>.06f?bank:null);
        Label("Kerbs",l,cy+204,14,Text);
        Choice(new Rect2(l,cy+216,w,32),new[]{"Auto","Off","Left","Right","Both"},(int)k.Kerb,
            n=>SetKerb(selected,(KerbMode)n));
    }

    void Toggle(float x,float y,float width,string title,bool on,Action click,bool strong=false)
    {
        var hit=new Rect2(x,y-18,width,36);
        Label(title,x,y,strong?17:15,Text,strong?bold:medium);
        Box(new Rect2(x+width-40,y-11,40,22),on?(Hot(hit)?Accent.Lerp(OnAccent,.15f):Accent):Hover,11);
        Dot(new(x+width-(on?11:29),y),8,on?OnAccent:Text);
        Register(hit,click,pad:PadFocus.Item);
    }
    void Slider(float x,float y,float width,string title,float value,float min,float max,Drag kind,float? actual=null)
    {
        Label(title,x,y,15,Text);
        bool elevation=kind==Drag.Elevation;
        bool banking=kind==Drag.Banking;
        string unit=banking?"°":" m";
        string number=Number(value,elevation?"0.0":"0.#")+unit;
        if (actual.HasValue) number+="  ·  fitted "+Number(actual.Value,"0.#")+unit;
        var label=new Rect2(x+width-Measure(number,13,bold)-20,y-14,Measure(number,13,bold)+20,28);
        if (elevation)
        {
            label=new Rect2(x+width-107,y-14,76,28);
            IconButton(new(x+width-138,y-14,28,28),"minus",()=>NudgeHeight(-1,Input.IsKeyPressed(Key.Shift)),
                "Lower by 0.5 m   ·   Shift for 0.1 m");
            IconButton(new(x+width-28,y-14,28,28),"plus",()=>NudgeHeight(1,Input.IsKeyPressed(Key.Shift)),
                "Raise by 0.5 m   ·   Shift for 0.1 m");
        }
        Box(label,Hover,6);
        Center(number,label,13,actual.HasValue?Warning:Text,bold);
        if(banking)
        {
            Register(label,()=>{ if(value!=0) Change("Reset banking",()=>track.Points[selected]=track.Points[selected] with { Banking=0 },$"point={selected+1}"); },
                "Reset banking to level");
            if(!actual.HasValue) Label(value==0?"Level":value<0?"Left":"Right",label.Position.X-8,y,13,Dim,medium,1);
        }
        float t=Math.Clamp((value-min)/(max-min),0,1);
        var rail=new Rect2(x,y+30,width,4);
        var hit=new Rect2(x-5,y+18,width+10,28);
        Box(rail,Divider,2);
        if(banking)
        {
            if(t!=.5f) Box(new Rect2(x+width*Math.Min(t,.5f),y+30,width*Math.Abs(t-.5f),4),Accent,2);
            Line(x+width*.5f,y+26,x+width*.5f,y+38,Text);
        }
        else if (t>0) Box(new Rect2(x,y+30,width*t,4),Accent,2);
        var thumb = new Vector2(x+width*t,y+32);
        Dot(thumb,9,Ink);
        Dot(thumb,drag==kind||Hot(hit)?8:7,Accent);
        Register(hit,()=>{ slider=rail; BeginDrag(kind); },banking?"Drag toward the inside of the turn   ·   Click degrees to reset":
            elevation?"Drag to adjust elevation   ·   Hold Shift for fine control":"");
    }
    void Choice(Rect2 area,string[] choices,int current,Action<int> change,bool focusCurrent=false)
    {
        Box(area,Ink,7);
        float w=(area.Size.X-6)/choices.Length;
        for(int i=0;i<choices.Length;i++)
        {
            int n=i;
            var b=new Rect2(area.Position+new Vector2(3+i*w,3),new(w,area.Size.Y-6));
            if (i==current || Hot(b)) Box(b,i==current?Divider:Hover,5);
            Center(choices[i],b,13,current==i?High:Dim,bold);
            Register(b,()=>{ if(n!=current) change(n); },pad:focusCurrent && i==current?PadFocus.Initial:PadFocus.Item);
        }
    }
}
