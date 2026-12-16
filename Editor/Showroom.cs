using Godot;
using System;

namespace TrackLab;
public partial class Studio
{
    static readonly string[][] ModelNames =
    {
        ["Vela F26", "Montier 79", "Aster X1"],
        ["Aldera GT", "Volante RS", "Mirage LM"],
        ["Kessel T8", "Ironvale RT", "Boreal HX"]
    };
    static readonly string[][] Bodies =
    {
        ["Modern single-seater", "Vintage single-seater", "Swept wings and nose"],
        ["GT coupé", "Widebody fastback", "Endurance prototype"],
        ["Cab-over", "Long-nose tractor", "High-roof cab"]
    };
    static readonly string[] Patterns = ["Twin stripe","Chevron","Diagonal","Apex fade","Checker","Lightning"];
    static readonly string[] Channels = ["Primary","Secondary","Detail"];
    static readonly string[] Swatches = ["131627","f6f7fb","c0c6d6","ff302e","ff8714","ffdc13","adff31","00a876","03e3ec","187bff","3c35b9","9751ff","ff61ae"];
    int ClassId=>(int)carClass;
    int Variant=>garage.Variant(ClassId);
    int Pattern=>garage.Pattern(ClassId);
    string CurrentModel=>ModelNames[ClassId][Variant];
    Color PaintAt(int channel) => new(garage.Colour(ClassId,channel));
    int channel;
    float showroomYaw, showroomPitch, hue, saturation, brightness;
    bool mixing;
    Rect2 hueRail, toneArea;
    void SaveGarage()
    {
        if(!garage.Save()) Notify("Could not save your garage");
    }
    bool inspectDriver;
    bool alternateDriverVoice, alternateEngineerVoice;
    static readonly string[] RadioNames=["John","Bryce","Cori","Kristin"];
    int DriverSpeaker=>TrackAudio.VoiceIndex(femaleDriver,alternateDriverVoice);
    int EngineerSpeaker=>TrackAudio.VoiceIndex(femaleEngineer,alternateEngineerVoice);
    void WarmRadio()=>sound.PrepareVoices(DriverSpeaker,EngineerSpeaker);

    void PickSpeaker(int index,bool driver)
    {
        bool female=index>=2, alternate=index%2==1;
        if(driver)
        {
            femaleDriver=female;
            alternateDriverVoice=alternate;
            previewCar!.SetDriver(femaleDriver);
            inspectDriver=true; showroomYaw=.34f; showroomPitch=carClass==CarClass.Formula?.42f:.11f; AimShowroom();
        }
        else
        {
            femaleEngineer=female;
            alternateEngineerVoice=alternate;
        }
        SavePreferences();
        if(muted || !teamVoice) return;
        WarmRadio();
        sound.Transmit(driver?"readback":"check",female,driver,alternate);
    }

