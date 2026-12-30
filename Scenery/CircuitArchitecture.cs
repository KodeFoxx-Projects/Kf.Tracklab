using System;
using Godot;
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
        (c.VenueId is Heathrow.Id or Antwerp.Id or Snetterton.Id or Kyalami.Id or Suzuka.Id or Fiorano.Id or Monza.Id or Lommel.Id or BrandsHatch.Id or Donington.Id or Indianapolis.Id or Daytona.Id ? c.VenueId : c.VenueName??c.Name) switch
    {
        Indianapolis.Id => new(Canopy.Sloped,0x263e57,0xf2eee6,0xb6ab92,"INDIANAPOLIS"),
        Daytona.Id => new(Canopy.Open,0x214996,0xffcb38,0xc9bb90,"DAYTONA"),
        Heathrow.Id => new(Canopy.Barrel,0x214374,0xe73944,0xa9977f,"LHR"),
        Antwerp.Id => new(Canopy.Folded,0x751d31,0xe7be58,0xaa9587,"ANTWERPEN"),
        Snetterton.Id => new(Canopy.Open,0xc72830,0xf3eee1,0xb7a075,"SNETTERTON"),
        Kyalami.Id => new(Canopy.Open,0xb62b32,0xf4eee2,0xb79873,"KYALAMI"),
        Monza.Id => new(Canopy.Barrel,0x164537,0xf9eee1,0xaca18a,"MONZA"),
        BrandsHatch.Id => new(Canopy.Sloped,0xb5232c,0xf6f6f2,0xb7a58d,"BRANDS HATCH"),
        Donington.Id => new(Canopy.Open,0x184986,0xf0f0f2,0xb5ab96,"DONINGTON"),
        Lommel.Id => new(Canopy.Open,0x163765,0xeaeef7,0xb5a98b,"LOMMEL"),
        Fiorano.Id => new(Canopy.Open,0xd52332,0xfaeee3,0xba9974,"FIORANO"),
        Suzuka.Id => new(Canopy.Sloped,0xcb2639,0xf4f3ec,0xbbaa89,"SUZUKA"),
        "Spa-Francorchamps" => new(Canopy.Folded,0x304355,0xffbc22,0xc3ac7f,"SPA"),
        _ when Geometry.IsZolder(c) => new(Canopy.Sloped,0x275947,0xf3c035,0xb5a481,"ZOLDER"),
        "Highbank Oval" => new(Canopy.Open,0x2555a4,0xde3743,0xd1bb93,"HIGHBANK"),
        "Meadow Club" => new(Canopy.Open,0x466749,0xf4f3d9,0xcdb081,"MEADOW"),
        "Porto Mare" => new(Canopy.Barrel,0x108ba8,0xff7c40,0xdec89e,"PORTO"),
        "Eifel GP" => new(Canopy.Folded,0x434956,0xe13230,0xa9a498,"EIFEL"),
        "Silver Basin" => new(Canopy.Sloped,0x285e9a,0xe8eeeb,0xb7afa2,"SILVER"),
        "Briarfall Park" => new(Canopy.Folded,0xae3539,0xece7cc,0xc3ac7f,"BRIARFALL"),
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

    // One 12 m bay follows the pit profile. Draw the exposed shell alone,
    // including the returns and floor inside the working garage, instead of
    // wrapping every shutter and window in a separate six-sided building.
    private void GarageBay(V p,V f,V r,int index,int count)
    {
        bool service=index==count/2,detail=!_coarse && !_economy;
        bool brick=_venue.Sign=="ANTWERPEN";
        const uint reveal=0x20303a;
        uint pier=brick?0xa35d49u:0xbbc5c6u;
        Vector3 Point(float x,float depth,float height)=>_batch.Aligned(p+f*x+r*depth,height);
        void Panel(float x0,float x1,float d,float low,float high,uint paint,bool masonry=false) =>
            _batch.Quad(Point(x0,d,low),Point(x0,d,high),Point(x1,d,high),Point(x1,d,low),
                paint,masonry?-7:0,from:x0,to:x1);
        void Side(float x,float d0,float d1,float low,float high,uint paint) =>
            _batch.Quad(Point(x,d0,low),Point(x,d0,high),Point(x,d1,high),Point(x,d1,low),paint,shade:.79f);
        Panel(-6,6,8.5f,-.4f,5,pier,brick);
        _batch.Flat(p-r*.25f,f,12,17.5f,5,0xaab3b4);
        Panel(-6,6,-8.5f,3.8f,5,reveal);
        for(int s=-1;s<=1;s+=2)
        {
            Panel(5*s,6*s,-8.5f,-.4f,3.8f,pier,brick);
            Side(5*s,-8.5f,service?-2:-8,-.4f,3.8f,service?Teal:reveal);
            if(s<0?index!=0:index!=count-1) continue;
            Side(6*s,-8.5f,8.5f,-.4f,5,pier);
            Side(6*s,-9,1,5,8,Glass);
            Side(6*s,-10,2,8,8.75f,Alloy);
        }
        if(service)
        {
            Panel(-5,5,-2,-.4f,3.8f,0x101a24);
            _batch.Flat(p-r*5.25f,f,10,6.5f,-.04f,0x424f56);
            _batch.Flat(p-r*5.25f,f,10,6.5f,3.8f,reveal);
            for(int s=-1;s<=1;s+=2)
            {
                Box(p-r*8.6f+f*s*4.85f,f,.24f,.32f,-.16f,3.8f,Teal);
                Panel(s*4.73f,s*4.97f,-8.8f,1.9f,3.61f,0x81ffb3);
                if(detail)
                {
                    var bench=p+f*s*3.48f-r*3;
                    Box(bench,f,2.7f,1.6f,-.04f,1.12f,_venue.Accent);
                    Box(bench,f,2.83f,1.72f,1.12f,1.24f,Alloy);
                    Panel(s*2.35f,s*4.6f,-2.16f,1.42f,2.84f,0x4e879f);
                    _batch.Flat(p+f*s*3.24f-r*5.3f,f,.26f,5.6f,3.73f,0xfff9d1);
                }
            }
            Panel(-5,5,-8.8f,3.62f,3.83f,0xfff9d1);
        }
        else
        {
            Panel(-5,5,-8,-.4f,3.8f,index%3==0?0x46525au:0x35434eu);
            _batch.Flat(p-r*8.25f,f,10,.5f,3.8f,reveal);
            if(detail)
            {
                Panel(-5,5,-8.06f,1.82f,2.35f,reveal);
                for(int i=-1;i<=1;i++) Panel(i*3-1.33f,i*3+1.33f,-8.1f,1.88f,2.28f,Glass);
            }
        }
        Panel(-6,6,-9,5,8,index%3==0?0x406679u:0x355665u);
        Panel(-6,6,1,5,8,0x2d4556);
        Panel(-6,6,-10,8,8.75f,Alloy);
        Panel(-6,6,2,8,8.75f,Alloy);
        _batch.Flat(p-r*4,f,12,12,8.75f,0xe6eae9);
        _batch.Flat(p-r*4,f,12,12,8,0x647987);
        Panel(-6,6,-8.65f,3.92f,4.91f,service?Teal:_venue.Accent);
        Panel(-6,6,-9.04f,5,5.29f,_venue.Trim);
        if(!detail) return;
        Panel(-6,6,-9.04f,7.63f,7.94f,0x263e50);
        for(int i=-2;i<2;i++) Panel(i*3,i*3+.16f,-9.08f,5.29f,8,0xaab9c5);
        Stencil(p-r*8.78f,r,4.05f,.75f,(index+1).ToString("00",System.Globalization.CultureInfo.InvariantCulture),Edge);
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
            "BRIARFALL" => CircuitFlag.Chevron,
            "MEADOW" => CircuitFlag.Horizontal,
            _ => CircuitFlag.Slashes
        },_venue.Accent,c.KerbBand,_venue.Trim);
        if (length>=48 && _venue.Sign.Length!=0 && !_coarse) PitSign(p-r*10.56f,f,r,length);
        if (length<24) return;
        if (c.Flag!=CircuitFlag.None)
        {
            V mount=p+f*(length*.5f-6)-r*9;
            Box(mount,f,8.35f,.2f,8.5f,14.4f,0x1e2b37);
            DrawCircuitBadge(c,mount,r,8.8f,7.9f);
        }
        if (_venue.Roof==Canopy.Open) return;
        int end=(int)(length/12)-(c.Flag==CircuitFlag.None?0:1);
        for (int k=1;k<end;++k)
        {
            V bay=p+f*(k*12-length*.5f+6);
            PitGallery(bay,f,r,k,k==1,k==end-1);
        }
    }

    // Use the same roof family as the stand opposite. Heathrow repeats the
    // terminal vault, Antwerp the gabled quayside sheds. Only the exposed
    // end bays need side walls. No additional mesh or material per module.
    private void PitGallery(V p,V f,V r,int bay,bool start,bool end)
    {
        bool detail=!_coarse && !_economy;
        bool barrel=_venue.Roof==Canopy.Barrel,wharf=_venue.Sign=="ANTWERPEN";
        Vector3 Point(float x,float depth,float h)=>_batch.Aligned(p+f*x+r*depth,h);
        const float ledge=8.75f,eave=10.88f;
        uint shade=wharf?0x953e37u:_venue.Accent;
        float Back(float x)=>_venue.Roof==Canopy.Sloped?eave-.85f:Front(x);
        float Front(float x)=>wharf?eave+(bay%3==0?3.1f:2.4f)*(1-MathF.Abs(x)/6):
            _venue.Roof==Canopy.Folded?eave+.89f+.89f*x/6*(bay%2==0?1:-1):eave;
        // Meet the roof at each inset wall, even when the editor uses
        // half as many vault segments and the underside is in view.
        int spans=detail?8:4;
        float Vault(float t)=>eave+2.9f*(1-t*t);
        float WallTop(float x,float d)
        {
            float t=(d+10.25f)/11.85f;
            if(!barrel) return Mathf.Lerp(Front(x),Back(x),t);
            float segment=t*spans,lower=MathF.Floor(segment);
            return Mathf.Lerp(Vault(2*lower/spans-1),Vault(2*(lower+1)/spans-1),segment-lower);
        }
        int pieces=wharf?2:1;
        for(int i=0;i<pieces;i++)
        {
            float a=12*i/pieces-6,b=12*(i+1)/pieces-6;
            _batch.Quad(Point(a,-8.6f,ledge),Point(a,-8.6f,WallTop(a,-8.6f)),Point(b,-8.6f,WallTop(b,-8.6f)),Point(b,-8.6f,ledge),
                wharf?0xad6249u:Glass,wharf?-7:0,from:a,to:b);
            _batch.Quad(Point(a,1,ledge),Point(a,1,WallTop(a,1)),Point(b,1,WallTop(b,1)),Point(b,1,ledge),shade);
            _batch.Quad(Point(a,-10.25f,Front(a)),Point(a,-10.25f,Front(a)-.36f),
                Point(b,-10.25f,Front(b)-.36f),Point(b,-10.25f,Front(b)),_venue.Trim);
            if(!barrel)
                _batch.Quad(Point(a,-10.25f,Front(a)),Point(b,-10.25f,Front(b)),Point(b,1.6f,Back(b)),
                    Point(a,1.6f,Back(a)),wharf?0x45535fu:Alloy,shade:Front(a)>Front(b)?.78f:1);
        }
        if(barrel)
        {
            Vector3 Arch(float x,float t)=>Point(x,-4.325f+t*5.925f,Vault(t));
            for(int i=0;i<spans;i++)
            {
                float a=2f*i/spans-1,b=2f*(i+1)/spans-1;
                _batch.Quad(Arch(-6,a),Arch(6,a),Arch(6,b),Arch(-6,b),
                    detail && i is 2 or 5?0x7596abu:Alloy,shade:.93f-a*.1f);
                for(int s=-1;s<=1;s+=2)
                {
                    if(!(s<0?start:end)) continue;
                    _batch.Quad(Point(s*6,-4.325f+a*5.925f,eave),Arch(s*6,a),
                        Arch(s*6,b),Point(s*6,-4.325f+b*5.925f,eave),Glass);
                }
            }
        }
        for(int s=-1;s<=1;s+=2)
        {
            float x=s*6;
            if(s<0?start:end)
                _batch.Quad(Point(x,-8.6f,ledge),Point(x,-8.6f,barrel?eave:WallTop(x,-8.6f)),
                    Point(x,1,barrel?eave:WallTop(x,1)),Point(x,1,ledge),shade);
            if(!detail) continue;
            if(wharf)
                _batch.Quad(Point(s*.45f,-8.66f,9.1f),Point(s*.45f,-8.66f,11.1f),
                    Point(s*4.83f,-8.66f,11.1f),Point(s*4.83f,-8.66f,9.1f),0x2c4958);
            else Brace(p-r*8.84f,ledge,p-r*8.84f+f*s*4.5f,Front(s*4.5f),.31f,Alloy);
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
            case "BRIARFALL":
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
