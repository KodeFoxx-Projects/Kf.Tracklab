using Godot;
using System;
using V = System.Numerics.Vector2;

namespace TrackLab;

public partial class Studio
{
    const float PickBendAt=.56f;

    void BeginCornerEdit()
    {
        editIndex=OpeningShots[filmIndex].Section!.Value;
        originalBend=film!.Points[editIndex];
    }

    void FilmCornerEdit(float age)
    {
        // Start tight and drag out to the exact bend the next camera flies over.
        // Keep the expensive scenery pass out of the intermediate drag frames.
        float drag=Mathf.SmoothStep(.62f,1.26f,age);
        if (drag!=editTime && (drag==1 || drag-editTime>=.025f))
        {
            film!.Points[editIndex]=drag==1 ? originalBend :
                originalBend with { Radius=Mathf.Lerp(19,originalBend.Radius,drag) };
            shot=drag==1 ? miniatures[film.Name] : Geometry.Build(film);
            world.Rebuild(film,shot,editTime>=0 && drag<1);
            if (editTime<0 || drag==1) details.Build(film,shot,world);
            editTime=drag;
        }

        float zoom=Mathf.SmoothStep(.30f,1.71f,age);
        var bend=originalBend.Position;
        var pair=V.Lerp(film!.Points[editIndex-1].Position,bend,.5f);
        var apex=Array.Find(shot.Road,p=>p.Segment==editIndex);
        camera.SetOrthogonal(Mathf.Lerp(427,82,zoom),1,4000);
        camera.Position=World(V.Lerp(pair,apex.Position-apex.Tangent*5,zoom),1250);
        camera.Rotation=new Vector3(-Mathf.Pi/2,.20f+.055f*zoom,0);
    }

    void TraceRepairs(Sample apex,float reveal)
    {
        // Sample the final seal shapes from the very same road station and
        // offset that the asphalt shader and the tyre contacts use.
        float half=film!.Width*.5f;
        var ink=new Color(new Color("73f3e0"),.54f*reveal);
        float thickness=.42f*Size.Y/camera.Size;
        for(float d=apex.Distance-23;d<apex.Distance+25;d+=.4f)
        {
            var sample=shot.Road[SurfaceMap.Interval(shot.Road,d)];
            var centre=OnTrack(shot,d);
            var right=SurfaceMap.Right(sample.Tangent);
            Vector2 Point(float x)=>camera.UnprojectPosition(World(centre+right*x));
            float start=-half;
            bool painting=false;
            for(float x=-half;x<=half+.25f;x+=.25f)
            {
                bool patched=x<=half && RoadPaving.At(film,sample,d,x)==RoadFinish.Patched;
                if(patched && !painting) start=x;
                if(!patched && painting) DrawLine(Point(start),Point(x),ink,thickness);
                painting=patched;
            }
        }
    }

    void CornerRaster(float age,float s,float opacity=1)
    {
        // Register with the grid under the film. A single CRT sweep picks out
        // the finer divisions before the pointer starts dragging the radius.
        float w=Size.X,h=Size.Y,step=64+age*6;
        float x0=opening*32%step, y0=opening*12%step;
        float scan=h*(age*1.35f-.12f);
        Color ink=new("a0eaff");
        for(float x=x0-step*.5f;x<w;x+=step)
            Line(x,0,x,h,new Color(ink,.077f*opacity));
        for(float y=y0-step*.5f;y<h;y+=step)
        {
            Line(0,y,w,y,new Color(ink,.077f*opacity));
            float row=y+step*.5f;
            float pulse=1-Mathf.SmoothStep(0,.14f*h,Math.Abs(scan-row));
            var tick=new Color(ink,(.41f+.43f*pulse)*opacity);
            float arm=(3+3*pulse)*s;
            for(float x=x0;x<w;x+=step*2)
            {
                Line(x-arm,row,x+arm,row,tick);
                Line(x,row-arm,x,row+arm,tick);
            }
        }
        if(scan>h*1.22f) return;
        for(int i=0;i<42;i++)
        {
            float y=scan-i*h*.005f;
            Line(0,y,w,y,new Color(ink,.15f*opacity*(1-i/42f)),s);
        }
        Line(0,scan,w,scan,new Color(ink,.42f*opacity),2*s);
    }

    void CornerTrace(float age,float start,float end,float s)
    {
        // Draw the two live bends in driving order, through the changing
        // fillet and on to its exit. Keep a thin trace after the head passes.
        float from=start-85, to=end+130;
        float head=Mathf.Lerp(from,to,Math.Clamp((age-.05f)/1.53f,0,1));
        Vector2 At(float distance)=>camera.UnprojectPosition(World(OnTrack(shot,distance)));
        var previous=At(from);
        for(float d=from;d<head;d+=3)
        {
            var point=At(Math.Min(head,d+3));
            float glow=1-Mathf.SmoothStep(0,98,head-d);
            DrawLine(previous,point,new Color(SignalRed,.62f+.38f*glow),(3+2*glow)*s,true);
            previous=point;
        }
        if(head<=from || head>=to) return;
        Dot(previous,13*s,new Color(SignalRed,.28f));
        Dot(previous,6*s,SignalRed);
        Dot(previous,3*s,Colors.White);
    }

