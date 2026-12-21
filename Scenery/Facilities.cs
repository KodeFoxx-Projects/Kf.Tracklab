using System;
using Godot;
using V = System.Numerics.Vector2;

namespace TrackLab;

public partial class CircuitWorld
{
    private readonly ClearanceMap _clearance = new();
    internal readonly System.Collections.Generic.List<V> MainStands = new(4);

    private void DrawFacilities(Circuit c, Layout layout)
    {
        PitDisplay=null;
        MainStands.Clear();
        if (layout.Road.Length < 2) return;
        var road = layout.Road;
        float half = c.Width / 2;
        for (int i = 0; i + 1 < road.Length;)
        {
            var a = road[i];
            int j = i+1;
            if (_coarse)
                while (j+1 < road.Length && j-i < 6 && V.DistanceSquared(a.Tangent,road[j+1].Tangent) < .02f) ++j;
            var b = road[j];
            for (int side = -1; side <= 1; side += 2)
            {
                if (_clearance.Guardrail(i,side) && _clearance.Guardrail(j-1,side))
                {
                    if(_clearance.Street)
                    {
                        StreetWall(a,b,side*(half+_clearance.WallGap));
                        continue;
                    }
                    var p = a.Position+Right(a.Tangent)*side*(half+8);
                    var q = b.Position+Right(b.Tangent)*side*(half+8);
                    float pa=EdgeHeight(a,side*(half+8)),pb=EdgeHeight(b,side*(half+8));
                    _batch.Quad(At(p,pa-.4f),At(p,pa+.83f),At(q,pb+.83f),At(q,pb-.4f),0xa7adb0,6,
                        from:a.Distance,to:b.Distance);
                    Strip(a,b,side*(half+8),side*(half+8),side*(half+8.3f),side*(half+8.3f),.83f,0xd4dbdd);
                }
                var (ia,wa) = _clearance.Gravel(i,side);
                var (ib,wb) = _clearance.Gravel(j,side);
                if (wa == 0 && wb == 0) continue;
                if (wa == 0) ia = wa = half+1.5f;
                if (wb == 0) ib = wb = half+1.5f;
                Strip(a,b,side*(half+.5f),side*(half+.5f),side*wa,side*wb,-.34f,_venue.Gravel,5);
                Strip(a,b,side*half,side*half,side*ia,side*ib,-.29f,0x538582,1);
                if (wa > half+8.5f && wb > half+8.5f)
                {
                    var p = a.Position + Right(a.Tangent)*side*(wa+2);
                    var q = b.Position + Right(b.Tangent)*side*(wb+2);
                    var color = ((int)(a.Distance/10) % 2 == 0) ? (c.Forest ? 0xc13e36u : 0x33746au) : 0xe9e9d8u;
                    float pa=EdgeHeight(a,side*(wa+2)),pb=EdgeHeight(b,side*(wb+2));
                    _batch.Quad(At(p,pa-.4f), At(p,pa+1.2f),
                        At(q,pb+1.2f), At(q,pb-.4f), color, 0,.72f);
                    Strip(a,b,side*(wa+2),side*(wb+2),side*(wa+3),side*(wb+3),1.2f,color);
                    Strip(a,b,side*(wa+2),side*(wb+2),side*(wa+5),side*(wb+5),-.38f,0x3e6047);
                }
            }
            i = j;
        }
        if (layout.Pit.Length > 1) DrawPaddock(c,layout);
        if (c.Closed && layout.Length > 100) DrawLights(c,layout);
    }

    private void DrawCircuitBadge(Circuit c,V mount,V forward,float bottom=7.79f,float width=3.6f)
    {
        var across=Right(forward);
        float depth=.11f;
        Vector3 Point(V uv)=>_batch.Aligned(mount+across*((uv.X-.5f)*width)-forward*depth,bottom+(1-uv.Y)*width/1.5f);
        CircuitFlags.Paint(c.Flag,c.KerbStripe,c.KerbBand,c.KerbAccent,
            (a,b,d,e,ink)=>_batch.Quad(Point(a),Point(b),Point(d),Point(e),ink),
            layer=>depth=.11f+layer*.015f);
    }