    void ApplyPaint(RaceCar car)
    {
        car.SetLivery(Pattern,PaintAt(0),PaintAt(1),PaintAt(2));
        car.SetDriver(femaleDriver);
    }
    void AimShowroom()
    {
        var lens=showroom.GetCamera3D();
        bool truck=carClass==CarClass.Truck;
        var center=Vector3.Up*(truck?1.38f:carClass==CarClass.GT?.67f:.55f);
        var position=new Vector3(MathF.Sin(showroomYaw)*MathF.Cos(showroomPitch),MathF.Sin(showroomPitch),
            -MathF.Cos(showroomYaw)*MathF.Cos(showroomPitch));
        float longitudinal=Math.Abs(MathF.Cos(showroomYaw))*MathF.Sin(showroomPitch);
        float fit=truck?5.85f+.85f*longitudinal:3.85f+2.55f*longitudinal*longitudinal;
        if (inspectDriver && previewCar!=null)
        {
            center=previewCar.DriverHead-Vector3.Up*.1f;
            fit=truck?1.72f:1.28f;
        }
        lens.SetOrthogonal(fit,.1f,70);
        lens.LookAtFromPosition(center+position*11,center);
        showroom.RenderTargetUpdateMode=SubViewport.UpdateMode.Once;
    }
    void SyncPaint()
    {
        Color sample=PaintAt(channel);
        hue=sample.H; saturation=sample.S; brightness=sample.V;
    }
    void Repaint(bool save=true)
    {
        ApplyPaint(previewCar!);
        showroom.RenderTargetUpdateMode=SubViewport.UpdateMode.Once;
        if(save) { SyncPaint(); SaveGarage(); }
        QueueRedraw();
    }
    void UpdatePaint()
    {
        if (drag==Drag.PaintHue) hue=Math.Clamp((pointer.X-hueRail.Position.X)/hueRail.Size.X,0,.99999f);
        else
        {
            saturation=Math.Clamp((pointer.X-toneArea.Position.X)/toneArea.Size.X,0,1);
            brightness=1-Math.Clamp((pointer.Y-toneArea.Position.Y)/toneArea.Size.Y,0,1);
        }
        garage.Paint(ClassId,channel,Color.FromHsv(hue,saturation,brightness).ToHtml(false));
        Repaint(false);
    }
    void PaintMixer(float x,float y,float width)
    {
        Label(Channels[channel]+" colour",x,y+17,18,Text,bold);
        Label("#"+garage.Colour(ClassId,channel).ToUpperInvariant(),x+width-103,y+17,13,Dim,bold,1);
        Button(new(x+width-82,y,82,35),"Done",()=>mixing=false,primary:true);
        toneArea=new(x,y+51,width,125);
        hueRail=new(x,y+191,width,21);
        void Ramp(Rect2 rect,Color a,Color b,bool vertical=false)
        {
            var tl=rect.Position; var br=rect.End;
            DrawPolygon(new Vector2[]{tl,new(br.X,tl.Y),br,new(tl.X,br.Y)},
                vertical?new Color[]{a,a,b,b}:new Color[]{a,b,b,a});
        }
        Ramp(toneArea,Colors.White,Color.FromHsv(hue,1,1));
        Ramp(toneArea,new Color(Colors.Black,0),Colors.Black,true);
        for(int i=0;i<6;i++)
            Ramp(new(x+width*i/6,hueRail.Position.Y,width/6+.1f,21),Color.FromHsv(i/6f,1,1),Color.FromHsv((i+1)/6f,1,1));
        Vector2 dot=toneArea.Position+new Vector2(saturation,1-brightness)*toneArea.Size;
        DrawCircle(dot,8,Colors.Black,false,3,true); DrawCircle(dot,7,Colors.White,false,2,true);
        var handle=new Rect2(x+hue*width-4,hueRail.Position.Y-3,8,27);
        DrawRect(handle.Grow(1),Colors.Black,false,2); DrawRect(handle,Colors.White,false,2);
        Register(hueRail,()=>{drag=Drag.PaintHue;UpdatePaint();});
        Register(toneArea,()=>{drag=Drag.PaintTone;UpdatePaint();});
    }
    void LiveryEditor(float x,float y,float w)
    {
        Label("Livery",x,y+17,17,Text,bold);
        Button(new(x+w-111,y,117,34),"Reset colours",()=>{garage.Reset(ClassId);Repaint();},bare:true);
        for(int i=0;i<6;i++)
        {
            int n=i;
            var tab=new Rect2(x+(i%3)*(w+7)/3,y+44+(i/3)*44,(w-14)/3,37);
            if(i==Pattern) Box(tab.Grow(1.7f),High,8);
            Box(tab,Hot(tab)?Hover:Ink,7);
            float sx=tab.Position.X+13, sy=tab.Position.Y+10;
            for(int j=0;j<3;j++)
            {
                Color colour=new(garage.Colour(ClassId,Variant,i,j));
                DrawColoredPolygon(new Vector2[]{new(sx,sy),new(sx+7,sy),new(sx+2,sy+17),new(sx-5,sy+17)},colour);
                sx+=7;
            }
            Label(Patterns[i],tab.Position.X+41,tab.GetCenter().Y,13,i==Pattern?Text:Dim,bold);
            Register(tab,()=>{garage.SelectPattern(ClassId,n);Repaint();},pad:PadFocus.Item);
        }
        for(int i=0;i<3;i++)
        {
            int n=i;
            var area=new Rect2(x+(i%3)*(w+7)/3,y+139,(w-14)/3,38);
            if(channel==i || Hot(area)) Box(area,channel==i?Active:Hover,6);
            Dot(area.Position+new Vector2(18,19),11,Divider);
            Dot(area.Position+new Vector2(18,19),9,PaintAt(i));
            Label(Channels[i],area.Position.X+37,area.GetCenter().Y,13,channel==i?Text:Dim,bold);
            Register(area,()=>{channel=n;SyncPaint();}, "Choose which paint to change",PadFocus.Item);
        }
        float step=(w-77)/Swatches.Length;
        for(int i=0;i<Swatches.Length;i++)
        {
            string code=Swatches[i];
            var swatch=new Rect2(x+i*step,y+190,step,34);
            var p=swatch.GetCenter();
            bool active=code==garage.Colour(ClassId,channel);
            if (active || Hot(swatch)) DrawCircle(p,11,active?Text:Dim,false,1.5f,true);
            Dot(p,9,new Color(code));
            Register(swatch,()=>{garage.Paint(ClassId,channel,code); Repaint();},"#"+code.ToUpperInvariant(),PadFocus.Item);
        }
        Button(new(x+w-67,y+190,67,34),"Mix",()=>{mixing=!mixing;SyncPaint();},"palette",mixing,"Mix a custom colour");
    }
    void SessionSetup()
    {
        var size=new Vector2(1030,690);
        Rect2 body=new((Size-size)/2,size);
        Register(body);
        FloatBox(body,14); Box(body,Panel,14);
        float x=body.Position.X+30,y=body.Position.Y,r=body.End.X-30;
        Label("Hotlap",x,y+42,27,Text,bold);
        Label(track.Name+"    /    "+Number(layout.Length/1000,"0.000")+" km",x+123,y+45,16,Dim,medium,0,281);
        Label(femaleDriver?"Driver  /  Female":"Driver  /  Male",x+420,y+17,13,Dim,bold);
        Choice(new(x+418,y+29,244,36),RadioNames,DriverSpeaker,i=>PickSpeaker(i,true));
        Label(femaleEngineer?"Engineer  /  Female":"Engineer  /  Male",x+680,y+17,13,Dim,bold);
        Choice(new(x+678,y+29,248,36),RadioNames,EngineerSpeaker,i=>PickSpeaker(i,false));
        IconButton(new(r-28,y+23,36,36),"close",()=>Open(Dialog.None),"Close  ·  Esc");
        Line(x,y+73,r,y+73,Divider);
        const float left=548;
        Choice(new Rect2(x,y+96,left,42),CarNames,ClassId,i=>ShowCar((CarClass)i));
        var stage=new Rect2(x,y+151,left,311);
        Box(stage,Ink,10);
        DrawTextureRect(showroom.GetTexture(),new Rect2(x,y+174,left,281),false);
        if(inspectDriver)
        {
            Box(new(x,y+160,left,49),new Color(Ink,.89f));
            Box(new(x+4,y+420,128,34),new Color(Ink,.86f),6);
        }
        Box(new Rect2(x,y+173,5,30),Accent,2);
        Label(CurrentModel.ToUpperInvariant(),x+19,y+186,32,Text,display);
        Label(Bodies[ClassId][Variant],stage.End.X-16,y+188,14,Dim,medium,1);
        Register(stage,()=>drag=Drag.Turntable);
        Label(usingPad?"Right stick   Rotate":"Drag to rotate",x+17,y+439,13,Dim);
        Button(new(stage.End.X-173,y+421,120,33),inspectDriver?"Show car":"See driver",()=>{
            inspectDriver=!inspectDriver;
            showroomYaw=inspectDriver?.34f:.85f;
            showroomPitch=inspectDriver?(carClass==CarClass.Formula?.42f:.11f):.40f; AimShowroom();
        },"eye");
        IconButton(new(stage.End.X-46,y+421,36,34),"fit",()=>{inspectDriver=false;showroomYaw=.85f;showroomPitch=.40f;AimShowroom();},"Reset camera");
        Label("Model",x,y+490,16,Text,bold);
        Label("Same performance within class",x+left,y+490,13,Dim,medium,1);
        Choice(new Rect2(x,y+511,left,42),ModelNames[ClassId],Variant,i=>
        {
            garage.SelectVariant(ClassId,i); ShowCar(carClass); SaveGarage();
        });
        float col=x+left+32, width=r-col;
        if(mixing) PaintMixer(col,y+90,width);
        else
        {
            Label("Run plan",col,y+102,17,Text,bold);
            Choice(new Rect2(col,y+121,width,42),PlanNames,(int)program,i=>SelectRunPlan((RunPlan)i));
            Label(program switch
            {
                RunPlan.LongRun=>"More fuel and gentler tyre use.",
                RunPlan.Push=>"Fast laps with a medium fuel load.",
                _=>"Light fuel and the most aggressive pace."
            },col,y+181,14,Dim);
            Button(new(col,y+201,151,36),"Tyres & weather",OpenTyreSetup);
            Label(TyreSetupLabel,col+171,y+219,14,Text,bold,0,width-171);
            Toggle(col,y+266,151,"AI driver",autopilot,()=>autopilot=!autopilot);
            Toggle(col+180,y+266,width-180,"Line and sectors",raceGuide,()=>raceGuide=!raceGuide);
            Toggle(col+180,y+308,width-225,"Radio voice",teamVoice,()=>{teamVoice=!teamVoice; if(!teamVoice) sound.StopVoice(); SavePreferences();});
            IconButton(new(r-35,y+290,35,35),"sound",ToggleMix,"Mix desk  ·  F6");
            Toggle(col,y+308,151,"Sound",!muted,()=>{muted=!muted; if(muted) sound.StopVoice(); SavePreferences();});
        }
        Line(col,y+332,r,y+332,Divider);
        LiveryEditor(col,y+341,width);
        Line(x,y+583,r,y+583,Divider);
        bool canLaunch=Vehicle.CanLaunch(layout,carClass,program,SelectedCompound,wetness);
        float fuel=program switch {RunPlan.LongRun=>1,RunPlan.Push=>.56f,_=>Math.Clamp(.22f+layout.Length*.000013f,.31f,.55f)};
        if(canLaunch && wetness>0 && SelectedCompound!=SuggestedCompound)
            Label($"Reduced grip   /   Consider {SuggestedCompound} tyres for {Conditions[conditions].ToLowerInvariant()}.",x,y+619,15,Warning,bold);
        else if(canLaunch) Label($"{fuel*100:F0}% fuel   /   Out lap + warm-up   /   Timed lap next   ·   E for pit wall",x,y+619,15,Text,bold);
        else Label("Pit too steep. Flatten the straight or choose another vehicle.",x,y+619,15,Warning,bold);
        Label(usingPad?"LB / RB   Class    ·    Y   AI driver    ·    A   Select    ·    B   Back":
            "Arrows drive  ·  ↓ or Space brake  ·  Tab AI  ·  C camera  ·  V filter  ·  H HUD",x,y+652,14,Dim);
        Button(new(r-430,y+614,107,44),"Start screen",GoHome);
        Button(new(r-316,y+614,96,44),"Exit game",RequestExit);
        Button(new Rect2(r-211,y+610,211,52),"Start hotlap",canLaunch?StartSession:null,"play",canLaunch,padDefault:true);
    }
}