    void CornerCaption(float age,float s)
    {
        // Slide in as the pointer leaves the bottom-left control.
        float enter=Mathf.SmoothStep(.39f,.79f,age);
        if(enter<=0) return;
        float w=Size.X,h=Size.Y;
        var clear=new Color(FilmBlack,0);
        DrawPolygon(new Vector2[]{new(0,h*.48f),new(w*.68f,h*.48f),new(w*.68f,h),new(0,h)},
            new Color[]{clear,clear,clear,new(FilmBlack,.93f*enter)});
        float x=w*.072f-(1-enter)*460*s,y=h*.782f;
        Label("01     /     CIRCUIT DESIGNER",x+5*s,y-48*s,Mathf.RoundToInt(15*s),Colors.White,bold);
        Box(new Rect2(x+5*s,y-30*s,44*s,4*s),SignalRed);
        Label("SHAPE THE TRACK",x,y+14*s,Mathf.RoundToInt(68*s),Colors.White,display);
    }

    void DrawCornerEdit(float age)
    {
        // Geometry starts each segment at the apex. The cursor stays attached
        // to that sample during both the zoom and the changing radius.
        var road=shot.Road;
        int first=Array.FindIndex(road,p=>p.Segment==editIndex-1);
        int next=Array.FindIndex(road,first,p=>p.Segment==editIndex);
        Vector2 Project(V p)=>camera.UnprojectPosition(World(p));
        Vector2 a=Project(road[first].Position), b=Project(road[next].Position);
        bool picked=age>=PickBendAt;
        int index=picked ? next : first;
        var apex=road[index];
        var handle=picked ? b : a;
        float radius=shot.Radii[apex.Segment];
        float s=Math.Min(Size.X/1280,Size.Y/720);
        CornerRaster(age,s);
        float reveal=Mathf.SmoothStep(1.26f,1.49f,age);
        if(reveal>0) TraceRepairs(apex,reveal);
        CornerTrace(age,road[first].Distance,road[next].Distance,s);

        // Recolour just the selected inside kerb over the blue camera grade.
        // Read its endpoints from the live road so the stripes grow with it.
        bool Inside(Sample p)=>apex.LeftKerb ? p.LeftKerb : p.RightKerb;
        float side=apex.LeftKerb ? -1 : 1;
        V Offset(Sample p,float metres)=>p.Position+SurfaceMap.Right(p.Tangent)*(side*metres);
        int begin=index;
        while (begin>0 && Inside(road[begin-1])) begin--;
        float edge=film!.Width*.5f+1.125f;
        float width=Math.Max(4*s,2.25f*Size.Y/camera.Size);
        for(int i=begin;i<road.Length-1 && Inside(road[i]);i++)
        {
            var from=Project(Offset(road[i],edge));
            var to=Project(Offset(road[i+1],edge));
            DrawLine(from,to,(int)((road[i].Distance-road[begin].Distance)/4)%2==0 ?
                KerbColour(film.KerbStripe??Circuit.DefaultStripe) : KerbColour(film.KerbBand??Circuit.DefaultBand),width,true);
        }

        var centre=Project(Offset(apex,radius));
        DrawDashedLine(centre,handle,new Color(Colors.White,.86f),2*s,7*s);
        DrawLine(centre-Vector2.One*6*s,centre+Vector2.One*6*s,Colors.White,2*s,true);
        var cross=new Vector2(6,-6)*s;
        DrawLine(centre-cross,centre+cross,Colors.White,2*s,true);
        var other=picked ? a : b;
        Dot(other,10*s,FilmBlack);
        Dot(other,6*s,Colors.White);
        float pulse=picked ? 1-Mathf.SmoothStep(PickBendAt,.88f,age) : 0;
        DrawCircle(handle,(23+14*pulse)*s,SignalRed,false,2*s,true);
        Dot(handle,15*s,SignalRed);
        Dot(handle,6*s,Colors.White);

        CornerCaption(age,s);
        var card=Size*new Vector2(.075f,.15f);
        Box(new Rect2(card,new Vector2(256,112)*s),FilmBlack);
        Box(new Rect2(card,new Vector2(6,112)*s),SignalRed);
        string field=reveal>.1f?"SURFACE":"RADIUS";
        Label($"BEND  {apex.Segment+1:00}     /     {field}",card.X+24*s,card.Y+26*s,
            Mathf.RoundToInt(16*s),Colors.White,bold);
        if(reveal>.1f)
            Label("PATCHED",card.X+22*s,card.Y+72*s,Mathf.RoundToInt(43*s),new Color("73f3e0"),display);
        else
            Label(Number(radius,"0.0")+" m",card.X+22*s,card.Y+72*s,
                Mathf.RoundToInt(53*s),Colors.White,display);

        var tip=a.Lerp(b,Mathf.SmoothStep(.09f,PickBendAt,age));
        tip=tip.Lerp(Project(OnTrack(shot,apex.Distance-14)),Mathf.SmoothStep(1.24f,1.49f,age));
        tip+=new Vector2(4,4)*s;
        Vector2 Point(float x,float y)=>tip+new Vector2(x,y)*(s*(1-.18f*pulse));
        Vector2[] arrow={tip,Point(2,34),Point(11,26),Point(19,42),Point(27,38),
            Point(19,22),Point(31,21)};
        DrawColoredPolygon(arrow,Colors.White);
        DrawPolyline(arrow,FilmBlack,3*s,true);
        DrawLine(arrow[^1],tip,FilmBlack,3*s,true);
    }
}
