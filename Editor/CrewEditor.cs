using Godot;
using System;

namespace TrackLab;

public partial class Studio
{
    Rect2 crewButton;
    CrewLook[]? crewDraft;
    Mechanic? crewPreview;
    int crewMember;
    bool crewClose;
    static readonly string[] CrewCuts=["Standard","Sprint","Heavy","Endurance"];
    static readonly string[] GarageHair=["Side part","Tied back","Curls","Waves"];
    static readonly string[] CrewCorners=["Front left","Front right","Rear left","Rear right"];

    void OpenCrew()
    {
        FinishDrag();
        (savedYaw,savedPitch)=(showroomYaw,showroomPitch);
        previewCar!.Hide();
        crewDraft=new CrewLook[CrewLook.Count];
        for(int i=0;i<crewDraft.Length;i++) crewDraft[i]=garage.Crew(i);
        crewPreview=new Mechanic{Assets=pitAssets};
        showroom.AddChild(crewPreview);
        LightPortrait(crewPreview);
        crewMember=0;
        crewClose=false;
        (showroomYaw,showroomPitch)=(.72f,.06f);
        PreviewCrew();
        WorkshopPage();
    }

    void CloseCrew(bool save)
    {
        if(crewDraft==null) return;
        if(save && !garage.SaveCrew(crewDraft))
        {
            LogDesign("Crew edit rejected · reason=save failed");
            Notify("Could not save your pit crew");
            return;
        }
        LogDesign($"Crew edit · {(save?"saved":"cancelled")}");
        FinishDrag();
        crewDraft=null;
        crewPreview!.Free();
        crewPreview=null;
        previewCar!.Show();
        (showroomYaw,showroomPitch)=(savedYaw,savedPitch);
        AimShowroom();
        WorkshopPage(crewButton);
    }

    void PreviewCrew()
    {
        crewPreview!.SetMember(crewMember);
        crewPreview.SetLook(crewDraft![crewMember]);
        crewPreview.Setup(false,PaintAt(0),PaintAt(1),PaintAt(2));
        AimCrew();
    }

    void AimCrew()
    {
        var target=crewClose?crewPreview!.HelmetCentre-Vector3.Up*.19f:Vector3.Up*.95f;
        var angle=new Vector3(MathF.Sin(showroomYaw)*MathF.Cos(showroomPitch),MathF.Sin(showroomPitch),
            -MathF.Cos(showroomYaw)*MathF.Cos(showroomPitch));
        var lens=showroom.GetCamera3D();
        lens.SetOrthogonal(crewClose?.89f:2.12f,.1f,70);
        lens.LookAtFromPosition(target+angle*5,target);
        showroom.RenderTargetUpdateMode=SubViewport.UpdateMode.Once;
    }

    void ToggleCrewView()
    {
        crewClose=!crewClose;
        AimCrew();
        QueueRedraw();
    }

    void ChangeMember(int delta)
    {
        crewMember=(crewMember+delta+CrewLook.Count)%CrewLook.Count;
        PreviewCrew();
        WorkshopPage(padArea);
    }

    void EditCrew(CrewLook look)
    {
        crewDraft![crewMember]=look;
        PreviewCrew();
        WorkshopPage(padArea);
    }

