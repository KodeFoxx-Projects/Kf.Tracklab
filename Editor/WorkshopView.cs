using Godot;
using System;

namespace TrackLab;

public partial class Studio
{
    void DrawWorkshop()
    {
        if(crewDraft!=null) { DrawCrewEditor(); return; }
        if(driverDraft!=null) { DrawDriver(); return; }
        var panel=GaragePanel;
        Register(panel);
        FloatBox(panel,16);
        Box(panel,Panel,16);
        float x=panel.Position.X+30,y=panel.Position.Y,r=panel.End.X-30;
        const float left=516;
        float col=x+left+28,w=r-col;
        Label("Livery studio",x,y+41,27,Text,bold);
        driverButton=new(col-154,y+21,134,41);
        crewButton=new(col-284,y+21,118,41);
        if(mixing) Label(CurrentModel,x+200,y+43,16,Dim,medium,0,176);
        else
        {
            Button(crewButton,"Pit crew",OpenCrew,hint:"Edit pit crew");
            Button(driverButton,"Edit driver",OpenDriver,hint:"Edit driver appearance");
        }
        Choice(new(col,y+21,w-59,41),Surfaces,workshopHelmet?1:0,ChangeSurface);
        IconButton(new(r-36,y+23,36,36),"close",CloseWorkshop,"Return to garage");
        Line(x,y+81,r,y+81,Divider);

        Rect2 stage=new(x,y+101,left,309);
        Box(stage,Ink,10);
        var bounds=new Rect2(x,stage.GetCenter().Y-left*.257f,left,left*.514f);
        DrawTextureRect(showroom.GetTexture(),bounds,false);
        Register(stage,()=>drag=Drag.Turntable);
        Box(new(x,y+121,4,27),Accent,2);
        Label(workshopHelmet?"Driver helmet":$"#{garage.Number(ClassId)}   {CurrentModel}",x+17,y+134,20,Text,bold,0,left-107);
        IconButton(new(stage.End.X-49,y+116,33,33),"fit",()=>{
            showroomYaw=workshopHelmet?.56f:.85f; showroomPitch=workshopHelmet?.2f:.4f; AimShowroom();
        },"Reset camera");
        Label(usingPad?"Right stick    Rotate":"Drag or Q / E    Rotate",x+17,y+388,13,Dim);
        string selected=CurrentDesign<0 ? workshopHelmet?"Original":Patterns[Pattern] : RaceDesigns.All[CurrentDesign].Name;
        Label(selected,stage.End.X-17,y+388,15,Text,bold,1,left*.47f);
        DrawWorkshopPaint(x,y+431,left);

        if(mixing)
        {
            Label(workshopHelmet?"Helmet paint":"Body paint",col,y+120,21,Text,bold);
            Label("Changes appear on the model as you mix.",col,y+154,14,Dim);
            PaintMixer(col,y+201,w);
            Label(usingPad?"LB / RB   Hue     ·     Hold X   Fine adjustments":"Q / E   Hue     ·     Shift   Fine adjustments",col,y+474,14,Dim);
            Label("Arrows   Saturation and brightness",col,y+502,14,Dim);
        }
        else
        {
            Choice(new(col,y+101,w,44),workshopHelmet?HelmetTabs:StyleTabs,workshopTab,EditTab);
            switch(workshopTab)
            {
                case 0: DesignGallery(col,y+169,w); break;
                case 1: SponsorGallery(col,y+169,w); break;
                default: NumberPanel(col,y+169,w); break;
            }
        }
        Line(x,y+606,r,y+606,Divider);
        Label(usingPad?"LB / RB   Groups     ·     X   Body or helmet     ·     A   Select     ·     B   Back":
            "Tab or arrows   Move     ·     Enter   Select     ·     PgUp / PgDn   Groups     ·     Esc   Back",
            x,y+646,14,Dim,medium,0,715);
        Button(new(r-211,y+624,211,44),"Back to garage",CloseWorkshop,primary:true);
        if(groupOpen) DrawGroupList();
    }

    void DrawWorkshopPaint(float x,float y,float width)
    {
        Label("Colours",x,y+15,18,Text,bold);
        Button(new(x+width-148,y-2,148,34),"Reset colours",()=>{
            if(workshopHelmet) garage.ResetHelmet(ClassId); else garage.Reset(ClassId);
            Repaint();
        },bare:true);
        float step=(width+9)/3;
        for(int i=0;i<3;i++)
        {
            int n=i;
            var tab=new Rect2(x+step*i,y+44,step-9,43);
            Box(tab,channel==i?Active:Hot(tab)?Hover:Ink,7);
            Dot(tab.Position+new Vector2(21,21.5f),12,Divider);
            Dot(tab.Position+new Vector2(21,21.5f),10,new Color(WorkshopInk(i)));
            Label(Channels[i],tab.Position.X+43,tab.GetCenter().Y,14,channel==i?High:Text,bold);
            Register(tab,()=>{ channel=n; SyncPaint(); QueueRedraw(); },"Edit "+Channels[i],PadFocus.Item);
        }
        float gap=(width-92)/Swatches.Length;
        for(int i=0;i<Swatches.Length;i++)
        {
            string code=Swatches[i];
            var swatch=new Rect2(x+gap*i,y+102,gap,40);
            if(code==WorkshopInk(channel) || Hot(swatch)) DrawCircle(swatch.GetCenter(),13.5f,Text,false,1.5f,true);
            Dot(swatch.GetCenter(),11,new Color(code));
            Register(swatch,()=>{PaintWorkshop(code);Repaint();},"#"+code.ToUpperInvariant(),PadFocus.Item);
        }
        paintButton=new(x+width-85,y+103,85,38);
        Button(paintButton,"Mix",TogglePaintMixer,"palette",mixing,"Mix a custom colour");
    }
}
