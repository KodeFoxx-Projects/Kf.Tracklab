using System;
using Godot;

namespace TrackLab;

public partial class Trackside
{
    // UV.x encodes the display type as a two-unit strip: passive, marshal, green,
    // then the five independent red lenses. All posts share this one material.
    private const string EquipmentShader = """
        shader_type spatial;
        render_mode unshaded, cull_disabled;
        uniform int red_count;
        uniform bool go;
        uniform int flag_mode;

        void fragment() {
            vec3 rgb = COLOR.rgb;
            int kind = int(floor(UV.x * .5));
            if (kind > 0) {
                vec2 p = UV - vec2(float(kind)*2., 0.);
                vec3 signal = vec3(.024,.043,.055);
                vec2 dots = vec2(20.,12.);
                if (kind == 1) {
                    if (flag_mode == 1) signal = vec3(.04,1.,.34);
                    if (flag_mode == 2) signal = vec3(1.,.81,.01);
                    if (flag_mode == 3 && abs(p.x-.5)>.047) signal = vec3(1.,.81,.01);
                    if (flag_mode == 4) signal = vec3(1.,.045,.012);
                    if (flag_mode == 5) signal = vec3(.045,.54,1.);
                    if (flag_mode == 6) signal = vec3(mod(floor(p.x*6.)+floor(p.y*4.),2.));
                    if (flag_mode == 7) signal = vec3(1.,mod(floor(7.*p.x),2.)<.5 ? .80 : .04,.02);
                    if (flag_mode == 8) signal = vec3(1.);
                    if (flag_mode == 9) signal = vec3(step(p.x,p.y));
                    if (flag_mode == 10 && length((p-.5)*vec2(1.6,1.))<.32) signal = vec3(1.,.32,.014);
                    if (flag_mode == 11) signal = vec3(max(abs(p.x-.5),abs(p.y-.5))>.45 ? .89 : .008);
                } else {
                    dots = vec2(10.);
                    bool lit = kind == 2 ? go : kind-2 <= red_count;
                    signal = kind == 2 ? vec3(.10,1.,.33) : vec3(1.,.067,.023);
                    if (!lit) signal = signal*.105 + vec3(.038,.041,.045);
                    float radial = length(p-.5);
                    if (radial>.49) signal = vec3(.052,.073,.079);
                    else signal += (lit ? .23 : .035)*(1.-smoothstep(.0,.48,radial));
                }
                float fade = 1.-smoothstep(.025,.068,fwidth(p.y));
                float grille = smoothstep(.32,.54,length(fract(p*dots)-.5));
                rgb = signal*(1.-fade*.45*grille);
            } else if (PROJECTION_MATRIX[3][3] < .5) {
                rgb = mix(rgb, vec3(.74,.82,.87), 1.-exp(-length(VERTEX)*.0013));
            }
            ALBEDO = OUTPUT_IS_SRGB ? rgb : pow(max(rgb,vec3(0.)),vec3(2.2));
        }
        """;

    private sealed class SignMesh
    {
        private readonly ImmediateMesh _mesh = new();
        public bool Reverse;
        public SignMesh(Material material) => _mesh.SurfaceBegin(Mesh.PrimitiveType.Triangles,material);
        public Mesh Finish() { _mesh.SurfaceEnd(); return _mesh; }

        private void Quad(Vector3 a,Vector3 b,Vector3 c,Vector3 d,uint tint,int kind=0)
        {
            _mesh.SurfaceSetColor(new Color((tint<<8)|255u));
            void Vertex(Vector3 p,float x,float y)
            {
                if(Reverse) p=new Vector3(-p.X,p.Y,-p.Z);
                _mesh.SurfaceSetUV(new Vector2(2*kind+x,y));
                _mesh.SurfaceAddVertex(p);
            }
            Vertex(a,0,0); Vertex(b,1,0); Vertex(c,1,1);
            Vertex(a,0,0); Vertex(c,1,1); Vertex(d,0,1);
        }

