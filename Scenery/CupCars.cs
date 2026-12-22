using System;
using Godot;

namespace TrackLab;

public partial class RaceCar
{
    // Painted body sections in metres. The roof and glass use a separate
    // profile so the coupé's boot and the hatchback's tail remain distinct.
    private readonly record struct Skin(float Z,float Width,float Height);
    private readonly record struct RoofEdge(Vector3 Rail,Vector3 Sill);

    private static void CupSpokes(Coachwork m,float radius,float edge,bool hatch)
    {
        const uint graphite=0x32353a;
        int pairs=hatch?6:5;
        for(int s=-1;s<=1;s+=2)
        {
            Vector3 At(float a,float r,float depth=.009f)=>
                new(s*(edge-depth),radius*r*MathF.Cos(a),radius*r*MathF.Sin(a));
            for(int i=0;i<pairs;i++)
            {
                float a=i*MathF.Tau/pairs;
                var fork=At(a,hatch?.32f:.385f);
                m.Beam(At(a,.114f),fork,hatch?.039f:.053f,.023f,graphite);
                for(int sign=-1;sign<=1;sign+=2)
                {
                    float d=a+sign*(hatch?.14f:.238f);
                    m.Beam(fork,At(d,.664f),hatch?.018f:.023f,.019f,graphite);
                    m.Quad(At(a,.338f,-.001f),At(a+.016f,.339f,-.001f),
                        At(d+.015f,.635f,-.001f),At(d,.635f,-.001f),0x6f747e);
                }
            }
            m.Beam(At(0,0,.005f),At(0,0,-.004f),.055f,Carbon,12);
            for(int i=0;i<5;i++)
            {
                float a=i*MathF.Tau/5;
                m.Beam(At(a,.128f,-.004f),At(a,.128f,-.01f),.007f,Alloy,5);
            }
        }
    }

    // Keep the full profile of the wheel arch. The strip mesh ends at the
    // opening, and the painted lip folds back onto a dark inner wheel well.
    private static void CupShell(Coachwork m,bool hatch,params Skin[] sections)
    {
        float front=hatch?-1.195f:-1.385f, rear=hatch?1.384f:1.308f;
        float scuttle=hatch?-.774f:-.672f, deck=hatch?1.906f:1.548f;
        float radius=hatch?.309f:.325f, arch=radius+.032f, lower=hatch?.135f:.108f;
        m.Box(0,lower+.029f,.01f,1.263f,.061f,hatch?3.903f:4.318f,Carbon);
        if(m.ImportSkin(hatch)) return;
        var knots=new System.Collections.Generic.SortedSet<float>();
        knots.Add(scuttle);
        knots.Add(deck);
        foreach(var section in sections) knots.Add(section.Z);
        foreach(float z in new[]{front,rear})
            for(int j=0;j<=16;j++) knots.Add(z+arch*MathF.Cos(j*MathF.PI/16));
        Skin Interpolate(float z)
        {
            for(int j=1;j<sections.Length;j++)
            {
                var a=sections[j-1];var b=sections[j];
                if(z>b.Z) continue;
                float t=(z-a.Z)/(b.Z-a.Z);
                return new(z,Mathf.Lerp(a.Width,b.Width,t),Mathf.Lerp(a.Height,b.Height,t));
            }
            return sections[^1];
        }
        float previous=sections[0].Z;
        foreach(float z in knots)
        {
            if(z-previous<.0005f) continue;
            var a=Interpolate(previous);var b=Interpolate(z);
            float mid=(previous+z)*.5f, axle=mid<0?front:rear;
            bool opening=MathF.Abs(mid-axle)<arch;
            for(int s=-1;s<=1;s+=2)
            {
                var p=SectionAt(a);var q=SectionAt(b);
                Vector3[] SectionAt(Skin row)
                {
                    float d=row.Z-axle;
                    float foot=opening?radius+MathF.Sqrt(Math.Max(0,arch*arch-d*d)):lower;
                    float w=row.Width,y=row.Height;
                    Vector3 V(float x,float h)=>new(s*x,h,row.Z);
                    float height=Math.Max(y-.148f,foot+.02f);
                    return [V(0,y),V(w*.62f,y-.005f),V(w*.845f,y-.019f),V(w-.032f,y-.054f),
                        V(w,height),V(w,foot)];
                }
                bool cabin=mid>=scuttle && mid<deck;
                for(int k=0;k<5;k++)
                    m.Quad(p[k],p[k+1],q[k+1],q[k],cabin && k<2?Ink:Red);
                if(opening)
                {
                    var inward=new Vector3(-s*.23f,0,0);
                    m.Quad(p[5],q[5],q[5]+inward,p[5]+inward,Black);
                    m.Beam(p[5],q[5],.009f,0x292c33,5);
                    foreach(var end in new[]{p[5],q[5]})
                    {
                        if(end.Y>radius+.002f) continue;
                        var bottom=end with {Y=lower};
                        m.Quad(end,bottom,bottom+inward,end+inward,Ink);
                        m.Beam(end,bottom,.01f,Carbon,5);
                    }
                }
                else m.Quad(p[5],q[5],q[5] with {X=0},p[5] with {X=0},Carbon);
                void EndFace(Vector3[] face)
                {
                    for(int i=0;i<5;i++)
                        m.Quad(face[i],face[i+1],face[i+1] with {Y=lower},face[i] with {Y=lower},Red);
                }
                if(previous==sections[0].Z) EndFace(p);
                if(z==sections[^1].Z) EndFace(q);
            }
            previous=z;
        }
    }

