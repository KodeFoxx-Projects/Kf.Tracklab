using Godot;
using System;

namespace TrackLab;

public partial class Studio
{
    DriverLook DriverIdentity=>garage.Driver??Garage.DefaultDriver(DriverSpeaker);
    DriverLook? driverDraft;
    DriverPortrait? portrait;
    Rect2 driverButton;
    int driverPage;
    bool faceView;
    float savedYaw,savedPitch;
    static readonly string[] DriverPages=["Build","Face","Suit"];
    static readonly string[] SkinTones=["482a20","673b29","8d5033","b97850","ce9269","d9a77f","eac099","f4d0b4"];
    static readonly string[] EyeTones=["38231e","553624","916135","78884f","4d7473","6292b5","999fa2"];
    static readonly string[] HairTones=["18171a","2b201b","6d442f","984c2e","ae8057","d9b979","8f8e93","ddd9d2"];
    static readonly string[] SuitTones=["131627","192552","f6f7fb","c0c6d6","ff302e","ff5726","ffdc13","00a876","03e3ec","187bff","9751ff","ff61ae"];

    void OpenDriver()
    {
        FinishDrag();
        (savedYaw,savedPitch)=(showroomYaw,showroomPitch);
        previewCar!.Hide();
        portrait=new DriverPortrait();
        showroom.AddChild(portrait);
        LightPortrait(portrait);
        driverDraft=DriverIdentity;
        portrait.Setup(driverDraft);
        DriverPage(0);
    }

    static void LightPortrait(Node3D stage)
    {
        // The paint shader on the garage car is self-lit. The portrait uses
        // fabric and skin materials, so light only this temporary stage.
        stage.AddChild(new WorldEnvironment { Environment=new Godot.Environment {
            AmbientLightSource=Godot.Environment.AmbientSource.Color,
            AmbientLightColor=new Color("eeeefe"),AmbientLightEnergy=.44f
        }});
        void Lamp(Vector3 from,float energy,string tint)
        {
            var light=new DirectionalLight3D { LightEnergy=energy,LightColor=new Color(tint) };
            stage.AddChild(light);
            light.LookAtFromPosition(from,Vector3.Zero);
        }
        Lamp(new(2,3,-4),.94f,"ffedda");
        Lamp(new(-3,1,-1),.35f,"e8f4ff");
        Lamp(new(-1,2,3),1.15f,"cce0ff");
    }

    void CloseDriver(bool save)
    {
        if(driverDraft==null) return;
        if(save && !garage.SaveDriver(driverDraft))
        {
            LogDesign("Driver edit rejected · reason=save failed");
            Notify("Could not save your driver");
            return;
        }
        LogDesign($"Driver edit · {(save?"saved":"cancelled")}");
        FinishDrag();
        driverDraft=null;
        portrait!.Free();
        portrait=null;
        if(save)
        {
            previewCar!.ShowHelmetOnly(false);
            ApplyPaint(previewCar);
            previewCar.ShowHelmetOnly(workshopHelmet);
        }
        previewCar!.Show();
        (showroomYaw,showroomPitch)=(savedYaw,savedPitch);
        AimShowroom();
        WorkshopPage(driverButton);
    }

    void DriverPage(int page)
    {
        driverPage=(page+DriverPages.Length)%DriverPages.Length;
        faceView=driverPage==1;
        (showroomYaw,showroomPitch)=faceView?(.09f,.02f):(.31f,.08f);
        AimPortrait();
        WorkshopPage();
    }

    void TogglePortrait()
    {
        faceView=!faceView;
        AimPortrait();
        QueueRedraw();
    }

    void AimPortrait()
    {
        float height=1.64f+.12f*driverDraft!.Height;
        var target=Vector3.Up*(faceView?height-.145f:height*.5f);
        var angle=new Vector3(MathF.Sin(showroomYaw)*MathF.Cos(showroomPitch),MathF.Sin(showroomPitch),
            -MathF.Cos(showroomYaw)*MathF.Cos(showroomPitch));
        var lens=showroom.GetCamera3D();
        lens.SetOrthogonal(faceView?.43f:2.1f,.1f,70);
        lens.LookAtFromPosition(target+angle*5,target);
        showroom.RenderTargetUpdateMode=SubViewport.UpdateMode.Once;
    }

    void EditDriver(DriverLook look)
    {
        driverDraft=look;
        portrait!.Setup(look);
        AimPortrait();
        WorkshopPage(padArea);
    }