    private void DrawLights(Circuit c, Layout layout)
    {
        var frame = TrackEquipment.Gantry(layout);
        _batch.Align(frame);
        var p = frame.Position;
        var f = frame.Tangent;
        var r = Right(f);
        float span = c.Width+6;
        Box(p,f,1.3f,span+1,5.7f,7.1f,0x29343b);
        Box(p,f,1.5f,span+1,7.1f,7.3f,0xd3dbda);
        for (int side = -1; side <= 1; side+=2)
        {
            var support = p + r*side*span*.5f;
            // A cantilever keeps the merge clear on short pit straights.
            if (_clearance.Fits(support,f,1.65f,1.5f))
            {
                Box(support,f,1.25f,1.1f,-.5f,5.7f,0x5e7274);
                Box(support,f,1.65f,1.5f,-.5f,1.25f,0x244444);
            }
            Box(support-r*side*2.7f-f*.67f,f,.14f,3.8f,6.25f,6.62f,Teal);
            Box(support-r*side*5.2f-f*.67f,f,.14f,.5f,6.25f,6.62f,Edge);
            if(c.Flag!=CircuitFlag.None)
            {
                // Keep both faces above the live marshal and start lights.
                var mount=support-r*side*1.35f;
                Box(mount,f,.18f,.18f,7.3f,7.76f,0x35414b);
                Box(mount,f,.18f,3.82f,7.68f,10.3f,0x202932);
                DrawCircuitBadge(c,mount,f);
                DrawCircuitBadge(c,mount,-f);
            }
        }
        for (int i = -2; i <= 2; ++i)
        {
            var lamp = p+r*i*.91f-f*.7f;
            Box(lamp,f,.35f,.83f,5.37f,6.97f,0x152124);
            // The live LED lenses are drawn by Trackside, just ahead of these hoods.
            Box(lamp-f*.20f,f,.24f,.82f,6.16f,6.23f,0x0b141a);
            Box(lamp-f*.20f,f,.24f,.82f,6.87f,6.96f,0x0b141a);
        }
    }

    private void Strip(Sample a, Sample b, float ia, float ib, float oa, float ob, float y, uint color, float texture = 0)
    {
        V r = Right(a.Tangent), s = Right(b.Tangent);
        _batch.Quad(At(a.Position + r*ia,EdgeHeight(a,ia)+y),At(a.Position + r*oa,EdgeHeight(a,oa)+y),
            At(b.Position + s*ob,EdgeHeight(b,ob)+y),At(b.Position + s*ib,EdgeHeight(b,ib)+y),color,texture);
    }

    private void DrawPaddock(Circuit c, Layout layout)
    {
        var pit = layout.Pit;
        float pitLength = pit[^1].Distance;
        var center = SampleAt(pit,pitLength/2);
        _batch.Align(center,pit);
        V f = center.Tangent, r = Right(f)*layout.PitSide;
        int bays = Math.Min(18,(int)(pitLength * .46f / 12));
        if (bays < 1) return;
        float length = bays * 12;
        var wall = center.Position-r*6.5f;
        if (_clearance.Fits(wall,f,length+16,.7f))
            Box(wall,f,length+16,.7f,-.5f,1.4f,0xecede1);
        while (bays >= 1 && !_clearance.Fits(center.Position+r*22,f,bays*12+4,28)) --bays;
        // An odd count puts an open door directly behind the service marks.
        if (bays > 0) DrawGarages(c,center,r,bays%2==0?bays-1:bays);
        V straight = center.Position - r*V.Dot(center.Position - pit[0].Position,r);
        DrawStands(straight,f,r,c.Width,length);
    }

