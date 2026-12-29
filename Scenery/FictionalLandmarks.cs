using System;
using Godot;
using V = System.Numerics.Vector2;

namespace TrackLab;

public partial class CircuitWorld
{
    // Each site has a fixed position in the infield. Moving the road, pits
    // or a user prop into it suppresses the entire site, including its glade.
    private V _landmarkCentre;
    private float _landmarkRadius;

    MeshInstance3D? _lakeTown;
    readonly System.Collections.Generic.List<V> _townSites=new();

    // Two staggered streets on the far shore. Rebuild when edits move the
    // terrain or the raceway. Reuse filtered office glass at night.
    void DrawLakeTown(Circuit circuit)
    {
        _lakeTown?.QueueFree();
        _lakeTown=null;
        _townSites.Clear();
        bool ridge=circuit.VenueId==Kestrel.Id;
        if(!ridge && _venue.Sign!="BRIARFALL") return;
        var random=new Random(ridge?93:37);
        V shore=ridge?new(408,530):new(-40,-657);
        V along=ridge?V.Normalize(new V(1,-.28f)):V.UnitX;
        V back=Right(along)*(ridge?1:-1);
        var land=new Batch();
        for(int row=0;row<2;row++)
        for(int i=-9;i<=9;i++)
        {
            V p=shore+along*(i*39+row*18)+back*(row*52+random.Next(10));
            if(!_clearance.Fits(p,along,68,68) || !ClearOfProps(p,along,43,43)) continue;
            _townSites.Add(p);
            V u=along*random.Next(8,16),v=back*random.Next(7,14);
            float h=_terrain.Ground(p,out _);
            float roof=h+random.Next(8,21)+row*8;
            if(row==1 && Math.Abs(i-(ridge?3:-2))<=1) roof+=random.Next(17,42);
            uint paint=random.Next(3) switch {0=>0x82929a,1=>0xb3a99b,_=>0x879597};
            void Wall(V l,V r,float shade)=>land.Quad(At(l,h-10),At(l,roof),At(r,roof),At(r,h-10),
                paint,1,shade,from:i*40,to:i*40+V.Distance(l,r));
            Wall(p-u-v,p+u-v,1);
            Wall(p-u+v,p+u+v,.74f);
            Wall(p-u-v,p-u+v,.8f);
            Wall(p+u-v,p+u+v,.91f);
            land.Quad(At(p-u-v,roof),At(p+u-v,roof),At(p+u+v,roof),At(p-u+v,roof),0xb2b4b1);
        }
        if(_townSites.Count!=0) _lakeTown=CityMesh("LakeTown",land);
    }

    private void ReserveLandmark()
    {
        foreach(var p in _townSites) Reserve(_cleared,p,23);
        if (_landmarkRadius>0) Reserve(_cleared,_landmarkCentre,_landmarkRadius);
        if (_basinLake) Reserve(_cleared,new V(BasinLake.X,BasinLake.Y),105);
    }

    private void DrawFictionalLandmarks(bool fast)
    {
        _landmarkRadius=0;
        if (_roadLength<100) return;
        (V p,float width,float depth)=_venue.Sign switch
        {
            "BRIARFALL" => (new V(-215,-152),44,38),
            "PORTO" => (new V(-205,72),70,98),
            "SILVER" => (new V(45,-138),78,60),
            "HIGHBANK" => (new V(113,-95),86,30),
            "MEADOW" => (new V(-152,15),56,34),
            _ => (V.Zero,0,0)
        };
        if (width==0 || !_clearance.Fits(p,V.UnitX,width+74,depth+74) ||
            !ClearOfProps(p,V.UnitX,width+6,depth+6)) return;
        float low=float.MaxValue,high=float.MinValue;
        for (int i=-1;i<=1;i++)
        for (int j=-1;j<=1;j++)
        {
            float h=_terrain.Ground(p+new V(i*width,j*depth)*.5f,out _);
            low=Math.Min(low,h);
            high=Math.Max(high,h);
        }
        if (high-low>6) return;
        _landmarkCentre=p;
        _landmarkRadius=MathF.Sqrt(width*width+depth*depth)*.5f+19;
        _batch.Align(new Sample { Height=high });
        Box(p,V.UnitX,width,depth,low-high-.8f,-.35f,_venue.Sign switch
        {
            "PORTO"=>0x918574, "MEADOW"=>0x969356, "BRIARFALL"=>0x887963, _=>0x7d8480
        });
        switch (_venue.Sign)
        {
            case "BRIARFALL": ForestLookout(p,fast); break;
            case "PORTO": Marina(p,fast); break;
            case "SILVER": Observatory(p,fast); break;
            case "HIGHBANK": Fairground(p,fast); break;
            case "MEADOW": Farmstead(p,fast); break;
        }
    }

