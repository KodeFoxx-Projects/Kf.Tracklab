using System;
using System.Collections.Generic;
using V = System.Numerics.Vector2;

namespace TrackLab;

// A and B are the actual front edge in plan view. Pit walls are two-sided
// with their half thickness supplied explicitly. All dimensions in metres.
internal readonly record struct BarrierFace(V A,V B,BarrierMaterial Material,float Radius=0,int Deck=0);
internal readonly record struct Protection(BarrierMaterial Material,float Offset,float Approach,float Residual,float Strength,
    bool Limited,bool Manual,bool Fence,bool Portal=false);

public sealed partial class ClearanceMap
{
    private Protection[] plan=[];
    private Sample[] alignment=[];
    private readonly Dictionary<(int,int),List<RiverPoint>> banks=new();
    internal BarrierFace[] PitWalls { get; private set; }=[];
    internal readonly List<BarrierFace> Fixtures=[];
    internal bool Matches(Layout layout)=>ReferenceEquals(alignment,layout.Road);
    internal int ProtectedBays { get; private set; }

    // The carrier planner and the rendered garage must agree on the end
    // doors. An odd count puts an open door behind the service marks.
    internal int GarageBays(V centre,V axis,V outwards)
    {
        int bays=ProtectedBays;
        while(bays>0 && !Fits(centre+outwards*22,axis,bays*12+4,28)) bays--;
        return bays>0 && bays%2==0?bays-1:bays;
    }
    private static int Slot(int index,int side)=>2*index+(side>0?1:0);
    internal Protection Edge(int index,int side)=>plan[Slot(index,side)];

    internal bool BeyondRunoff(V point,float radius)
    {
        for(int i=0;i<alignment.Length;i++)
        {
            var sample=alignment[i];
            var delta=point-sample.Position;
            if(Math.Abs(V.Dot(delta,sample.Tangent))>radius+1.1f) continue;
            float cross=sample.Tangent.X*delta.Y-sample.Tangent.Y*delta.X;
            int side=cross<0?-1:1;
            float edge=Math.Max(Edge(i,side).Offset,Gravel(i,side).stop);
            if(Math.Abs(cross)<edge+radius+1) return false;
        }
        return true;
    }

    internal BarrierFace Face(int index,int side)
    {
        var a=Edge(index,side);
        var b=Edge(index+1,side);
        if(a.Material==BarrierMaterial.Open || b.Material==BarrierMaterial.Open) return default;
        static V At(Sample p,float offset)=>p.Position+new V(-p.Tangent.Y,p.Tangent.X)*offset;
        return new(At(alignment[index],a.Offset*side),At(alignment[index+1],b.Offset*side),a.Material,
            Deck:alignment[index].Deck);
    }

    public bool Guardrail(int index,int side)=>Edge(index,side).Offset==HalfWidth(index)+WallGap &&
        Edge(index+1,side).Offset==HalfWidth(index+1)+WallGap && Face(index,side).Material!=BarrierMaterial.Open;

    // Measure along the lap, never in plan distance. A fast road directly
    // overhead must not inherit the runoff on the lower approach.
    static float[]? PortalDistances(Sample[] road,bool closed)
    {
        int n=road.Length-(closed?1:0);
        float[]? distances=null;
        for(int i=0;i<n;i++)
        {
            if(!road[i].Covered) continue;
            if(distances==null)
            {
                distances=new float[road.Length];
                Array.Fill(distances,float.PositiveInfinity);
            }
            distances[i]=0;
            for(int direction=-1;direction<=1;direction+=2)
            for(int step=1;step<n;step++)
            {
                int j=i+direction*step;
                if(!closed && (j<0 || j>=n)) break;
                j=(j+n)%n;
                if(road[j].Covered || road[j].OnBridge) break;
                float d=Math.Abs(road[j].Distance-road[i].Distance);
                if(closed) d=Math.Min(d,road[^1].Distance-d);
                if(d>105) break;
                distances[j]=Math.Min(distances[j],d);
            }
        }
        if(closed && distances!=null) distances[^1]=distances[0];
        return distances;
    }

