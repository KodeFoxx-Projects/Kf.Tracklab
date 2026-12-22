using Godot;
using System;

namespace TrackLab;

public partial class Studio
{
    sealed record LoadingBrief(string Title,string Fact,string Stats,Vector2[] Outline,Vector2? Highlight);
    LoadingBrief? loadingBrief;

    // Build once from the same fitted road the player is about to drive.
    // Never use a template name to infer the geometry of an edited layout.
    static LoadingBrief DescribeCircuit(Circuit course,Layout road)
    {
        if(course.PrivatePreview)
            return new("Private circuit","Circuit details are hidden for this preview.","",[],null);
        string title=string.IsNullOrWhiteSpace(course.Name)?"Untitled circuit":course.Name;
        if(road.Road.Length<2 || road.Length<1)
            return new(title,"Place two points to draw your first straight.","Draft",[],null);
        var (lo,hi)=Bounds(road);
        float scale=Math.Min(216/Math.Max(1,hi.X-lo.X),108/Math.Max(1,hi.Y-lo.Y));
        Vector2 At(Sample p)=>Screen(p.Position-(lo+hi)*.5f)*scale;
        int n=Math.Min(320,road.Road.Length);
        var outline=new Vector2[n];
        for(int i=0;i<n;i++) outline[i]=At(road.Road[(int)((long)i*(road.Road.Length-1)/(n-1))]);
        string distance=road.Length>=1000?Number(road.Length/1000,"0.000")+" km":Number(road.Length,"0.#")+" m";
        string width=Number(course.Width)+" m";
        string stats=distance+"   ·   "+road.Corners+(road.Corners==1?" turn":" turns")+"   ·   "+width+" wide";
        string fact=course.Closed?"The track is "+width+" wide.":"This open layout runs for "+distance+" from end to end.";
        Vector2? focus=null;
        float tightest=float.PositiveInfinity;
        foreach(var p in road.Road)
        {
            int knot=p.Segment,turn=road.TurnNumber(knot);
            if(turn<=0 || (uint)knot>=road.Radii.Length) continue;
            float radius=road.Radii[knot];
            if(!(radius>=.1f && radius<tightest)) continue;
            tightest=radius;
            focus=At(p);
            fact=$"Turn {turn} is the tightest bend, with a radius of {Number(radius)} m.";
        }
        return new(title,fact,stats,outline,focus);
    }

    void DrawLoadingRoute(LoadingBrief brief,float x,float y)
    {
        if(brief.Outline.Length<2) return;
        DrawSetTransform(new Vector2(x,y));
        DrawPolyline(brief.Outline,new Color("080914db"),8,true);
        DrawPolyline(brief.Outline,Colors.White,3.2f,true);
        if(brief.Highlight is {} point)
        {
            Dot(point,10,new Color("080914"));
            Dot(point,8,Colors.White);
            Dot(point,5,SignalRed);
        }
        DrawSetTransform(Vector2.Zero);
    }
}
