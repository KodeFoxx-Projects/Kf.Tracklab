using System;
using Godot;
using V = System.Numerics.Vector2;

namespace TrackLab;

public partial class CircuitWorld
{
    // Only the active layout owns timing, tyre contact, water and recovery.
    // Clip inactive asphalt to the same live road and pit clearance as props.
    internal int ClosedRoadSpans { get; private set; }
    internal int ClosureMarks { get; private set; }

    void DrawClosedRoads()
    {
        for(int route=0;route<3;route++)
        {
            var road=Snetterton.Pavement(route);
            float half=route==2?5.75f:6.5f;
            bool Clear(Sample s)=>Snetterton.SharedOrLink(route,s) &&
                _clearance.Fits(s.Position,s.Tangent,2.1f,2*half);
            bool previous=Clear(road[0]);
            int begin=previous?0:-1;
            for(int i=1;i<road.Length;i++)
            {
                var a=road[i-1];
                var b=road[i];
                bool clear=Clear(b);
                if(previous && clear)
                    ClosedSpan(a,b,half,half,route==0 && !Snetterton.LinkMouth(a.Position));
                else if(clear) begin=i;
                if(begin>=0 && (!clear || i==road.Length-1))
                {
                    var end=clear?i:i-1;
                    if(end>begin) MarkClosedEnds(road[begin..(end+1)]);
                    begin=-1;
                }
                previous=clear;
            }
        }
    }

    void ClosedSpan(Sample a,Sample b,float start,float end,bool lines,bool approach=false)
    {
        // The lawn surface sits 0.5 m below its datum.
        Vector3 Surface(Sample s,float lateral,float lift)
        {
            V p=s.Position+Right(s.Tangent)*lateral;
            float ground=_terrain.Ground(p,out _);
            // A steep bank can cut below the coarse terrain near the shoulder.
            if(approach) ground=Math.Min(ground,_terrain.HeightAt(p));
            return At(p,ground-.39f+lift);
        }
        void Band(float left,float right,float farLeft,float farRight,float lift,uint paint)=>
            _batch.Quad(Surface(a,left,lift),Surface(a,right,lift),
                Surface(b,farRight,lift),Surface(b,farLeft,lift),paint,1);
        Band(-start,start,-end,end,0,0x535658);
        if(lines)
        {
            Band(-start+.22f,-start+.40f,-end+.22f,-end+.40f,.026f,0xd1d0c4);
            Band(start-.40f,start-.22f,end-.40f,end-.22f,.026f,0xd1d0c4);
        }
        ClosedRoadSpans++;
    }

    static readonly Lazy<Sample[][]> IndyLinks=new(()=>
    {
        var roads=Indianapolis.All();
        return [Geometry.Build(roads[0]).Road,Geometry.Build(roads[1]).Road,Geometry.Build(roads[4]).Road];
    });
    static readonly Lazy<Sample[][]> DaytonaLinks=new(()=>
    {
        var roads=Daytona.All();
        return [Geometry.Build(roads[0]).Road,Geometry.Build(roads[1]).Road];
    });
    readonly System.Collections.Generic.List<V> _closedLanes=[];

    static readonly Lazy<Sample[][]> BrandsLinks=new(()=>Array.ConvertAll(BrandsHatch.Create(),c=>Geometry.Build(c).Road));
    static readonly Lazy<Sample[][]> DoningtonLinks=new(()=>Array.ConvertAll(Donington.Create(),c=>Geometry.Build(c).Road));

