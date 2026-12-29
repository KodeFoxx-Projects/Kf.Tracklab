using Godot;
using System;

namespace TrackLab;

public partial class Studio
{
    static readonly string[] AxisNames=["Steering","LT   Brake","RT   Throttle"];
    static readonly string[] TuneNames=["Dead zone","Full input at","Response curve"];
    static readonly float[] TuneMin=[0,.55f,.5f],TuneMax=[.45f,1,2];
    static readonly float[] ResponsePresets=[.8f,1,1.5f];
    bool padBindings,padTesting,returnToDrivingControls;
    JoyButton testedButton=JoyButton.Invalid;
    int tuneAxis,tuneDrag=-1;
    Rect2 tuneRail;
    int driftAxis=-1;
    float driftPeak,driftElapsed;
    int SuggestedDeadZone => (int)MathF.Ceiling(driftPeak*100)+1;

    string DriftHelp => driftAxis<0
        ? "Measure drift checks for unwanted input. Release the control for 2 seconds, then review the suggestion."
        : driftElapsed<2
            ? "Keep the control at rest. Select again to cancel. Your current dead zone stays in place."
            : $"Peak drift {Number(driftPeak*100,"0.###")}%. Rounded up plus 1 point for safety. Apply to ignore the first {SuggestedDeadZone}% of travel.";

    void CheckDrift()
    {
        if(driftAxis==tuneAxis && driftElapsed>=2)
        {
            SetTune(tuneAxis,0,SuggestedDeadZone*.01f);
            driftAxis=-1;
            return;
        }
        driftAxis=driftAxis>=0?-1:tuneAxis;
        driftPeak=driftElapsed=0;
        QueueRedraw();
    }

    void SampleDrift(float input,float dt)
    {
        if(driftAxis<0 || driftElapsed>=2) return;
        driftElapsed=Math.Min(2,driftElapsed+Math.Min(.1f,dt));
        driftPeak=Math.Max(driftPeak,Math.Abs(input));
        if(driftPeak>.15f)
        {
            driftAxis=-1;
            Notify("Too much movement. Release the controls and measure again.");
        }
        QueueRedraw();
    }

    void ClearPadTest()
    {
        FinishTune();
        assistOptions=false;
        driftAxis=-1;
        padTesting=false;
        testedButton=JoyButton.Invalid;
    }

    void ControllerOptions()
    {
        ClearPadTest();
        controllerOpen=!controllerOpen;
        if(!controllerOpen && returnToDrivingControls) Open(Dialog.None);
        returnToDrivingControls=false;
        padBindings=false;
        tuneAxis=0;
        bindAction=-1;
        calibrating=padArmed=false;
        toastTime=0;
        targets.Clear();
        QueueRedraw();
    }

    static string PadButtonName(JoyButton key)=>key switch
    {
        JoyButton.Back=>"View / Back",JoyButton.Start=>"Menu / Start",
        JoyButton.LeftShoulder=>"LB",JoyButton.RightShoulder=>"RB",
        JoyButton.LeftStick=>"Left stick press",JoyButton.RightStick=>"Right stick press",
        JoyButton.DpadLeft=>"D-pad left",JoyButton.DpadRight=>"D-pad right",
        JoyButton.DpadUp=>"D-pad up",JoyButton.DpadDown=>"D-pad down",
        _=>key.ToString()
    };

