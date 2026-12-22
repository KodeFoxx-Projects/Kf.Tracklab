using Godot;
using System;
using V=System.Numerics.Vector2;

namespace TrackLab;

public partial class Trackside
{
    MultiMesh? flags;
    MultiMesh legs=null!,coats=null!,sleeves=null!,forearms=null!,hands=null!;
    MultiMesh[] headgear=[];
    int headOffset;
    float armLift,secondLift,idleClock;
    // The headless display server does not retain MultiMesh transforms.
    internal Vector3 FirstWrist {get; private set;}
    internal bool GripAligned=>hands.GetInstanceTransform(0).Origin.IsEqualApprox(FirstWrist)
        && flags!.GetInstanceTransform(0).Origin.IsEqualApprox(FirstWrist);
    // Small parts share draw calls across every marshal, including both arms.
    void PrepareCrew()
    {
        if(flags!=null) return;
        var uniform=new ShaderMaterial { Shader=new Shader { Code="""
            shader_type spatial;
            render_mode unshaded, cull_disabled;
            varying vec3 tint;
            void vertex() {
                tint=COLOR.rgb;
                if(UV.x>1.5) tint*=mix(vec3(.09,.065,.05),vec3(.82,.59,.36),INSTANCE_CUSTOM.a);
                else if(UV.x>.5) tint*=INSTANCE_CUSTOM.rgb;
            }
            void fragment() { ALBEDO=OUTPUT_IS_SRGB?tint:pow(tint,vec3(2.2)); }
            """ } };
        MultiMesh Tinted(string name,Mesh mesh)
        {
            var group=Instances(name,mesh);
            group.UseColors=true;
            group.UseCustomData=true;
            return group;
        }
        legs=Tinted("Boots",new Kit(uniform).Legs());
        coats=Tinted("Overalls",new Kit(uniform).Coat());
        headgear=[
            Tinted("Helmets",new Kit(uniform).Helmet()),
            Tinted("RadioCaps",new Kit(uniform).Headset(false,true)),
            Tinted("HardHats",new Kit(uniform).Headset(true,false)),
            Tinted("RadioHeadsets",new Kit(uniform).Headset(false,false))
        ];
        sleeves=Tinted("Sleeves",new Kit(uniform).Sleeve(false));
        forearms=Tinted("Forearms",new Kit(uniform).Sleeve(true));
        hands=Instances("Gloves",new Kit(uniform).Glove());
        flags=Instances("WavingFlags",WavingFlag());
    }

    // Interleave four head silhouettes. Each one needs just one batch, even
    // on a long circuit. Appearance data is uploaded once per track build.
    MultiMesh HeadBatch(int i)=>headgear[(i+headOffset)%headgear.Length];
    static readonly uint[] SkinTones=[0x8c5338,0xf5bd90,0xcc8455,0xf1ad78,0x6f402e,0xd59265,0xaf693f];
    void DressCrew(int i,int seed)
    {
        int kit=(seed+i*3)%5;
        Color orange=kit==3 ? new(0xff7824ff) : new(0xfa591aff);
        Color graphite=new(0x3b4754ff);
        Color trouser=kit is 1 or 2 ? graphite : orange;
        Color arm=kit is 2 or 4 ? graphite : orange;
        var skin=new Color((SkinTones[(seed+i)%SkinTones.Length]<<8)|255);
        skin.A=((seed+i*5)%9)/8f; // hair shade
        static void Tint(MultiMesh group,int slot,Color colour)
        {
            // Compatibility multiplies COLOR by the instance colour before
            // vertex(). Explicit white preserves trim and the baked shading.
            group.SetInstanceColor(slot,Colors.White);
            group.SetInstanceCustomData(slot,colour);
        }
        Tint(HeadBatch(i),i/headgear.Length,skin);
        Tint(legs,i,trouser);
        Tint(coats,i,orange);
        for(int slot=i;slot<2*PostCount;slot+=PostCount)
        {
            Tint(sleeves,slot,arm);
            Tint(forearms,slot,arm);
        }
    }
    readonly ShaderMaterial cloth=new();
    float flagClock;
    internal int PostCount=>_postFrames.Count;
    internal int BentleyPosts { get; private set; }
    internal int WavingCount=>flags?.VisibleInstanceCount??0;
    internal Transform3D FirstPost=>_postFrames[0];
    internal bool GreenGantry=>_go;
    internal int GantryReds=>_redCount;

