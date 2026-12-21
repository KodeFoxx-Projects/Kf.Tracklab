using Godot;
using System;

namespace TrackLab;

public partial class Trackside
{
    // One reusable set of low-poly uniform pieces. Rings are elliptical
    // sections, with offsets for the boots, knee bends, visor and gloves.
    sealed class Kit
    {
        // UV.x selects a tint for cloth, skin or hair. Soles, gloves, silver
        // tape and radio hardware retain the same colour on every uniform.
        const uint Orange=0x1000000, Fold=0x1000001, Light=0x1000002, Skin=0x1000003, Hair=0x1000004;
        const uint Silver=0xdde8dd, Dark=0x202935;
        readonly ImmediateMesh mesh=new();
        public Kit(Material fabric)=>mesh.SurfaceBegin(Mesh.PrimitiveType.Triangles,fabric);
        Mesh Done() { mesh.SurfaceEnd(); return mesh; }
        readonly record struct Ring(float Y,float W,float D,float X=0,float Z=0);
        void Join(Ring a,Ring b,uint colour,int slices=10)
        {
            bool tint=colour>=Orange;
            mesh.SurfaceSetUV(new Vector2(colour==Hair ? 2 : tint ? 1 : 0,0));
            var c=tint ? Colors.White : new Color((colour<<8)|255);
            float gain=colour switch { Fold=>.74f, Light=>1.14f, _=>1f };
            void Vtx(Ring r,float angle)
            {
                var (x,z)=MathF.SinCos(angle);
                float slope=((a.W-b.W)*x*x+(a.D-b.D)*z*z)/Math.Max(.0005f,b.Y-a.Y);
                var normal=new Vector3(x,slope,z).Normalized();
                float sun=gain*(.75f+.25f*normal.Dot(new Vector3(-.48f,.65f,.58f)));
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
            int sides=width<.075f ? 6 : 10;
            Join(b with {W=0,D=0},b,color,sides);
            Join(b,t,color,sides);
            Join(t,t with {W=0,D=0},color,sides);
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
                (new(.111f,.123f,.13f),0xfa591a),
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
        // Flag posts have hearing protection and wraparound safety glasses.
        // Keep the boom, headgear and tied hair attached to the gaze bone.
        public Mesh Headset(bool hardHat,bool cap)
        {
            Shape(new(-.134f,.053f,.055f),
                (new(-.107f,.056f,.062f),Skin),
                (new(-.097f,.058f,.077f,0,.03f),Skin),
                (new(-.066f,.079f,.092f,0,.016f),Skin),
                (new(-.024f,.09f,.11f,0,.007f),Skin),
                (new(.045f,.093f,.112f),Skin),
                (new(.09f,.082f,.092f),Skin));
            Shape(new(-.042f,0,0,0,.127f),(new(-.03f,.017f,.014f,0,.119f),Skin),
                (new(.002f,.01f,.009f,0,.109f),Skin));
            Trim(new(0,-.061f,.109f),.024f,.003f,.004f,0x56372e);
            Shape(new(-.079f,.04f,.04f,0,-.052f),(new(.013f,.097f,.081f,0,-.037f),Hair),
                (new(.056f,.1f,.112f,0,-.011f),Hair),(new(.109f,.085f,.096f),Hair),
                (new(.139f,0,0),Hair));
            if(hardHat || cap)
            {
                uint shell=hardHat ? 0xf6f7eeu : 0x283345u;
                Shape(new(.041f,.095f,.108f),(new(.05f,.117f,.144f,0,.014f),shell),
                    (new(.066f,.11f,.12f),shell),(new(.083f,.105f,.117f),0xfc6324),
                    (new(.137f,.077f,.084f),shell),(new(.155f,0,0),shell));
                Trim(new(0,.045f,.111f),.102f,cap ? .088f : .062f,.009f,shell);
                if(cap)
                    Shape(new(-.1f,0,0,0,-.131f),(new(-.061f,.066f,.064f,0,-.136f),Hair),
                        (new(.003f,.068f,.061f,0,-.127f),Hair),(new(.029f,0,0,0,-.123f),Hair));
            }
            else
            {
                for(int i=-2;i<=2;i++)
                {
                    float x=.036f*i,y=.078f-.005f*i*i+.006f*i;
                    Shape(new(y-.021f,0,0,x,.053f),(new(y,.039f,.059f,x,.053f),Hair),
                        (new(y+.042f,.029f,.057f,x,.045f),Hair),(new(y+.053f,0,0,x,.041f),Hair));
                }
            }
            Trim(new(0,.002f,.103f),.089f,.022f,.041f,0x1d2b37);
            for(int i=-1;i<=1;i+=2)
            {
                Trim(new(.044f*i,.009f,.122f),.029f,.003f,.005f,0x89b2c1);
                Trim(new(.085f*i,.002f,.054f),.01f,.056f,.016f,Dark);
                Trim(new(.106f*i,-.012f,0),.029f,.057f,.113f,Dark);
                Trim(new(.124f*i,-.013f,0),.02f,.045f,.085f,hardHat ? 0xfa591au : 0x718395u);
                Shape(new(.027f,.009f,.016f,.111f*i),
                    (new(.099f,.008f,.016f,.108f*i),Dark),
                    (new(.14f,.008f,.016f,.081f*i),Dark),
                    (new(.157f,.009f,.016f,.046f*i),Dark));
            }
            Trim(new(0,.154f,0),.054f,.016f,.012f,Dark);
            Trim(new(-.091f,-.044f,.061f),.005f,.079f,.009f,Dark);
            Trim(new(-.058f,-.044f,.134f),.04f,.011f,.021f,Dark);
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
