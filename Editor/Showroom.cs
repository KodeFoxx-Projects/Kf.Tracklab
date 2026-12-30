using Godot;
using System;

namespace TrackLab;
public partial class Studio
{
    static readonly string[][] ModelNames =
    {
        ["Vela F26", "Montier 79", "Aster X1"],
        ["Aldera GT", "Volante RS", "Mirage LM"],
        ["Kessel T8", "Ironvale RT", "Boreal HX"],
        ["Renault Clio Cup"],
        ["BMW M2 CS Racing"],
        ["Ridgeback","Nightjar","Breakwater","Firewatch","Copperhead",
         "Icebreaker","Sandcat","Thunderhead","Sawtooth","Wild Comet"],
        ["Apex Runner"],
        ["Fun Cup 1.8"]
    };
    static readonly string[][] Bodies =
    {
        ["Modern single-seater", "Vintage single-seater", "Swept wings and nose"],
        ["GT coupé", "Widebody fastback", "Endurance prototype"],
        ["Cab-over", "Long-nose tractor", "High-roof cab"],
        ["Front-drive hatchback"],
        ["Rear-drive coupé"],
        ["Lifted pickup","Custom panel wagon","Marine fastback","Rescue truck","Twin-stack hot rod",
         "Armoured utility","Desert buggy","Aero coupé","Forestry cab","Jet-tail racer"],
        ["Spec V8 racer"],
        ["Mid-engine endurance racer"]
    };
    static readonly string[] Patterns = ["Twin stripe","Chevron","Diagonal","Apex fade","Checker","Lightning","Offset","Sweep","Pulse","Comet"];
    static readonly string[] Channels = ["Primary","Secondary","Detail"];
    static readonly string[] Swatches = ["131627","f6f7fb","c0c6d6","ff302e","ff8714","ffdc13","adff31","00a876","03e3ec","187bff","3c35b9","9751ff","ff61ae"];
    int ClassId=>(int)carClass;
    // Keep saved class IDs stable and group the Cup cars together on screen.
    static readonly string[] CarNames = { "Formula", "GT", "Truck", "Clio Cup", "M2 CS", "Monster Truck", "Stadium Truck", "Fun Cup" };
    static readonly CarClass[] ClassOrder=[CarClass.ClioCup,CarClass.M2CS,CarClass.FunCup,CarClass.Truck,CarClass.GT,
        CarClass.Formula,CarClass.MonsterTruck,CarClass.StadiumTruck];
    static readonly string[] ClassLabels=Array.ConvertAll(ClassOrder,car=>car switch {
        CarClass.MonsterTruck=>"Monster", CarClass.StadiumTruck=>"Stadium", _=>CarNames[(int)car]
    });
    int ClassTab=>Array.IndexOf(ClassOrder,carClass);
    int Variant=>garage.Variant(ClassId);
    int Pattern=>garage.Pattern(ClassId);
    string CurrentModel=>ModelNames[ClassId][Variant];
    Color PaintAt(int channel) => new(garage.Colour(ClassId,channel));
    int channel;
    float showroomYaw, showroomPitch, hue, saturation, brightness;
    bool mixing;
    Rect2 hueRail, toneArea, paintButton;
    bool EditingPaint=>mixing && dialog==Dialog.Setup && voiceList==VoiceList.Closed &&
        !confirmExit && !mixOpen && !deskOpen;
    void SaveGarage()
    {
        if(!garage.Save()) Notify("Could not save your garage");
    }
    bool inspectDriver;
    bool alternateDriverVoice, alternateEngineerVoice;
    static readonly string[] RadioNames=["John","Bryce","Cori","Kristin","GP Lambiasa","GP Lambiasa F"];
    static readonly string[] SharedVoices=RadioNames[..TrackAudio.GpSpeaker];
    enum VoiceList { Closed, Driver, Engineer }
    VoiceList voiceList;
    int DriverSpeaker=>TrackAudio.VoiceIndex(femaleDriver,alternateDriverVoice);
    int EngineerSpeaker=>gpEngineer ? (femaleEngineer?TrackAudio.GpFemaleSpeaker:TrackAudio.GpSpeaker)
        : TrackAudio.VoiceIndex(femaleEngineer,alternateEngineerVoice);
    void WarmRadio()=>sound.PrepareVoices(DriverSpeaker,EngineerSpeaker);