    // A single instanced mesh for the entire field. Turn the pole around
    // the marshal's hand, then let the free edge lag the change of direction.
    Mesh WavingFlag()
    {
        cloth.Shader=new Shader {Code="""
            shader_type spatial;
            render_mode unshaded, cull_disabled;
            uniform float clock_seconds;
            varying float shade;
            void vertex() {
                float phase=clock_seconds*8.6+float(INSTANCE_ID)*1.71;
                float fly=UV.x;
                float wave=sin(phase-fly*7.+UV.y*1.6);
                // The pole and hoist stay at the wrist. The loose edge
                // follows the hand and curls independently along the hem.
                VERTEX.y+=fly*(.14*wave-.06*fly);
                VERTEX.z+=fly*(.23*wave+.08*sin(fly*14.-phase*1.6));
                VERTEX.x-=fly*.07*abs(wave);
                shade=mix(.88+.12*cos(phase-fly*7.+UV.y*1.6),.23,step(1.5,UV.y));
            }
            void fragment() {
                vec3 rgb=vec3(1.,.86,.008)*shade;
                ALBEDO=OUTPUT_IS_SRGB?rgb:pow(rgb,vec3(2.2));
            }
            """};
        var mesh=new ImmediateMesh();
        mesh.SurfaceBegin(Mesh.PrimitiveType.Triangles,cloth);
        void Vertex(float x,float y,float u,float v)
        {
            mesh.SurfaceSetUV(new(u,v));
            mesh.SurfaceAddVertex(new(x,y,0));
        }
        void Strip(float a,float b,float low,float high,float u,float v,float group)
        {
            Vertex(a,low,u,group); Vertex(b,low,v,group); Vertex(b,high,v,group+1);
            Vertex(a,low,u,group); Vertex(b,high,v,group+1); Vertex(a,high,u,group+1);
        }
        Strip(-.015f,.015f,-.15f,1.06f,0,0,2);
        for(int i=0;i<18;i++) Strip(i*.066f,(i+1)*.066f,.32f,1.05f,i/18f,(i+1)/18f,0);
        mesh.SurfaceEnd();
        return mesh;
    }

    void AddMarshalPosts(Circuit circuit,Layout layout)
    {
        PrepareCrew();
        _postFrames.Clear();
        BentleyPosts=0;
        // Cover long gaps too, including a circuit without marker boards.
        if(layout.Pit.Length>1 && circuit.Closed && !layout.Intersects)
        {
            // Pin the live LED posts either side of Bentley Bridge before
            // filling the long gaps. A relocated road uses normal coverage.
            if(circuit.VenueId==Snetterton.Id && !Snetterton.IsInfield(circuit))
            {
                var span=SurfaceMap.Project(layout.Road,Snetterton.Point(690,467));
                if(Math.Abs(span.Offset)<circuit.Width*.5f && span.Forward.X>.95f)
                {
                    PlacePost(span.Distance-24,1,65,true);
                    PlacePost(span.Distance+60,-1,65,true);
                    BentleyPosts=PostCount;
                }
            }
            foreach(var board in Boards)
                if(board.Metres==100) PlacePost(board.Distance+22,board.Side,92);
            int count=Math.Max(1,(int)MathF.Ceiling(layout.Length/230));
            for(int i=0;i<count;i++) PlacePost((i+.5f)*layout.Length/count,i%2==0?1:-1,125);
        }
        void PlacePost(float distance,int side,float separation,bool fixedSide=false)
        {
            if(distance<0) distance+=layout.Length;
            var s=layout.Road[SurfaceMap.Interval(layout.Road,distance%layout.Length)];
            for(int pass=0;pass<(fixedSide?1:2);pass++,side=-side)
            {
                V outward=SurfaceMap.Right(s.Tangent)*side;
                V p=s.Position+outward*(circuit.Width*.5f+(fixedSide?13f:10.4f));
                if(fixedSide && !clear.BeyondRunoff(p,3)) continue;
                if(!clear.Fits(p,s.Tangent,4,6)) continue;
                if(V.DistanceSquared(p,TrackEquipment.Gantry(layout).Position)<24*24) continue;
                Vector3 centre=Point(p,terrain.HeightAt(p)-.42f);
                foreach(var other in _postFrames)
                    if(other.Origin.DistanceSquaredTo(centre)<separation*separation) return;
                // Face oncoming traffic, with the flag clear of the LED panel.
                var basis=SignBasis(V.Normalize(s.Tangent+outward*.34f));
                if(side>0) basis.X=-basis.X;
                _postFrames.Add(new(basis,centre));
                return;
            }
        }
        Reserve(_marshals,PostCount);
        Reserve(legs,PostCount); Reserve(coats,PostCount);
        int seed=0;
        foreach(char ch in circuit.VenueId ?? circuit.Name) seed=(seed*31+ch)%65521;
        headOffset=seed%headgear.Length;
        for(int i=0;i<headgear.Length;i++)
            Reserve(HeadBatch(i),(PostCount+headgear.Length-1-i)/headgear.Length);
        Reserve(sleeves,PostCount*2); Reserve(forearms,PostCount*2);
        Reserve(hands,PostCount*2); Reserve(flags!,PostCount*2);
        for(int i=0;i<PostCount;i++)
        {
            var post=_postFrames[i];
            DressCrew(i,seed);
            _marshals.SetInstanceTransform(i,post);
            legs.SetInstanceTransform(i,post.TranslatedLocal(Feet));
        }
        flags!.VisibleInstanceCount=0;
        armLift=secondLift=idleClock=0;
        PoseCrew(false);
    }

