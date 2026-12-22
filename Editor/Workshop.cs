using Godot;
using System;
using System.Linq;

namespace TrackLab;

public partial class Studio
{
    bool workshopOpen,workshopHelmet,groupOpen;
    int workshopTab,designPage,brandPage,brandSlot;
    float galleryScroll;
    int numberPrefix=-1;
    Rect2 workshopButton,groupButton;
    static readonly string[] Surfaces=["Bodywork","Helmet"];
    static readonly string[] StyleTabs=["Designs","Sponsors","Number"];
    static readonly string[] HelmetTabs=["Designs","Sponsors"];
    bool InWorkshop=>workshopOpen && dialog==Dialog.Setup && !confirmExit && !mixOpen && !deskOpen;
    int CurrentDesign=>workshopHelmet?garage.HelmetDesign(ClassId):garage.Design(ClassId);
    int CurrentBrand=>garage.Sponsor(ClassId,brandSlot,workshopHelmet);
    string WorkshopInk(int i)=>workshopHelmet?garage.HelmetColour(ClassId,i):garage.Colour(ClassId,i);
    int Collection=>workshopTab==0?designPage:brandPage;
    const int PageSize=RaceDesigns.GroupSize;
    int CollectionCount=>((workshopTab==0?RaceDesigns.Count:SponsorMarks.Names.Length)+PageSize-1)/PageSize;
    // The gallery can change without renumbering saved partners or their art.
    static readonly Lazy<int[]> PartnerOrder=new(()=>{
        int[] featured=[54,55,0,1,2,3,4,5,6];
        return featured.Concat(Enumerable.Range(0,SponsorMarks.Names.Length).Except(featured)
            .OrderBy(i=>SponsorMarks.Names[i],StringComparer.OrdinalIgnoreCase)).ToArray();
    });
    static int PartnerPage(int id)=>Math.Max(0,Array.IndexOf(PartnerOrder.Value,id)/PageSize);