    void DrawInactiveLinks(Circuit c)
    {
        // All of a venue's routes share the same starting straight. A copy
        // moved away from it must not inherit a detached loop and two gates
        // at the old stripe.
        var roads=c.VenueId switch
        {
            BrandsHatch.Id=>BrandsLinks.Value,
            Donington.Id=>DoningtonLinks.Value,
            Daytona.Id=>DaytonaLinks.Value,
            _=>IndyLinks.Value
        };
        var stripe=roads[0][0];
        if(_clearance.Fits(stripe.Position,stripe.Tangent,3,stripe.Width+6)) return;
        if(c.VenueId is BrandsHatch.Id or Donington.Id)
        {
            // Pilgrims Drop and the Melbourne loop are unique to the longer
            // layouts. Use their position so a renamed copy keeps its links.
            bool gp=c.VenueId==BrandsHatch.Id ? c.Points.Exists(k=>k.X>400) :
                c.Points.Exists(k=>k.X<0 && k.Y>100);
            Inactive(roads[gp?0:1]);
        }
        else if(_daytona)
        {
            bool infield=c.Speedway!=SpeedwayRoute.DaytonaOval;
            Inactive(DaytonaLinks.Value[infield?0:1]);
        }
        else
        {
            // The pre-2014 layouts had the banked finish. Do not overlay a
            // newer infield or the superseded double hairpin on those events.
            bool oval=c.Speedway==SpeedwayRoute.IndyOval;
            var links=IndyLinks.Value;
            Inactive(links[oval?1:0]);
            if(c.Speedway is SpeedwayRoute.IndyGrandPrix or SpeedwayRoute.IndyRunoffs)
            {
                bool longLoop=c.Speedway==SpeedwayRoute.IndyRunoffs;
                // At the T5 split the short cut and the Runoffs loop meet
                // again on Hulman. Reuse just that section of the other lap.
                Inactive(links[longLoop?1:2],longLoop?7:8);
            }
        }
        _batch.Align(default);

        void Inactive(Sample[] road,int lastSegment=-1)
        {
            bool Available(Sample s)
            {
                if(lastSegment>=0 && (s.Segment<5 || s.Segment>lastSegment)) return false;
                if(!ClearOfProps(s.Position,s.Tangent,3,s.Width+2)) return false;
                foreach(var (site,span,depth) in _clearance.Grandstands)
                {
                    float reach=MathF.Sqrt(span.LengthSquared()+depth.LengthSquared())+s.Width*.5f+2;
                    if(V.DistanceSquared(s.Position,site)<reach*reach) return false;
                }
                foreach(var (centre,radius) in _waterSites)
                {
                    float reach=radius+s.Width*.5f;
                    if(V.DistanceSquared(s.Position,new(centre.X,centre.Z))<reach*reach) return false;
                }
                return true;
            }
            bool Open(Sample s)=>_clearance.Fits(s.Position,s.Tangent,3,s.Width+6) && Available(s);
            // Leave the physical blocks outside the racing runoff. Continue
            // the unused approach under the shoulder, without a second face
            // or painted edge leading a driver into the closed branch.
            void Approach(int gate,int step)
            {
                var previous=road[gate];
                float half=previous.Width*.5f;
                float stop=78;
                for(int i=gate+step;(uint)i<road.Length;i+=step)
                {
                    var s=road[i];
                    float d=Math.Abs(s.Distance-road[gate].Distance);
                    if(d>stop || !Available(s)) break;
                    float next=s.Width*.5f*(1-.38f*Math.Min(1,d/20));
                    ClosedSpan(previous,s,half,next,false,approach:true);
                    if((i-gate)%4==0) _closedLanes.Add(s.Position);
                    // Fits includes a 2 m shoulder allowance. Run beneath
                    // it for two more samples so diagonal joins have no gap.
                    if(!_clearance.Fits(s.Position,s.Tangent,1,1)) stop=Math.Min(stop,d+4.1f);
                    previous=s;
                    half=next;
                }
            }
            int begin=0;
            while(begin<road.Length)
            {
                while(begin<road.Length && !Open(road[begin])) begin++;
                int stop=begin;
                while(stop<road.Length && Open(road[stop])) stop++;
                int end=stop-1;
                while(begin<end && !_clearance.BeyondRunoff(road[begin].Position,road[begin].Width*.5f+1)) begin++;
                while(end>begin && !_clearance.BeyondRunoff(road[end].Position,road[end].Width*.5f+1)) end--;
                if(begin<end && road[end].Distance-road[begin].Distance>=16)
                {
                    for(int i=begin;i<end;i++)
                    {
                        ClosedSpan(road[i],road[i+1],road[i].Width*.5f,road[i+1].Width*.5f,true);
                        if((i-begin)%4==0) _closedLanes.Add(road[i].Position);
                    }
                    MarkClosedEnds(road.AsSpan(begin,end-begin+1));
                    Gate(road[begin]);
                    Gate(road[end]);
                    Approach(begin,-1);
                    Approach(end,1);
                }
                begin=stop+1;
            }
        }
        void Gate(Sample s)
        {
            var across=Right(s.Tangent);
            var edge=across*(s.Width*.5f);
            _clearance.Fixtures.Add(new(s.Position-edge,s.Position+edge,BarrierMaterial.Concrete,.4f,Deck:-1));
            _batch.Align(new Sample{Height=_terrain.Ground(s.Position,out _)});
            float span=s.Width/7;
            for(int j=-3;j<=3;j++)
                Box(s.Position+across*(j*span),across,span,.8f,-.85f,.7f,j%2==0?Edge:0xef5127);
        }
    }

    void MarkClosedEnds(System.ReadOnlySpan<Sample> road)
    {
        // Walk along the surviving curve from each cut, skipping the whole
        // runoff apron. A short link may only have room for one cross.
        // On the 300, the short 100 connector has only a two-metre
        // clear radius between the runoff zones. Keep its X on the link.
        bool compact=road[^1].Distance-road[0].Distance<30;
        float arm=compact?1.75f:4;
        float marked=float.NegativeInfinity;
        for(int dir=1;dir>=-1;dir-=2)
        {
            int end=dir==1?0:road.Length-1;
            for(int i=end;i>=0 && i<road.Length;i+=dir)
            {
                var s=road[i];
                float d=System.Math.Abs(s.Distance-road[end].Distance);
                if(d>55) break;
                if(d<5 || s.Distance-road[0].Distance<5 || road[^1].Distance-s.Distance<5 ||
                    System.Math.Abs(s.Distance-marked)<14 || !_clearance.BeyondRunoff(s.Position,compact?2:5)) continue;
                for(int sign=-1;sign<=1;sign+=2)
                {
                    V along=V.Normalize(s.Tangent+Right(s.Tangent)*sign);
                    V r=Right(along)*.32f;
                    Vector3 Paint(V p)=>At(p,_terrain.Ground(p,out _)-.335f);
                    V start=s.Position-along*arm,stop=s.Position+along*arm;
                    _batch.Quad(Paint(start-r),Paint(start+r),Paint(stop+r),Paint(stop-r),0xffcf55);
                }
                marked=s.Distance;
                ClosureMarks++;
                break;
            }
        }
    }
}