    static readonly Vector3 Feet=new(2.33f,.77f,0);
    static Transform3D Between(Vector3 a,Vector3 b)
    {
        var y=b-a;
        var x=y.Cross(Vector3.Back).Normalized();
        var z=x.Cross(y).Normalized();
        return new(new Basis(x,y,z),a);
    }
    void PoseCrew(bool waving)
    {
        for(int i=0;i<PostCount;i++)
        {
            var stand=_postFrames[i];
            float pace=.95f+.065f*MathF.Sin(i*2.7f);
            float beat=flagClock*pace+i*1.871f;
            float wave=beat*6.28f+.24f*MathF.Sin(beat*2.2f);
            float lean=armLift*.06f*MathF.Sin(wave-.55f);
            float scan=.21f*MathF.Sin(beat*1.44f);
            Vector3 hips=Feet+new Vector3(lean*.53f,.848f+.008f*MathF.Sin(beat*2.84f),.015f);
            var torso=new Transform3D(Basis.FromEuler(new(.085f+lean*.65f,scan*.41f,-lean)),hips);
            coats.SetInstanceTransform(i,stand*torso);
            var gaze=new Basis(Vector3.Up,scan+.22f)*new Basis(Vector3.Right,.06f*MathF.Sin(beat));
            HeadBatch(i).SetInstanceTransform(i/headgear.Length,stand*torso*new Transform3D(gaze,new Vector3(0,.61f,.009f)));
            for(int j=0;j<2;j++)
            {
                int side=j==0?1:-1, slot=i+j*PostCount;
                float lift=j==0?armLift:secondLift;
                float phase=wave+j*2.73f;
                Vector3 shoulder=torso*new Vector3(side*.195f,.373f,0);
                // Two rigid links. Bending the elbow leads wrist reversal,
                // with a forward component as the flag sweeps past neutral.
                float swing=.5f+.5f*MathF.Sin(phase);
                float reach=Mathf.Lerp(.21f,1.19f+.49f*MathF.Sin(phase+.44f),lift);
                var upper=new Vector3(side*MathF.Sin(reach),-MathF.Cos(reach),.22f+.18f*lift).Normalized();
                var elbow=shoulder+upper*.307f;
                float curl=Mathf.Lerp(.41f,1.85f+.59f*MathF.Sin(phase+.13f),lift);
                var lower=new Vector3(side*MathF.Sin(curl)*.78f,-MathF.Cos(curl),.79f+.21f*MathF.Cos(phase)*lift);
                if(lift<1) lower=lower.Lerp(new(-side*.29f,-.70f,.68f),1-lift);
                Vector3 grip=elbow+lower.Normalized()*.303f;
                sleeves.SetInstanceTransform(slot,stand*Between(shoulder,elbow));
                forearms.SetInstanceTransform(slot,stand*Between(elbow,grip));
                var glove=stand.TranslatedLocal(grip);
                if(slot==0) FirstWrist=glove.Origin;
                hands.SetInstanceTransform(slot,glove);
                if(!waving || j==1 && secondLift==0) continue;
                float tilt=.13f+.69f*(1-swing);
                var pole=Basis.FromEuler(new(.17f*MathF.Cos(phase),.15f*side*MathF.Sin(phase),-side*tilt));
                pole.X*=side;
                flags!.SetInstanceTransform(slot,stand*new Transform3D(pole,grip));
            }
        }
    }

    void UpdateMarshals(int mode,float dt)
    {
        if(flags==null || PostCount==0) return;
        bool active=mode is 2 or 3;
        int count=mode switch {2=>PostCount,3=>2*PostCount,_=>0};
        bool changed=flags.VisibleInstanceCount!=count;
        if(changed) flags.VisibleInstanceCount=count;
        idleClock+=dt;
        if(!active && armLift<=0 && !changed && idleClock<.083f || idleClock==0 && !changed) return;
        flagClock=(flagClock+idleClock)%3600;
        armLift=Mathf.MoveToward(armLift,active?1:0,idleClock*3.2f);
        secondLift=Mathf.MoveToward(secondLift,mode==3?1:0,idleClock*3.2f);
        idleClock=0;
        if(active) cloth.SetShaderParameter("clock_seconds",flagClock);
        PoseCrew(active);
    }

    static void MarshalFigure(SignMesh m)
    {
        // Raised metal platform, two guard rails and an opening on the road side.
        m.Box(2.29f,.33f,0,2.1f,.68f,1.43f,0x354752);
        m.Box(2.29f,.716f,0,2.18f,.108f,1.50f,0x8797a0);
        for(int i=0;i<3;i++)
        {
            m.Box(1.34f+i*.96f,1.19f,-.64f,.055f,.99f,.055f,0x9ca6aa);
            m.Box(2.29f,.17f+i*.182f,.726f,2.07f,.146f,.043f,0x5e737e);
        }
        m.Box(2.29f,1.685f,-.64f,2.04f,.058f,.058f,0xaab4ba);
        m.Box(2.29f,1.27f,-.64f,2.04f,.04f,.053f,0xaab4ba);
    }
}