    void SelectEngineer(int index)
    {
        gpEngineer=index>=TrackAudio.GpSpeaker;
        femaleEngineer=index is 2 or 3 or TrackAudio.GpFemaleSpeaker;
        alternateEngineerVoice=index is 1 or 3;
        garage.SelectVoices(DriverSpeaker,EngineerSpeaker);
    }

    void PickSpeaker(int index,bool driver)
    {
        if((uint)index>=(driver?SharedVoices.Length:RadioNames.Length)) return;
        // Commit the legacy portrait under the original voice before its
        // owner changes in preferences, including after an app restart.
        if(index!=(driver?DriverSpeaker:EngineerSpeaker) && !garage.Save())
        {
            Notify("Could not save garage identities");
            return;
        }
        if(driver)
        {
            femaleDriver=index>=2;
            alternateDriverVoice=index%2==1;
            garage.SelectVoices(DriverSpeaker,EngineerSpeaker);
            previewCar!.SetDriver(DriverIdentity);
            inspectDriver=true; showroomYaw=.34f; showroomPitch=carClass==CarClass.Formula?.42f:.11f; AimShowroom();
        }
        else SelectEngineer(index);
        SavePreferences();
        PreviewSpeaker(driver,false);
    }

    void PreviewSpeaker(bool driver,bool requested)
    {
        if(dialog!=Dialog.Setup || view==View.Race) return;
        sound.StopVoice();
        if(muted || !teamVoice || levels[6]<=.01f)
        {
            if(requested) Notify(muted?"Turn on Sound to listen":!teamVoice?"Turn on Radio voice to listen":
                "Raise the radio volume in Mix to listen");
            return;
        }
        WarmRadio();
        var take=sound.ChooseDialogue(driver?"readback":"check");
        sound.Transmit(take.Key,driver?DriverSpeaker:EngineerSpeaker,driver);
    }

    Rect2 GaragePanel => new((Size-new Vector2(1030,690))/2,new(1030,690));

    Rect2 VoiceField(VoiceList list)
    {
        bool driver=list==VoiceList.Driver;
        return new(GaragePanel.Position+new Vector2(30+(driver?322:580),34),new(driver?242:346,36));
    }

    void SetVoiceList(VoiceList list)
    {
        voiceList=list;
        targets.Clear();
        QueueRedraw();
    }

    void VoiceSelector(VoiceList list)
    {
        bool driver=list==VoiceList.Driver;
        int index=driver?DriverSpeaker:EngineerSpeaker;
        string role=driver?"AI driver":"Engineer";
        string name=RadioNames[index];
        var field=VoiceField(list);
        float x=field.Position.X,y=field.Position.Y-34,width=field.Size.X;
        Label(role,x+2,y+18,14,Dim,bold);
        Box(field,voiceList==list?Active:Hot(field)?Divider:Hover,7);
        Label(name,x+14,y+52,15,Text,bold);
        float end=field.End.X-18;
        Line(end-5,y+50,end,y+55,Text,2);
        Line(end,y+55,end+5,y+50,Text,2);
        Register(field,()=>SetVoiceList(list),"Choose "+role+" voice",PadFocus.Item);
        Button(new(x+width-78,y+5,78,25),"Listen",()=>PreviewSpeaker(driver,true),"sound",
            hint:"Play a sample from "+name);
    }