    private static void CupCabin(Coachwork m,bool hatch,params RoofEdge[] rows)
    {
        var glass=m.Windows;
        static Vector3 Other(Vector3 v)=>new(-v.X,v.Y,v.Z);
        // The side edges share the control curves of the Blender pillars.
        Vector3 Edge(RoofEdge row,float t,bool front)
        {
            var p=row.Sill.Lerp(row.Rail,t);
            if(!m.Sculpted) return p;
            var bow=front?new Vector3(.019f,.03f,-.038f):new Vector3(.035f,.015f,.035f);
            return p+bow*(4*t*(1-t));
        }
        void Pane(RoofEdge row,bool front)
        {
            float sign=front?-1:1;
            Vector3 At(float x,float t)
            {
                var p=Edge(row,t,front);
                float crest=1-x*x;
                return new(p.X*x,p.Y+crest*(.005f+t*.028f),
                    p.Z+sign*crest*(front?.092f-.027f*t:.046f));
            }
            // Narrow strips at the edges are the screen seals. Breaking up the
            // glass surface also makes highlights move over the curved pane.
            ReadOnlySpan<float> heights=[0,.036f,.27f,.53f,.78f,.94f,1];
            for(int i=-5;i<5;i++)
            for(int j=1;j<heights.Length;j++)
            {
                float u=i*.2f,v=(i+1)*.2f;
                float t=heights[j-1],r=heights[j];
                bool seal=j==1 || j==heights.Length-1;
                (seal?m:glass).Quad(At(u,t),At(v,t),At(v,r),At(u,r),seal?Ink:Glass);
            }
            if(front)
            {
                var pad=new Vector3(0,.007f,-.006f);
                m.Beam(At(.46f,.031f)+pad,At(-.16f,.097f)+pad,.009f,Ink,6);
                m.Beam(At(-.56f,.117f)+pad,At(.03f,.084f)+pad,.009f,Ink,6);
                m.Beam(At(.03f,.084f)+pad,At(.51f,.062f)+pad,.009f,Ink,6);
            }
        }
        Pane(rows[0],true);
        Pane(rows[^1],false);
        for(int s=-1;s<=1;s+=2)
        {
            Vector3 Side(Vector3 v)=>s>0?v:Other(v);
            for(int j=1;j<rows.Length;j++)
            {
                var a=Side(rows[j-1].Rail);var b=Side(rows[j].Rail);
                var c=Side(rows[j].Sill);var d=Side(rows[j-1].Sill);
                var ridgeline=a with {X=0,Y=a.Y+.035f};
                var next=b with {X=0,Y=b.Y+.035f};
                if(!m.Sculpted) m.Quad(a,ridgeline,next,b,Red);
                if(!m.Sculpted) m.Beam(a,b,.021f,Red,6);
                m.Beam(c,d,.014f,Ink,6);
                // Door cards and headliner face the cabin. Neither the paint
                // nor its projected livery should continue inside the shell.
                var drop=Vector3.Down*.014f;
                m.Quad(a+drop,ridgeline+drop,next+drop,b+drop,Ink);
                m.Quad(c,d,d+new Vector3(-s*.072f,-.015f,0),c+new Vector3(-s*.072f,-.015f,0),Black);
                m.Quad(c,d,d+new Vector3(s*.056f,-.076f,0),c+new Vector3(s*.056f,-.076f,0),Red);
                bool pillar=j==rows.Length-1;
                if(pillar)
                {
                    if(!m.Sculpted)
                    {
                        m.Quad(a,b,c,d,Red);
                        m.Beam(b,c,.038f,Red,7);
                    }
                }
                else
                {
                    Vector3 PaneEdge(int index,float t)
                    {
                        var edge=rows[index];
                        if(index==0) return Side(Edge(edge,t,true));
                        float lift=index==rows.Length-2?.035f:.019f;
                        var offset=new Vector3(lift,.012f,0)* (4*t*(1-t));
                        return Side(edge.Sill.Lerp(edge.Rail,t)+offset);
                    }
                    for(int i=1;i<=5;i++)
                    {
                        float t=(i-1)*.2f,u=i*.2f;
                        var left=PaneEdge(j-1,t);var right=PaneEdge(j,t);
                        var end=PaneEdge(j,u);var start=PaneEdge(j-1,u);
                        glass.Quad(left,right,end,start,Glass);
                        if(j==rows.Length-2) m.Beam(right,end,.021f,Ink,5);
                        if(j==2) m.Beam(right,end,.067f,.033f,Black);
                    }
                    m.Beam(a,b,.024f,Ink,6);
                    if(j==1 && !m.Sculpted) m.Beam(a,d,.038f,Red,7);
                }
            }
            // Crossed rear stays and diagonal side bars sit inside the glass.
            var foot=new Vector3(s*.538f,.922f,hatch?1.56f:1.262f);
            var brace=new Vector3(s*.502f,hatch?1.326f:1.25f,hatch?.524f:.574f);
            m.Beam(foot,brace,.022f,Alloy,6);
            m.Beam(foot,Other(brace),.018f,Alloy,6);
            m.Beam(brace,new(s*.517f,1.22f,-.044f),.02f,Carbon,6);
            float x=hatch?.808f:.82f;
            float y=hatch?.894f:.876f;
            var mirror=m.Mirror(s);
            var mount=new Vector3(s*x,y,hatch?-.544f:-.479f);
            var centre=mount+new Vector3(s*.145f,.054f,-.157f);
            mirror.Beam(mount+Vector3.Down*.036f,centre+Vector3.Down*.037f,.021f,Black,6);
            // A rounded teardrop housing and broad, recessed reflector.
            Vector3 Cap(float angle,float size,float z)=>centre+new Vector3(
                .093f*size*MathF.Cos(angle),.05f*size*MathF.Sin(angle),z);
            for(int k=0;k<10;k++)
            {
                float a=k*MathF.Tau/10,b=(k+1)*MathF.Tau/10;
                mirror.Quad(Cap(a,0,-.078f),Cap(a,.81f,-.046f),Cap(b,.81f,-.046f),Cap(b,0,-.078f),k<5?Detail:Carbon);
                mirror.Quad(Cap(a,.81f,-.046f),Cap(a,1,.006f),Cap(b,1,.006f),Cap(b,.81f,-.046f),k<5?Detail:Carbon);
                mirror.Quad(Cap(a,1,.006f),Cap(a,.89f,.046f),Cap(b,.89f,.046f),Cap(b,1,.006f),Carbon);
                mirror.Quad(Cap(a,.89f,.046f),Cap(a,0,.044f),Cap(b,0,.044f),Cap(b,.89f,.046f),Glass);
            }
        }
    }

