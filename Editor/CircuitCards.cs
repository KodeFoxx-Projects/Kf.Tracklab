using Godot;
using System;
using System.Collections.Generic;

namespace TrackLab;

public partial class Studio
{
    Circuit[] libraryEntries=[];
    readonly Dictionary<int,Layout> libraryPageMaps=new();

    // Compose the graphic separately from the scene. The same background can
    // be used after renaming a route or changing theme and input device.
    void DrawCircuitArt(Circuit course,Layout road,Rect2 area,bool lit,string? label=null,int route=0)
    {
        bool tiny=area.Size.Y<58, full=label!=null;
        float x=area.Position.X,y=area.Position.Y,w=area.Size.X,h=area.Size.Y;
        var image=Postcard(course);
        Box(area,new Color("1d3043"));
        if(image!=null)
        {
            Vector2 size=image.GetSize();
            float scale=Math.Max(w/size.X,h/size.Y)*(lit?1.04f:1);
            var extent=area.Size/scale;
            DrawTextureRectRegion(image,area,new Rect2((size-extent)/2,extent));
        }
        var night=new Color("07122b");
        DrawPolygon([area.Position,new(area.End.X,y),area.End,new(x,area.End.Y)],
            [new(night,.04f),new(night,.02f),new(night,.46f),new(night,.72f)]);
        Color tint=course.VenueId switch { Heathrow.Id=>new("4be6ee"),Antwerp.Id=>new("ffad54"),
            _=>course.Forest?new("84ffc4"):new("ffdf67") };
        if(full)
        {
            Box(new(x,y,Math.Max(105,Measure(label!,11,bold)+51),24),new Color("071124dd"));
            Label(route.ToString("00"),x+9,y+12,13,tint,bold);
            Label(label!,x+35,y+12,11,White,bold);
            KerbSample(new(area.End.X-74,y+8,64,9),KerbStyle.From(course),2);
        }
        if(road.Road.Length<2 || road.Length<1)
        {
            Center("Draft",area,14,White,bold);
            return;
        }
        // Keep the real road proportions. Outline and timing dot remain
        // readable across both bright sky and dark tree lines.
        var (lo,hi)=Bounds(road);
        float margin=tiny?6:11, cap=full?24:0;
        float fit=Math.Min((w-2*margin)/Math.Max(hi.X-lo.X,1),(h-2*margin-cap)/Math.Max(hi.Y-lo.Y,1));
        Vector2 centre=area.GetCenter()+new Vector2(0,cap*.5f);
        Vector2 At(Sample sample)=>centre+Screen(sample.Position-(lo+hi)*.5f)*fit;
        int stride=Math.Max(1,road.Road.Length/(tiny?110:260));
        var trace=new Vector2[(road.Road.Length-2)/stride+2];
        for(int i=0;i<trace.Length-1;i++) trace[i]=At(road.Road[i*stride]);
        trace[^1]=At(road.Road[^1]);
        float thickness=tiny?2:full?4:3;
        DrawPolyline(trace,new Color("071124ce"),thickness+(tiny?2:4),true);
        DrawPolyline(trace,lit?tint:White,thickness,true);
        int start=Array.FindIndex(road.Road,p=>p.Distance>=road.StartDistance);
        var pin=At(road.Road[Math.Max(0,start)]);
        Dot(pin,thickness+2,new Color("0d1426"));
        Dot(pin,thickness+1,lit?White:tint);
        if(lit) Box(new(x,area.End.Y-3,w,3),tint);
    }
}