    private static V Axis(int index,int count)
    {
        var (z,x)=MathF.SinCos(index*MathF.Tau/count);
        return new V(x,z);
    }

    // A faceted masonry course. A zero upper radius closes the cap.
    private void Band(V p,float y0,float y1,float r0,float r1,uint colour,int count=12)
    {
        for (int i=0;i<count;i++)
        {
            V a=Axis(i,count), b=Axis(i+1,count);
            _batch.Quad(_batch.Aligned(p+a*r0,y0),_batch.Aligned(p+b*r0,y0),
                _batch.Aligned(p+b*r1,y1),_batch.Aligned(p+a*r1,y1),
                colour,shade:.86f-.12f*(a.X+a.Y));
        }
    }

    // Closed barrel with a contrasting front collar and inset lens or cap.
    private void Barrel(Vector3 start,Vector3 end,float radius,uint shell,uint trim,uint cap)
    {
        var axis=(end-start).Normalized();
        var up=axis.Cross(Vector3.Right);
        Vector3 Radius(int i) => (Vector3.Right*MathF.Cos(i*MathF.Tau/12)+up*MathF.Sin(i*MathF.Tau/12))*radius;
        var rim=end-axis*radius*.5f;
        for(int i=0;i<12;i++)
        {
            var a=Radius(i);
            var b=Radius(i+1);
            float shade=.86f+.12f*a.Y/radius;
            _batch.Quad(start+a,start+b,rim+b,rim+a,shell,shade:shade);
            _batch.Quad(rim+a,rim+b,end+b,end+a,trim,shade:shade);
            _batch.Quad(end+a,end+b,end+b*.78f,end+a*.78f,trim);
            _batch.Quad(end+a*.78f,end+b*.78f,end,end,cap);
        }
    }

    // Timber lookout with a splayed trestle, wraparound viewing deck and
    // deep, pitched eaves. Brace pairs on each face follow the taper.
    private void ForestLookout(V p,bool fast)
    {
        SetFlyoverSite("Briarfall fire lookout",p,55);
        for (int i=0;i<4;i++)
        {
            V a=Axis(i,4),b=Right(a);
            Brace(p+(a+b)*11,-.52f,p+(a+b)*5,35,1.66f,0x684135);
            int levels=fast?2:4;
            for(int j=0;j<levels;j++)
            {
                float t=j/(float)levels,u=(j+1f)/levels;
                for(int s=-1;s<=1;s+=2)
                    Brace(p+(a+b*s)*(11-6*t),35*t,p+(a-b*s)*(11-6*u),35*u,.7f,0xb87d49);
            }
            Box(p+a*9.5f,b,19.5f,.5f,36,37.7f,0x923625);
            var x=_batch.Aligned(p+(a+b)*10,43);
            var y=_batch.Aligned(p+(a-b)*10,43);
            var tip=_batch.Aligned(p,49);
            _batch.Quad(x,y,tip,tip,0x364856,shade:.87f+.09f*i);
            if (!fast)
                for(int j=-2;j<=2;j++) Box(p+a*6.6f+b*(3*j),a,.53f,.45f,37,43,0x573928);
        }
        Box(p,V.UnitX,20,20,34.4f,36,0xc69b69);
        Box(p,V.UnitX,13,13,36,38.4f,0xb88757);
        Box(p,V.UnitX,13.2f,13.2f,38.4f,43,0x365364);
        Box(p,V.UnitX,.32f,.32f,48,55.25f,Alloy);
        VenueFlag(p,55,5.1f,CircuitFlag.Chevron,0xb62b32,Edge,0x415944);
    }

