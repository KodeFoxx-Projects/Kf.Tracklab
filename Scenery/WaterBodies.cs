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

    private bool DrawWaterBody(TrackProp prop)
    {
        if (!LevelShore(prop,out float y)) return false;
        var (width,depth)=PropPlacement.Size(prop.Kind);
        V p=new(prop.X,prop.Y),f=PropPlacement.Forward(prop.Angle),r=Right(f);
        bool lake=prop.Kind==PropKind.Lake;
        int n=(lake?48:32)/(_coarse || _economy ? 2 : 1);
        float exposure=lake?.63f:.18f;
        RegisterWater(p,y,width*.5f);
        V Rim(int i)
        {
            V uv=PropPlacement.Shore(prop.Kind,i*MathF.Tau/n);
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
