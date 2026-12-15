using Godot;
using System;
using System.Globalization;
using V = System.Numerics.Vector2;

namespace TrackLab;
public partial class Studio
{
    static string TimeLabel(float seconds) => seconds<=0 ? "–:––.–––" :
        TimeSpan.FromSeconds(seconds).ToString(@"m\:ss\.fff",CultureInfo.InvariantCulture);
    static readonly Color White = new("ffffff"), Soft = new("d1d7de"), Shade = new("070a12"),
        Violet = new("e4aaff"), GlassEdge = new("ffffff30");
    static readonly string[] CameraNames = ["Chase","Top-down","Circuit","TV"];
    float controlsTime;
    bool hudHidden;

    void NextBroadcast()
    {
        SetBroadcast((broadcast+1)%BroadcastNames.Length);
        playtest?.Write("camera",DrivingContext());
        SavePreferences(); controlsTime=2.4f; QueueRedraw();
    }
    void ToggleHud()
    {
        hudHidden=!hudHidden;
        controlsTime=hudHidden?0:3.6f;
        QueueRedraw();
    }
    // A compact broadcast graphic stays legible against bright sky and white kerbs.
    // Using a dark fade also keeps the timing colours consistent in every app theme.
    void Glass(float x,float y,float width,float height,float from=.78f,float to=.54f,float cut=10)
    {
        var a=new Color(Shade,from);
        var b=new Color(Shade,to);
        DrawPolygon(new Vector2[]{new(x,y),new(x+width,y),new(x+width,y+height-cut),
            new(x+width-cut,y+height),new(x,y+height)}, new Color[]{a,b,b,b,a});
        Line(x,y,x+width,y,GlassEdge);
    }

    void Tower(float x,float y)
    {
        const float width=221;
        float r=x+width-14;
        Glass(x,y,width,36,.88f,.66f,0);
        Icon("mark",new(x+19,y+18),Accent,25);
        Label(track.Name.ToUpperInvariant(),x+40,y+16,20,White,display,0,width-49);
        Line(x,y+36,x+width,y+36,Accent,2);
        y+=40;
        Glass(x,y,width,69,.85f,.55f,0);
        Label($"LAP {race.Lap:00}",x+13,y+15,13,Soft,bold);
        Label(race.Phase,r,y+15,12,White,bold,1);
        Label(TimeLabel(race.LapTime),x+11,y+43,36,race.LapValid?White:CoastColor,display);
        var active=new Color(Accent,.9f);
        for(int i=0;i<3;i++)
        {
            float pos=r-i*8;
            DrawColoredPolygon(new Vector2[]{new(pos-5,y+36),new(pos,y+36),new(pos-9,y+55),new(pos-14,y+55)},
                new Color(active,.95f-.29f*i));
        }
        y+=71;
        Glass(x,y,width,80,.72f,.55f,0);
        void Row(float by,string name,float time,Color color)
        {
            Label(name,x+13,by,13,Soft);
            Label(TimeLabel(time),r,by,14,time>0?color:Soft,bold,1);
        }
        Row(y+15,"Last",race.LastLap,White);
        Row(y+40,"Session best",race.BestLap,White);
        Row(y+65,"Car record",times.Best[0],Violet);
        y+=82;
        Glass(x,y,width,116,.71f,.54f);
        Label("SECTOR",x+13,y+15,10,Soft,bold);
        Label("LAST",x+129,y+15,10,Soft,bold,1);
        Label("BEST",r,y+15,10,Soft,bold,1);
        for(int i=0;i<3;i++)
        {
            float by=y+40+27*i;
            bool now=race.Sector==i+1;
            if(now)
            {
                Box(new(x,by-12,width,24),new Color(White,.09f));
                Box(new(x,by-12,3,24),Accent);
            }
            Label("S"+(i+1),x+13,by,13,White,bold);
            float last=race.LastSectors[i], best=times.Best[i+1];
            Label(last>0?Number(last,"0.000"):"–",x+129,by,13,White,bold,1);
            Label(best>0?Number(best,"0.000"):"–",r,by,13,best>0?Violet:Soft,bold,1);
        }
    }