    void DrivingControls(float x,float y,float right)
    {
        Label("DRIVING CONTROLS",x,y+94,13,High,bold);
        Toggle(right-428,y+94,220,"Reduce onboard motion",reduceOnboardMotion,()=>{
            reduceOnboardMotion=!reduceOnboardMotion;
            if(angle==Chase.Onboard && !inRecovery) FollowCar(0);
            SavePreferences();
        });
        Button(new(right-190,y+75,190,38),"Controller setup",()=>{
            Open(Dialog.Graphics);
            ControllerOptions();
            returnToDrivingControls=true;
        },padDefault:pauseHelp);
        float width=right-x;
        void Row(int index,string action,string control,string key)
        {
            bool header=index==0;
            float cy=y+135+index*24;
            if(index%2==1) Box(new(x,cy-12,width,24),Dark,4);
            Label(action,x+10,cy,header?12:15,header?Dim:Text,bold,0,width*.35f-16);
            Label(control,x+width*.35f,cy,header?12:15,header?Dim:Text,bold,0,width*.36f-6);
            Label(key,x+width*.71f,cy,header?12:15,header?Dim:Text,medium,0,width*.29f-10);
        }
        Row(0,"ACTION",selectedPad>=0?"CONTROLLER":"CONTROLLER OFFLINE","KEYBOARD");
        Row(1,"Steer","Left stick","← / →   or   A / D");
        Row(2,"Accelerate","RT","↑   or   W");
        Row(3,"Brake","LT","↓   or   S   or   Space");
        Row(4,practice==null?"AI / manual":"Switch and retry",PadButtonName(padButtons[3]),"Tab");
        Row(5,"Camera",PadButtonName(padButtons[0]),"C");
        if(practice==null) Row(6,"Pit request",PadButtonName(padButtons[1]),"P");
        else Row(6,"Retry drill","—","R");
        Row(7,"Pause",PadButtonName(padButtons[2]),practice==null?"Esc":"—");
        if(practice==null)
        {
            Row(8,"Toggle ghost",PadButtonName(padButtons[4]),"G");
            Row(9,"Call flatbed…",PadButtonName(padButtons[5]),"T");
        }
        Line(x,y+369,right,y+369,Divider);
        void Hint(int row,string message)=>Label(message,x+10,y+391+row*27,14,Dim,medium,0,width-20);
        Hint(0,"Controller     D-pad   Move     A   Select     B   "+(pauseHelp?"Back to timing":"Resume"));
        if(practice==null)
        {
            Hint(1,sessionMap==null?"Enable recording in Run history for lap traces and corner review.":
                "Timing     LB / RB or ← / →   Previous / next turn     Right stick   Scrub telemetry");
            Hint(2,"Keyboard     H   HUD     J   Compare lines     B   Racing line     V   Filter");
            Hint(3,"E   Pit wall     F   Speed     1–4   AI pace     F6   Mix     F7   Flags     F8   Mark     F9   Log");
            Hint(4,keyboardFocus?"Tab   Next     Shift + Tab   Previous     Enter   Select     Esc   Back to timing":
                "M   Sound     F10   Settings     F11   Full screen     Esc   Resume");
        }
        else
        {
            Hint(1,"V   Filter     M   Sound     Esc   Return to designer while driving");
            Hint(2,"Full lap comparisons are available in Hotlap.");
        }
    }

    void PadButtonTest(JoyButton code)
    {
        testedButton=code;
        if(code==JoyButton.B) padTesting=false;
    }

    void ResetTriggerRange()
    {
        triggerRest=Vector2.Zero;
        triggerFull=Vector2.One;
        padArmed=false;
        waitForNeutral=view==View.Race;
        SaveController();
        QueueRedraw();
    }

    void FinishTune()
    {
        if(tuneDrag<0) return;
        int option=tuneDrag;
        tuneDrag=-1;
        SetTune(tuneAxis,option,TuneValue(tuneAxis,option));
    }

    void TuneAtPointer()
    {
        float fraction=Math.Clamp((pointer.X-tuneRail.Position.X)/tuneRail.Size.X,0,1);
        float step=tuneDrag==2?.05f:.01f;
        float value=MathF.Round(float.Lerp(TuneMin[tuneDrag],TuneMax[tuneDrag],fraction)/step)*step;
        SetTune(tuneAxis,tuneDrag,value,false);
        QueueRedraw();
    }

    void SelectTuneAxis(int axis)
    {
        FinishTune();
        driftAxis=-1;
        tuneAxis=axis;
        QueueRedraw();
    }

    // Dragging updates the live meters continuously. Write the profile once
    // on release, even if the pointer has left the slider.
    bool TuneDrag(InputEvent e)
    {
        if(tuneDrag<0) return false;
        if(e is InputEventMouseMotion motion)
        {
            pointer=motion.Position;
            TuneAtPointer();
        }
        else if(e is InputEventMouseButton {ButtonIndex:MouseButton.Left,Pressed:false} release)
        {
            pointer=release.Position;
            TuneAtPointer();
            FinishTune();
        }
        return true;
    }