    private void DrawGarages(Circuit c,Sample center, V r, int bays)
    {
        float length = bays * 12;
        V f = center.Tangent;
        V apron = center.Position + r*21;
        _batch.Flat(apron,f,length+20,36,-.21f,0x7d837e,1);
        _batch.Flat(center.Position + r*7,f,length+6,6,-.16f,0xa9aea9,1);
        _batch.Flat(center.Position + r*5,f,length+6,.6f,-.08f,0xefe9c7);
        var garage = center.Position + r*19;
        _batch.Flat(garage + new V(5,5),f,length+2,18,-.12f,0x515e58);
        Box(garage,f,length,17,-.4f,5,0xb7bdb5);
        Box(garage-r*4,f,length,10,5,8,0x3d5761);
        Box(garage-r*4,f,length+2,12,8,8.75f,0xedeee4);
        GarageDetails(c,garage,f,r,length);
        for (int i = 0; i < bays; ++i)
        {
            var p = garage + f*((i - (bays-1)*.5f)*12);
            bool active=i==bays/2;
            Box(p-r*8.6f,f,10,.4f,-.16f,3.8f,active?0x18202au:0x3b4142u);
            if(active)
            {
                for(int side=-1;side<=1;side+=2)
                {
                    Box(p-r*8.9f+f*side*4.85f,f,.24f,.32f,-.16f,4,Teal);
                    Box(p-r*8.9f+f*side*4.85f,f,.25f,.33f,2.1f,3.5f,0x81ffb3);
                }
                Box(p-r*8.9f,f,9.8f,.3f,3.64f,3.8f,0xfff9d1);
            }
            Box(p-r*9.15f,f,11,.5f,4.2f,4.85f,(i/3)%2 == 0 ? _venue.Accent : _venue.Trim);
            Box(p + r*4,f,7,3,5,5.45f,0x7e8e91);
            Box(p - r*3,f,1.2f,10,8.75f,8.95f,0xb0bec1);
            _batch.Flat(p-r*12 + f*5.5f,f,.3f,4.8f,-.1f,Edge);
            // Transporters parked behind the garages.
            if (i%4 != 0)
            {
                var van = p + r*14;
                Box(van,f,8,2.7f,-.1f,3.1f,i%3 == 0 ? 0xc04938u : 0xd8d9cfu);
                Box(van+f*5.1f,f,2,2.6f,-.1f,2.7f,0xe5e8e3);
            }
        }

    }

    private void DrawStands(V straight, V f, V r, float width, float length)
    {
        int blocks = Math.Min(4, Math.Max(1, (int)length/46));
        for (int i = 0; i < blocks; ++i)
        {
            V p = straight - r*(width/2 + 17) + f*((i-(blocks-1)*.5f)*52);
            if (!_clearance.Fits(p,f,50,21)) continue;
            if (!ClearOfProps(p,f,50,21)) continue;
            MainStands.Add(p);
            StandBlock(p,f,r,i);
        }
    }

    private void StandBlock(V p,V f,V r,int i)
    {
        _batch.Flat(p + new V(4,4),f,50,21,-.26f,0x415944);
        Box(p+r*10,f,50,.6f,-.4f,1.5f,0xcdcec5);
        for (int row = 0; row < 9; ++row)
        {
            var step = p + r*(7-row*1.6f);
            Box(step,f,48,1.62f,-.45f,1+row*.86f,0xbec5ba);
            for (int sec = 0; sec < 5; ++sec)
            {
                var chairs = step+f*((sec-2)*9.4f);
                uint colour=((row+sec)%5 == 0) ? 0xe6e1d3u : ((sec+i)%3==0) ? _venue.Trim : _venue.Accent;
                float seat=1.13f+row*.86f;
                _batch.Flat(chairs,f,8.5f,1.12f,seat,colour);
                if (_coarse || _economy) continue;
                // One cutout strip of spectators per seating block in the same
                // mesh as the steps. Leave the gangways and seat fronts clear.
                var span=f*4.25f;
                float seed=row*37+sec*11+i*103;
                _batch.Quad(_batch.Aligned(chairs-span,seat),_batch.Aligned(chairs-span,seat+1.37f),
                    _batch.Aligned(chairs+span,seat+1.37f),_batch.Aligned(chairs+span,seat),colour,
                    -2,from:seed,to:seed+10);
            }
        }
        StandRoof(p,f,r);
    }

    private void Box(V p, V tangent, float length, float width, float bottom, float top, uint tint)
    {
        if (length>12)
        {
            int count=(int)MathF.Ceiling(length/12);
            float step=length/count;
            for(int i=0;i<count;++i)
                Box(p+tangent*((i+.5f)*step-length/2),tangent,step,width,bottom,top,tint);
            return;
        }
        var f = tangent * length * .5f;
        var r = Right(tangent) * width * .5f;
        Span<V> corners = stackalloc V[] { p-f-r,p-f+r,p+f+r,p+f-r };
        for (int i=0; i<4; ++i)
        {
            V a = corners[i], b = corners[(i+1)%4];
            V dir = V.Normalize(b-a);
            float shade = .71f - (dir.X - dir.Y)*.12f;
            _batch.Quad(_batch.Aligned(a,bottom),_batch.Aligned(a,top),
                _batch.Aligned(b,top),_batch.Aligned(b,bottom),tint,0,shade);
        }
        _batch.Flat(p,tangent,length,width,top,tint);
    }
}