    private static void CupPlate(Coachwork m,float y,float z,string name)
    {
        m.Box(0,y,z,.51f,.116f,.018f,Ink);
        m.Box(0,y,z+.01f,.492f,.099f,.008f,White);
        const float u=.0145f;
        for(int i=0;i<name.Length;i++)
        {
            int bits=TrackStencil.Glyph(name[i]);
            for(int j=0;j<15;j++)
                if((bits&(1<<(14-j)))!=0)
                {
                    var p=new Vector3((4*i+j%3-2*name.Length+.5f)*u,y+(2.5f-j/3)*u,z+.016f);
                    var x=Vector3.Right*u;
                    var down=Vector3.Down*u;
                    m.Quad(p,p+x,p+x+down,p+down,Ink);
                }
        }
    }

    private static void CupHandle(Coachwork m,int s,float x,float y,float z)
    {
        m.Box(s*x,y,z,.015f,.039f,.146f,Carbon);
        m.Beam(new(s*(x+.021f),y+.009f,z-.065f),new(s*(x+.021f),y+.009f,z+.066f),.012f,Red,6);
    }

    // Interpolate the top and bottom rails separately so the light or
    // air intake wraps around the bumper instead of sticking out of it.
    private static void FaceInset(Coachwork panel,uint colour,params (Vector3 Low,Vector3 High)[] rails)
    {
        for(int i=1;i<rails.Length;i++)
        {
            var before=rails[Math.Max(0,i-2)];
            var a=rails[i-1];var b=rails[i];
            var after=rails[Math.Min(rails.Length-1,i+1)];
            var low=a.Low;var high=a.High;
            for(int j=1;j<=3;j++)
            {
                var next=a.Low.CubicInterpolate(b.Low,before.Low,after.Low,j/3f);
                var top=a.High.CubicInterpolate(b.High,before.High,after.High,j/3f);
                panel.Quad(low,high,top,next,colour);
                // Return the perimeter into the bumper surface. The little
                // bevel also catches the sky reflection behind a light.
                var recess=new Vector3(-next.X*.028f,0,next.Z<0?.024f:-.024f);
                panel.Quad(high,high+recess,top+recess,top,Carbon);
                panel.Quad(low,low+recess,next+recess,next,Ink);
                high=top;low=next;
            }
        }
    }