        // Fold the shell and its foot into the existing impact half.
        // No orphaned trim or extra draw remains when the board shears.
        public void Shell(Mesh shell)
        {
            using var arrays=shell.SurfaceGetArrays(0);
            using var vertices=arrays[(int)Mesh.ArrayType.Vertex];
            using var indices=arrays[(int)Mesh.ArrayType.Index];
            using var paint=arrays[(int)Mesh.ArrayType.Color];
            var points=vertices.AsVector3Array();
            var colours=paint.AsColorArray();
            _mesh.SurfaceSetUV(Vector2.Zero);
            foreach(int id in indices.AsInt32Array())
            {
                _mesh.SurfaceSetColor(colours[id].LinearToSrgb());
                _mesh.SurfaceAddVertex(points[id]);
            }
        }

        public void Face(float x,float y,float z,float width,float height,uint tint,int kind=0)
        {
            float a=x-width/2,b=x+width/2,c=y-height/2,d=y+height/2;
            Quad(new(a,c,z),new(b,c,z),new(b,d,z),new(a,d,z),tint,kind);
        }

        public void Box(float x,float y,float z,float width,float height,float depth,uint tint)
        {
            Face(x,y,z+depth/2,width,height,tint);
            Face(x,y,z-depth/2,width,height,tint);
            float a=x-width/2,b=x+width/2,c=y-height/2,d=y+height/2,e=z-depth/2,f=z+depth/2;
            foreach (float side in new[]{a,b})
                Quad(new(side,c,e),new(side,c,f),new(side,d,f),new(side,d,e),0x63717b);
            foreach (float level in new[]{c,d})
                Quad(new(a,level,e),new(b,level,e),new(b,level,f),new(a,level,f),0x889399);
        }

        public void Countdown(int lines)
        {
            // Repeat the British three/two/one bar cue below the printed
            // distance. Attach it to the wider half, even when knocked over.
            Face(0,-.974f,.097f,1.72f,.485f,0xfffdf1);
            for(int i=0;i<lines;i++)
            {
                float x=(i-(lines-1)*.5f)*.49f;
                Quad(new(x-.19f,-1.17f,.11f),new(x+.02f,-1.17f,.11f),
                    new(x+.19f,-.78f,.11f),new(x-.02f,-.78f,.11f),0xba1621);
            }
        }

        public void Cone()
        {
            Box(0,-.331f,0,.49f,.068f,.49f,0x151b21);
            Vector3 Ring(int k,float y)
            {
                var (s,c)=MathF.SinCos(k*MathF.Tau/12);
                float radius=.198f-(y+.30f)*.24f;
                return new Vector3(c*radius,y,s*radius);
            }
            void Band(float bottom,float top,uint tint)
            {
                for(int k=0;k<12;k++)
                    Quad(Ring(k,bottom),Ring(k+1,bottom),Ring(k+1,top),Ring(k,top),tint);
            }
            Band(-.30f,-.08f,0xff5609);
            Band(-.08f,.062f,0xfff9df);
            Band(.062f,.164f,0xf84a09);
            Band(.164f,.263f,0xfff9df);
            Band(.263f,.365f,0xff5d0c);
        }

        // Build heavy, condensed numerals directly as geometry so there is no
        // per-board font atlas, viewport or label draw call.
        public void Digit(float x,int digit)
        {
            const uint black=0x07121b;
            Vector3 P(float dx,float y)=>new(x+dx,y+.035f,.112f);
            if (digit==0)
            {
                Vector3 Ring(int i,bool outer)
                {
                    var (s,c)=MathF.SinCos(i*MathF.Tau/24);
                    // Superellipse gives the zeros rounded, nearly square shoulders.
                    float Round(float v)=>MathF.CopySign(MathF.Pow(Math.Abs(v),.7f),v);
                    return P(Round(c)*(outer?.323f:.145f),Round(s)*(outer?.545f:.378f));
                }
                for(int i=0;i<24;i++) Quad(Ring(i,true),Ring(i+1,true),Ring(i+1,false),Ring(i,false),black);
            }
            else if (digit==1)
            {
                Face(x+.06f,.035f,.112f,.20f,1.07f,black);
                Face(x,-.436f,.112f,.52f,.14f,black);
                Quad(P(-.24f,.37f),P(-.035f,.535f),P(.025f,.36f),P(-.24f,.19f),black);
            }
            else if (digit==5)
            {
                Face(x,.493f,.112f,.60f,.16f,black);
                Face(x-.213f,.265f,.112f,.18f,.49f,black);
                Face(x,.035f,.112f,.60f,.155f,black);
                Face(x+.214f,-.193f,.112f,.185f,.51f,black);
                Face(x,-.423f,.112f,.60f,.16f,black);
            }
            else
            {
                Face(x,.493f,.112f,.59f,.16f,black);
                Face(x,-.423f,.112f,.62f,.16f,black);
                Face(x+.215f,.267f,.112f,.185f,.46f,black);
                if (digit==2)
                    Quad(P(-.31f,-.41f),P(-.31f,-.255f),P(.307f,.163f),P(.307f,-.04f),black);
                else
                {
                    Face(x-.004f,.035f,.112f,.47f,.155f,black);
                    Face(x+.215f,-.194f,.112f,.185f,.50f,black);
                }
            }
        }
    }

