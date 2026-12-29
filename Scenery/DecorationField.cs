using System;
using System.Collections.Generic;
using System.Linq;
using V = System.Numerics.Vector2;

namespace TrackLab;

// A sparse plan of the ground under authored scenery only. Red reserves the
// driving deck, green is a continuous union of stream, lake and bank coverage.
// Shader clipping leaves the circuit, its terrain mesh and collisions intact.
internal sealed class DecorationField
{
    internal const int Tile=64;
    internal readonly int Left,Top,Columns,Rows,Pitch,Side;
    internal readonly byte[] Pages,Pixels;
    readonly Dictionary<(int x,int y),int> tiles=new();
    readonly float step;

    static V Extent(TrackProp prop)
    {
        var (width,length)=PropPlacement.Size(prop);
        V f=V.Abs(PropPlacement.Forward(prop.Angle));
        return (f*length+new V(f.Y,f.X)*width)*.5f;
    }

    internal static (V Low,V High)? Bounds(Circuit circuit)
    {
        V low=new(float.PositiveInfinity),high=new(float.NegativeInfinity);
        void Include(V p,V radius)
        {
            low=V.Min(low,p-radius);
            high=V.Max(high,p+radius);
        }
        foreach(var prop in circuit.Props??[])
            if(prop.Valid()) Include(new(prop.X,prop.Y),Extent(prop));
        foreach(var path in circuit.Rivers??[])
        foreach(var point in Watercourse.Sample(path))
            Include(point.Position,new(point.Width*.5f));
        return low.X<=high.X?(low,high):null;
    }

    static int Cell(float x)=>(int)MathF.Floor(x/Tile);
    internal DecorationField(Circuit circuit,Layout layout, bool fast=false)
    {
        int left=int.MaxValue,top=int.MaxValue,right=int.MinValue,bottom=int.MinValue;
        void Include(V p,V radius)
        {
            V a=p-radius-new V(3),b=p+radius+new V(3);
            int x0=Cell(a.X),y0=Cell(a.Y),x1=Cell(b.X),y1=Cell(b.Y);
            left=Math.Min(x0,left); top=Math.Min(y0,top);
            right=Math.Max(x1,right); bottom=Math.Max(y1,bottom);
            for(int y=y0;y<=y1;y++)
            for(int x=x0;x<=x1;x++) tiles.TryAdd((x,y),tiles.Count);
        }
        foreach(var prop in circuit.Props??[])
        {
            if(!prop.Valid()) continue;
            Include(new(prop.X,prop.Y),Extent(prop));
        }
        var paths=new List<RiverPoint[]>();
        bool narrow=false;
        foreach(var path in circuit.Rivers??[])
        {
            var samples=Watercourse.Sample(path,4).ToArray();
            narrow|=path.Any(p=>p.Width<4);
            foreach(var p in samples) Include(p.Position,new(p.Width*.5f));
            paths.Add(samples);
        }
        Left=left; Top=top;
        Columns=tiles.Count==0?1:right-left+1;
        Rows=tiles.Count==0?1:bottom-top+1;
        Pages=new byte[Columns*Rows*2];
        // Cap the atlas at 4096² even at the portable file limits. Adjacent
        // tiles duplicate a one-texel border for hardware bilinear filtering.
        int across=Math.Max(1,(int)Math.Ceiling(Math.Sqrt(tiles.Count)));
        Pitch=Math.Min(narrow?130:fast?66:98,4096/across);
        Side=across*Pitch;
        step=(float)Tile/(Pitch-2);
        Pixels=new byte[Side*Side*2];
        foreach(var (key,id) in tiles)
        {
            int k=2*((key.y-Top)*Columns+key.x-Left);
            Pages[k]=(byte)(1+id%across);
            Pages[k+1]=(byte)(1+id/across);
        }
        foreach(var prop in circuit.Props??[])
        {
            if(!prop.Valid() || !PropPlacement.IsWater(prop.Kind)) continue;
            var (width,length)=PropPlacement.Size(prop);
            V f=PropPlacement.Forward(prop.Angle),r=new(-f.Y,f.X),centre=new(prop.X,prop.Y);
            V extent=Extent(prop)+new V(6);
            Paint(centre-extent,centre+extent,1,p=>
            {
                V q=p-centre;
                V uv=new(2*V.Dot(q,r)/width,2*V.Dot(q,f)/length);
                float len=uv.Length();
                if(len>=1.12f) return 0;
                float edge=PropPlacement.Shore(prop,MathF.Atan2(uv.Y,uv.X)).Length();
                float ratio=len/Math.Max(edge,.25f);
                // Full coverage under the 3D water surface; drop below 0.42 right at the
                // waterline so only the damp sand/pebble bank collar shows on rising slopes.
                if(ratio<=.90f) return 1f;
                if(ratio<=1f) return 1f-.58f*((ratio-.90f)/.10f);
                if(ratio>=1.08f) return 0f;
                return .42f*(1f-(ratio-1f)/.08f);
            });
        }
        foreach(var path in paths)
        for(int i=1;i<path.Length;i++)
        {
            var a=path[i-1];
            var b=path[i];
            V edge=b.Position-a.Position;
            float inverse=1/Math.Max(.000001f,edge.LengthSquared());
            V radius=new(Math.Max(a.Width,b.Width)*.5f);
            Paint(V.Min(a.Position,b.Position)-radius,V.Max(a.Position,b.Position)+radius,1,p=>
            {
                float t=Math.Clamp(V.Dot(p-a.Position,edge)*inverse,0,1);
                float r=.5f*(a.Width+t*(b.Width-a.Width));
                return (r-V.Distance(p,a.Position+edge*t))/Math.Min(r*.48f,2);
            });
        }
        Deck(layout.Road,circuit.Width*.5f+1);
        Deck(layout.Pit,5.5f,layout.PitSide);
    }