    // A dry stone quay separates the beacon from two moored sloops.
    private void Marina(V p,bool fast)
    {
        V basePoint=p-new V(0,29);
        SetFlyoverSite("Porto lighthouse",basePoint,52);
        V basin=p+new V(0,19);
        Vector3 EdgeAt(float x,float z) => _batch.Aligned(basin+new V(x,z),-.19f);
        _batch.Quad(EdgeAt(-33,-30),EdgeAt(33,-30),EdgeAt(33,30),EdgeAt(-33,30),
            0x327689,-5,1,from:.32f,to:.32f);
        RegisterWater(basin,EdgeAt(0,0).Y,45);
        Box(basePoint,V.UnitX,68,38,-.4f,1,0xbaa582);
        for(int s=-1;s<=1;s+=2)
        {
            Box(p+new V(s*34,16),V.UnitY,66,2,-.4f,1,0xb4a888);
            V boat=p+new V(s*15,18+s*6);
            Box(boat,V.UnitY,21,5,-.4f,.91f,s<0?0x20506bu:0xdc652eu);
            Box(boat,V.UnitY,20,4.7f,.91f,1.21f,Edge);
            Box(boat,V.UnitY,.36f,.36f,1,19,Alloy);
            if (!fast)
            {
                var peak=_batch.Aligned(boat,18);
                for(int end=-1;end<=1;end+=2)
                    _batch.Quad(peak,_batch.Aligned(boat+V.UnitY*end,3),
                        _batch.Aligned(boat+V.UnitY*(9*end)+V.UnitX*4,3),peak,end>0?Edge:0xf8c854);
            }
        }
        Box(p+V.UnitY*11,V.UnitY,45,5,-.4f,1,0x977965);
        for (int i=0;i<5;i++) Band(basePoint,1+7*i,8+7*i,9-i,8-i,i%2==0?Edge:0xd43f36);
        Band(basePoint,36,38,5,7,0x344351);
        Band(basePoint,38,38.1f,7,4,0x88939c);
        Band(basePoint,38,44,4,4,0xffd789);
        if (!fast) for(int i=0;i<8;i++)
        {
            V bar=basePoint+Axis(i,8)*4;
            Box(bar,V.UnitX,.42f,.42f,38,44,0x273446);
        }
        Band(basePoint,44,45,4,5.5f,0x203446);
        Band(basePoint,45,49,5.5f,0,0xc43e31);
        Box(basePoint,V.UnitX,.38f,.38f,48,52,Alloy);
    }

    // Silver Basin's twin survey domes. The dark slot follows the shell,
    // with a copper base and the instrument aimed over the infield.
    private void Observatory(V p,bool fast)
    {
        SetFlyoverSite("Silver Basin observatory",p-V.UnitX*5,39);
        Box(p,V.UnitX,40,12,-.4f,6,0x5c707b);
        Box(p,V.UnitX,40.5f,12.5f,6,6.65f,Edge);
        for (int d=0;d<2;d++)
        {
            V q=p+new V(d==0?-12:22,d==0?0:8);
            float radius=d==0?21:10;
            int n=fast?12:20;
            Band(q,-.41f,radius*.48f,radius,radius,0xc9d2d7,n);
            Band(q,radius*.48f,radius*.75f,radius,radius,0x274159,n);
            Band(q,radius*.75f,radius*.83f,radius,radius,0xdf8d48,n);
            int steps=fast?4:8;
            for (int i=0;i<steps;i++)
            {
                var (h0,r0)=MathF.SinCos(i*MathF.PI/(2*steps));
                var (h1,r1)=MathF.SinCos((i+1)*MathF.PI/(2*steps));
                float y0=(.83f+h0)*radius,y1=(.83f+h1)*radius;
                Band(q,y0,y1,radius*r0,radius*r1,0xe3e9ee,n);
                var a=q+V.UnitY*(radius*r0+.27f);
                var b=q+V.UnitY*(radius*r1+.27f);
                V split=V.UnitX*(radius*.16f);
                _batch.Quad(_batch.Aligned(a-split,y0),_batch.Aligned(a+split,y0),
                    _batch.Aligned(b+split,y1),_batch.Aligned(b-split,y1),0x1d314a);
            }
            Barrel(_batch.Aligned(q+V.UnitY*(radius*.55f),radius*1.35f),
                _batch.Aligned(q+V.UnitY*(radius*1.25f),radius*1.84f),
                radius*.118f,0x435f78,0xb5c3cb,0x17344b);
        }
    }