    void VoiceChoices()
    {
        bool driver=voiceList==VoiceList.Driver;
        int selected=driver?DriverSpeaker:EngineerSpeaker;
        string[] names=driver?SharedVoices:RadioNames;
        var field=VoiceField(voiceList);
        float width=field.Size.X,x=field.Position.X,y=field.End.Y+6;
        // A click outside dismisses the list without activating the garage behind it.
        targets.Clear();
        Register(new Rect2(Vector2.Zero,Size),()=>SetVoiceList(VoiceList.Closed));
        Rect2 menu=new(x,y,width,12+names.Length*42);
        FloatBox(menu,10);
        Box(menu,Ink,10);
        for(int i=0;i<names.Length;i++)
        {
            int n=i;
            var row=new Rect2(x+6,y+6+i*42,width-12,40);
            if(i==selected || Hot(row)) Box(row,Hot(row)?Divider:Active,6);
            Label(names[i],x+18,row.GetCenter().Y,15,Text,bold);
            if(i==selected) Label("Selected",row.End.X-12,row.GetCenter().Y,12,High,bold,1);
            Register(row,()=>{SetVoiceList(VoiceList.Closed); PickSpeaker(n,driver);},
                "Choose "+names[i],i==selected?PadFocus.Initial:PadFocus.Item);
        }
    }

    void ApplyPaint(RaceCar car)
    {
        car.CrewGarage=garage;
        car.SetLivery(garage.Scheme(ClassId),PaintAt(0),PaintAt(1),PaintAt(2));
        Color Helmet(int i)=>new(garage.HelmetColour(ClassId,i));
        car.SetHelmetPaint(garage.HelmetScheme(ClassId),Helmet(0),Helmet(1),Helmet(2));
        car.SetMarkings(garage.Number(ClassId),garage.Sponsor(ClassId,0),garage.Sponsor(ClassId,1),
            garage.Sponsor(ClassId,2),garage.Sponsor(ClassId,0,true),garage.Sponsor(ClassId,1,true),garage.Sponsor(ClassId,2,true));
        car.SetDriver(DriverIdentity);
    }
    void AimShowroom()
    {
        if(crewDraft!=null) { AimCrew(); return; }
        if(driverDraft!=null) { AimPortrait(); return; }
        var lens=showroom.GetCamera3D();
        bool truck=carClass==CarClass.Truck;
        var center=Vector3.Up*(carClass switch {
            CarClass.MonsterTruck=>1.88f, CarClass.StadiumTruck=>1.13f, CarClass.Truck=>1.38f,
            CarClass.Formula=>.55f, _=>.69f
        });
        var position=new Vector3(MathF.Sin(showroomYaw)*MathF.Cos(showroomPitch),MathF.Sin(showroomPitch),
            -MathF.Cos(showroomYaw)*MathF.Cos(showroomPitch));
        float longitudinal=Math.Abs(MathF.Cos(showroomYaw))*MathF.Sin(showroomPitch);
        float fit=carClass switch {
            CarClass.MonsterTruck=>5.9f+2.5f*Math.Abs(MathF.Sin(showroomPitch)),
            CarClass.StadiumTruck=>4.25f+2f*Math.Abs(MathF.Sin(showroomPitch)),
            CarClass.Truck=>5.85f+.85f*longitudinal,
            CarClass.ClioCup or CarClass.M2CS or CarClass.FunCup=>3.42f+2.18f*longitudinal*longitudinal,
            _=>3.85f+2.55f*longitudinal*longitudinal
        };
        if(workshopHelmet && previewCar!=null)
        {
            center=previewCar.DriverHead;
            fit=.53f;
        }
        else if (inspectDriver && previewCar!=null)
        {
            center=previewCar.DriverHead-Vector3.Up*.1f;
            fit=truck || carClass==CarClass.MonsterTruck?1.72f:1.28f;
        }
        lens.SetOrthogonal(fit,.1f,70);
        lens.LookAtFromPosition(center+position*11,center);
        showroom.RenderTargetUpdateMode=SubViewport.UpdateMode.Once;
    }
    void SyncPaint()
    {
        Color sample=new(WorkshopInk(channel));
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
        ApplyCustomPaint(false);
    }

    void ApplyCustomPaint(bool save)
    {
        PaintWorkshop(Color.FromHsv(hue,saturation,brightness).ToHtml(false));
        // Keep the chosen hue through grey/black and avoid rounding each step to RGB.
        Repaint(false);
        if(save) SaveGarage();
    }

    void TogglePaintMixer()
    {
        mixing=!mixing;
        if(mixing) SyncPaint();
        padArea=paintButton;
        targets.Clear();
        QueueRedraw();
    }