    // Sideways motion acquired before takeoff cannot be steered away until
    // touching down. Size the escape bed from the landing, not the takeoff.
    float[]? CrestExits(float reach,bool closed)
    {
        float[]? exits=null;
        int n=alignment.Length-(closed?1:0);
        if(n<3) return null;
        static V Right(V tangent)=>new(-tangent.Y,tangent.X);
        int At(int i)=>closed?(i+n)%n:Math.Clamp(i,0,n-1);
        V EdgeAt(int i,int side)=>alignment[i].Position+Right(alignment[i].Tangent)*(side*HalfWidth(i));
        float Z(int i,int side)=>alignment[i].HeightAtOffset(side*HalfWidth(i));
        int Beyond(int i,int dir)
        {
            for(int k=1;k<n;k++)
            {
                int j=At(i+dir*k);
                if(V.DistanceSquared(alignment[j].Position,alignment[i].Position)>=64) return j;
                if(!closed && (j==0 || j==n-1)) break;
            }
            return i;
        }
        const float gravity=9.81f;
        for(int i=0;i<n;i++)
        {
            if(alignment[i].OnBridge) continue;
            int a=Beyond(i,-1),b=Beyond(i,1);
            if(a==i || b==i) continue;
            for(int side=-1;side<=1;side+=2)
            {
                V origin=EdgeAt(i,side);
                float da=V.Distance(origin,EdgeAt(a,side)),db=V.Distance(origin,EdgeAt(b,side));
                if(da<1 || db<1) continue;
                float z=Z(i,side);
                float from=(z-Z(a,side))/da,to=(Z(b,side)-z)/db;
                float slope=(from+to)*.5f,curve=2*(from-to)/(da+db);
                if(curve*88*88<=gravity) continue;
                curve/=MathF.Pow(1+slope*slope,1.5f);
                for(int dir=-1;dir<=1;dir+=2)
                {
                    float d=alignment[i].Distance-dir*reach;
                    var tangent=Tangent(alignment,d,closed);
                    float speed=Approach(d,tangent,dir,closed);
                    if(curve*speed*speed<=gravity) continue;
                    var forward=V.Normalize(EdgeAt(b,side)-EdgeAt(a,side))*dir;
                    // Same outward countersteer angle as the missed-turn model.
                    var trajectory=V.Normalize(forward+Right(forward)*(.12f*dir*side));
                    float lateral=V.Dot(trajectory,Right(alignment[i].Tangent));
                    float grade=slope*dir+alignment[i].HeightAtOffset(lateral)-alignment[i].Height;
                    bool aloft=false;
                    for(int k=1;k<n;k++)
                    {
                        int j=At(i+k*dir);
                        var road=alignment[j];
                        float facing=V.Dot(road.Tangent,trajectory);
                        if(facing*dir<=0 || road.OnBridge) break;
                        float t=V.Dot(road.Position-origin,road.Tangent)/facing;
                        if(t<=0) break;
                        float offset=V.Dot(origin+trajectory*t-road.Position,Right(road.Tangent))*side;
                        if(Math.Abs(offset)>HalfWidth(j)+6.5f+21) break; // outside even a full-width trap
                        float rise=z+grade*t-gravity*t*t/(2*speed*speed)-road.HeightAtOffset(offset*side);
                        if(rise>0)
                        {
                            aloft=true;
                            if(!closed && (j==0 || j==n-1)) break;
                            continue;
                        }
                        if(!aloft && t<8) continue;
                        float escape=offset-HalfWidth(j);
                        if(!aloft || escape<=WallGap) break;
                        // Keep the 3.5 m obstacle margin through the landing
                        // window and next approach length. Use the portal taper.
                        float width=escape+3.5f;
                        exits??=new float[2*n];
                        for(int h=-1;h<=1;h+=2)
                        for(int m=0;m<n;m++)
                        {
                            int l=At(j+h*m);
                            float delta=Math.Abs(alignment[l].Distance-road.Distance);
                            if(closed) delta=Math.Min(delta,alignment[^1].Distance-delta);
                            float desired=(width-6.5f-.29f*Math.Max(0,delta-(h==dir?reach:8)))/21;
                            if(desired<=0) break;
                            int slot=Slot(l,side);
                            exits[slot]=Math.Max(exits[slot],Math.Min(1,desired));
                            if(!closed && (l==0 || l==n-1)) break;
                        }
                        break;
                    }
                }
            }
        }
        return exits;
    }