    void DrawDriver()
    {
        var d=driverDraft!;
        var panel=GaragePanel;
        Register(panel);
        FloatBox(panel,16);
        Box(panel,Panel,16);
        float x=panel.Position.X+30,y=panel.Position.Y,r=panel.End.X-30;
        float col=x+490,w=r-col;
        Label("Your driver",x,y+41,27,Text,bold);
        Label(RadioNames[DriverSpeaker]+"   ·   All cars",x+188,y+43,16,Dim,medium);
        Choice(new(col,y+21,w,41),DriverPages,driverPage,DriverPage,true);
        Line(x,y+81,r,y+81,Divider);
        var stage=new Rect2(x,y+101,456,456);
        Box(stage,Ink,10);
        float h=showroom.Size.Y;
        DrawTextureRectRegion(showroom.GetTexture(),stage,new((showroom.Size.X-h)/2,0,h,h));
        Register(stage,()=>drag=Drag.Turntable);
        Button(new(x+12,y+112,128,35),faceView?"Full figure":"Close-up",TogglePortrait,hint:"Toggle portrait view");
        IconButton(new(stage.End.X-49,y+112,34,34),"fit",()=>{
            showroomYaw=showroomPitch=0; AimPortrait();
        },"Reset camera");
        Label(usingPad?"Right stick    Rotate     ·     X    Change view":"Drag or Q / E    Rotate",
            x+228,y+580,14,Dim,medium,.5f);
        void Options(int row,string title,string[] choices,int current,Action<int> change)
        {
            float top=y+112+row*(driverPage==1?92:115);
            Label(title,col,top+14,16,Text,bold);
            Choice(new(col,top+39,w,46),choices,current,change);
        }
        void Swatch(int row,string title,string[] colours,string selected,Action<string> change)
        {
            float top=y+112+row*(driverPage==1?92:115);
            Label(title,col,top+14,16,Text,bold);
            Label("#"+selected.ToUpperInvariant(),r,top+14,14,Dim,medium,1);
            float width=w/colours.Length;
            for(int i=0;i<colours.Length;i++)
            {
                string colour=colours[i];
                var cell=new Rect2(col+i*width,top+39,width,46);
                var centre=cell.GetCenter();
                if(Hot(cell)) Box(cell,Hover,6);
                Dot(centre,15,Divider);
                Dot(centre,14,new Color(colour));
                if(colour==selected) DrawCircle(centre,17.4f,Text,false,2,true);
                Register(cell,()=>change(colour),title+" #"+colour.ToUpperInvariant(),PadFocus.Item);
            }
        }
        if(driverPage==0)
        {
            Options(0,"Body",["Male","Female"],d.Female?1:0,i=>EditDriver(d with{Female=i==1}));
            Options(1,"Build",["Slim","Standard","Broad"],d.Build,i=>EditDriver(d with{Build=i}));
            Options(2,"Chest shape",["Flat","Medium","Full"],d.Chest,i=>{
                if(!faceView && MathF.Abs(showroomYaw)<.45f) showroomYaw=.82f;
                EditDriver(d with{Chest=i});
            });
            Options(3,"Height",["164 cm","176 cm","188 cm"],d.Height,i=>EditDriver(d with{Height=i}));
            Button(new(col,y+548,150,38),"Reset driver",()=>EditDriver(Garage.DefaultDriver(DriverSpeaker)),
                hint:"Restore this voice’s original appearance");
            Label("Edits follow this voice.",r,y+567,14,Dim,medium,1,w-165);
        }
        else if(driverPage==1)
        {
            Swatch(0,"Skin",SkinTones,d.Skin,c=>EditDriver(d with{Skin=c}));
            Swatch(1,"Eyes",EyeTones,d.Eyes,c=>EditDriver(d with{Eyes=c}));
            Options(2,"Hairstyle",["Crop","Waves","Tied","Shaved","Ponytail"],d.Hair,i=>EditDriver(d with{Hair=i}));
            Swatch(3,"Hair colour",HairTones,d.HairColour,c=>EditDriver(d with{HairColour=c}));
            Options(4,"Face shape",["Oval","Round","Defined"],d.Face,i=>EditDriver(d with{Face=i}));
        }
        else
        {
            Options(0,"Suit design",["Classic","Stripe","Panels"],d.Suit,i=>EditDriver(d with{Suit=i}));
            Swatch(1,"Main fabric",SuitTones,d.Primary,c=>EditDriver(d with{Primary=c}));
            Swatch(2,"Secondary",SuitTones,d.Secondary,c=>EditDriver(d with{Secondary=c}));
            Swatch(3,"Accent",SuitTones,d.Accent,c=>EditDriver(d with{Accent=c}));
            Label("Each car keeps its helmet design.",col,y+577,14,Dim);
        }
        Line(x,y+606,r,y+606,Divider);
        Label(usingPad?"LB / RB   Pages     ·     A   Select     ·     B   Cancel":
            "Tab or arrows   Move     ·     Enter   Select     ·     PgUp / PgDn   Pages",
            x,y+646,14,Dim,medium,0,600);
        Button(new(r-339,y+624,145,44),"Cancel",()=>CloseDriver(false),hint:"Discard driver changes");
        Button(new(r-182,y+624,182,44),"Save driver",()=>CloseDriver(true),primary:true,hint:"Save driver appearance");
    }
}
