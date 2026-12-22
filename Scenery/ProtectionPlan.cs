using System;
using System.Collections.Generic;
using V = System.Numerics.Vector2;

namespace TrackLab;

// A and B are the actual front edge in plan view. Pit walls are two-sided
// with their half thickness supplied explicitly. All dimensions in metres.
internal readonly record struct BarrierFace(V A,V B,BarrierMaterial Material,float Radius=0);
internal readonly record struct Protection(BarrierMaterial Material,float Offset,float Approach,float Residual,
    bool Limited,bool Manual,bool Fence);

public sealed partial class ClearanceMap
{
    private Protection[] plan=[];
    private Sample[] alignment=[];
    private readonly Dictionary<(int,int),List<RiverPoint>> banks=new();
    internal BarrierFace[] PitWalls { get; private set; }=[];
    private static int Slot(int index,int side)=>2*index+(side>0?1:0);
    internal Protection Edge(int index,int side)=>plan[Slot(index,side)];

    internal BarrierFace Face(int index,int side)
    {
        var a=Edge(index,side);
        var b=Edge(index+1,side);
        if(a.Material==BarrierMaterial.Open || b.Material==BarrierMaterial.Open) return default;
        static V At(Sample p,float offset)=>p.Position+new V(-p.Tangent.Y,p.Tangent.X)*offset;
        return new(At(alignment[index],a.Offset*side),At(alignment[index+1],b.Offset*side),a.Material);
    }

    public bool Guardrail(int index,int side)=>Edge(index,side).Offset==_halfWidth+WallGap &&
        Edge(index+1,side).Offset==_halfWidth+WallGap && Face(index,side).Material!=BarrierMaterial.Open;

    private void PlanProtection(Layout layout,bool forest)
    {
        alignment=layout.Road;
        PitWalls=[];
        int n=alignment.Length;
        if(n<2) return;
        if(_strength.Length<n) _strength=new float[n+n/4];
        if(plan.Length<2*n) plan=new Protection[2*(n+n/4)];
        bool closed=alignment[0].Position==alignment[^1].Position;
        bool airport=layout.VenueId==Heathrow.Id;
        banks.Clear();
        foreach(var river in layout.Rivers)
        foreach(var point in Watercourse.Sample(river,3))
        {
            float radius=point.Width*.5f+2;
            for(int y=Cell(point.Y-radius);y<=Cell(point.Y+radius);y++)
            for(int x=Cell(point.X-radius);x<=Cell(point.X+radius);x++)
            {
                if(!banks.TryGetValue((x,y),out var list)) banks[(x,y)]=list=new();
                list.Add(point);
            }
        }
        bool oval=closed && layout.Knots.Length>=3 && Array.TrueForAll(layout.Knots,k=>Math.Abs(k.Banking)>=9);
        float reach=Math.Min(34,layout.Length*.16f);
        var pit=layout.Pit;
        if(pit.Length>1)
        {
            float length=pit[^1].Distance;
            int bays=Math.Min(18,(int)(length*.46f/12));
            var axis=pit[0].Tangent;
            var centre=TrackEquipment.At(pit,length*.5f).Position-new V(-axis.Y,axis.X)*(6.5f*layout.PitSide);
            if(bays>0 && Fits(centre,axis,bays*12+16,.7f))
            {
                V a=centre-axis*(bays*6+8),b=centre+axis*(bays*6+8);
                PitWalls=[new(a,a+axis*3,BarrierMaterial.PitEnd,.35f),
                    new(a+axis*3,b-axis*3,BarrierMaterial.Concrete,.35f),
                    new(b-axis*3,b,BarrierMaterial.PitEnd,.35f)];
            }
        }
        for(int i=0;i<n;i++)
        {
            var s=alignment[i];
            float d=s.Distance;
            var before=Tangent(alignment,d-reach,closed);
            var after=Tangent(alignment,d+reach,closed);
            float turn=MathF.Atan2(before.Y*after.X-before.X*after.Y,V.Dot(before,after));
            float bend=Math.Abs(turn);
            // Follow the incoming tangent back to the last significant turn.
            // A long run into a hairpin stores more energy than a chicane.
            float run=0;
            for(float back=40;back<=Math.Min(640,layout.Length*.49f);back+=40)
            {
                if(!closed && d-reach<back || V.Dot(before,Tangent(alignment,d-reach-back,closed))<.98f) break;
                run=back;
            }
            float approach=Math.Min(88,MathF.Sqrt(30*30+11*run));
            float corner=Math.Min(approach,MathF.Sqrt(14*2*reach/Math.Max(.01f,bend)));
            float crest=Math.Max(0,alignment[Math.Max(0,i-8)].Grade-alignment[Math.Min(n-1,i+8)].Grade);
            float braking=Math.Max(0,approach-corner);
            float demand=Math.Clamp(.68f+braking/67+crest-s.Grade,1,1.35f);
            // Preserve usable existing escape space. Extend shallow entries
            // for a long braking zone rather than shortening the exit bed.
            float target=Street || oval?0:Math.Min(1,bend*1.12f*demand);
            _strength[i]=0;
            bool pitZone=false;
            if(pit.Length>1)
            {
                var rel=s.Position-pit[0].Position;
                var dir=pit[0].Tangent;
                var p=V.Dot(rel,dir);
                pitZone=p>=-20 && p<=pit[^1].Distance+20 && Math.Abs(rel.X*dir.Y-rel.Y*dir.X)<40;
            }
            var knot=(uint)s.Segment<(uint)layout.Knots.Length?layout.Knots[s.Segment]:default;
            for(int side=-1;side<=1;side+=2)
            {
                var manual=side<0?knot.LeftBarrier:knot.RightBarrier;
                bool outside=turn*side>0;
                bool pitGap=pitZone && side==layout.PitSide;
                float wanted=outside && !pitGap?target:0;
                float maxOffset=_halfWidth+Math.Max(WallGap+1,7.5f+21*wanted);
                bool checkLand=wanted>0 || Street || oval || forest || manual!=null;
                float land=checkLand?Limit(s,side,_halfWidth,maxOffset):maxOffset;
                if(layout.Objects.Length>0) land=ObjectLimit(layout.Objects,s,side,land);
                if(banks.Count>0) land=BankLimit(s,side,land);
                float strength=Math.Clamp((land-_halfWidth-7.5f)/21,0,wanted);
                if(strength>.001f) _strength[i]=strength*side;
                bool bed=strength>4f/21;
                float offset=_halfWidth+(bed?6.5f+21*strength:WallGap);
                // Wet escape is the conservative design case. The live car
                // still loses speed on the actual patches before any strike.
                float angle=outside?Math.Min(1.48f,bend*.8f+.12f):.12f;
                float normal=(corner+braking*.82f)*MathF.Sin(angle);
                float gravel=18*strength;
                float residual=MathF.Sqrt(Math.Max(0,normal*normal-2*(gravel*5.4f+
                    Math.Max(0,offset-_halfWidth-gravel)*(Street?4.6f:2.9f))));
                var auto=Street ? outside && residual>21?BarrierMaterial.BeltedTyres:BarrierMaterial.Concrete :
                    oval ? BarrierMaterial.SteelFoam :
                    airport ? bed && residual>14?BarrierMaterial.BeltedTyres:BarrierMaterial.Open :
                    bed ? residual>30?BarrierMaterial.Modular:BarrierMaterial.BeltedTyres :
                    forest && strength<=.001f && !pitZone ? BarrierMaterial.SteelRail : BarrierMaterial.Open;
                var material=manual??auto;
                bool limited=strength+.001f<wanted;
                var point=s.Position+new V(-s.Tangent.Y,s.Tangent.X)*(offset*side);
                if(material!=BarrierMaterial.Open && (pitGap || land+.01f<offset+1 ||
                    !Fits(point,s.Tangent,2,Street || bed?3.5f:6)))
                {
                    limited=true;
                    material=BarrierMaterial.Open;
                }
                plan[Slot(i,side)]=new(material,offset,approach,residual,limited,manual.HasValue,Street || oval);
            }
        }
        if(closed)
        {
            _strength[n-1]=_strength[0];
            plan[2*n-2]=plan[0];
            plan[2*n-1]=plan[1];
        }
    }