    private static void Splitter(Coachwork p,float width,float depth)
    {
        Vector3 Edge(int i,float y)
        {
            float t=i/8f;
            return new(width*t,y,depth+.194f*t*t*t*t);
        }
        for(int i=-8;i<8;i++)
        {
            var a=Edge(i,.147f);var b=Edge(i+1,.147f);
            p.Quad(Edge(i,.102f),a,b,Edge(i+1,.102f),Carbon);
            p.Quad(a,a+Vector3.Back*.146f,b+Vector3.Back*.146f,b,Ink);
        }
    }

    private static void CupHatch(Coachwork m)
    {
        CupShell(m,true,
            new(-2.015f,.635f,.625f),new(-1.901f,.817f,.685f),
            new(-1.69f,.873f,.724f),new(-1.34f,.898f,.776f),
            new(-1.094f,.9f,.806f),new(-.76f,.865f,.844f),
            new(.1f,.865f,.877f),new(.97f,.866f,.93f),
            new(1.317f,.9f,.981f),new(1.637f,.886f,1.017f),
            new(1.861f,.837f,1.025f),new(2.013f,.717f,.961f));
        CupCabin(m,true,
            new(new(.584f,1.326f,-.132f),new(.744f,.83f,-.781f)),
            new(new(.619f,1.378f,.13f),new(.749f,.846f,-.289f)),
            new(new(.637f,1.399f,.577f),new(.762f,.882f,.393f)),
            new(new(.612f,1.383f,1.051f),new(.756f,.933f,1.013f)),
            new(new(.571f,1.34f,1.316f),new(.744f,1.025f,1.462f)),
            new(new(.576f,1.323f,1.568f),new(.705f,.99f,1.925f)));
        // Raised air intake, deep hatch lip and brake lamp below the roof.
        m.Loft(0,Carbon,new(-.022f,.361f,1.39f,1.464f),new(.227f,.408f,1.402f,1.467f),
            new(.424f,.278f,1.414f,1.43f));
        m.Box(0,1.438f,-.024f,.277f,.038f,.009f,0x070b12);
        for(int i=-8;i<8;i++)
        {
            Vector3 Lip(int k,float depth,float drop=0)
            {
                float t=k/8f;
                return new(.606f*t,1.404f-depth*.025f-.052f*t*t-drop,
                    1.461f+.231f*depth-.048f*t*t*t*t);
            }
            var wing=m.Rear;
            wing.Quad(Lip(i,0),Lip(i+1,0),Lip(i+1,1),Lip(i,1),Red);
            wing.Quad(Lip(i,1),Lip(i+1,1),Lip(i+1,1,.041f),Lip(i,1,.041f),Red);
            wing.Quad(Lip(i,1,.041f),Lip(i+1,1,.041f),Lip(i+1,0,.041f),Lip(i,0,.041f),Carbon);
        }
        m.Rear.Box(0,1.311f,1.696f,.36f,.019f,.014f,Brake);
        m.Box(0,.178f,1.992f,1.027f,.139f,.083f,Carbon);
        m.Beam(new(-.465f,.158f,1.912f),new(-.465f,.158f,2.052f),.066f,Alloy,14);
        m.Beam(new(-.465f,.158f,2.052f),new(-.465f,.158f,2.057f),.053f,Black,14);
        CupPlate(m,.402f,2.021f,"RENAULT");
        m.Box(0,.573f,2.016f,1.217f,.009f,.009f,Carbon);
        Splitter(m.Front,.85f,-2.062f);
        for(int i=0;i<4;i++) m.Box(0,.193f+.036f*i,-2.029f,.935f,.009f,.008f,Carbon);
        for(int s=-1;s<=1;s+=2)
        {
            // Door seams and the rear door release high in the C-pillar.
            m.Box(s*.856f,.141f,.114f,.085f,.073f,1.878f,Carbon);
            m.Beam(new(s*.869f,.227f,-.79f),new(s*.87f,.297f,.978f),.014f,Ink,6);
            m.Beam(new(s*.867f,.209f,.423f),new(s*.867f,.729f,.393f),.004f,Carbon,5);
            m.Beam(new(s*.867f,.729f,.393f),new(s*.758f,.885f,.393f),.005f,Carbon,5);
            CupHandle(m,s,.864f,.704f,.264f);
            m.Beam(new(s*.744f,1.016f,1.438f),new(s*.717f,1.079f,1.452f),.019f,Ink,5);

            // Thin running light above a dark, angled C-shaped headlamp.
            var lamp=m.Front;
            Vector3 Front(float x,float y,float z)=>new(s*x,y,z);
            FaceInset(lamp,Black,(Front(0,.446f,-2.032f),Front(0,.61f,-2.029f)),
                (Front(.269f,.464f,-2.032f),Front(.279f,.609f,-2.029f)),
                (Front(.489f,.495f,-2.031f),Front(.482f,.6f,-2.029f)));
            FaceInset(lamp,Ink,(Front(.448f,.526f,-2.036f),Front(.445f,.600f,-2.04f)),
                (Front(.581f,.489f,-2.036f),Front(.593f,.619f,-2.039f)),
                (Front(.712f,.473f,-2.012f),Front(.733f,.642f,-2.003f)),
                (Front(.806f,.555f,-1.934f),Front(.824f,.66f,-1.895f)),
                (Front(.856f,.626f,-1.802f),Front(.864f,.675f,-1.766f)));
            Vector3[] signature=[Front(.477f,.586f,-2.051f),Front(.615f,.604f,-2.047f),
                Front(.722f,.625f,-2.019f),Front(.776f,.626f,-1.987f),
                Front(.802f,.606f,-1.96f),Front(.805f,.558f,-1.95f),
                Front(.774f,.506f,-1.984f),Front(.718f,.481f,-2.021f),Front(.666f,.48f,-2.04f)];
            for(int j=1;j<signature.Length;j++) lamp.Beam(signature[j-1],signature[j],.011f,0xbbefff,5);
            lamp.Beam(Front(.609f,.548f,-2.036f),Front(.61f,.548f,-2.048f),.043f,Light,12);
            lamp.Beam(Front(.705f,.557f,-2.008f),Front(.706f,.557f,-2.026f),.029f,0x8097ad,9);
            FaceInset(lamp,Ink,(Front(0,.159f,-2.022f),Front(0,.368f,-2.023f)),
                (Front(.418f,.159f,-2.022f),Front(.416f,.36f,-2.023f)),
                (Front(.547f,.199f,-2.022f),Front(.486f,.316f,-2.023f)));
            FaceInset(lamp,Ink,(Front(.624f,.208f,-2.024f),Front(.622f,.354f,-2.026f)),
                (Front(.747f,.177f,-1.984f),Front(.745f,.414f,-1.989f)),
                (Front(.806f,.223f,-1.928f),Front(.782f,.39f,-1.956f)));
            lamp.Beam(Front(0,.372f,-2.032f),Front(.423f,.366f,-2.032f),.012f,Detail,6);
            if(!m.Sculpted) m.Beam(Front(.497f,.642f,-1.955f),Front(.553f,.833f,-.786f),.008f,Red,5);

            // Tail lamps wrap around the corners, tapering into the hatch.
            Vector3 T(float x,float y,float z)=>new(s*x,y,z);
            var tip=T(.342f,.799f,2.025f);
            var end=T(.719f,.854f,2.024f);
            var turn=T(.798f,.866f,1.98f);
            var outside=T(.855f,.884f,1.861f);
            m.Quad(tip,end,T(.702f,.692f,2.025f),T(.531f,.692f,2.025f),0x571327);
            m.Quad(end,turn,T(.798f,.712f,1.98f),T(.702f,.692f,2.025f),0x7f1020);
            m.Quad(turn,outside,T(.855f,.749f,1.855f),T(.798f,.712f,1.98f),0x7f1020);
            m.Beam(tip+Vector3.Back*.008f,end+Vector3.Back*.008f,.025f,.034f,Brake);
            m.Beam(end,turn,.026f,.036f,Brake);
            m.Beam(turn,outside,.026f,.036f,Brake);
            m.Beam(T(.513f,.718f,2.036f),T(.696f,.719f,2.036f),.023f,.024f,Brake);
            m.Beam(T(.482f,.777f,2.035f),T(.666f,.782f,2.035f),.009f,Alloy,5);
            m.Beam(T(.597f,.579f,2.024f),T(.679f,.957f,2.024f),.005f,Carbon,5);
            m.Box(s*.633f,.262f,2.02f,.139f,.018f,.012f,0xbd111c);
            m.Beam(T(.498f,.177f,2.017f),T(.69f,.202f,2.015f),.056f,.083f,Carbon);
            m.Beam(T(.689f,.198f,2.011f),T(.823f,.227f,1.865f),.059f,.058f,Carbon);
            m.Beam(T(.264f,.466f,2.03f),T(.364f,.363f,2.031f),.014f,.029f,Wine);
            m.Beam(T(.364f,.363f,2.031f),T(.675f,.367f,2.029f),.017f,.034f,Red);
            m.Box(s*.133f,.161f,2.027f,.016f,.103f,.052f,Black);
            m.Rear.Quad(T(.606f,1.352f,1.413f),T(.606f,1.327f,1.644f),
                T(.606f,1.286f,1.644f),T(.606f,1.311f,1.413f),Red);
        }
        Diamond(m,2.034f,.813f,.079f);
        Diamond(m.Front,-2.06f,.547f,.093f);
    }