    // A parked observation wheel, with offset spokes and paired side rims.
    private void Fairground(V p,bool fast)
    {
        SetFlyoverSite("Highbank wheel",p,79);
        const int cabins=18;
        const float radius=35,hub=43;
        for(int s=-1;s<=1;s+=2)
        {
            V axle=p+V.UnitY*(s*4);
            Barrel(_batch.Aligned(p,hub),_batch.Aligned(p+V.UnitY*(s*6),hub),
                4.65f,0x9d2933,0xe0443d,Edge);
            for(int edge=-1;edge<=1;edge+=2)
                Brace(p+new V(edge*20,s*10),-.4f,axle,hub,3.8f,0x315377);
            for(int i=0;i<cabins;i++)
            {
                V a=Axis(i,cabins),b=Axis(i+1,cabins);
                V pa=axle+V.UnitX*(a.X*radius),pb=axle+V.UnitX*(b.X*radius);
                float y=hub+a.Y*radius;
                Brace(axle,hub,pa,y,fast?.8f:.53f,Alloy);
                // Ribbons in the XY plane keep the horizontal sections
                // visible edge-on from both long straights.
                Vector3 Rim(V point,float r) => _batch.Aligned(axle+V.UnitX*(point.X*r),hub+point.Y*r);
                _batch.Quad(Rim(a,34),Rim(a,36),Rim(b,36),Rim(b,34),Edge);
                Brace(pa,y,pb,hub+b.Y*radius,1.6f,0x9ca6ad);
                if (s<0) continue;
                V car=pa-V.UnitY*4;
                Box(car,V.UnitY,8.48f,1,y-.4f,y+.4f,0x313e52);
                Box(car,V.UnitY,5.1f,4.3f,y-4.1f,y-2.6f,i%2==0?0xe64542u:0x2555a4u);
                Box(car,V.UnitY,4.9f,4.1f,y-2.6f,y-.4f,0x345368);
                if (!fast) Box(car,V.UnitY,5.3f,4.6f,y-.8f,y-.44f,Edge);
            }
        }
        Box(p,V.UnitX,34,14,-.4f,2.1f,0x4c6177);
        Box(p,V.UnitX,31,14,2.1f,2.6f,Edge);
    }

    // Gambrel barn, split stable doors, a corrugated silo and straw bales.
    private void Farmstead(V p,bool fast)
    {
        SetFlyoverSite("Meadow farm",p,28);
        V barn=p-V.UnitX*8;
        Box(barn,V.UnitX,28,21,-.4f,10,0xa34333);
        for(int s=-1;s<=1;s+=2)
        {
            V wall=barn+V.UnitX*(14*s);
            Box(wall,V.UnitX,.28f,9,-.35f,7.5f,0x743534);
            Box(wall,V.UnitX,.36f,.5f,-.32f,7.5f,Edge);
            Box(wall,V.UnitX,.4f,10,7.5f,8.1f,Edge);
            for(int d=-1;d<=1;d+=2)
                Brace(wall+new V(s*.21f,d*4.4f),0,wall+new V(s*.21f,-d*4.4f),7.4f,.81f,Edge);
            var a=_batch.Aligned(wall-V.UnitY*10.5f,10);
            var b=_batch.Aligned(wall+V.UnitY*10.5f,10);
            var c=_batch.Aligned(wall+V.UnitY*6,17);
            var e=_batch.Aligned(wall-V.UnitY*6,17);
            var tip=_batch.Aligned(wall,20);
            _batch.Quad(a,b,c,e,0x843d35);
            _batch.Quad(e,c,tip,tip,0x843d35);
            Vector3 Roof(float x,float z,float y)=>_batch.Aligned(barn+new V(x*15,z*s),y);
            _batch.Quad(Roof(-1,11,9.55f),Roof(1,11,9.55f),Roof(1,6,17),Roof(-1,6,17),0x344758);
            _batch.Quad(Roof(-1,6,17),Roof(1,6,17),Roof(1,0,20),Roof(-1,0,20),0x546a77);
            if(!fast) for(int i=-2;i<=2;i++)
            {
                var window=barn+new V(5*i,s*10.54f);
                Box(window,V.UnitX,3.1f,.26f,3,6.6f,Edge);
                Box(window,V.UnitX,2.55f,.34f,3.3f,6.3f,0x2d3e4c);
            }
        }
        V grain=p+new V(17,7);
        Band(grain,-.42f,23,6,6,0xb7bdbe);
        Band(grain,23,27,6,0,0x546578);
        if (!fast)
        {
            for(int i=1;i<8;i++) Band(grain,3*i,3*i+.21f,6.11f,6.11f,0x707980);
            for(int i=0;i<3;i++) Box(p+new V(16+4*i,-9),V.UnitX,3.9f,4,-.4f,2.4f,0xe2b54f);
        }
    }
}
