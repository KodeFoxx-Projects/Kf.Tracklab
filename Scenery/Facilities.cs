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
        PaddockTriangles=0;
        RaceControl=Restaurant=null;
        _tyreCaps.Clear();
        _moduleCaps.Clear();
        if (layout.Road.Length < 2 || Lommel.IsTestGround(c)) return;
        foreach(var bar in layout.JumpBars) DrawJumpBar(bar);
        var road = layout.Road;
        for (int i = 0; i + 1 < road.Length; ++i)
        {
            var a=road[i];
            var b=road[i+1];
            float half=a.Width*.5f,end=b.Width*.5f;
            for(int side=-1;side<=1;side+=2)
            {
                var face=_clearance.Face(i,side);
                if(face.Material!=BarrierMaterial.Open) DrawBarrier(a,b,i,side,face,half);
                if(_clearance.Edge(i,side).Portal)
                {
                    // A continuous paved escape strip, including straight exits
                    // without an apex kerb. Leave any raised kerb unobstructed.
                    bool kerb=side<0?a.LeftKerb:a.RightKerb;
                    float inner=side*(half+(kerb?2.25f:1.5f)),outer=side*(half+3),delta=side*(end-half);
                    Strip(a,b,inner,inner+delta,outer,outer+delta,-.016f,_daytona?0x696b6au:0x347a71u,1);
                    Strip(a,b,outer-side*.14f,outer+delta-side*.14f,outer,outer+delta,-.009f,Edge,1);
                }
                var (ia,wa) = _clearance.Gravel(i,side);
                var (ib,wb) = _clearance.Gravel(i+1,side);
                if (wa == 0 && wb == 0) continue;
                if (wa == 0) ia = wa = half+1.5f;
                if (wb == 0) ib = wb = end+1.5f;
                // A compacted lip catches loose gravel beside the asphalt.
                // Taper it with the bed so neither edge crosses onto grass.
                float startA=half+.5f,startB=end+.5f;
                if(!ReducedTrackside && !a.OnBridge && !b.OnBridge)
                {
                    static float Lip(Sample s,float width)=>
                        Math.Min(width*.28f,.42f+.16f*MathF.Sin(s.Distance*.51f));
                    float lipA=ia+Lip(a,wa-ia),lipB=ib+Lip(b,wb-ib);
                    Strip(a,b,side*startA,side*startB,side*lipA,side*lipB,-.34f,0x9c8565,5);
                    startA=lipA;
                    startB=lipB;
                }
                Strip(a,b,side*startA,side*startB,side*wa,side*wb,-.34f,_venue.Gravel,5);
                Strip(a,b,side*half,side*end,side*ia,side*ib,-.29f,_daytona?0x666969u:0x538582u,1);
            }
        }
        if (layout.Pit.Length > 1) DrawPaddock(c,layout);
        if (c.Closed && layout.Length > 100) DrawLights(c,layout);
    }

    private void DrawJumpBar(JumpBar bar)
    {
        var centre=At(bar.Center,bar.BaseHeight);
        var right=At(Right(bar.Forward),0);
        var depth=At(bar.Forward,bar.Grade)*JumpBar.HalfDepth;
        var rise=Vector3.Up*bar.Height;
        // Fit whole stripes between the collision edges, with a bright cap at each end.
        const uint light=0xf0f0dd,red=0xc93732;
        int stripes=2*Math.Max(1,(int)MathF.Round(bar.HalfWidth/.5f))+1;
        var a=centre-right*bar.HalfWidth;
        for(int i=1;i<=stripes;i++)
        {
            var b=centre+right*(bar.HalfWidth*(2f*i/stripes-1));
            uint paint=i%2==1?light:red;
            _batch.Quad(a-depth,b-depth,b-depth+rise,a-depth+rise,paint,WallPaint,.86f);
            _batch.Quad(b+depth,a+depth,a+depth+rise,b+depth+rise,paint,WallPaint,.86f);
            _batch.Quad(a-depth+rise,b-depth+rise,b+depth+rise,a+depth+rise,paint,WallPaint);
            a=b;
        }
        for(int side=-1;side<=1;side+=2)
        {
            var end=centre+right*(side*bar.HalfWidth);
            var d=depth*side;
            _batch.Quad(end-d,end+d,end+d+rise,end-d+rise,light,WallPaint,.76f);
        }
    }

    // Keep the drivable face fixed across detail levels. Rails, the belt
    // covering a tyre pack and the debris net are separate visual layers.
    private void DrawBarrier(Sample a,Sample b,int i,int side,BarrierFace face,float half)
    {
        var edge=_clearance.Edge(i,side);
        float oa=side*edge.Offset,ob=side*_clearance.Edge(i+1,side).Offset;
        float ha=EdgeHeight(a,oa),hb=EdgeHeight(b,ob);
        float start=side*(half+1.5f),stop=side*(b.Width*.5f+1.5f);
        var innerA=a.Position+Right(a.Tangent)*start;
        var innerB=b.Position+Right(b.Tangent)*stop;
        var a0=At(innerA,EdgeHeight(a,start));
        var b0=At(innerB,EdgeHeight(b,stop));
        var a1=At(face.A,ha);
        var b1=At(face.B,hb);
        if(!a.OnBridge && !b.OnBridge && _terrain.Shoulder(a0,a1,b1,b0))
        {
            var below=Vector3.Down*.41f;
            _batch.Quad(a0+below,a1+below,b1+below,b0+below,0x658e61,2);
        }
        if(_clearance.Street && face.Material==BarrierMaterial.Concrete && oa==ob)
        {
            StreetWall(a,b,oa);
            return;
        }
        void Band(float low,float high,uint colour,float texture=WallPaint)=>
            _batch.Quad(At(face.A,ha+low),At(face.A,ha+high),At(face.B,hb+high),At(face.B,hb+low),
                colour,texture,.86f,a.Distance,b.Distance);
        bool low=_coarse || _economy;
        bool alternate=(int)(a.Distance/8)%2==0;
        var (height,depth,paint)=face.Material switch
        {
            BarrierMaterial.SteelRail => (.91f,.24f,0xbfc6c9u),
            BarrierMaterial.SteelFoam => (1.22f,.84f,0xdedfdau),
            BarrierMaterial.BeltedTyres => (1.12f,.96f,alternate?0x2b5554u:0xe6e1d4u),
            BarrierMaterial.Modular => (1.24f,1.12f,alternate?0xc93732u:0xf0f0ddu),
            BarrierMaterial.PitEnd => (1.18f,.76f,alternate?0xf9aa21u:0x31343au),
            _ => (1.12f,.5f,0xdad7cdu)
        };
        if(low) Band(-.45f,height,paint);
        else switch(face.Material)
        {
            case BarrierMaterial.SteelRail:
                for(int rail=0;rail<3;rail++)
                    Band(rail*.38f-.18f,rail*.38f+.15f,paint,WallRail);
                break;
            case BarrierMaterial.BeltedTyres:
                Band(-.48f,.05f,0x282b30);
                Band(.05f,.98f,paint);
                Band(.98f,height,0x303338);
                break;
            case BarrierMaterial.Modular:
                Band(-.48f,.11f,0x343338);
                Band(.11f,height,paint);
                break;
            case BarrierMaterial.SteelFoam:
                Band(-.48f,.86f,paint,WallRail);
                Band(.86f,1.05f,0x286287);
                Band(1.05f,height,paint,WallRail);
                break;
            default:
                Band(-.48f,height,paint);
                break;
        }
        Strip(a,b,oa,ob,oa+side*depth,ob+side*depth,height,
            face.Material==BarrierMaterial.BeltedTyres?0x292c30u:paint,WallPaint);
        if(edge.Portal && face.Material==BarrierMaterial.SteelRail && (int)(a.Distance/4)%3==0)
            Strip(a,b,oa,ob,oa+side*depth,ob+side*depth,height+.012f,0xffc653);
        if(face.Material is BarrierMaterial.BeltedTyres or BarrierMaterial.Modular)
        {
            var cap=face.Material==BarrierMaterial.BeltedTyres?_tyreCaps:_moduleCaps;
            cap.Place(At(face.A,ha+height),At(face.B,hb+height),
                At(Right(a.Tangent),BankGrade(a))*side,At(Right(b.Tangent),BankGrade(b))*side,depth,paint);
        }
        if(edge.Fence && !_coarse)
            CatchNet(At(face.A,ha+height),At(face.A,ha+3.33f),At(face.B,hb+3.33f),At(face.B,hb+height),
                a.Distance,b.Distance);
        // Close exposed ends instead of leaving a paper-thin silhouette.
        if(i==0 || _clearance.Edge(i-1,side).Material==BarrierMaterial.Open)
            End(a,face.A,ha);
        if(b.Distance>=_roadLength || _clearance.Edge(i+2,side).Material==BarrierMaterial.Open)
            End(b,face.B,hb);
        void End(Sample s,V p,float h)
        {
            var back=p+Right(s.Tangent)*(side*depth);
            _batch.Quad(At(p,h-.48f),At(back,h-.48f),At(back,h+height),At(p,h+height),paint,WallPaint);
        }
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
        float span = Geometry.WidthAt(layout,frame.Distance)+6;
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
        foreach(var wall in _clearance.PitWalls)
        {
            var centre=(wall.A+wall.B)*.5f;
            if(wall.Material==BarrierMaterial.Concrete)
                Box(centre,f,V.Distance(wall.A,wall.B),.7f,-.5f,1.4f,0xecede1,WallPaint);
            else
                for(int n=-2;n<=2;n++)
                    Box(centre+f*(.6f*n),f,.6f,.7f,-.5f,1.18f,n%2==0?0xf9aa21u:0x31343au,WallPaint);
        }
        bays=_clearance.GarageBays(center.Position,f,r);
        if (bays > 0) DrawGarages(c,center,r,bays);
        if(c.VenueId==Indianapolis.Id) DrawPagoda(layout);
        bool stadium=c.VenueId==Daytona.Id && DrawSpeedwayStands(layout);
        _batch.Align(center,pit);
        if(stadium) return;
        if (c.VenueId is Snetterton.Id or Fiorano.Id or Lommel.Id) return; // Fixed stands or private test sites.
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
        bool snet=c.VenueId==Snetterton.Id && !Snetterton.IsInfield(c) && SnettertonPits(garage,f,r,bays);
        bool convention=c.VenueId==Kyalami.Id && KyalamiPits(garage,f,r,length);
        if(!snet && !convention) GarageDetails(c,garage,f,r,length);
        for (int i = 0; i < bays; ++i)
        {
            var p = garage + f*((i - (bays-1)*.5f)*12);
            if(snet && i>=bays-2) continue;
            if(!snet && !convention)
            {
                GarageBay(p,f,r,i,bays);
                Box(p + r*4,f,7,3,5,5.45f,0x7e8e91);
            }
            _batch.Flat(p-r*12 + f*5.5f,f,.3f,4.8f,-.1f,Edge);
            // Transporters parked behind the garages.
            if (i%4 != 0)
            {
                var van = p + r*14;
                Box(van,f,8,2.7f,-.1f,3.1f,i%3 == 0 ? 0xc04938u : 0xd8d9cfu);
                Box(van+f*5.1f,f,2,2.6f,-.1f,2.7f,0xe5e8e3);
            }
            else if(!ReducedTrackside && !snet && !convention && ClearOfProps(p+r*14,f,3,2))
                SpeedwayPart("Cabinet",p+r*14,f,r);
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

    private void StandBlock(V p,V f,V r,int i,StandType kind=StandType.Main,float width=1,float depth=1)
    {
        RegisterSeats(p,f,r,kind,_venue.Roof!=Canopy.Open,width,depth);
        // Keep both the front wall (+10.3 m) and the rear canopy supports
        // (-8.26 m) clear of the flatbed on either side of the grandstand.
        _clearance.Grandstands.Add((p+r*depth,f*(25*width),r*(9.5f*depth)));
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
            }
        }
        StandRoof(p,f,r);
    }

    private void Box(V p, V tangent, float length, float width, float bottom, float top, uint tint,float texture=0)
    {
        if (length>12)
        {
            int count=(int)MathF.Ceiling(length/12);
            float step=length/count;
            for(int i=0;i<count;++i)
                Box(p+tangent*((i+.5f)*step-length/2),tangent,step,width,bottom,top,tint,texture);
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
                _batch.Aligned(b,top),_batch.Aligned(b,bottom),tint,texture,shade);
        }
        _batch.Flat(p,tangent,length,width,top,tint,texture);
    }
}