    private static void Diamond(Coachwork part,float z,float y,float radius)
    {
        var c=new Vector3(0,y,z);
        var x=Vector3.Right*(radius*.813f);
        var v=Vector3.Up*radius;
        var depth=Vector3.Back*(Math.Sign(z)*.013f);
        Vector3[] corners=[v,x,-v,-x];
        for(int i=0;i<4;i++)
        {
            var a=corners[i];var b=corners[(i+1)%4];
            part.Quad(c+a,c+b,c+b*.66f+depth,c+a*.66f+depth,i%2==0?Alloy:White);
            part.Quad(c+a*.66f+depth,c+b*.66f+depth,c+b*.45f,c+a*.45f,0x606a76);
            part.Quad(c+a*.45f,c+b*.45f,c,c,Ink);
        }
    }

    private static void CupCoupe(Coachwork m)
    {
        CupShell(m,false,
            new(-2.218f,.715f,.688f),new(-2.138f,.842f,.724f),
            new(-1.92f,.885f,.768f),new(-1.366f,.927f,.827f),
            new(-1.009f,.902f,.861f),new(-.835f,.888f,.868f),
            new(.728f,.888f,.9f),new(1.165f,.926f,.926f),
            new(1.477f,.927f,.958f),new(1.822f,.899f,.958f),
            new(2.093f,.855f,.927f),new(2.208f,.769f,.904f));
        CupCabin(m,false,
            new(new(.602f,1.263f,-.062f),new(.771f,.854f,-.68f)),
            new(new(.62f,1.309f,.102f),new(.779f,.858f,-.266f)),
            new(new(.632f,1.322f,.557f),new(.785f,.879f,.523f)),
            new(new(.623f,1.284f,.835f),new(.806f,.882f,.909f)),
            new(new(.604f,1.195f,1.013f),new(.787f,.901f,1.132f)),
            new(new(.577f,1.129f,1.154f),new(.779f,.94f,1.557f)));
        // Bonnet relief with a central heat extractor and two power creases.
        m.Loft(0,Red,new(-2.031f,.406f,.716f,.749f),new(-1.638f,.554f,.75f,.822f),
            new(-1.405f,.646f,.791f,.86f),new(-.726f,.712f,.842f,.873f));
        m.Beam(new(0,.808f,-1.741f),new(0,.843f,-1.531f),.444f,.017f,Black);
        for(int i=0;i<4;i++) m.Box(0,.82f+.008f*i,-1.715f+.048f*i,.428f,.016f,.021f,Carbon);

        Splitter(m.Front,.902f,-2.266f);
        for(int j=0;j<4;j++) m.Front.Box(0,.203f+j*.042f,-2.239f,1.013f-.022f*j,.008f,.009f,Carbon);
        m.Box(0,.169f,2.185f,1.491f,.139f,.099f,Carbon);
        m.Rear.Beam(new(0,1.164f,1.925f),new(0,1.209f,2.206f),1.661f,.047f,0x242631);
        m.Rear.Box(0,1.237f,2.206f,1.663f,.037f,.027f,Carbon);
        CupPlate(m,.514f,2.216f,"M2 CS");
        Roundel(m,.706f,-2.212f);
        Roundel(m,.778f,2.224f);
        for(int s=-1;s<=1;s+=2)
        {
            Vector3 P(float x,float y,float z)=>new(s*x,y,z);
            var front=m.Front;
            var kidney=P(.188f,.527f,-2.236f);
            Vector3[] surround=[
                P(.022f,.627f,-2.24f),P(.297f,.622f,-2.24f),
                P(.377f,.591f,-2.241f),P(.325f,.458f,-2.24f),
                P(.256f,.424f,-2.24f),P(.073f,.425f,-2.24f),P(.023f,.481f,-2.24f)
            ];
            for(int j=0;j<surround.Length;j++)
            {
                var a=surround[j];var b=surround[(j+1)%surround.Length];
                var prev=surround[(j+surround.Length-1)%surround.Length];
                var next=surround[(j+2)%surround.Length];
                var v=a;
                for(int k=1;k<=4;k++)
                {
                    var end=a.CubicInterpolate(b,prev,next,k*.25f);
                    front.Quad(v,end,kidney,kidney,0x070b12);
                    front.Beam(v,end,.011f,0x44464c,5);
                    v=end;
                }
            }
            for(int j=0;j<8;j++)
            {
                float x=.056f+j*.038f;
                front.Beam(P(x,.446f+Math.Max(0,j-5)*.021f,-2.248f),
                    P(x,.614f,-2.248f),.009f,0x2d3542,5);
            }
            // Twin broken light rings with dark projector housings.
            FaceInset(front,0x141d2a,(P(.355f,.512f,-2.233f),P(.381f,.606f,-2.235f)),
                (P(.475f,.481f,-2.238f),P(.501f,.633f,-2.24f)),
                (P(.677f,.491f,-2.229f),P(.685f,.652f,-2.228f)),
                (P(.791f,.541f,-2.189f),P(.797f,.679f,-2.182f)),
                (P(.858f,.621f,-2.091f),P(.864f,.693f,-2.051f)));
            front.Beam(P(.384f,.599f,-2.243f),P(.525f,.622f,-2.247f),.009f,Alloy,5);
            front.Beam(P(.525f,.622f,-2.247f),P(.696f,.64f,-2.236f),.009f,Alloy,5);
            front.Beam(P(.696f,.64f,-2.236f),P(.79f,.672f,-2.19f),.009f,Alloy,5);
            for(int j=0;j<2;j++)
            {
                var centre=P(.487f+j*.142f,.547f+j*.014f,-2.244f);
                front.Beam(centre,centre+Vector3.Forward*.009f,.041f,0x557799,9);
                Vector3 Edge(float t)=>centre+new Vector3(.057f*MathF.Cos(t),.046f*MathF.Sin(t),-.014f);
                for(int k=0;k<6;k++)
                    front.Beam(Edge((2.5f+k)*MathF.Tau/8),Edge((3.5f+k)*MathF.Tau/8),.009f,0xe2f8ff,5);
                // Only the forward-facing projector produces a lens source.
                front.Beam(centre+Vector3.Forward*.009f,centre+Vector3.Forward*.012f,.02f,Light,9);
            }
            FaceInset(front,Ink,(P(0,.171f,-2.23f),P(0,.356f,-2.232f)),
                (P(.431f,.171f,-2.23f),P(.424f,.356f,-2.232f)),
                (P(.535f,.189f,-2.232f),P(.486f,.336f,-2.232f)));
            FaceInset(front,Ink,(P(.568f,.211f,-2.244f),P(.528f,.37f,-2.244f)),
                (P(.703f,.16f,-2.224f),P(.663f,.436f,-2.239f)),
                (P(.802f,.174f,-2.173f),P(.786f,.437f,-2.192f)),
                (P(.856f,.241f,-2.112f),P(.841f,.37f,-2.135f)));
            for(int j=0;j<3;j++)
                front.Beam(P(.576f,.248f+j*.042f,-2.266f),P(.789f,.269f+j*.045f,-2.212f),.014f,.012f,0x353c46);
            front.Beam(P(.613f,.261f,-2.267f),P(.797f,.171f,-2.219f),.027f,.035f,Secondary);

            if(!m.Sculpted) m.Beam(P(.461f,.716f,-2.098f),P(.584f,.866f,-.681f),.009f,Red,5);
            m.Beam(P(.903f,.147f,-.998f),P(.902f,.147f,.914f),.075f,.058f,Carbon);
            m.Beam(P(.909f,.161f,-.912f),P(.91f,.161f,.673f),.009f,Detail,5);
            m.Quad(P(.911f,.704f,-.93f),P(.897f,.684f,-.657f),
                P(.9f,.623f,-.75f),P(.907f,.602f,-.916f),Black);
            m.Beam(P(.905f,.674f,-.896f),P(.901f,.677f,-.742f),.009f,Alloy,5);
            m.Beam(P(.891f,.189f,.558f),P(.891f,.748f,.533f),.004f,Ink,5);
            m.Beam(P(.891f,.748f,.533f),P(.782f,.885f,.526f),.004f,Ink,5);
            CupHandle(m,s,.888f,.711f,.404f);
            m.Beam(P(.911f,.702f,-1.022f),P(.891f,.729f,.658f),.006f,Red,5);
            // Hockey-stick tail lamps flow into the flared rear quarters.
            FaceInset(m,0x571124,(P(.421f,.676f,2.224f),P(.306f,.756f,2.222f)),
                (P(.552f,.632f,2.224f),P(.489f,.783f,2.224f)),
                (P(.723f,.633f,2.221f),P(.732f,.806f,2.224f)),
                (P(.828f,.682f,2.173f),P(.821f,.831f,2.171f)),
                (P(.867f,.764f,2.066f),P(.868f,.849f,2.055f)));
            m.Beam(P(.348f,.754f,2.246f),P(.732f,.774f,2.246f),.024f,.027f,Brake);
            m.Beam(P(.731f,.774f,2.246f),P(.828f,.795f,2.19f),.024f,.027f,Brake);
            m.Beam(P(.828f,.795f,2.19f),P(.869f,.821f,2.089f),.024f,.027f,Brake);
            m.Beam(P(.718f,.662f,2.245f),P(.721f,.767f,2.245f),.028f,.028f,Brake);
            m.Beam(P(.438f,.667f,2.245f),P(.718f,.662f,2.245f),.022f,.022f,Brake);
            m.Box(s*.454f,.704f,2.239f,.202f,.023f,.01f,Alloy);
            m.Box(s*.733f,.361f,2.213f,.023f,.139f,.019f,0x98122b);
            m.Beam(P(.731f,.268f,2.243f),P(.695f,.415f,2.243f),.022f,.075f,Carbon);
            m.Beam(P(.681f,.598f,2.223f),P(.52f,.557f,2.224f),.005f,Carbon,5);
            m.Beam(P(.519f,.557f,2.224f),P(.5f,.402f,2.223f),.005f,Carbon,5);
            m.Beam(P(.5f,.402f,2.223f),P(0,.402f,2.223f),.005f,Carbon,5);
            m.Beam(P(.532f,.284f,2.21f),P(.707f,.236f,2.215f),.049f,.077f,Black);
            m.Beam(P(.704f,.222f,2.223f),P(.839f,.18f,2.151f),.067f,.109f,Carbon);
            for(int j=0;j<2;j++)
            {
                float x=.373f+.134f*j;
                m.Beam(P(x,.196f,2.101f),P(x,.196f,2.264f),.062f,Alloy,13);
                m.Beam(P(x,.196f,2.264f),P(x,.196f,2.269f),.05f,Black,13);
            }
            m.Rear.Box(s*.481f,.958f,1.941f,.124f,.057f,.224f,Carbon);
            m.Rear.Beam(P(.481f,.965f,1.913f),P(.481f,1.184f,2.06f),.053f,.131f,Carbon);
            m.Rear.Box(s*.829f,1.181f,2.071f,.031f,.184f,.358f,Black);
        }
        for(int j=-2;j<=2;j++) m.Box(j*.105f,.141f,2.129f,.015f,.16f,.283f,Black);
        uint[] stripes=[0x31a0e8,0x293881,0xc41237];
        for(int j=0;j<3;j++)
            m.Beam(new(.476f+.016f*j,.822f,2.22f),new(.498f+.016f*j,.861f,2.22f),.014f,.012f,stripes[j]);
    }

    private static void Roundel(Coachwork m,float y,float z)
    {
        var c=new Vector3(0,y,z);
        var dir=Vector3.Back*Math.Sign(z);
        m.Beam(c,c+dir*.016f,.048f,Alloy,16);
        m.Beam(c+dir*.016f,c+dir*.019f,.044f,Black,16);
        c+=dir*.02f;
        Vector3 Edge(int i)=>c+new Vector3(.031f*MathF.Cos(i*MathF.Tau/16),.031f*MathF.Sin(i*MathF.Tau/16),0);
        for(int j=0;j<16;j++) m.Quad(c,Edge(j),Edge(j+1),c,j/4%2==0?0x1678d5u:White);
    }

}