    private Mesh BoardPiece(int number,bool first)
    {
        var m = new SignMesh(_signPaint);
        bool fifty=number==0;
        float width=fifty?1.36f:first?.96f:1.76f;
        if(FittedBoards) m.Shell(shells[fifty?"Equal":first?"Narrow":"Wide"]);
        else
        {
            m.Box(fifty||first?0:.4f,-.97f,0,.12f,.84f,.13f,0xe6e5d9);
            m.Box(0,0,0,width,1.46f,.17f,0x1e272e);
        }
        // The rear gets its own correctly ordered print. A trackside TV
        // camera may face the car and see only this side of the panel.
        for(int face=0;face<2;face++)
        {
            bool back=m.Reverse=face==1;
            float edge=first!=back?.03f:-.03f;
            m.Face(edge,0,.098f,width-.06f,1.34f,0xfffdf1);
            m.Face(edge,-.601f,.105f,width-.06f,.111f,0xea281b);
            if(StripedBoards && !fifty && !first) m.Countdown(number);
            if(fifty) m.Digit(2*edge,first!=back?5:0);
            else if(first) m.Digit(back?-.053f:.053f,back?0:number);
            else if(back) { m.Digit(-.347f,number); m.Digit(.48f,0); }
            else { m.Digit(-.48f,0); m.Digit(.347f,0); }
        }
        return m.Finish();
    }

    // Both the mesh and the optical pass use the actual planes of the LED glass.
    private const float LensSize = .615f;
    private static Vector3 StartGlass(int i,bool green) => new((i-2)*.91f,green?5.84f:6.55f,.90f);
    private static Vector3 FlagGlass(int side) => side==0 ? new(0,2.79f,.14f) : new(3.82f*side,6.35f,.953f);
    private static Vector2 FlagSize(int side) => side==0 ? new(1.79f,1.15f) : new(2.04f,1.185f);

    private static void FlagFace(SignMesh mesh,int side)
    {
        var face=FlagGlass(side);
        var size=FlagSize(side);
        mesh.Face(face.X,face.Y,face.Z,size.X,size.Y,0,1);
    }

    private Mesh StartSignals()
    {
        var m=new SignMesh(_signPaint);
        for(int i=0;i<5;i++)
        {
            var green=StartGlass(i,true);
            var red=StartGlass(i,false);
            m.Face(green.X,green.Y,green.Z,LensSize,LensSize,0,2);
            m.Face(red.X,red.Y,red.Z,LensSize,LensSize,0,3+i);
        }
        foreach (int side in new[]{-1,1})
        {
            m.Box(3.82f*side,6.35f,.83f,2.25f,1.39f,.21f,0x0d151c);
            FlagFace(m,side);
        }
        return m.Finish();
    }

    private Mesh MarshalPost()
    {
        var m=new SignMesh(_signPaint);
        m.Box(0,1.14f,0,.16f,2.38f,.17f,0x596870);
        m.Box(0,.49f,0,.31f,1.02f,.29f,0x26373e);
        m.Box(0,2.79f,0,1.97f,1.36f,.25f,0x121e22);
        m.Box(0,3.47f,.12f,2.06f,.075f,.46f,0x26373e);
        FlagFace(m,0);
        MarshalFigure(m);
        return m.Finish();
    }
}