    void DrawCrewEditor()
    {
        var d=crewDraft![crewMember];
        var panel=GaragePanel;
        Register(panel);
        FloatBox(panel,16);
        Box(panel,Panel,16);
        float x=panel.Position.X+30,y=panel.Position.Y,r=panel.End.X-30;
        float col=x+490,w=r-col;
        bool staff=crewMember>=CrewLook.PitCount;
        Label(staff?"Garage":"Pit crew",x,y+41,27,Text,bold);
        Label($"{crewMember+1} / {CrewLook.Count}",x+121,y+43,15,Dim,medium);
        Button(new(x+198,y+21,125,41),crewMember==CrewLook.Engineer?"Pit crew":"Engineer",
            ()=>ChangeMember((crewMember==CrewLook.Engineer?0:CrewLook.Engineer)-crewMember),
            hint:crewMember==CrewLook.Engineer?"Show pit crew":"Edit race engineer");
        Button(new(x+332,y+21,124,41),crewMember==CrewLook.Analyst?"Pit crew":"Analyst",
            ()=>ChangeMember((crewMember==CrewLook.Analyst?0:CrewLook.Analyst)-crewMember),
            hint:crewMember==CrewLook.Analyst?"Show pit crew":"Edit data analyst");
        string role=crewMember switch {
            <4=>"Wheel gun", <8=>"Tyre removal", <12=>"Tyre fitting", <CrewLook.PitCount=>"Jack",
            CrewLook.Engineer=>"Race engineer", _=>"Data analyst"
        };
        string station=crewMember==CrewLook.Engineer?RadioNames[EngineerSpeaker]:staff?"Garage":
            crewMember<12?CrewCorners[crewMember%4]:crewMember==12?"Front":"Rear";
        Button(new(col,y+21,46,41),"‹",()=>ChangeMember(-1),hint:"Previous crew member");
        Label(role+"   ·   "+station,col+w/2,y+41,16,Text,bold,.5f,w-108);
        Button(new(r-46,y+21,46,41),"›",()=>ChangeMember(1),hint:"Next crew member",padDefault:true);
        Line(x,y+81,r,y+81,Divider);

        var stage=new Rect2(x,y+101,456,456);
        Box(stage,Ink,10);
        float h=showroom.Size.Y;
        DrawTextureRectRegion(showroom.GetTexture(),stage,new((showroom.Size.X-h)/2,0,h,h));
        Register(stage,()=>drag=Drag.Turntable);
        Button(new(x+12,y+112,128,35),crewClose?"Full figure":"Close-up",ToggleCrewView,hint:"Toggle crew view");
        IconButton(new(stage.End.X-49,y+112,34,34),"fit",()=>{
            showroomYaw=showroomPitch=0; AimCrew();
        },"Reset camera");
        Label(usingPad?"Right stick    Rotate     ·     X    Change view":"Drag or Q / E    Rotate",
            x+228,y+580,14,Dim,medium,.5f);

        Label(staff?"Build & hair":"Build",col,y+112,16,Text,bold);
        float cutWidth=(w-18)/CrewCuts.Length;
        for(int i=0;i<CrewCuts.Length;i++)
        {
            int cut=i;
            var cell=new Rect2(col+i*(cutWidth+6),y+130,cutWidth,54);
            string body=i is 1 or 3?"Female":"Male";
            Box(cell,d.Cut==i?Divider:Hot(cell)?Hover:Ink,7);
            Label(body,cell.GetCenter().X,y+146,14,Text,bold,.5f);
            string style=staff?GarageHair[i]:CrewCuts[i];
            Label(style,cell.GetCenter().X,y+168,13,d.Cut==i?High:Dim,bold,.5f);
            Register(cell,()=>EditCrew(d with{Cut=cut}),body+" · "+style,PadFocus.Item);
        }
        Label("Chest shape",col,y+205,16,Text,bold);
        Choice(new(col,y+227,w,44),["Flat","Medium","Full"],d.Chest,i=>{
            if(MathF.Abs(showroomYaw)<.45f) showroomYaw=.82f;
            EditCrew(d with{Chest=i});
        });
        Label("Height",col,y+317,16,Text,bold);
        Button(new(r-249,y+296,50,42),"−",d.Height<=163?null:()=>EditCrew(d with{Height=d.Height-1}),
            hint:"Shorter by 1 cm");
        Label(d.Height+" cm",r-124,y+317,16,Text,bold,.5f);
        Button(new(r-50,y+296,50,42),"+",d.Height>=189?null:()=>EditCrew(d with{Height=d.Height+1}),
            hint:"Taller by 1 cm");

        void Swatch(float top,string title,string[] colours,string selected,Action<string> change)
        {
            Label(title,col,top,16,Text,bold);
            Label("#"+selected.ToUpperInvariant(),r,top,14,Dim,medium,1);
            float width=w/colours.Length;
            for(int i=0;i<colours.Length;i++)
            {
                string colour=colours[i];
                var cell=new Rect2(col+i*width,top+18,width,43);
                if(Hot(cell)) Box(cell,Hover,6);
                Dot(cell.GetCenter(),15,Divider);
                Dot(cell.GetCenter(),14,new Color(colour));
                if(colour==selected) DrawCircle(cell.GetCenter(),17.4f,Text,false,2,true);
                Register(cell,()=>change(colour),title+" #"+colour.ToUpperInvariant(),PadFocus.Item);
            }
        }
        Swatch(y+369,"Skin",SkinTones,d.Skin,c=>EditCrew(d with{Skin=c}));
        Swatch(y+460,"Hair colour",HairTones,d.HairColour,c=>EditCrew(d with{HairColour=c}));
        Button(new(col,y+548,150,38),"Reset member",()=>EditCrew(crewMember==CrewLook.Engineer
            ?Garage.DefaultEngineer(EngineerSpeaker):CrewLook.Default(crewMember)),hint:"Reset this member");
        Label(crewMember==CrewLook.Engineer?"Edits follow this voice.":"Team colours follow the car.",r,y+567,14,Dim,medium,1,w-165);

        Line(x,y+606,r,y+606,Divider);
        Label(usingPad?"LB / RB   Member     ·     A   Select     ·     B   Cancel":
            "Tab or arrows   Move     ·     Enter   Select     ·     PgUp / PgDn   Member",
            x,y+646,14,Dim,medium,0,600);
        Button(new(r-339,y+624,145,44),"Cancel",()=>CloseCrew(false),hint:"Discard crew changes");
        Button(new(r-182,y+624,182,44),"Save crew",()=>CloseCrew(true),primary:true,hint:"Save pit crew");
    }
}
