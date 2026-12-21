using System;
using V = System.Numerics.Vector2;

namespace TrackLab;

public partial class CircuitWorld
{
    private enum Canopy { Open, Sloped, Barrel, Folded }
    private readonly record struct VenueStyle(Canopy Roof,uint Accent,uint Trim,uint Gravel);
    private VenueStyle _venue;

    // Keep sibling layouts recognisably part of one venue. A custom circuit
    // uses its own paint on the buildings, including any user-placed stands.
    private static VenueStyle Architecture(Circuit c) => (c.VenueId??c.Name) switch
    {
        Heathrow.Id => new(Canopy.Barrel,0x214374,0xe73944,0xa9977f),
        Antwerp.Id => new(Canopy.Folded,0x751d31,0xe7be58,0xaa9587),
        "Spa-Francorchamps" => new(Canopy.Folded,0x304355,0xffbc22,0xc3ac7f),
        "Circuit Zolder" => new(Canopy.Sloped,0x275947,0xf3c035,0xb5a481),
        "Highbank Oval" => new(Canopy.Open,0x2555a4,0xde3743,0xd1bb93),
        "Meadow Club" => new(Canopy.Open,0x466749,0xf4f3d9,0xcdb081),
        "Porto Mare" => new(Canopy.Barrel,0x108ba8,0xff7c40,0xdec89e),
        "Eifel GP" => new(Canopy.Folded,0x434956,0xe13230,0xa9a498),
        "Silver Basin" => new(Canopy.Sloped,0x285e9a,0xe8eeeb,0xb7afa2),
        "Ardenne Park" => new(Canopy.Folded,0xae3539,0xece7cc,0xc3ac7f),
        _ => new(c.Forest?Canopy.Sloped:Canopy.Barrel,c.KerbStripe??0xb64539,c.KerbAccent??0x3a6d83,
            c.Forest?0xb7a887u:0xc3ac7fu)
    };

    private void StandRoof(V p,V f,V r)
    {
        var roof=_venue.Roof;
        if (roof==Canopy.Open)
        {
            Box(p-r*8,f,49,.55f,7.8f,9,_venue.Accent);
            Box(p-r*8,f,49,.59f,9,9.24f,_venue.Trim);
            return;
        }
        float Height(float t) => roof switch {
            Canopy.Barrel => 11.6f+3.1f*(1-t*t),
            Canopy.Folded => 13.2f-1.6f*MathF.Abs(MathF.Sin(t*MathF.PI)),
            _ => 12.6f+t*1.35f
        };
        for (int i=-2;i<=2;++i)
        {
            V post=p+f*(i*11);
            Box(post-r*8,f,.52f,.52f,-.45f,Height(-.8f)+.10f,0x637787);
            if (i%2==0) Box(post+r*8.6f,f,.3f,.3f,-.45f,Height(.86f)+.10f,0x87919b);
        }
        int spans=roof==Canopy.Sloped?1:8;
        for (int i=0;i<spans;++i)
        {
            float a=2f*i/spans-1,b=2f*(i+1)/spans-1;
            V left=p+r*(10*a),right=p+r*(10*b);
            var x=f*24.8f;
            _batch.Quad(_batch.Aligned(left-x,Height(a)),_batch.Aligned(left+x,Height(a)),
                _batch.Aligned(right+x,Height(b)),_batch.Aligned(right-x,Height(b)),
                i is 2 or 5 ? 0x608498u : 0xe6e9e2u,shade:.92f+.08f*(Height(b)-Height(a)));
            for (int side=-1;side<=1;side+=2)
            {
                var edge=x*side;
                _batch.Quad(_batch.Aligned(left+edge,Height(a)),_batch.Aligned(right+edge,Height(b)),
                    _batch.Aligned(right+edge,Height(b)-.4f),_batch.Aligned(left+edge,Height(a)-.4f),_venue.Accent);
            }
        }
        Box(p+r*10,f,50,.28f,Height(1)-1,Height(1),_venue.Accent);
        Box(p+r*10,f,50,.3f,Height(1)-.2f,Height(1)+.08f,_venue.Trim);
    }

    private void GarageDetails(Circuit c,V p,V f,V r,float length)
    {
        TimingTower(p-f*(length*.5f-6),f,r);
        if (length<24) return;
        if (c.Flag!=CircuitFlag.None)
        {
            V mount=p+f*(length*.5f-6)-r*9;
            Box(mount,f,8.35f,.2f,8.5f,14.4f,0x1e2b37);
            DrawCircuitBadge(c,mount,r,8.8f,7.9f);
        }
        if (_venue.Roof==Canopy.Open) return;
        float ledge=_venue.Roof==Canopy.Barrel?10.3f:9.3f;
        int end=(int)(length/12)-(c.Flag==CircuitFlag.None?0:1);
        for (int k=1;k<end;++k)
        {
            V bay=p+f*(k*12-length*.5f+6);
            float top=ledge+(_venue.Roof==Canopy.Folded && k%2==0?1.8f:.2f);
            Box(bay-r*5,f,11.8f,7.2f,8.55f,top,
                _venue.Roof==Canopy.Barrel?Glass:_venue.Accent);
            Box(bay-r*5,f,12,10,top,top+.34f,_venue.Trim);
        }
    }
}