    void ControllerPanel()
    {
        var size=new Vector2(876,596);
        var panel=new Rect2((Size-size)/2,size);
        Register(panel);
        FloatBox(panel,15); Box(panel,Panel,15);
        float x=panel.Position.X+28,y=panel.Position.Y,r=panel.End.X-28;
        Label("Controller",x,y+40,26,Text,bold);
        Choice(new(x+208,y+19,455,42),["Test & tune","Buttons","Driving aids"],assistOptions?2:padBindings?1:0,i=>{
            ClearPadTest();
            padBindings=i==1;
            assistOptions=i==2;
            calibrating=false;
            bindAction=-1;
            targets.Clear();
            QueueRedraw();
        });
        IconButton(new(r-32,y+21,38,38),"close",ControllerOptions,returnToDrivingControls?
            "Back to driving controls  ·  Esc":"Back to settings  ·  Esc");
        if(assistOptions)
        {
            DrawDrivingAids(x,y,r);
            Button(new(r-119,y+530,119,42),"Done",ControllerOptions,primary:true);
            return;
        }
        var pads=Input.GetConnectedJoypads();
        bool connected=selectedPad>=0;
        bool fixture=isolated && testPadInput.HasValue;
        bool mapped=fixture || connected && Input.IsJoyKnown(selectedPad);
        string name=fixture?"Test controller   ·   Simulated axes":connected?$"Pad {pads.IndexOf(selectedPad)+1}   ·   {Input.GetJoyName(selectedPad)}":
            padSlot<0?"Keyboard only":pads.Count>0?"Waiting for your pad   ·   Select another with the arrows":
            OS.HasFeature("macos")?"Pair an Xbox pad in System Settings → Bluetooth":"Connect a controller to tune its inputs";
        Box(new(x,y+76,r-x,42),Ink,7);
        Label(name,x+52,y+97,15,Text,bold,0,r-x-294);
        bool custom=triggerRest!=Vector2.Zero || triggerFull!=Vector2.One;
        string status=!connected?"No input":calibrating?"Hold LT and RT fully down":!mapped?"Check device mapping":
            custom?$"LT {triggerRest.X*100:0}–{triggerFull.X*100:0}%    RT {triggerRest.Y*100:0}–{triggerFull.Y*100:0}%":"Standard mapping";
        Label(status,r-53,y+97,13,connected && !mapped?SlowColor:Dim,medium,1);
        IconButton(new(x+4,y+78,38,38),"back",pads.Count>0?()=>ChoosePad(-1):null,"Previous device");
        IconButton(new(r-42,y+78,38,38),"next",pads.Count>0?()=>ChoosePad(1):null,"Next device");
        var raw=fixture?testPadInput!.Value:connected?CalibratedValues(Input.GetJoyAxis(selectedPad,JoyAxis.LeftX),RawTriggers()):default;
        var output=PadValues(raw);
        for(int i=0;i<3;i++)
        {
            int axis=i;
            float left=x+i*278;
            var area=new Rect2(left,y+136,264,98);
            Color color=AxisColor(i);
            bool selected=!padBindings && tuneAxis==i;
            Box(area,selected?Hover:!padBindings && Hot(area)?Divider:Ink,8);
            if(selected) Box(new(left+10,y+136,244,3),color,1);
            Label(AxisNames[i],left+14,y+157,15,Text,bold);
            Label(connected?$"{output[i]*100:0}%":"—",left+249,y+158,20,color,bold,1);
            void Meter(float top,string title,float value,Color tint)
            {
                Label(title,left+14,top,12,Dim,medium);
                float start=left+72,span=135,zero=start+(axis==0?span*.5f:0);
                Box(new(start,top-3,span,6),Panel,3);
                float fill=value*span*(axis==0?.5f:1);
                if(Math.Abs(fill)>.01f) Box(new(zero+Math.Min(fill,0),top-3,Math.Abs(fill),6),tint,2);
                if(axis==0) Line(zero,top-6,zero,top+6,Dim);
                Label(connected?$"{value*100:0}":"—",left+249,top,12,tint,bold,1);
            }
            Meter(y+188,"Input",raw[i],Dim);
            Meter(y+212,"Output",output[i],color);
            if(!padBindings) Register(area,()=>SelectTuneAxis(axis),
                "Tune "+AxisNames[i],selected?PadFocus.Initial:PadFocus.Item);
        }
        if(padBindings) ButtonPage(x,y,r,connected);
        else TunePage(x,y,r,connected,raw[tuneAxis]);
        Button(new(r-119,y+530,119,42),"Done",ControllerOptions,primary:true);
    }

