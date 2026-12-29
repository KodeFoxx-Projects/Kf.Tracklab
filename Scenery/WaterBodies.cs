using System;
using Godot;
using V = System.Numerics.Vector2;

namespace TrackLab;

public partial class CircuitWorld
{
    private static readonly TrackProp BasinLake=new(PropKind.Lake,34,8,0);
    private bool _basinLake;
    private Func<V,float>? _readTerrain;
    private float ReadTerrain(V p) => _terrain.Ground(p,out _);

    internal bool LevelShore(TrackProp prop,out float surface) =>
        PropPlacement.WaterLevel(prop,_readTerrain??=ReadTerrain,out surface);

    // Strictly horizontal 3D water surface with multi-ring shallow-to-deep bathymetry
    // sitting over the carved terrain basin.
    private void DrawLakeBody(Circuit circuit,TrackProp prop)
    {
        var (width,depth)=PropPlacement.Size(prop);
        V p=new(prop.X,prop.Y), f=PropPlacement.Forward(prop.Angle), r=Right(f);
        bool lake=prop.Kind==PropKind.Lake;
        bool authored=circuit.Land!=null || circuit.Sculpt is {Count:>0} || circuit.Points.Exists(k=>k.WaterBridge);
        float y;
        if(authored) y=new LandRecipe.Basin(circuit,prop).Level-.5f;
        else if(!LevelShore(prop,out y)) y=ReadTerrain(p)-.44f;

        RegisterWater(p,y,.5f*MathF.Sqrt(width*width+depth*depth));
        int n=(lake?56:40)/(_coarse || _economy ? 2 : 1);
        float maxFetch=lake?.72f:.28f;
        uint deepTint=lake?0x133c4eu:0x1b454eu;
        uint midTint=lake?0x215b6au:0x27595eu;
        uint shelfTint=lake?0x3b7d83u:0x3f7872u;
        uint shoreTint=lake?0x5e9182u:0x588272u;
        uint tuckTint=0x6e9278u;

        V Rim(int i)
        {
            V uv=PropPlacement.Shore(prop,i*MathF.Tau/n);
            return (r*(uv.X*width)+f*(uv.Y*depth))*.5f;
        }
        var centre=At(p,y);
        var a=Rim(0);
        for(int i=1;i<=n;i++)
        {
            var b=Rim(i%n);
            var a1=At(p+a*.34f,y); var b1=At(p+b*.34f,y);
            var a2=At(p+a*.64f,y); var b2=At(p+b*.64f,y);
            var a3=At(p+a*.84f,y); var b3=At(p+b*.84f,y);
            var a4=At(p+a*.95f,y); var b4=At(p+b*.95f,y);
            var a5=At(p+a*1.04f,y); var b5=At(p+b*1.04f,y);
            _batch.WaterQuad(centre,a1,b1,centre,deepTint,deepTint,maxFetch,maxFetch);
            _batch.WaterQuad(a1,a2,b2,b1,deepTint,midTint,maxFetch,maxFetch*.76f);
            _batch.WaterQuad(a2,a3,b3,b2,midTint,shelfTint,maxFetch*.76f,maxFetch*.46f);
            _batch.WaterQuad(a3,a4,b4,b3,shelfTint,shoreTint,maxFetch*.46f,maxFetch*.21f);
            _batch.WaterQuad(a4,a5,b5,b4,shoreTint,tuckTint,maxFetch*.21f,.07f);
            // Subtle wet-pebble bank collar tucking from just underwater up into the carved earth bank.
            var shA=At(p+a*.96f,y-.04f); var shB=At(p+b*.96f,y-.04f);
            var bkA=At(p+a*1.04f,y+.22f); var bkB=At(p+b*1.04f,y+.22f);
            float rimA=ReadTerrain(p+a*1.12f)-.54f;
            float rimB=ReadTerrain(p+b*1.12f)-.54f;
            _batch.Quad(shA,bkA,bkB,shB,0x8a7e64u);
            _batch.Quad(bkA,At(p+a*1.12f,Math.Min(rimA,y+.45f)),At(p+b*1.12f,Math.Min(rimB,y+.45f)),bkB,0x677e51u);
            if(!_coarse && !_economy && i%6 is 1 or 2)
            {
                for(int j=0;j<4;j++)
                {
                    V spot=p+a*(.985f-.015f*(j%2))+(b-a)*(.18f*j+.1f);
                    var root=At(spot,y-.08f);
                    var tip=root+new Vector3(.1f*j,.58f+.26f*((i+j)%3),-.16f);
                    var leaf=Vector3.Right*.09f;
                    _batch.Quad(root-leaf,tip,root+leaf,root+Vector3.Back*.09f,
                        i%2==0?0x667942u:0x8e8d4fu);
                }
            }
            a=b;
        }
    }

    private bool DrawWaterBody(TrackProp prop)
    {
        if (!LevelShore(prop,out float y)) return false;
        var (width,depth)=PropPlacement.Size(prop);
        V p=new(prop.X,prop.Y),f=PropPlacement.Forward(prop.Angle),r=Right(f);
        bool lake=prop.Kind==PropKind.Lake;
        int n=(lake?48:32)/(_coarse || _economy ? 2 : 1);
        float exposure=lake?.63f:.18f;
        RegisterWater(p,y,width*.5f);
        V Rim(int i)
        {
            V uv=PropPlacement.Shore(prop,i*MathF.Tau/n);
            return (r*(uv.X*width)+f*(uv.Y*depth))*.5f;
        }
        // Sloping soil meets the true ground outside the shelf. All water
        // triangles share a single world elevation, even on gentle grades.
        var centre=At(p,y);
        var a=Rim(0);
        for (int i=1;i<=n;i++)
        {
            var b=Rim(i%n);
            var va=At(p+a*.82f,y);
            var vb=At(p+b*.82f,y);
            _batch.Quad(centre,va,vb,centre,lake?0x305e68u:0x32565au,-5,1,from:exposure,to:exposure);
            var sa=At(p+a*.87f,y+.13f);
            var sb=At(p+b*.87f,y+.13f);
            var ta=At(p+a*.93f,y+.21f);
            var tb=At(p+b*.93f,y+.21f);
            _batch.Quad(va,sa,sb,vb,0x908369);
            _batch.Quad(sa,ta,tb,sb,0x798655);
            _batch.Quad(ta,At(p+a,ReadTerrain(p+a)-.71f),At(p+b,ReadTerrain(p+b)-.71f),tb,0x628154);
            if (!_coarse && !_economy && i%5 is 1 or 2)
            {
                for(int j=0;j<4;j++)
                {
                    var root=va.Lerp(vb,.18f*j+.1f);
                    var tip=root+new Vector3(.1f*j,.64f+.28f*((i+j)%3),-.18f);
                    var leaf=Vector3.Right*.095f;
                    _batch.Quad(root-leaf,tip,root+leaf,root+Vector3.Back*.1f,
                        i%2==0?0x697b43u:0x979452u);
                }
            }
            a=b;
        }
        return true;
    }
}