    void PaintWorkshop(string hex)
    {
        if(workshopHelmet) garage.PaintHelmet(ClassId,channel,hex);
        else garage.Paint(ClassId,channel,hex);
    }
    void WorkshopPage(Rect2 focus=default)
    {
        targets.Clear();
        padArea=focus;
        galleryScroll=0;
        QueueRedraw();
    }
    void OpenWorkshop()
    {
        FinishDrag();
        mixing=inspectDriver=workshopHelmet=groupOpen=false;
        workshopOpen=true;
        workshopTab=brandSlot=channel=0;
        designPage=Math.Max(0,CurrentDesign/PageSize);
        brandPage=PartnerPage(CurrentBrand);
        SyncPaint();
        AimShowroom();
        WorkshopPage();
    }
    void CloseWorkshop()
    {
        if(driverDraft!=null) CloseDriver(false);
        if(crewDraft!=null) CloseCrew(false);
        FinishDrag();
        workshopOpen=workshopHelmet=groupOpen=mixing=false;
        previewCar?.ShowHelmetOnly(false);
        showroomYaw=.85f; showroomPitch=.40f;
        AimShowroom();
        SyncPaint();
        WorkshopPage(workshopButton);
    }
    void ChangeSurface(int side)
    {
        if(mixing) FinishDrag();
        workshopHelmet=side==1;
        previewCar!.ShowHelmetOnly(workshopHelmet);
        mixing=groupOpen=false;
        if(workshopHelmet && workshopTab==2) workshopTab=0;
        designPage=Math.Max(0,CurrentDesign/PageSize);
        brandPage=PartnerPage(CurrentBrand);
        showroomYaw=workshopHelmet?.56f:.85f;
        showroomPitch=workshopHelmet?.2f:.4f;
        channel=0;
        SyncPaint();
        if(workshopTab==1) AimAtPlacement();
        else AimShowroom();
        WorkshopPage(padArea);
    }
    void EditTab(int tab)
    {
        groupOpen=mixing=false;
        workshopTab=tab;
        numberPrefix=-1;
        if(tab==1) AimAtPlacement();
        if(tab==2) { showroomYaw=.19f; showroomPitch=1.04f; AimShowroom(); }
        WorkshopPage(padArea);
    }
    string PlacementName(int slot)=>SponsorMarks.Placement(carClass,Variant,slot,workshopHelmet);
    void AimAtPlacement()
    {
        (showroomYaw,showroomPitch)=PlacementName(brandSlot) switch {
            "Brow"=>(.08f,.23f), "Back"=>(Mathf.Pi,.14f),
            "Temples"=>(1.47f,.12f), "Tail" or "Bumper"=>(2.93f,.28f),
            "Rear wing" or "Pod tops"=>(2.82f,.97f),
            "Nose" or "Bonnet"=>(.22f,.94f),
            "Endplates"=>(1.94f,.24f), "Front wing"=>(1.05f,.28f),
            _=>(1.28f,.22f)
        };
        AimShowroom();
    }
    void ChooseDesign(int index)
    {
        if(workshopHelmet) garage.SelectHelmetDesign(ClassId,index);
        else garage.SelectDesign(ClassId,index);
        Repaint();
    }
    void BrandAt(int index)
    {
        garage.SetSponsor(ClassId,brandSlot,index,workshopHelmet);
        Repaint();
    }
    void UsePartnerDesign()
    {
        if(!garage.UseSponsorColours(ClassId,workshopHelmet)) return;
        designPage=CurrentDesign/PageSize;
        Repaint();
    }
    void ChangeCollection(int index)
    {
        index=(index+CollectionCount)%CollectionCount;
        if(workshopTab==0) designPage=index;
        else brandPage=index;
        bool leaving=groupOpen;
        groupOpen=false;
        WorkshopPage(leaving?groupButton:padArea);
    }
    void CloseGroup()
    {
        groupOpen=false;
        WorkshopPage(groupButton);
    }
    void WorkshopBack()
    {
        if(driverDraft!=null) CloseDriver(false);
        else if(crewDraft!=null) CloseCrew(false);
        else if(groupOpen) CloseGroup();
        else if(mixing) TogglePaintMixer();
        else CloseWorkshop();
    }
    bool WorkshopPointer(InputEvent input)
    {
        if(!InWorkshop || drag!=Drag.None || mixing) return false;
        if(input is InputEventMouseButton { Pressed:true,ButtonIndex:MouseButton.Right })
        { WorkshopBack(); return true; }
        if(driverDraft!=null || crewDraft!=null || workshopTab==2) return false;
        if(input is InputEventPanGesture pan)
        {
            galleryScroll+=Math.Abs(pan.Delta.X)>Math.Abs(pan.Delta.Y)?pan.Delta.X:pan.Delta.Y;
            if(Math.Abs(galleryScroll)>=2.8f) ChangeCollection(Collection+Math.Sign(galleryScroll));
            return true;
        }
        if(input is not InputEventMouseButton { Pressed:true } mouse) return false;
        int direction=mouse.ButtonIndex switch {
            MouseButton.WheelUp or MouseButton.WheelLeft=>-1,
            MouseButton.WheelDown or MouseButton.WheelRight=>1,_=>0
        };
        if(direction==0) return false;
        ChangeCollection(Collection+direction);
        return true;
    }
    bool WorkshopButton(JoyButton button)
    {
        if(!InWorkshop || mixing) return false;
        if(button==JoyButton.B) { WorkshopBack(); return true; }
        if(crewDraft!=null)
        {
            if(button is JoyButton.LeftShoulder or JoyButton.RightShoulder)
                ChangeMember(button==JoyButton.LeftShoulder?-1:1);
            else if(button==JoyButton.X) ToggleCrewView();
            else return button==JoyButton.Y;
            return true;
        }
        if(driverDraft!=null)
        {
            if(button is JoyButton.LeftShoulder or JoyButton.RightShoulder)
                DriverPage(driverPage+(button==JoyButton.LeftShoulder?-1:1));
            else if(button==JoyButton.X) TogglePortrait();
            else return button==JoyButton.Y;
            return true;
        }
        if(button is JoyButton.LeftShoulder or JoyButton.RightShoulder)
        {
            if(workshopTab!=2) ChangeCollection(Collection+(button==JoyButton.LeftShoulder?-1:1));
            return true;
        }
        if(button==JoyButton.X) { ChangeSurface(workshopHelmet?0:1); return true; }
        return button==JoyButton.Y;
    }
    bool WorkshopKey(InputEventKey key)
    {
        if(!InWorkshop || mixing) return false;
        if(key.Keycode is Key.Escape or Key.Backspace) { WorkshopBack(); return true; }
        if(crewDraft!=null && key.Keycode is Key.Pageup or Key.Pagedown)
        {
            ChangeMember(key.Keycode==Key.Pageup?-1:1);
            return true;
        }
        if(driverDraft!=null && key.Keycode is Key.Pageup or Key.Pagedown)
        {
            DriverPage(driverPage+(key.Keycode==Key.Pageup?-1:1));
            return true;
        }
        if(driverDraft==null && crewDraft==null && workshopTab==2 && key.Keycode is >=Key.Key0 and <=Key.Key9 or >=Key.Kp0 and <=Key.Kp9)
        {
            int digit=(int)key.Keycode-(int)(key.Keycode>=Key.Kp0?Key.Kp0:Key.Key0);
            garage.SetNumber(ClassId,numberPrefix<0?digit:numberPrefix*10+digit);
            numberPrefix=numberPrefix<0?digit:-1;
            Repaint();
            return true;
        }
        if(key.Keycode is Key.Pageup or Key.Pagedown)
        {
            if(workshopTab!=2) ChangeCollection(Collection+(key.Keycode==Key.Pageup?-1:1));
            return true;
        }
        if(key.Keycode is Key.Q or Key.E)
        {
            showroomYaw+=key.Keycode==Key.Q?-.28f:.28f;
            AimShowroom(); QueueRedraw(); return true;
        }
        if(key.Keycode is Key.Enter or Key.KpEnter && !keyboardFocus)
        {
            keyboardFocus=true; padArea=FocusedTarget().Area;
            QueueRedraw(); return true;
        }
        return false;
    }