    static Color AxisColor(int axis)=>axis switch {0=>AiPaint,1=>SlowColor,_=>GoColor};

    void TunePage(float x,float y,float r,bool connected,float input)
    {
        Label(AxisNames[tuneAxis].ToUpperInvariant(),x,y+263,13,High,bold);
        Label(connected?"LB / RB   Change axis    ·    Auto-save on":"Choose an axis to preview",x+438,y+263,12,Dim,medium,1);
        for(int i=0;i<3;i++)
        {
            int option=i;
            float top=y+295+i*75;
            float value=TuneValue(tuneAxis,i);
            float step=i==2?.05f:.01f;
            string hint=i switch {
                0=>"Raise until drift stops. Lower for a quicker first response.",
                1=>"Lower if you cannot reach 100% output.",
                _=>"Below 1 feels quicker. Above 1 gives finer control near zero."
            };
            Label(TuneNames[i],x,top,15,Text,bold);
            Label(i==2?Number(value,"0.00"):$"{value*100:0}%",x+439,top,15,Text,bold,1);
            var rail=new Rect2(x+42,top+14,356,24);
            float start=rail.Position.X,mid=rail.GetCenter().Y;
            float fill=rail.Size.X*(value-TuneMin[i])/(TuneMax[i]-TuneMin[i]);
            Color tint=connected?AxisColor(tuneAxis):Dim;
            Box(new(start,mid-3,rail.Size.X,6),Hover,3);
            if(fill>0) Box(new(start,mid-3,fill,6),tint,3);
            Dot(new(start+fill,mid),7,tint);
            Dot(new(start+fill,mid),3,Ink);
            Register(rail,connected?()=>{driftAxis=-1;tuneRail=rail;tuneDrag=option;TuneAtPointer();}:null,hint);
            void Adjust(float delta) { driftAxis=-1;SetTune(tuneAxis,option,value+delta); }
            IconButton(new(x-4,top+9,34,34),"minus",connected?()=>Adjust(-step):null,"Decrease "+TuneNames[i]);
            IconButton(new(x+409,top+9,34,34),"plus",connected?()=>Adjust(step):null,"Increase "+TuneNames[i]);
            Label(hint,x,top+53,12,Dim,medium);
        }
        ResponsePlot(new(x+463,y+255,r-x-463,242),input,connected);
        if(connected && !calibrating) Label(DriftHelp,x,y+513,13,driftAxis<0?Dim:Text,medium,0,r-x);
        else Line(x,y+512,r,y+512,Divider);
        bool custom=triggerRest!=Vector2.Zero || triggerFull!=Vector2.One;
        Button(new(x,y+530,224,42),calibrating?"Hold LT + RT and confirm":"Release LT + RT to calibrate",
            connected && driftAxis<0?CalibratePad:null,primary:calibrating);
        Button(new(x+234,y+530,120,42),calibrating?"Cancel":"Reset range",
            connected && driftAxis<0 && (calibrating || custom)?()=>{
                if(calibrating) { calibrating=false;QueueRedraw(); }
                else ResetTriggerRange();
            }:null);
        string measure=driftAxis<0?"Measure drift   ·   2 s":driftElapsed<2?$"Hands off   ·   {2-driftElapsed:F1} s":
            $"Apply {SuggestedDeadZone}% dead zone";
        Button(new(x+364,y+530,192,42),measure,connected && !calibrating?CheckDrift:null,
            primary:driftAxis>=0 && driftElapsed>=2);
        Button(new(x+566,y+530,125,42),"Reset axis",connected && !calibrating?()=>{driftAxis=-1;ResetAxis(tuneAxis);}:null);
    }