    // Sample the same varying-width watercourse as the terrain editor.
    float BankLimit(Sample s,int side,float far)
    {
        V dir=new V(-s.Tangent.Y,s.Tangent.X)*side;
        V end=s.Position+dir*far;
        V low=V.Min(s.Position,end),high=V.Max(s.Position,end);
        for(int y=Cell(low.Y);y<=Cell(high.Y);y++)
        for(int x=Cell(low.X);x<=Cell(high.X);x++)
        {
            if(!banks.TryGetValue((x,y),out var points)) continue;
            foreach(var p in points)
            {
                V delta=p.Position-s.Position;
                float radius=p.Width*.5f+2, cross=V.Dot(delta,s.Tangent);
                if(Math.Abs(cross)>=radius) continue;
                float distance=V.Dot(delta,dir), reach=MathF.Sqrt(radius*radius-cross*cross);
                if(distance+reach>0) far=Math.Min(far,Math.Max(0,distance-reach));
            }
        }
        return far;
    }

    // Clip the outward ray against each placed object's oriented footprint,
    // including the full bank of a pond or lake and room for wall thickness.
    static float ObjectLimit(TrackProp[] objects,Sample s,int side,float far)
    {
        V dir=new V(-s.Tangent.Y,s.Tangent.X)*side;
        foreach(var prop in objects)
        {
            V delta=new V(prop.X,prop.Y)-s.Position;
            if(!prop.Valid()) continue;
            var (width,depth)=PropPlacement.Size(prop);
            float radius=far+Math.Max(width,depth)*.71f+2;
            if(delta.LengthSquared()>radius*radius) continue;
            var f=PropPlacement.Forward(prop.Angle);
            float near=0,end=far;
            bool Slab(V axis,float radius)
            {
                float slope=V.Dot(axis,dir), centre=V.Dot(axis,delta);
                if(Math.Abs(slope)<.00001f) return Math.Abs(centre)<=radius;
                float a=(centre-radius)/slope,b=(centre+radius)/slope;
                near=Math.Max(near,Math.Min(a,b));
                end=Math.Min(end,Math.Max(a,b));
                return near<=end;
            }
            if(Slab(f,depth*.5f+1) && Slab(new V(-f.Y,f.X),width*.5f+1)) far=near;
        }
        return far;
    }
}