    string GroupName(int index)
    {
        int first=index*PageSize;
        if(workshopTab==0) return RaceDesigns.All[first].Group;
        if(index==0) return "Featured";
        int last=Math.Min(first+PageSize,SponsorMarks.Names.Length)-1;
        string BrandName(int i)=>SponsorMarks.Names[PartnerOrder.Value[i]];
        return first==last?BrandName(first):$"{BrandName(first)} – {BrandName(last)}";
    }
    void CollectionPicker(float x,float y,float width)
    {
        groupButton=new(x+48,y,width-96,37);
        Button(new(x,y,40,37),"‹",()=>ChangeCollection(Collection-1),hint:"Previous group");
        Button(new(x+width-40,y,40,37),"›",()=>ChangeCollection(Collection+1),hint:"Next group");
        Button(groupButton,FitLabel(GroupName(Collection),bold,14,groupButton.Size.X-46)+"     ▾",()=>{
            groupOpen=true;
            WorkshopPage(GroupArea(Collection));
        },hint:"Choose a group");
    }
    // Column-major order follows the first Down press and the Tab sequence.
    int GroupRows=>(CollectionCount+2)/3;
    Rect2 GroupArea(int i)
    {
        var panel=GaragePanel;
        float width=(panel.Size.X-96)/3;
        return new(panel.Position.X+54+i/GroupRows*width,
            panel.GetCenter().Y+22-GroupRows*26+(i%GroupRows)*52,width-12,42);
    }
    void DrawGroupList()
    {
        targets.Clear();
        Register(new(Vector2.Zero,Size),CloseGroup);
        Box(GaragePanel,new Color("060913ca"),16);
        var start=GroupArea(0).Position;
        var pop=new Rect2(start.X-20,start.Y-64,GaragePanel.Size.X-68,GroupRows*52+74);
        FloatBox(pop,12); Box(pop,Panel,12);
        Label(workshopTab==0?$"Browse {RaceDesigns.Count} designs":$"Browse {Garage.SponsorCount} sponsors",
            start.X,start.Y-32,21,Text,bold);
        Label(usingPad?"B   Back":"Esc   Back",pop.End.X-74,start.Y-32,14,Dim,bold,1);
        IconButton(new(pop.End.X-52,start.Y-50,36,36),"close",CloseGroup,"Close groups");
        for(int i=0;i<CollectionCount;i++)
        {
            int n=i;
            var area=GroupArea(i);
            string name=GroupName(i);
            Button(area,FitLabel(name,bold,14,area.Size.X-26),()=>ChangeCollection(n),
                primary:i==Collection,hint:"Browse "+name,padDefault:i==Collection);
        }
    }

