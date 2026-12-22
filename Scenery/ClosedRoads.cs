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
                {
                    // The lawn surface sits 0.5 m below its datum.
                    Vector3 Surface(Sample s,float lateral,float lift)
                    {
                        V p=s.Position+Right(s.Tangent)*lateral;
                        return At(p,_terrain.Ground(p,out _)-.39f+lift);
                    }
                    void Band(float left,float right,float lift,uint paint)=>
                        _batch.Quad(Surface(a,left,lift),Surface(a,right,lift),
                            Surface(b,right,lift),Surface(b,left,lift),paint,1);
                    Band(-half,half,0,0x535658);
                    // Leave the two connector mouths unlined where they
                    // meet the continuous 300 surface.
                    if(route==0 && !Snetterton.LinkMouth(a.Position))
                    {
                        Band(-half+.22f,-half+.40f,.026f,0xd1d0c4);
                        Band(half-.40f,half-.22f,.026f,0xd1d0c4);
                    }
                    ClosedRoadSpans++;
                }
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
