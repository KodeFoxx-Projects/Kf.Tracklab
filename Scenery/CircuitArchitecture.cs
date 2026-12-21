using System;
using V = System.Numerics.Vector2;

namespace TrackLab;

public partial class CircuitWorld
{
    private enum Canopy { Open, Sloped, Barrel, Folded }
    private readonly record struct VenueStyle(Canopy Roof,uint Accent,uint Trim,uint Gravel,string Sign="");
    private VenueStyle _venue;

    // Keep sibling layouts recognisably part of one venue. A custom circuit
    // uses its own paint on the buildings, including any user-placed stands.
    private static VenueStyle Architecture(Circuit c) =>
        (c.VenueId is Heathrow.Id or Antwerp.Id ? c.VenueId : c.VenueName??c.Name) switch
    {
        Heathrow.Id => new(Canopy.Barrel,0x214374,0xe73944,0xa9977f,"LHR"),
        Antwerp.Id => new(Canopy.Folded,0x751d31,0xe7be58,0xaa9587),
        "Spa-Francorchamps" => new(Canopy.Folded,0x304355,0xffbc22,0xc3ac7f,"SPA"),
        "Circuit Zolder" => new(Canopy.Sloped,0x275947,0xf3c035,0xb5a481,"ZOLDER"),
        "Highbank Oval" => new(Canopy.Open,0x2555a4,0xde3743,0xd1bb93,"HIGHBANK"),
        "Meadow Club" => new(Canopy.Open,0x466749,0xf4f3d9,0xcdb081,"MEADOW"),
        "Porto Mare" => new(Canopy.Barrel,0x108ba8,0xff7c40,0xdec89e,"PORTO"),
        "Eifel GP" => new(Canopy.Folded,0x434956,0xe13230,0xa9a498,"EIFEL"),
        "Silver Basin" => new(Canopy.Sloped,0x285e9a,0xe8eeeb,0xb7afa2,"SILVER"),
        "Ardenne Park" => new(Canopy.Folded,0xae3539,0xece7cc,0xc3ac7f,"ARDENNE"),
        _ => new(c.Forest?Canopy.Sloped:Canopy.Barrel,c.KerbStripe??0xb64539,c.KerbAccent??0x3a6d83,
            c.Forest?0xb7a887u:0xc3ac7fu)
    };