    void PaintTile(Rect2 tile,Design design)
    {
        Color body=new(design.Main),stripe=new(design.Second),trim=new(design.Accent);
        float x=tile.Position.X+7,y=tile.Position.Y+7,w=tile.Size.X-14;
        Box(new(x,y,w,35),body,4);
        void Ribbon(float a,float b,float size,Color colour)
        {
            DrawColoredPolygon([new(x+a*w,y),new(x+(a+size)*w,y),
                new(x+(b+size)*w,y+35),new(x+w*b,y+35)],colour);
        }
        switch(design.Scheme%5)
        {
            case 0: Ribbon(.08f,.36f,.51f,stripe); Ribbon(.045f,.325f,.053f,trim); break;
            case 1: Ribbon(.14f,.38f,.46f,stripe); Ribbon(.82f,.55f,.13f,trim); break;
            case 2: Ribbon(.33f,.2f,.34f,stripe); Ribbon(.36f,.23f,.028f,trim); Ribbon(.61f,.48f,.028f,trim); break;
            case 3: Box(new(x,y+21,w,14),stripe); Box(new(x,y+16,w,2),trim); break;
            default: Ribbon(.43f,.12f,.4f,stripe); Ribbon(.87f,.56f,.07f,trim); break;
        }
    }
    void DesignGallery(float x,float y,float w)
    {
        int current=CurrentDesign;
        Label("Collection",x,y+12,16,Text,bold);
        Label($"{designPage+1}  /  {CollectionCount}",x+w,y+12,14,Dim,bold,1);
        CollectionPicker(x,y+34,w);
        float column=(w-16)/3;
        for(int i=0;i<PageSize;i++)
        {
            int id=designPage*PageSize+i;
            if(id>=RaceDesigns.Count) break;
            var entry=RaceDesigns.All[id];
            Rect2 tile=new(x+i%3*(column+8),y+85+i/3*81,column,73);
            if(current==id) Box(tile.Grow(2),Accent,9);
            Box(tile,Hot(tile)?Hover:Ink,7);
            PaintTile(tile,entry);
            Label(entry.Name,tile.Position.X+9,tile.End.Y-16,13,current==id?High:Text,bold,0,column-14);
            Register(tile,()=>ChooseDesign(id),"Apply "+entry.Name,current==id?PadFocus.Initial:PadFocus.Item);
        }
        Button(new(x,y+341,w,39),workshopHelmet?"Use original helmet":"Return to standard patterns",()=>ChooseDesign(-1));
        Label("Pick a design, then fine-tune its three colours.",x,y+409,14,Dim,medium,0,w);
    }
    void SponsorGallery(float x,float y,float w)
    {
        float col=(w-16)/3;
        for(int i=0;i<3;i++)
        {
            int slot=i,id=garage.Sponsor(ClassId,i,workshopHelmet);
            Rect2 a=new(x+i*(col+8),y,col,54);
            if(i==brandSlot) Box(a.Grow(2),Accent,8);
            Box(a,Hot(a)?Hover:Ink,6);
            Label((i==0?"Main":"P"+i)+" · "+PlacementName(i),a.Position.X+8,y+15,12,Dim,bold,0,col-14);
            Label(id<0?"Empty":SponsorMarks.Names[id],a.Position.X+10,y+36,14,Text,bold,0,col-17);
            Register(a,()=>{brandSlot=slot; brandPage=PartnerPage(CurrentBrand); AimAtPlacement(); WorkshopPage(padArea);},
                "Choose placement "+(i+1),PadFocus.Item);
        }
        CollectionPicker(x,y+69,w);
        var atlas=SponsorMarks.Texture(this);
        for(int i=0;i<PageSize;i++)
        {
            int position=brandPage*PageSize+i;
            if(position>=SponsorMarks.Names.Length) break;
            int id=PartnerOrder.Value[position];
            Rect2 tile=new(x+i%3*(col+8),y+119+i/3*73,col,65);
            if(id==CurrentBrand) Box(tile.Grow(2),Accent,9);
            bool light=SponsorMarks.LightTile(id);
            Color surface=light?new("e6e9ef"):new("222530");
            if(Hot(tile)) surface=surface.Lerp(Accent,.24f);
            Box(tile,surface,7);
            float width=Math.Min(col-18,93);
            DrawTextureRectRegion(atlas,new Rect2(tile.GetCenter().X-width/2,tile.Position.Y+5,width,width/3),SponsorMarks.Region(id));
            Label(SponsorMarks.Names[id],tile.GetCenter().X,tile.End.Y-14,12,light?new Color("161924"):Colors.White,bold,.5f,col-12);
            Register(tile,()=>BrandAt(id),"Apply "+SponsorMarks.Names[id],PadFocus.Item);
        }
        int main=garage.Sponsor(ClassId,0,workshopHelmet);
        Button(new(x,y+351,col,38),"Clear slot",CurrentBrand<0?null:()=>BrandAt(-1),hint:"Clear sponsor");
        Button(new(x+col+8,y+351,w-col-8,38),"Use main sponsor colours",main<0?null:UsePartnerDesign,
            hint:"Use main sponsor colours");
        string tip=main<0?"Pick a main sponsor to unlock its colours.":
            brandSlot!=0?$"Partner {brandSlot}   ·   {PlacementName(brandSlot)}   /   Keeps your paint.":
            CurrentDesign==RaceDesigns.ForSponsor(main)?$"{SponsorMarks.Names[main]} colours selected. Fine-tune them on the left.":
            $"Main sponsor   ·   Apply {RaceDesigns.All[RaceDesigns.ForSponsor(main)].Name} or keep your paint.";
        Label(tip,x,y+410,14,Dim,medium,0,w);
    }
    void NumberPanel(float x,float y,float w)
    {
        int number=garage.Number(ClassId);
        Box(new(x,y,w,83),Ink,7);
        Label("Race number",x+19,y+26,18,Text,bold);
        Label("Type 0–99 or pick both digits.",x+19,y+54,14,Dim);
        Label(number.ToString(),x+w-21,y+42,54,High,display,1);
        float step=(w+6)/5;
        for(int place=0;place<2;place++)
        {
            bool tens=place==0;
            int value=tens?number/10:number%10;
            float top=y+104+place*156;
            Label(tens?"Tens":"Units",x,top+10,15,Text,bold);
            for(int i=0;i<10;i++)
            {
                int digit=i;
                Button(new(x+i%5*step,top+35+(i/5)*52,step-6,45),i.ToString(),()=>{
                    numberPrefix=-1;
                    int now=garage.Number(ClassId);
                    garage.SetNumber(ClassId,tens?digit*10+now%10:now/10*10+digit);
                    Repaint();
                },primary:i==value,hint:(tens?"Tens ":"Units ")+i);
            }
        }
    }
}
