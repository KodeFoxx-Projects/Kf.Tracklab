using Godot;
using System;
using V=System.Numerics.Vector2;

namespace TrackLab;

public partial class Studio
{
    // Thin diagonal timing gates sweep across selected cuts. The long
    // sunset-to-rain pass deliberately has no raster, wipe or flash.
    void OpeningSweep(float at,float seconds,int direction=1)
    {
        float u=(opening-at)/seconds+.5f;
        if(u<=0 || u>=1) return;
        float w=Size.X,h=Size.Y,s=Math.Min(w/1280,h/720);
        if(s<=0) return;
        float gain=MathF.Sin(MathF.PI*u);
        float centre=Mathf.Lerp(-h*.46f,w+h*.46f,direction>0?u:1-u);
        Stripe(centre,3*s,new Color(Colors.White,.82f*gain));
        Stripe(centre-direction*15*s,7*s,new Color(SignalRed,.88f*gain));
        Stripe(centre-direction*45*s,31*s,new Color(Colors.White,.11f*gain));
        for(int i=1;i<=5;i++)
            Stripe(centre-direction*(58+i*18)*s,s,new Color(Colors.White,(.43f-i*.07f)*gain));
        float step=44*s;
        for(float y=h*.075f;y<h*.94f;y+=step)
        {
            float x=centre+.49f*(h*.5f-y);
            for(int j=1;j<=6;j++)
            {
                float tick=x-direction*step*j;
                var colour=new Color(Colors.White,gain*(.66f-j*.09f));
                Line(tick-4*s,y,tick+4*s,y,colour,1.4f*s);
                Line(tick,y-4*s,tick,y+4*s,colour,1.4f*s);
            }
        }
    }

    // The projected plan uses the same radius solver as a drag in the editor.
    // Leave the full 3D scene in place beneath it and let the last projection
    // settle exactly on its kerbs before the real cars enter the bend.
    Layout? runwayEditShot;
    float runwayEditTime=-1;
    int runwayApex;

    void UpdateRunwayEdit(float age)
    {
        if(age<.88f) return;
        float a=Mathf.SmoothStep(1.04f,1.72f,age);
        if(a==runwayEditTime || a<1 && a-runwayEditTime<.042f) return;
        runwayEditTime=a;
        if(a==1) runwayEditShot=shot;
        else
        {
            var c=filmAirport!.Course.Copy();
            var point=c.Points[2];
            c.Points[2]=point with { X=point.X-14*(1-a),Y=point.Y+18*(1-a),
                Radius=Mathf.Lerp(24,point.Radius,a) };
            runwayEditShot=Geometry.Build(c);
        }
        runwayApex=Array.FindIndex(runwayEditShot.Road,s=>s.Segment==2);
    }

    void DrawRunwayEdit(float age)
    {
        if(runwayEditShot==null || runwayApex<0) return;
        float fade=Mathf.SmoothStep(1.04f,1.32f,age)*(1-Mathf.SmoothStep(1.73f,2.03f,age));
        if(fade<=0) return;
        var road=runwayEditShot.Road;
        var apex=road[runwayApex];
        float s=Math.Min(Size.X/1280,Size.Y/720);
        Color chalk=new(new Color("acecff"),fade);
        Color light=new(Colors.White,fade);
        Color drag=new(SignalRed,fade);
        Box(new Rect2(Vector2.Zero,Size),new Color(new Color("071933"),.52f*fade));
        CornerRaster(age-1.04f,s,fade);
        Vector2 Project(V p)=>camera.UnprojectPosition(World(p));
        float half=filmAirport!.Course.Width*.5f;
        int first=Math.Max(0,runwayApex-60),last=Math.Min(road.Length-1,runwayApex+60);
        var prev=road[first];
        float pulse=apex.Distance-55+110*Mathf.SmoothStep(1.09f,1.91f,age);
        for(int i=first+1;i<=last;i++)
        {
            var point=road[i];
            var start=SurfaceMap.Right(prev.Tangent)*half;
            var end=SurfaceMap.Right(point.Tangent)*half;
            DrawLine(Project(prev.Position),Project(point.Position),
                new Color(SignalRed,(point.Distance<=pulse?.95f:.38f)*fade),4*s,true);
            for(int sign=-1;sign<=1;sign+=2)
            {
                bool striped=sign<0?prev.LeftKerb:prev.RightKerb;
                DrawLine(Project(prev.Position+start*sign),Project(point.Position+end*sign),
                    striped?(i%4<2?drag:light):chalk,(striped?7:2)*s,true);
            }
            prev=point;
        }
        var handle=Project(apex.Position);
        var vertex=Project(filmAirport.Course.Points[2].Position);
        DrawLine(vertex,handle,chalk,2*s,true);
        Dot(vertex,4*s,chalk);
        DrawArc(handle,23*s,0,Mathf.Tau,40,light,2*s,true);
        Dot(handle,13*s,drag); Dot(handle,5*s,light);
        var tip=handle+new Vector2(6,7)*s;
        DrawColoredPolygon([tip,tip+new Vector2(3,29)*s,tip+new Vector2(24,15)*s],light);

        float x=.073f*Size.X,y=.16f*Size.Y;
        Box(new(x,y,245*s,103*s),new Color(FilmBlack,.9f*fade));
        Box(new(x,y,5*s,103*s),drag);
        Label("03     /     TURN RADIUS",x+19*s,y+24*s,Mathf.RoundToInt(16*s),chalk,bold);
        Label(Number(runwayEditShot.Radii[2],"0.0")+" m",x+18*s,y+66*s,Mathf.RoundToInt(48*s),light,display);
        Label("KERBS     /     AUTO",Size.X-x,Size.Y-y,Mathf.RoundToInt(17*s),light,bold,1);
    }
}