    private void StandRoof(V p,V f,V r)
    {
        if (!_economy && !_coarse) StandDetails(p,f,r);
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
            if (i%2==0 && _venue.Sign!="SPA")
                Box(post+r*8.6f,f,.3f,.3f,-.45f,Height(.86f)+.10f,0x87919b);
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
        V tower=p-f*(length*.5f-6);
        TimingTower(tower,f,r);
        Box(tower,f,.28f,.28f,19.5f,28.2f,0x62707a);
        VenueFlag(tower,28,4.7f,c.Flag!=CircuitFlag.None ? c.Flag : _venue.Sign switch
        {
            "SPA" or "ZOLDER" => CircuitFlag.Belgium,
            "EIFEL" => CircuitFlag.Germany,
            "HIGHBANK" => CircuitFlag.Chequer,
            "PORTO" => CircuitFlag.Wings,
            "ARDENNE" => CircuitFlag.Chevron,
            "MEADOW" => CircuitFlag.Horizontal,
            _ => CircuitFlag.Slashes
        },_venue.Accent,c.KerbBand,_venue.Trim);
        if (length>=48 && _venue.Sign.Length!=0 && !_coarse) PitSign(p-r*9.52f,f,r,length);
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

    private void PitSign(V p,V f,V r,float length)
    {
        // Recess the lettering into a two-tone frame. The lower edge clears
        // the live service door and the upper deck holds the support posts.
        float height=Math.Min(3.5f,(length-29)*1.25f/_venue.Sign.Length);
        float width=height*.8f*_venue.Sign.Length+4;
        for (int side=-1;side<=1;side+=2)
            Box(p+r*2+f*(side*width*.4f),f,.48f,1.3f,8.65f,13,0x273c49);
        Box(p+r,f,width,2.4f,11.58f,13+height,0x172b3b);
        Box(p+r,f,width+.45f,2.65f,11.24f,11.58f,_venue.Trim);
        Stencil(p-r*.38f,r,12.24f,height,_venue.Sign,0xf3efdf);
    }

    // Every feature here stays within a stand's own footprint. A placed
    // grandstand and the main stand use the same local forward/right axes.
    private void StandDetails(V p,V f,V r)
    {
        switch (_venue.Sign)
        {
            case "HIGHBANK":
                // Stadium-style light banks, represented by bright reflectors.
                for(int s=-1;s<=1;s+=2)
                {
                    V mast=p-r*8+f*(19*s);
                    Box(mast,f,.52f,.52f,-.4f,18,0x536675);
                    Box(mast,f,7.6f,.68f,17,20,0x2d3e50);
                    for(int i=-2;i<=2;i++)
                    for(int j=0;j<2;j++)
                        Box(mast+r*.4f+f*(1.38f*i),f,1.11f,.26f,17.4f+1.3f*j,18.3f+1.3f*j,0xffedc4);
                }
                break;
            case "MEADOW":
                // Small timber commentary box above the open club terraces.
                Box(p-r*8,f,12,4,8.7f,11.2f,0x79523d);
                Box(p-r*8,f,11.7f,4.2f,11.2f,13.4f,0x325867);
                Box(p-r*8,f,13.6f,5.6f,13.4f,13.92f,0xe6e1d3);
                for(int i=-2;i<=2;i++) Box(p-r*5.82f+f*(i*2.7f),f,.23f,.25f,11.2f,13.4f,0xf0f1eb);
                break;
            case "SPA":
                // Rear masts keep a clear view over the entire front tier.
                for(int i=-2;i<=2;i++)
                {
                    var q=p+f*(i*11);
                    Box(q-r*8,f,.43f,.43f,10,19,0x475462);
                    Brace(q-r*8,18.7f,q+r*9.8f,13.2f,.25f,_venue.Trim);
                    Brace(q-r*8,18.7f,q,13.2f,.16f,Alloy);
                }
                break;
            case "PORTO":
                // Paired sail-shaped shade panels.
                for(int s=-1;s<=1;s+=2)
                {
                    V q=p+f*(s*12);
                    Box(q,f,.28f,.28f,14.4f,21,0x717e7f);
                    var tip=_batch.Aligned(q,21);
                    _batch.Quad(tip,_batch.Aligned(q-f*11+r*8,14),_batch.Aligned(q+f*10+r*8,14),
                        _batch.Aligned(q+f*11-r*6,14),s==1?Edge:_venue.Trim);
                }
                break;
            case "ARDENNE":
                for(int i=-2;i<=2;i++)
                {
                    V truss=p+f*(11*i);
                    Brace(truss-r*9,13,truss,16.2f,.56f,0x966742);
                    Brace(truss+r*9,13,truss,16.2f,.56f,0x966742);
                }
                Box(p,f,48,.65f,15.92f,16.42f,0x684433);
                break;
            case "ZOLDER":
                // Steel lattice over the sloping roof.
                for (int i=0;i<8;i++)
                    Brace(p+f*(i*6-24),i%2==0?12.5f:15,p+f*(i*6-18),i%2==0?15:12.5f,.44f,_venue.Trim);
                Box(p,f,48,.5f,14.81f,15.21f,_venue.Accent);
                break;
            case "SILVER":
                // Inset braces tie the horizontal solar panels to the
                // sloping canopy without protruding through its underside.
                for (int side=-1;side<=1;side+=2)
                    Box(p+r*(side*3.92f),f,46,.33f,12.58f+side*.53f,13.55f,0x596a76);
                for (int i=-4;i<=4;i++)
                    Box(p+f*(i*5.4f),f,3.8f,11,13.48f,13.86f,0x536e87);
                break;
            case "EIFEL":
                for (int s=-1;s<=1;s+=2)
                {
                    V q=p+f*(20*s)-r*6;
                    Box(q,f,6,6,11.6f,16.3f,0x78797b);
                    Box(q,f,6.12f,6.12f,16.3f,17.5f,0x2b4052);
                    Box(q,f,6.66f,6.66f,17.5f,18.1f,0xb5ae9f);
                    for (int i=-1;i<=1;i++) Box(q+f*(i*2.5f),f,1.25f,6.45f,18.1f,18.9f,0xb5ae9f);
                }
                break;
        }
    }
}