    bool PaintKey(Key code,bool fine)
    {
        if(targets.Count==0 || drawnPage!=CurrentPage) return true;
        float step=fine?.01f:.05f;
        switch(code)
        {
            case Key.Left: saturation=Math.Max(0,saturation-step); break;
            case Key.Right: saturation=Math.Min(1,saturation+step); break;
            case Key.Up: brightness=Math.Min(1,brightness+step); break;
            case Key.Down: brightness=Math.Max(0,brightness-step); break;
            case Key.Q: case Key.E:
                hue=Mathf.PosMod(hue+(code==Key.Q?-1:1)*(fine?1:10)/360f,1);
                break;
            case Key.Enter: case Key.KpEnter: case Key.Escape:
                keyboardFocus=!usingPad;
                TogglePaintMixer();
                return true;
            case Key.Tab: return true;
            default: return false;
        }
        keyboardFocus=!usingPad;
        ApplyCustomPaint(true);
        return true;
    }
    void PaintMixer(float x,float y,float width)
    {
        Label(Channels[channel]+" colour",x,y+17,18,Text,bold);
        Label("#"+WorkshopInk(channel).ToUpperInvariant(),x+width-103,y+17,13,Dim,bold,1);
        Button(new(x+width-82,y,82,35),"Done",TogglePaintMixer,primary:true);
        toneArea=new(x,y+51,width,116);
        hueRail=new(x,y+182,width,21);
        Label($"Hue {hue*360:0}°      Saturation {saturation*100:0}%      Brightness {brightness*100:0}%",
            x+width/2,y+224,13,Text,medium,.5f);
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
        // Align reset with the third column so Left returns to the GT swatch.
        float cell=(w-14)/3;
        Button(new(x+w-cell,y,cell,34),"Reset colours",()=>{garage.Reset(ClassId);Repaint();},bare:true);
        for(int i=0;i<Garage.PatternCount(ClassId);i++)
        {
            int n=i;
            // The GT-exclusive swatch sits between the heading and reset.
            var tab=i==Garage.Comet ? new Rect2(x+cell+7,y+2,cell,30)
                : new Rect2(x+(i%3)*(cell+7),y+37+(i/3)*36,cell,30);
            if(i==Pattern && garage.Design(ClassId)<0) Box(tab.Grow(1.7f),High,8);
            Box(tab,Hot(tab)?Hover:Ink,7);
            float sx=tab.Position.X+13, sy=tab.GetCenter().Y-8.5f;
            for(int j=0;j<3;j++)
            {
                Color colour=new(garage.Colour(ClassId,Variant,i,j));
                DrawColoredPolygon(new Vector2[]{new(sx,sy),new(sx+7,sy),new(sx+2,sy+17),new(sx-5,sy+17)},colour);
                sx+=7;
            }
            Label(Patterns[i],tab.Position.X+41,tab.GetCenter().Y,13,i==Pattern && garage.Design(ClassId)<0?Text:Dim,bold);
            Register(tab,()=>{garage.SelectPattern(ClassId,n);Repaint();},pad:PadFocus.Item);
        }
        for(int i=0;i<3;i++)
        {
            int n=i;
            var area=new Rect2(x+(i%3)*(w+7)/3,y+144,(w-14)/3,38);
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
        paintButton=new(x+w-67,y+190,67,34);
        Button(paintButton,"Mix",TogglePaintMixer,"palette",mixing,"Mix a custom colour");
    }
    // Keep the circuit choice explicit. A short course must never get an
    // obstacle on a blind corner or switch venues on the first click.
    Layout? noStuntRoom;
    void CreateTruckEvent()
    {
        if(dialog!=Dialog.Setup || layout.JumpBars.Length!=0 ||
            !HotLap.CanJump(carClass)) return;
        var source=noStuntRoom==layout ? Array.Find(examples,c=>c.Name=="Silver Basin")! : track;
        var next=Geometry.JumpCopy(source,source==track?layout:Geometry.Build(source),0,true);
        if(next==null)
        {
            noStuntRoom=layout;
            targets.Clear();
            QueueRedraw();
            return;
        }
        noStuntRoom=null;
        next.Name=store.SuggestCopyName(source.Name,ReservedTrackNames());
        Switch(next);
        LogDesign("Garage · stunt copy · 1 jump with bar");
        Open(Dialog.Setup);
        ShowCar(carClass);
    }

    void SessionSetup()
    {
        if(workshopOpen) { DrawWorkshop(); return; }
        var body=GaragePanel;
        Register(body);
        FloatBox(body,14); Box(body,Panel,14);
        float x=body.Position.X+30,y=body.Position.Y,r=body.End.X-30;
        Label(ModeLabel,x,y+28,26,Text,bold);
        Label(track.Name,x,y+57,16,Text,medium,0,200);
        Label(Number(layout.Length/1000,"0.000")+" km",x+306,y+57,14,Dim,medium,1);
        VoiceSelector(VoiceList.Driver);
        VoiceSelector(VoiceList.Engineer);
        IconButton(new(r-28,y+23,36,36),"close",()=>Open(Dialog.None),"Close  ·  Esc");
        Line(x,y+78,r,y+78,Divider);
        const float left=548;
        Choice(new Rect2(x,y+96,left,42),ClassLabels,ClassTab,i=>ShowCar(ClassOrder[i]));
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
        string bodyStyle=Bodies[ClassId][Variant];
        if(carClass is CarClass.MonsterTruck or CarClass.StadiumTruck)
            bodyStyle=$"{CarNames[ClassId]}   /   {bodyStyle}";
        Label(bodyStyle,stage.End.X-16,y+188,14,Dim,medium,1,300);
        Register(stage,()=>drag=Drag.Turntable);
        Label(usingPad?"Right stick   Rotate":"Drag to rotate",x+17,y+439,13,Dim);
        if(track.VenueId==Lommel.Id)
            Button(new(x+173,y+421,195,33),"Lommel test ground",StartTestGround,
                hint:"Drive this car on a dry test pad. No timing or recording.");
        Button(new(stage.End.X-173,y+421,120,33),inspectDriver?"Show car":"See driver",()=>{
            inspectDriver=!inspectDriver;
            showroomYaw=inspectDriver?.34f:.85f;
            showroomPitch=inspectDriver?(carClass==CarClass.Formula?.42f:.11f):.40f; AimShowroom();
        },"eye");
        IconButton(new(stage.End.X-46,y+421,36,34),"fit",()=>{inspectDriver=false;showroomYaw=.85f;showroomPitch=.40f;AimShowroom();},"Reset camera");
        Label("Model",x,y+490,16,Text,bold);
        Label(garage.Design(ClassId)<0?Garage.ModelCount(ClassId)==1?"One-make series":"Same performance within class":RaceDesigns.All[garage.Design(ClassId)].Name+"   /   #"+garage.Number(ClassId),
            x+68,y+490,13,Dim,medium,0,205);
        workshopButton=new(x+left-250,y+471,250,34);
        Button(workshopButton,"Designs, sponsors & helmet",OpenWorkshop,"palette",true,
            $"Edit driver, helmet and number  ·  {RaceDesigns.Count} designs, {Garage.SponsorCount} sponsors");
        void SelectBody(int i)
        {
            garage.SelectVariant(ClassId,i); ShowCar(carClass); SaveGarage();
        }
        if(carClass==CarClass.MonsterTruck)
        {
            // Ten reachable targets without a scrolling list or a second menu.
            const float cell=(left-4*5)/5;
            for(int i=0;i<ModelNames[ClassId].Length;i++)
            {
                int modelId=i;
                var button=new Rect2(x+i%5*(cell+5),y+510+i/5*35,cell,31);
                Button(button,ModelNames[ClassId][i],()=>SelectBody(modelId),primary:i==Variant);
            }
        }
        else if(Garage.ModelCount(ClassId)==1)
        {
            Box(new(x,y+511,left,42),Ink,7);
            Label(carClass switch {
                CarClass.ClioCup=>"200 bhp   /   5-speed   ·   Forgiving over kerbs",
                CarClass.FunCup=>"130 bhp   /   5-speed sequential   ·   Rear-wheel drive",
                CarClass.StadiumTruck=>"Spec V8   /   Long-travel suspension   ·   Built for jumps",
                _=>"365 PS   /   7-speed DCT   ·   Power on corner exit"
            },x+16,y+532,15,Text,bold);
        }
        else Choice(new Rect2(x,y+511,left,42),ModelNames[ClassId],Variant,SelectBody);
        float col=x+left+32, width=r-col;
        if(mixing) PaintMixer(col,y+90,width);
        else
        {
            Label("Run plan",col,y+102,17,Text,bold);
            Choice(new Rect2(col,y+121,width,42),PlanNames,(int)program,i=>SelectRunPlan((RunPlan)i));
            Label(program switch
            {
                RunPlan.LongRun=>"Smoother inputs for consistent laps.",
                RunPlan.Push=>"Fast laps at a sustained pace.",
                _=>"Maximum pace for a flying lap."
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
        bool canLaunch=Vehicle.CanLaunch(layout,carClass,program,SelectedCompound,wetness,chosenMode,DefaultLoad(chosenMode));
        bool canPlan=canLaunch || Array.Exists(TyreOptions.For(carClass),tyre=>
            Array.Exists(SurfaceWater,water=>Vehicle.CanLaunch(layout,carClass,program,tyre,water,chosenMode) || Vehicle.CanLaunch(layout,carClass,program,tyre,water,SessionMode.Hotlap,.1f)));
        float fuel=DefaultLoad(chosenMode);
        if(canLaunch && wetness>0 && SelectedCompound!=SuggestedCompound)
            Label($"Reduced grip   /   Consider {SuggestedCompound} tyres for {Conditions[conditions].ToLowerInvariant()}.",x,y+619,15,Warning,bold);
        else if(canLaunch && !HotLap.CanJump(carClass) && Geometry.HasStunts(track))
            Label("Clear road   /   Jumps only for Monster and Stadium Trucks",x,y+619,15,Text,bold);
        else if(canLaunch && !mixing && HotLap.CanJump(carClass))
        {
            if(layout.JumpBars.Length==0)
            {
                bool fallback=noStuntRoom==layout;
                Button(new(x,y+600,190,36),fallback?"Silver Basin stunt copy":"Create stunt copy",CreateTruckEvent,
                    hint:"Add a jump and a 14 cm bar to an editable copy. Keep the original.");
                Label(fallback?"No safe straight here. Try Silver Basin.":"Optional jump + bar   ·   Original stays intact",
                    x+202,y+618,14,Dim);
            }
            else Label("Stunt layout   ·   Jump the striped bar or pass on either side.",x,y+619,15,Text,bold);
        }
        else if(canLaunch) Label($"{ModeLabel}   /   {fuel:P0} fuel   /   Adjust fuel on Review",x,y+619,15,Text,bold);
        else Label(canPlan?"Choose different weather or tyres to launch on this pit slope.":
            "Pit too steep. Flatten the straight or choose another vehicle.",x,y+619,15,Warning,bold);
        string controls=voiceList!=VoiceList.Closed
            ? "← →   Role    ·    ↑ ↓   Voice    ·    "+(usingPad?"A   Select    ·    B   Back":"Enter   Select    ·    Esc   Back")
            : mixing ? "← → Saturation    ↑ ↓ Brightness    "+(usingPad?"LB/RB Hue    Hold X Fine    A Done":"Q/E Hue    Shift Fine    Enter Done")
            : usingPad?"LB / RB   Class    ·    X   Voices    ·    Y   AI driver    ·    A   Select    ·    B   Back":
            "Tab   Voices & setup    ·    Arrows   Move    ·    Enter   Select    ·    Esc   Back";
        Label(controls,x,y+652,14,Dim,medium,0,532);
        Button(new(r-430,y+614,107,44),"Start screen",GoHome);
        Button(new(r-316,y+614,96,44),"Exit game",RequestExit);
        weatherButton=new(r-211,y+610,211,52);
        Button(weatherButton,"Next   ·   Weather",canPlan?PlanHotlap:null,primary:canPlan,padDefault:true);
        if(voiceList!=VoiceList.Closed) VoiceChoices();
    }
}