    void Deck(Sample[] samples,float radius,int pitSide=0)
    {
        V centre=default;
        float range=radius+step;
        float Stamp(V q)=>V.DistanceSquared(centre,q)<=range*range?1:0;
        Func<V,float> mark=Stamp;
        foreach(var point in samples)
        {
            if(point.OnBridge) continue;
            if(pitSide==0 && point.Width>0) range=point.Width*.5f+1+step;
            centre=point.Position;
            V extent=new(range);
            Paint(centre-extent,centre+extent,0,mark);
            if(pitSide==0 || Math.Abs(point.Distance-samples[^1].Distance*.5f)>46) continue;
            // Keep the service apron and pull-off clear as well as the lane.
            centre+=new V(-point.Tangent.Y,point.Tangent.X)*(pitSide*6);
            Paint(centre-extent,centre+extent,0,mark);
        }
    }

    void Paint(V a,V b,int channel,Func<V,float> coverage)
    {
        for(int y=Cell(a.Y-step);y<=Cell(b.Y+step);y++)
        for(int x=Cell(a.X-step);x<=Cell(b.X+step);x++)
        {
            if(!tiles.TryGetValue((x,y),out int id)) continue;
            V start=new V(x*Tile,y*Tile)-new V(step*.5f);
            int across=Side/Pitch;
            int k=((id/across)*Side+id%across)*Pitch;
            V lo=V.Max((a-start)/step,V.Zero),hi=V.Min((b-start)/step,new V(Pitch-1));
            for(int j=(int)lo.Y;j<=hi.Y;j++)
            for(int i=(int)lo.X;i<=hi.X;i++)
            {
                int offset=2*(k+j*Side+i)+channel;
                if(Pixels[offset]==255) continue;
                float alpha=coverage(start+new V(i,j)*step);
                if(alpha>0) Pixels[offset]=Math.Max(Pixels[offset],(byte)(255*Math.Min(1,alpha)));
            }
        }
    }
}