    Vector2[] outline=Array.Empty<Vector2>();
    V raceMapOrigin;
    float raceMapScale;
    Vector2 MapPoint(V p) => Screen(p-raceMapOrigin)*raceMapScale;
    void BuildRaceMap()
    {
        var (lo,hi)=Bounds(layout);
        raceMapOrigin=(hi+lo)/2;
        raceMapScale=Math.Min(173/Math.Max(hi.X-lo.X,1),118/Math.Max(hi.Y-lo.Y,1));
        int count=Math.Min(540,layout.Road.Length);
        outline=new Vector2[count];
        for(int i=0;i<count;i++) outline[i]=MapPoint(layout.Road[(int)((long)i*(layout.Road.Length-1)/(count-1))].Position);
    }
    void Locator()
    {
        bool map=angle!=Chase.Circuit;
        if(map)
        {
            DrawSetTransform(new Vector2(Size.X-128,150));
            DrawPolyline(outline,new Color(Shade,.69f),6.2f,true);
            DrawPolyline(outline,new Color(White,.94f),2.6f,true);
            for(int i=0;i<3;i++)
            {
                var pos=MapPoint(OnLap(layout.StartDistance+(i==0?0:guide!.Sectors[i-1])));
                Dot(pos,4.3f,Shade); Dot(pos,2.7f,i==0?White:CoastColor);
            }
        }
        var p=map?MapPoint(race.Position):camera.UnprojectPosition(model.Position);
        Dot(p,9,new Color(Shade,.64f));
        Dot(p,7.3f,White); Dot(p,5.4f,Accent);
        if(map) DrawSetTransform(Vector2.Zero);
    }
    void Dash(float cx,float y)
    {
        var c=new Vector2(cx,y);
        const float left=214;
        // The circular tach overlaps both wings of the lower dash.
        for(int sign=-1;sign<=1;sign+=2)
        {
            Vector2 Point(float dx,float dy)=>c+new Vector2(sign*dx,dy);
            Color inboard=new(Shade,.81f),edge=new(Shade,.42f);
            var vertices=new Vector2[]{Point(35,-32),Point(left,-32),Point(left-12,32),Point(35,32)};
            DrawPolygon(vertices,new Color[]{inboard,edge,edge,inboard});
            DrawLine(vertices[0],vertices[1],GlassEdge,1,true);
        }
        Label(Number(race.Speed*3.6f,"0"),cx-119,y-4,46,White,display,1);
        Label("km/h",cx-108,y+8,15,Soft,bold);
        Dot(c,57,new Color(Shade,.78f));
        DrawArc(c,57,-Mathf.Pi,Mathf.Pi,96,GlassEdge,1,true);
        for(int i=0;i<29;i++)
        {
            float a=Mathf.DegToRad(142+256*i/28f);
            Color color=i<17?GoColor:i<24?CoastColor:SlowColor;
            var u=new Vector2(MathF.Cos(a),MathF.Sin(a));
            DrawLine(c+u*42,c+u*51,race.Rpm*29>i?color:new Color(White,.17f),4.4f,true);
        }
        Label(race.Gear<0?"R":race.Gear.ToString(),cx-1,y-6,52,White,display,.5f);
        Label("GEAR",cx,y+29,10,Soft,bold,.5f);
        void Pedal(float by,string title,float ratio,Color color)
        {
            Label(title,cx+70,by,11,White,bold);
            Box(new(cx+119,by-4,70,8),new Color(White,.19f));
            if(ratio>.01f) Box(new(cx+119,by-4,70*ratio,8),color);
        }
        Pedal(y-11,"GAS",race.Throttle,GoColor);
        Pedal(y+11,"BRAKE",race.Brake,SlowColor);
    }
    void Instruments(float w,float y)
    {
        const float left=24;
        float right=w-left;
        string surface=race.Surface==Surface.WhiteLine?"White line":race.Surface.ToString();
        Glass(left,y,218,87,.76f,.47f);
        Box(new(left,y,3,25),Accent);
        Label(race.AutoDrive?"AI DRIVER":"MANUAL",left+13,y+15,12,White,bold);
        Label(race.DriverStatus,left+204,y+15,11,White,bold,1);
        Line(left+12,y+30,left+204,y+30,GlassEdge);
        Label(race.AutoDrive?"Track learned":"Grip surface",left+13,y+46,13,Soft);
        Label(race.AutoDrive?Number(race.Learned*100,"0")+"%":surface,left+204,y+46,13,White,bold,1);
        Label(race.AutoDrive?"Target":"Run plan",left+13,y+69,13,Soft);
        Label(race.AutoDrive?Number(race.TargetSpeed*3.6f,"0")+" km/h":PlanNames[(int)program],left+204,y+69,13,White,bold,1);
        Glass(right-208,y,208,87,.47f,.77f);
        Label(CurrentModel.ToUpperInvariant(),right-195,y+14,16,White,display);
        Label(surface.ToUpperInvariant(),right-14,y+15,11,White,bold,1);
        Line(right-195,y+30,right-14,y+30,GlassEdge);
        void Detail(float x,string label,string value,bool warn)
        {
            Label(label,x,y+46,10,Soft,bold,.5f);
            Label(value,x,y+66,15,warn?CoastColor:White,bold,.5f);
        }
        Detail(right-169,"TYRES",Number(race.TyreTemp,"0")+" °C",race.TyreTemp>112);
        Detail(right-100,"WEAR",Number(race.Wear*100,"0.0")+"%",race.Wear>.7f);
        Detail(right-39,"FUEL",Number(race.Fuel*100,"0")+"%",race.Fuel<.12f);
    }
}
