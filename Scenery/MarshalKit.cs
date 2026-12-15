using Godot;
using System;

namespace TrackLab;

public partial class Trackside
{
    // One reusable set of low-poly uniform pieces. Rings are elliptical
    // sections, with offsets for the boots, knee bends, visor and gloves.
    sealed class Kit
    {
        const uint Orange=0xfa591a, Fold=0xca3d0c, Light=0xff7226, Silver=0xdde8dd, Dark=0x202935;
        readonly ImmediateMesh mesh=new();
        public Kit(Material fabric)=>mesh.SurfaceBegin(Mesh.PrimitiveType.Triangles,fabric);
        Mesh Done() { mesh.SurfaceEnd(); return mesh; }
        readonly record struct Ring(float Y,float W,float D,float X=0,float Z=0);
        void Join(Ring a,Ring b,uint colour,int slices=10)
        {
            void Vtx(Ring r,float angle)
            {
                var (x,z)=MathF.SinCos(angle);
                float slope=((a.W-b.W)*x*x+(a.D-b.D)*z*z)/Math.Max(.0005f,b.Y-a.Y);
                var normal=new Vector3(x,slope,z).Normalized();
                float sun=.75f+.25f*normal.Dot(new Vector3(-.48f,.65f,.58f));
                var c=new Color((colour<<8)|255);
                mesh.SurfaceSetColor(new Color(c.R*sun,c.G*sun,c.B*sun));
                mesh.SurfaceAddVertex(new Vector3(r.X+x*r.W,r.Y,r.Z+z*r.D));
            }
            for(int i=0;i<slices;i++)
            {
                float j=Mathf.Tau*i/slices,k=Mathf.Tau*(i+1)/slices;
                Vtx(a,j); Vtx(a,k); Vtx(b,k);
                Vtx(a,j); Vtx(b,k); Vtx(b,j);
            }
        }
        void Shape(Ring from,params (Ring end,uint colour)[] layers)
        {
            foreach(var (to,colour) in layers) { Join(from,to,colour); from=to; }
        }
        void Trim(Vector3 centre,float width,float depth,float height,uint color)
        {
            var r=new Ring(centre.Y,width,depth,centre.X,centre.Z);
            var b=r with {Y=r.Y-height/2};
            var t=r with {Y=r.Y+height/2};
            Shape(b with {W=0,D=0},(b,color),(t,color),(t with {W=0,D=0},color));
        }
        public Mesh Legs()
        {
            for(int side=-1;side<=1;side+=2)
            {
                float x=.188f*side,z=.118f*side;
                Shape(new(0,0,0,x,z),
                    (new(.005f,.082f,.155f,x,z+.047f),0x111921),
                    (new(.042f,.082f,.155f,x,z+.047f),0x111921),
                    (new(.092f,.072f,.138f,x,z+.041f),Dark),
                    (new(.134f,.065f,.084f,x,z),Dark),
                    (new(.185f,.073f,.085f,x,z),0x353c47),
                    (new(.187f,.101f,.092f,x,z),Fold),
                    (new(.222f,.09f,.088f,x,z),Orange),
                    (new(.264f,.091f,.091f,x,z+.017f),Silver),
                    (new(.343f,.081f,.082f,x*.94f,z+.038f),Orange),
                    (new(.391f,.088f,.1f,x*.88f,z+.071f),Fold),
                    (new(.453f,.093f,.104f,x*.85f,z+.092f),Orange),
                    (new(.491f,.09f,.107f,x*.8f,z+.082f),Light),
                    (new(.525f,.078f,.085f,x*.8f,z+.071f),Fold),
                    (new(.667f,.103f,.103f,x*.71f,z*.66f+.04f),Orange),
                    (new(.795f,.108f,.123f,x*.55f,z*.38f),Orange),
                    (new(.883f,.101f,.124f,x*.51f,z*.26f),Fold));
                Trim(new(x*1.12f,.63f,z*.65f+.046f),.03f,.074f,.125f,Fold);
            }
            return Done();
        }
        public Mesh Coat()
        {
            Shape(new(-.074f,.14f,.105f),
                (new(-.024f,.198f,.145f),Fold),
                (new(.034f,.201f,.146f),0x303443),
                (new(.052f,.192f,.141f),Fold),
                (new(.105f,.205f,.149f),Orange),
                (new(.133f,.196f,.142f),Fold),
                (new(.215f,.21f,.157f),Orange),
                (new(.253f,.216f,.162f),Silver),
                (new(.369f,.222f,.161f),Orange),
                (new(.416f,.231f,.138f),Light),
                (new(.468f,.14f,.108f),Orange),
                (new(.482f,.113f,.112f),Fold),
                (new(.528f,.109f,.102f),Dark));
            Trim(new(.0f,.243f,.153f),.009f,.012f,.361f,0x852d13);
            Trim(new(-.108f,.334f,.148f),.055f,.018f,.068f,Silver);
            Trim(new(.124f,.335f,.137f),.043f,.03f,.109f,Dark);
            Trim(new(.15f,.416f,.137f),.005f,.005f,.087f,Dark);
            Trim(new(.176f,.023f,.117f),.059f,.05f,.148f,Dark);
            return Done();
        }
        public Mesh Helmet()
        {
            Shape(new(-.138f,.054f,.068f),
                (new(-.104f,.105f,.107f,0,.026f),Dark),
                (new(-.049f,.12f,.141f,0,.01f),0xd8dcd9),
                (new(.011f,.127f,.154f,0,.011f),0x152332),
                (new(.04f,.134f,.158f,0,.012f),0x344656),
                (new(.055f,.14f,.17f,0,.015f),0x182535),
                (new(.068f,.137f,.166f,0,.014f),0xffffff),
                (new(.093f,.135f,.14f),0xe6eae9),
                (new(.111f,.123f,.13f),Orange),
                (new(.144f,.087f,.10f),0xfafbf8),
                (new(.16f,0,0),0xf6f7f0));
            for(int i=-1;i<=1;i+=2)
            {
                Trim(new(.131f*i,-.013f,0),.035f,.067f,.125f,Dark);
                Trim(new(.151f*i,-.012f,0),.027f,.051f,.10f,0xeda923);
                Trim(new(.129f*i,.057f,0),.014f,.02f,.11f,Dark);
            }
            Trim(new(-.065f,-.076f,.151f),.033f,.016f,.023f,Dark);
            Trim(new(-.023f,.023f,.174f),.055f,.003f,.006f,0x86a6b0);
            return Done();
        }
        // Sleeves run from the origin to +Y. Their lengths come from the
        // upper arm and forearm, independent of the motion of the hands.
        public Mesh Sleeve(bool forearm)
        {
            if(forearm)
                Shape(new(-.17f,.008f,.009f),
                    (new(-.045f,.084f,.078f),Fold),(new(.1f,.082f,.078f),Orange),
                    (new(.23f,.077f,.074f),Light),(new(.33f,.081f,.078f),Fold),
                    (new(.53f,.072f,.07f),Orange),(new(.68f,.072f,.07f),Silver),
                    (new(.855f,.06f,.06f),Orange),(new(1,.057f,.055f),Dark));
            else
                Shape(new(-.22f,0,0),
                    (new(-.12f,.08f,.082f),Light),(new(.09f,.093f,.094f),Orange),
                    (new(.27f,.088f,.082f),Orange),(new(.39f,.086f,.08f),Silver),
                    (new(.70f,.077f,.076f),Orange),(new(.84f,.07f,.07f),Fold),
                    (new(1,.081f,.08f),Orange),(new(1.16f,0,0),Fold));
            return Done();
        }
        public Mesh Glove()
        {
            Shape(new(-.082f,0,0),(new(-.056f,.052f,.061f),Dark),(new(.04f,.052f,.058f),0x333948),(new(.064f,0,0),Dark));
            Trim(new(-.034f,.012f,.033f),.03f,.026f,.066f,0x454954);
            return Done();
        }
    }
}