    void ResponsePlot(Rect2 area,float input,bool connected)
    {
        Box(area,new Color("0d1320"),9);
        float x=area.Position.X+42,y=area.Position.Y+46,w=area.Size.X-64,h=area.Size.Y-(connected?121:92);
        bool preview=Hot(new(x,y,w,h)) && tuneDrag<0;
        float value=preview?Math.Clamp((pointer.X-x)/w,0,1):Math.Abs(input);
        Color tint=AxisColor(tuneAxis);
        float Shape(float u)=>ShapeInput(u,TuneValue(tuneAxis,0),TuneValue(tuneAxis,1),TuneValue(tuneAxis,2));
        Label(preview?"PREVIEW":connected?"LIVE RESPONSE":"RESPONSE",x-26,y-25,12,Soft,bold);
        Label(connected || preview?$"{value*100:0}% in   →   {Shape(value)*100:0}% out":"Hover to preview",
            x+w,y-25,14,tint,bold,1);
        for(int i=0;i<=4;i++)
        {
            float px=x+w*i/4,py=y+h-h*i/4;
            Line(px,y,px,y+h,GlassEdge);
            Line(x,py,x+w,py,GlassEdge);
            if(i%2==0) Label((25*i).ToString(),x-7,py,11,Soft,medium,1);
            Label($"{25*i}%",px,y+h+16,11,Soft,medium,.5f);
        }
        Line(x,y+h,x+w,y,new Color(Soft,.35f));
        for(int i=0;i<100;i++)
            Line(x+w*i/100,y+h*(1-Shape(i*.01f)),x+w*(i+1)/100,y+h*(1-Shape((i+1)*.01f)),tint,2);
        if(connected || preview)
        {
            var dot=new Vector2(x+w*value,y+h*(1-Shape(value)));
            Line(dot.X,y+h,dot.X,dot.Y,White);
            Dot(dot,6,White); Dot(dot,4,tint);
        }
        if(connected)
        {
            int current=Array.FindIndex(ResponsePresets,v=>Math.Abs(v-TuneValue(tuneAxis,2))<.001f);
            Choice(new(area.Position.X+12,area.End.Y-45,area.Size.X-24,36),["Quick","Linear","Smooth"],current,
                i=>SetTune(tuneAxis,2,ResponsePresets[i]));
        }
        else Label("Input travel   /   Output before driving assists",x+w*.5f,y+h+34,11,Soft,medium,.5f);
    }

    void ButtonPage(float x,float y,float r,bool connected)
    {
        Label("DRIVING BUTTONS",x,y+265,13,High,bold);
        Label("Select an action, then press a button to remap it.",x,y+290,14,Dim);
        for(int i=0;i<padButtons.Length;i++)
        {
            int k=i;
            float top=y+307+i*34;
            Label(PadActions[i],x,top+15,15,Text,bold);
            Button(new(x+160,top,270,30),bindAction==i?"Press a button…":PadButtonName(padButtons[i]),
                connected && !padTesting?()=>{bindAction=k;QueueRedraw();}:null,primary:bindAction==i);
        }
        float left=x+460;
        Box(new(left,y+254,r-left,243),Ink,9);
        Label("BUTTON TEST",left+20,y+278,13,High,bold);
        Label(testedButton==JoyButton.Invalid?"—":PadButtonName(testedButton),left+180,y+328,24,Text,bold,.5f);
        int action=Array.IndexOf(padButtons,testedButton);
        Label(action>=0?PadActions[action]:testedButton==JoyButton.Invalid?"Test without changing bindings":"No driving action",
            left+180,y+361,15,Dim,medium,.5f);
        Button(new(left+28,y+397,304,42),padTesting?"B   Stop testing":"Test buttons",connected?()=>{
            padTesting=!padTesting;bindAction=-1;testedButton=JoyButton.Invalid;QueueRedraw();
        }:null,primary:padTesting);
        Label(padTesting?"Press a button to see its action.":"B ends the test. Your bindings stay the same.",left+180,y+467,13,Dim,medium,.5f);
        Line(x,y+512,r,y+512,Divider);
        Button(new(x,y+530,170,42),"Reset buttons",!padTesting?()=>{
            DefaultButtons.CopyTo(padButtons,0);bindAction=-1;ClearPadTest();SaveController();QueueRedraw();
        }:null);
        Label("Shared across pads. Reusing a button swaps the two actions.",x+196,y+551,14,Dim);
    }
}