    float Approach(float d,V before,int dir,bool closed)
    {
        float run=0,length=alignment[^1].Distance;
        for(float back=40;back<=Math.Min(640,length*.49f);back+=40)
        {
            float at=d-dir*back;
            if(!closed && (at<0 || at>length) || V.Dot(before,Tangent(alignment,at,closed))<.98f) break;
            run=back;
        }
        return Math.Min(88,MathF.Sqrt(30*30+11*run));
    }

    private void PlanProtection(Layout layout,bool forest)
    {
        alignment=layout.Road;
        Fixtures.Clear();
        PitWalls=[];
        ProtectedBays=0;
        int n=alignment.Length;
        if(n<2) return;
        if(plan.Length<2*n) plan=new Protection[2*(n+n/4)];
        bool closed=alignment[0].Position==alignment[^1].Position;
        var portals=PortalDistances(alignment,closed);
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
        // A timing, width or pit anchor on a flat straight isn't a turn.
        // A road course with opposing banks isn't a speedway either.
        bool oval=closed && !Street && layout.Corners>=3;
        int bankSign=0;
        for(int i=0;oval && i<layout.Knots.Length;i++)
        {
            if(layout.TurnNumber(i)==0) continue;
            float bank=layout.Knots[i].Banking;
            if(Math.Abs(bank)<9 || bankSign*bank<0) oval=false;
            bankSign=Math.Sign(bank);
        }
        float reach=Math.Min(34,layout.Length*.16f);
        var exits=Street || oval ? null : CrestExits(reach,closed);
        var pit=layout.Pit;
        if(pit.Length>1)
        {
            float length=pit[^1].Distance;
            int bays=Math.Min(18,(int)(length*.46f/12));
            var mid=TrackEquipment.At(pit,length*.5f);
            var axis=layout.PitEntryDistance.HasValue ? V.Normalize(mid.Tangent) : pit[0].Tangent;
            var centre=mid.Position-new V(-axis.Y,axis.X)*(6.5f*layout.PitSide);
            // A merge ramp can obstruct one end of the longest wall even
            // when the centre bays have space. Keep both end cushions and
            // shorten the straight section until the full footprint clears.
            while(bays>0 && !Fits(centre,axis,bays*12+16,.7f)) bays--;
            ProtectedBays=bays;
            if(bays>0)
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
            float half=HalfWidth(i);
            float d=s.Distance;
            var before=Tangent(alignment,d-reach,closed);
            var after=Tangent(alignment,d+reach,closed);
            // The entry and exit of a chicane can have the same heading.
            // Keep each change of direction as a separate escape path.
            static float Turn(V a,V b)=>MathF.Atan2(a.Y*b.X-a.X*b.Y,V.Dot(a,b));
            float turn=Turn(before,after);
            float entry=Turn(before,s.Tangent), exit=Turn(s.Tangent,after);
            float curvature=Math.Max(Math.Abs(turn),Math.Max(Math.Abs(entry),Math.Abs(exit)));
            // Follow the incoming tangent back to the last significant turn.
            // A long run into a hairpin stores more energy than a chicane.
            float approach=Approach(d-reach,before,1,closed);
            float corner=Math.Min(approach,MathF.Sqrt(14*2*reach/Math.Max(.01f,curvature)));
            float crest=Math.Max(0,alignment[Math.Max(0,i-8)].Grade-alignment[Math.Min(n-1,i+8)].Grade);
            float braking=Math.Max(0,approach-corner);
            float demand=Math.Clamp(.68f+braking/67+crest-s.Grade,1,1.35f);
            float distance=portals?[i]??float.PositiveInfinity;
            bool portal=distance<=42+.65f*approach;
            bool pitZone=false;
            if(pit.Length>1 && layout.PitEntryDistance is {} from && layout.PitExitDistance is {} to)
            {
                float travelled=(d-from+layout.Length)%layout.Length;
                pitZone=travelled<=(to-from+layout.Length)%layout.Length+20 || layout.Length-travelled<=20;
            }
            else if(pit.Length>1)
            {
                var rel=s.Position-pit[0].Position;
                var dir=pit[0].Tangent;
                var p=V.Dot(rel,dir);
                pitZone=p>=-20 && p<=pit[^1].Distance+20 && Math.Abs(rel.X*dir.Y-rel.Y*dir.X)<40;
            }
            var knot=(uint)s.Segment<(uint)layout.Knots.Length?layout.Knots[s.Segment]:default;
            for(int side=-1;side<=1;side+=2)
            {
                // The lower road must not punch a hole in the upper rail.
                if(s.OnBridge)
                {
                    plan[Slot(i,side)]=new(BarrierMaterial.SteelRail,half+Geometry.BridgeShoulder,
                        approach,approach,0,false,false,false);
                    continue;
                }
                var manual=side<0?knot.LeftBarrier:knot.RightBarrier;
                float bend=Math.Max(0,Math.Max(side*turn,Math.Max(side*entry,side*exit)));
                bool outside=bend>0;
                float target=Street || oval?0:Math.Min(1,bend*1.12f*demand);
                if(portal && !Street)
                {
                    // Keep the throat paved. Open a progressively wider bed
                    // back towards the outside of the preceding bend.
                    float room=Math.Clamp((distance-9)/55,0,1);
                    target=knot.Runoff switch {
                        RunoffMode.Paved=>0,
                        RunoffMode.Gravel=>room*.55f,
                        _=>room*Math.Max(target,outside?.24f:approach>55?.13f:0)
                    };
                }
                bool pitGap=pitZone && side==layout.PitSide;
                float wanted=(outside || portal) && !pitGap?target:0;
                if(exits!=null && !portal && !pitGap && manual is null && knot.Runoff!=RunoffMode.Paved)
                    wanted=Math.Max(wanted,exits[Slot(closed && i==n-1?0:i,side)]);
                float maxOffset=half+Math.Max(WallGap+1,7.5f+21*wanted);
                bool checkLand=portal || wanted>0 || Street || oval || forest || manual!=null;
                float land=checkLand?Limit(s,side,half,maxOffset,portal):maxOffset;
                if(layout.Objects.Length>0) land=ObjectLimit(layout.Objects,s,side,land);
                if(banks.Count>0) land=BankLimit(s,side,land);
                float strength=Math.Clamp((land-half-7.5f)/21,0,wanted);
                bool bed=strength>4f/21;
                float offset=half+(bed?6.5f+21*strength:WallGap);
                if(portal && !pitGap)
                {
                    float verge=5.1f+Math.Min(2.9f,distance*.09f)+21*strength;
                    offset=Math.Min(land-1.25f,half+verge);
                    offset=Math.Max(half+3,offset);
                    strength=Math.Min(strength,Math.Max(0,(offset-half-5.1f)/21));
                }
                // Evaluate the missed turn and a smaller countersteer slide.
                // Both use the same wet escape across the actual verge widths.
                bool kerb=side<0?s.LeftKerb:s.RightKerb;
                float escape=offset-half;
                var (start,stop)=GravelProfile(strength,half);
                float paved=Street?escape:Math.Min(escape,start>0?start-half:kerb?4.4f:portal?3:1.5f);
                float gravel=Math.Min(stop-start,escape-paved);
                float grass=escape-paved-gravel;
                float work=paved*4.6f+gravel*5.4f+grass*2.9f;
                // Cars that made the first turn into an S have already shed
                // some speed before they can miss the second apex.
                bool second=entry*side<-.01f && exit*side>.01f;
                float missed=Remaining(corner+braking*(second?.46f:.82f),bend*.8f+.12f,work,escape,s,side);
                float slide=Remaining(corner+braking*.32f,curvature*.34f+.12f,work,escape,s,side);
                float residual=Math.Max(missed,slide);
                var auto=Street ? outside && residual>21?BarrierMaterial.BeltedTyres:BarrierMaterial.Concrete :
                    oval ? BarrierMaterial.SteelFoam :
                    airport ? bed && residual>16?BarrierMaterial.BeltedTyres:BarrierMaterial.Open :
                    bed ? residual>30?BarrierMaterial.Modular:BarrierMaterial.BeltedTyres :
                    forest && strength<=.001f && !pitZone ? BarrierMaterial.SteelRail : BarrierMaterial.Open;
                var material=manual??auto;
                if(portal && !pitGap && manual is null or BarrierMaterial.Open)
                    material=residual>=23?BarrierMaterial.Modular:
                        residual>=12 || outside && braking>10?BarrierMaterial.BeltedTyres:
                        approach>=57?BarrierMaterial.SteelFoam:BarrierMaterial.SteelRail;
                bool limited=strength+.001f<wanted;
                var point=s.Position+new V(-s.Tangent.Y,s.Tangent.X)*(offset*side);
                if(material!=BarrierMaterial.Open && (pitGap || land+.01f<offset+1 ||
                    !portal && !Fits(point,s.Tangent,2,Street || bed?3.5f:6)))
                {
                    limited=true;
                    material=BarrierMaterial.Open;
                }
                plan[Slot(i,side)]=new(material,offset,approach,residual,strength,limited,manual.HasValue,
                    Street || oval || layout.VenueId==Kyalami.Id,portal && !pitGap);
            }
        }
        // A wide gravel trap must feed into the throat gradually. Constrain
        // both sides of each width change, never widening into an obstacle.
        if(portals!=null)
        for(int side=-1;side<=1;side+=2)
        for(int direction=-1;direction<=1;direction+=2)
        {
            int count=closed?n-1:n;
            int first=closed?Array.FindIndex(alignment,r=>r.Covered):direction>0?0:count-1;
            for(int step=1;step<count;step++)
            {
                int j=(first+direction*step+count)%count;
                int k=(j-direction+count)%count;
                if(portals[j]>105 || alignment[j].OnBridge || alignment[k].OnBridge) continue;
                var previous=Edge(k,side);
                ref var edge=ref plan[Slot(j,side)];
                if(previous.Material==BarrierMaterial.Open || edge.Material==BarrierMaterial.Open) continue;
                float max=previous.Offset+.29f*V.Distance(alignment[k].Position,alignment[j].Position);
                if(edge.Offset<=max) continue;
                edge=edge with {Offset=max,Strength=Math.Min(edge.Strength,Math.Max(0,(max-HalfWidth(j)-5.1f)/21))};
            }
        }
        if(closed)
        {
            plan[2*n-2]=plan[0];
            plan[2*n-1]=plan[1];
        }
    }

    // Distance along a trajectory is normal distance / sin(angle).
    // Project the braking work back onto the normal before testing exposure.
    static float Remaining(float speed,float angle,float work,float escape,Sample sample,int side)
    {
        var (sin,cos)=MathF.SinCos(Math.Min(angle,1.48f));
        float bank=sample.Banking==0?0:-MathF.Tan(sample.Banking*(MathF.PI/180));
        float slope=sample.Grade*cos+bank*side*sin;
        float normal=speed*sin;
        return MathF.Sqrt(Math.Max(0,normal*normal-2*sin*Math.Max(0,work+9.81f*escape*slope)));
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
