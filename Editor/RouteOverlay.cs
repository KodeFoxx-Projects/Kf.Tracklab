using Godot;
using System;
using V = System.Numerics.Vector2;

namespace TrackLab;
public partial class Studio
{
    readonly MeshInstance3D route = new() { Visible=false, Name="RacingLine" };
    ArrayMesh? routeMesh;
    Vector3[] routePoints=[];
    Vector2[] routeUV=[];
    Color[] routeTints=[];
    int[] routeFaces=[];
    int guideLap,guideTick,guideDamage;
    PaceOrder guideOrder;
    TyreCompound guideCompound;
    readonly MultiMeshInstance3D rubber = new() { Name="TyreMarks" };
    const int MarkLimit=4096;
    int mark;
    readonly V[] lastPatch=new V[4];
    readonly Surface[] lastSurface=new Surface[4];
    int patchMask,markTick,lastMarkTick;
    readonly ShaderMaterial markMaterial=new();
    readonly StringName markClock=new("mark_clock"),incidentClock=new("incident_clock");
    int incidentMarkTick=-1;
    TyrePlume livePlume=null!;

    // Keep the replay window, including airborne dust at the start and
    // the half-second between the coast window and the usual red flag.
    enum Wake { Smoke, Spray, Grass, Gravel }
    sealed class TyrePlume
    {
        internal const int Life=192;
        const int Capacity=4*(ApproachFrames+CoastFrames+Life+60);
        internal readonly MultiMesh Particles;
        internal int Count { get; private set; }
        readonly StringName timeParam=new("now_tick");
        readonly ShaderMaterial haze=new();
        readonly MultiMeshInstance3D cloud;
        int next,latest,clock,drawn;
        bool active;

        internal TyrePlume(Node parent,Shader shader)
        {
            haze.Shader=shader;
            Particles=new MultiMesh {
                TransformFormat=MultiMesh.TransformFormatEnum.Transform3D,UseCustomData=true,
                Mesh=new QuadMesh { Material=haze },InstanceCount=Capacity,VisibleInstanceCount=0
            };
            cloud=new MultiMeshInstance3D { Name="TyrePlume",Multimesh=Particles,Visible=false,
                ExtraCullMargin=5,CastShadow=GeometryInstance3D.ShadowCastingSetting.Off };
            parent.AddChild(cloud);
        }

        internal void Clear()
        {
            next=Count=drawn=0;
            Particles.VisibleInstanceCount=0;
            active=false;
            cloud.Hide();
        }

        internal void Emit(int tick,Transform3D pose,float strength,Wake wake)
        {
            if(strength<.025f) return;
            Particles.SetInstanceTransform(next,pose);
            Particles.SetInstanceCustomData(next,TreadData(tick,strength,(int)wake));
            next=(next+1)%Capacity;
            Count=Math.Min(Count+1,Capacity);
            latest=tick;
        }

        internal void ShowAt(int tick)
        {
            if(Count==0) return;
            if(tick-latest>=Life)
            {
                if(active) cloud.Hide();
                active=false;
                return;
            }
            if(clock!=tick || !active) haze.SetShaderParameter(timeParam,clock=tick);
            if(drawn!=Count) Particles.VisibleInstanceCount=drawn=Count;
            if(!active) cloud.Show();
            active=true;
        }
    }

    // A little carry in the direction of the contact strip, then drift
    // independently of the car. Never attach old dust to the next patch.
    readonly Shader plumeShader=new() { Code="""
        shader_type spatial;
        render_mode unshaded, cull_disabled, depth_draw_never, skip_vertex_transform;
        uniform int now_tick;
        varying vec4 puff;
        varying vec3 tint;
        void vertex() {
            vec4 d=INSTANCE_CUSTOM;
            int birth=int(d.x)+(int(d.w)<<11)+((int(d.z)>>2)<<22);
            int kind=int(d.z)&3;
            bool spray=kind==1, grass=kind==2, gravel=kind==3;
            float age=float(now_tick-birth)/(spray?66.:grass?115.:gravel?192.:148.);
            puff=vec4(0.);
            tint=spray?vec3(.69,.78,.85):grass?vec3(.53,.48,.29):
                 gravel?vec3(.78,.65,.48):vec3(.84,.85,.86);
            if(age<0. || age>=1.) {
                VERTEX=vec3(0.,0.,1.);
            } else {
                float phase=d.x*1.73+MODEL_MATRIX[3].x*2.;
                vec3 centre=MODELVIEW_MATRIX[3].xyz;
                centre+=VIEW_MATRIX[1].xyz*(.18+age*(spray?.6:grass?.83:gravel?1.7:1.55));
                centre-=MODELVIEW_MATRIX[2].xyz*age*(2.-age)*1.3;
                centre+=MODELVIEW_MATRIX[0].xyz*sin(phase)*age*2.;
                float width=(grass||gravel?1.45:.73)+(gravel?3.9:2.55)*age;
                VERTEX=centre+vec3(VERTEX.xy*vec2(1.,.79)*width,0.);
                // Thin close to the camera so the cockpit stays readable.
                puff=vec4(d.y*(1.-age)*(1.-age)*smoothstep(1.,4.,-centre.z),
                    phase,age,spray?.36:grass?.49:gravel?.65:.42);
            }
        }
        void fragment() {
            vec2 p=2.*UV-1.;
            float w=max(0.,1.-dot(p,p));
            float eddy=.83+.17*sin(7.*p.x+puff.y+puff.z*4.)*cos(8.*p.y-puff.z*3.);
            ALPHA=puff.x*puff.w*w*w*eddy;
            ALBEDO=tint;
        }
        """ };

    // During the automatic rewind keep later tyre marks and dust invisible.
    // The live ring stays intact and resumes its own clock on dispatch.
    void IncidentMarks(int tick)
    {
        if(incidentMarkTick==tick) return;
        incidentMarkTick=tick;
        markMaterial.SetShaderParameter(incidentClock,tick);
        if(tick>=0) livePlume.ShowAt(tick);
        else livePlume.Clear();
    }
    // Compatibility stores each instance component as a half float. Birth
    // seconds lost a quarter second of precision after four minutes. Three
    // exactly representable integers retain all 31 tick bits and the surface.
    static Color TreadData(int tick,float opacity,int surface)=>
        new(tick&2047,opacity,((tick>>22)<<2)|surface,(tick>>11)&2047);

    bool stamping;
    bool showGuide, raceGuide=true, tvGuide;
    bool CurrentGuide=>!comparisonMesh.Visible && (angle==Chase.Director?tvGuide:raceGuide);
    RaceLine? guide;
    float[] brakeSpeeds=[];
    static StandardMaterial3D Paint(bool translucent=false) => new()
    {
        ShadingMode=BaseMaterial3D.ShadingModeEnum.Unshaded,
        VertexColorUseAsAlbedo=true,
        CullMode=BaseMaterial3D.CullModeEnum.Disabled,
        Transparency=translucent?BaseMaterial3D.TransparencyEnum.Alpha:BaseMaterial3D.TransparencyEnum.Disabled
    };
    void InitRoutes()
    {
        AddChild(route);
        route.CastShadow=GeometryInstance3D.ShadowCastingSetting.Off;
        var line=new ShaderMaterial { Shader=RaceCar.GroundOverlayShader(this) };
        line.SetShaderParameter("racing_line",true);
        route.MaterialOverride=line;
        AddChild(comparisonMesh);
        comparisonMesh.Multimesh=new MultiMesh
        {
            TransformFormat=MultiMesh.TransformFormatEnum.Transform3D, UseColors=true,
            Mesh=new PlaneMesh { Size=Vector2.One, Material=Paint() }
        };
        AddChild(rubber);
        // Use the simulation clock so pause and replay cannot age the marks.
        // Instance data carries birth time, opacity and the loose surface.
        markMaterial.Shader=new Shader { Code="""
            shader_type spatial;
            render_mode unshaded, cull_disabled, depth_draw_never, skip_vertex_transform;
            uniform int mark_clock;
            uniform int incident_clock = -1;
            varying vec4 tread;
            void vertex() {
                tread=INSTANCE_CUSTOM;
                int birth=int(tread.x)+(int(tread.w)<<11)+((int(tread.z)>>2)<<22);
                tread.z=float(int(tread.z)&3);
                if(incident_clock>=0 && birth>incident_clock) tread.y=0.;
                int now=incident_clock>=0 ? incident_clock : mark_clock;
                float age=max(0.,float(now-birth)/120.);
                VERTEX=(MODELVIEW_MATRIX*vec4(VERTEX,1.)).xyz;
                tread.y*=1.-(tread.z>0.?smoothstep(3.,16.,age):smoothstep(12.,38.,age));
            }
            void fragment() {
                vec2 p=2.*UV-1.;
                if (tread.z>0.) {
                    // The compressed strip stays on the terrain after
                    // the airborne wake has dispersed.
                    float edge=1.-smoothstep(.42,1.,abs(p.x));
                    float ridges=.72+.28*sin(p.x*13.+.8*sin(p.y*8.));
                    // Feather the 4% overlap between adjacent strips.
                    ALPHA=tread.y*edge*ridges*(1.-smoothstep(.92,1.,abs(p.y)));
                    ALBEDO=tread.z>1.5 ? vec3(.26,.19,.12) : vec3(.13,.17,.06);
                } else {
                    float edge=1.-smoothstep(.72,1.,abs(p.x));
                    float grooves=.88+.12*sin(p.x*19.);
                    ALPHA=tread.y*edge*grooves;
                    ALBEDO=vec3(.024,.027,.031);
                }
            }
            """ };
        rubber.Multimesh=new MultiMesh
        {
            TransformFormat=MultiMesh.TransformFormatEnum.Transform3D, UseCustomData=true,
            Mesh=new PlaneMesh { Size=Vector2.One, Material=markMaterial },
            InstanceCount=MarkLimit, VisibleInstanceCount=0
        };
        MaterialWarmup.Submit(this,rubber.Multimesh);
        livePlume=new(rubber,plumeShader);
        MaterialWarmup.Submit(this,livePlume.Particles);
    }
    void RefreshLine(bool fast)
    {
        route.Visible=false;
        guide=null;
        if (showGuide && !fast && track.Closed && layout.Length>=10) BuildLine();
    }
    void ToggleGuide()
    {
        if (!track.Closed || layout.Length<10) { Notify("Close the circuit for a racing line"); return; }
        if(view==View.Race && comparisonMesh.Visible)
        {
            comparisonMesh.Visible=false;
            if(angle==Chase.Director) tvGuide=true; else raceGuide=true;
        }
        else if(view==View.Race && angle==Chase.Director) tvGuide=!tvGuide;
        else if(view==View.Race) raceGuide=!raceGuide;
        else showGuide=!showGuide;
        if ((view==View.Race?CurrentGuide:showGuide) && guide==null) BuildLine();
        route.Visible=view==View.Race?CurrentGuide:showGuide;
        QueueRedraw();
    }
    static readonly Color GoColor=new("55ee8c"), SlowColor=new("ff3749"), CoastColor=new("ffca47");
    void BuildLine()
    {
        guide = new RaceLine(track,layout);
        DrawRoute(guide.Positions);
    }
    V[]? displayedLine,displayedReference;
    void DrawRoute(V[] p,V[]? reference=null,HotLap? live=null,bool samePath=false)
    {
        if(guide==null) return;
        displayedLine=p;
        displayedReference=reference;
        var car=Vehicle.For(carClass);
        if(live==null)
            brakeSpeeds=HotLap.BrakingFor(car).Estimate(layout,p,car.Power,car.DriveForce,car.Mass+.5f*car.FuelMass);
        else
        {
            if(brakeSpeeds.Length!=p.Length) brakeSpeeds=new float[p.Length];
            live.GuideSpeeds(p,brakeSpeeds);
        }
        bool ReferenceAt(int i)=>reference!=null && i%5 is 0 or 2 &&
            V.DistanceSquared(reference[i],p[i])>.5f && V.DistanceSquared(reference[i+1],p[i+1])>.5f;
        int segments=p.Length-1;
        int quads=segments-segments/5+guide.Sectors.Length;
        if(reference!=null)
            for(int i=0;i<segments;i++) if(ReferenceAt(i)) ++quads;
        // Reuse the banked ribbon. Repaint only when a cue actually changes,
        // and upload the mesh in one batch instead of calling Godot per vertex.
        if(routePoints.Length!=quads*4)
        {
            routePoints=new Vector3[quads*4];
            routeUV=new Vector2[quads*4];
            routeTints=new Color[quads*4];
            routeFaces=new int[quads*6];
            for(int k=0;k<quads;k++)
            {
                int j=k*6, v=k*4;
                routeFaces[j]=routeFaces[j+3]=v;
                routeFaces[j+1]=v+1;
                routeFaces[j+2]=routeFaces[j+4]=v+2;
                routeFaces[j+5]=v+3;
            }
            samePath=false;
        }
        int vertex=0;
        bool changed=!samePath;
        void Point(V pos,Color c,float height,float side,float zone)
        {
            if(!samePath) routePoints[vertex]=World(pos,height+.065f);
            if(c!=routeTints[vertex]) changed=true;
            routeTints[vertex]=c;
            routeUV[vertex++]=new(side,zone);
        }
        void Quad(V a,V b,V c,V d,Color color,float start,float end,float left,float right,float zone)
        {
            Point(a,color,start-left,-1,zone); Point(b,color,start+left,1,zone); Point(c,color,end+right,1,zone);
            Point(d,color,end-right,-1,zone);
        }
        for (int i=0;i<p.Length-1;i++)
        {
            var a=layout.Road[i]; var b=layout.Road[i+1];
            if (i%5==4) continue;
            var cue=live==null
                ? HotLap.Cue(brakeSpeeds[i],brakeSpeeds[i+1],V.Distance(p[i],p[i+1]),car.TopSpeed)
                : live.LiveCue(p,brakeSpeeds,i);
            Color tint=cue==HotLap.GuideCue.Brake?SlowColor:cue==HotLap.GuideCue.Coast?CoastColor:GoColor;
            V rightA=SurfaceMap.Right(a.Tangent),rightB=SurfaceMap.Right(b.Tangent);
            float da=CircuitWorld.BankGrade(a),db=CircuitWorld.BankGrade(b);
            void Ribbon(V[] path,float radius,Color color,float zone)
            {
                V from=path[i],to=path[i+1],r1=rightA*radius,r2=rightB*radius;
                Quad(from-r1,from+r1,to+r2,to-r2,color,
                    a.Height+V.Dot(from-a.Position,rightA)*da,b.Height+V.Dot(to-b.Position,rightB)*db,
                    da*radius,db*radius,zone);
            }
            Ribbon(p,.54f,tint,tint==GoColor?0:1);
            // Same mesh and bank as the live line. Only paint the previous
            // line where there is room for a distinct, thin dashed stroke.
            if(ReferenceAt(i)) Ribbon(reference!,.15f,AiPaint,1);
        }
        for(int i=0;i<guide.Sectors.Length;i++)
        {
            float d=guide.Sectors[i];
            var a=OnLap(layout.StartDistance+d);
            var b=OnLap(layout.StartDistance+d+1);
            V r=SurfaceMap.Right(b-a)*(Geometry.WidthAt(layout,layout.StartDistance+d)*.5f+1);
            Quad(a-r,a+r,b+r,b-r,SectorColours[i+1],Geometry.HeightAt(layout,layout.StartDistance+d),
                Geometry.HeightAt(layout,layout.StartDistance+d+1),
                -r.Length()*MathF.Tan(Mathf.DegToRad(Geometry.BankingAt(layout,layout.StartDistance+d))),
                -r.Length()*MathF.Tan(Mathf.DegToRad(Geometry.BankingAt(layout,layout.StartDistance+d+1))),2);
        }
        if(!changed) return;
        var old=routeMesh;
        route.Mesh=routeMesh=CircuitWorld.UploadMesh(routePoints,routeTints,routeUV,routeFaces);
        old?.Dispose();
        route.Visible=true;
    }
    void SectorPins()
    {
        if (!showGuide || guide==null || !Plan) return;
        for(int i=0;i<2;i++)
        {
            float d=layout.StartDistance+guide.Sectors[i];
            Vector2 a=Project(OnLap(d));
            var dir=(Project(OnLap(d+2))-a).Normalized();
            Vector2 p=a+dir.Orthogonal()*39;
            DrawLine(a,p,Ink,1.8f,true);
            Rect2 sign=new(p-new Vector2(18,12),new(36,24));
            Box(sign,SectorColours[i+1],6); Center("S"+(i+2),sign,12,Shade,bold);
        }
        var first=new Rect2(Project(OnLap(layout.StartDistance))-new Vector2(18,44),new(36,24));
        Box(first,SectorColours[0],6); Center("S1",first,12,Shade,bold);
    }

    void LeaveMarks() => LeaveMarks(race.Tyres);
    void LeaveMarks(TyreContact contact)
    {
        if(!stamping) patchMask=0;
        int previous=patchMask;
        patchMask=0;
        var mm=rubber.Multimesh;
        markTick++;
        if(markTick%12==0 && mm.VisibleInstanceCount>0)
        {
            markMaterial.SetShaderParameter(markClock,markTick);
            if(markTick-lastMarkTick>38*120) mm.VisibleInstanceCount=mark=0;
        }
        if(contact.Speed<3 || inRecovery || race.ServiceRemaining>0 ||
            contact.Scrub<.24f && contact.Grass+contact.Gravel==0)
        { stamping=false; livePlume.ShowAt(markTick); return; }
        var vehicle=Vehicle.For(carClass);
        float staticLoad=vehicle.Mass*Vehicle.Gravity*.25f;
        for(int i=0;i<4;i++)
        {
            var patch=race.Patch(i);
            if(race.Wheel(i) is WheelDamage.Detached or WheelDamage.Hanging || patch.Load<=0) continue;
            bool loose=patch.Surface is Surface.Grass or Surface.Gravel;
            if(!loose && (patch.Scrub<.24f || !patch.Rubber || race.BareRim(i))) continue;
            float relative=Math.Clamp(patch.Load/staticLoad,.15f,1.35f);
            float strength=loose ? .42f*Mathf.SmoothStep(3,34,contact.Speed)*(1-patch.Water) :
                .74f*Mathf.SmoothStep(.22f,.96f,patch.Scrub)*(1-.91f*patch.Water);
            float opacity=Math.Min(.85f,strength*relative);
            if(opacity<.012f) continue;
            int bit=1<<i;
            patchMask|=bit;
            var a=lastPatch[i];
            var b=patch.Position;
            var delta=b-a;
            float length=delta.LengthSquared();
            if((previous&bit)!=0 && patch.Surface==lastSurface[i] && length<4)
            {
                if(length<(loose?1.44f:.09f)) continue;
                float width=carClass switch {
                    CarClass.Formula=>i>=2?.4f:Variant==1?.235f:.34f,
                    CarClass.GT=>i>=2?.305f:.285f, CarClass.Truck=>i>=2?.42f:.36f,
                    CarClass.ClioCup=>.205f, CarClass.FunCup=>.195f,_=>.27f };
                V across=V.Normalize(SurfaceMap.Right(delta))*(width*(.72f+.24f*relative));
                int road=VehicleRoadIndex;
                float h1=DrivingHeight(a,road),h2=DrivingHeight(b,road);
                float rise=patch.Surface switch {Surface.Kerb=>.085f, Surface.WhiteLine=>.045f, _=>0};
                var basis=new Basis(World(across,DrivingHeight(a+across,road)-h1),Vector3.Up,World(-delta,h1-h2)*1.04f);
                var pose=new Transform3D(basis,World((a+b)*.5f,.024f+rise+(h1+h2)*.5f));
                int surface=loose?patch.Surface==Surface.Gravel?2:1:0;
                mm.SetInstanceTransform(mark,pose);
                mm.SetInstanceCustomData(mark,TreadData(markTick,opacity,surface));
                if(loose)
                    livePlume.Emit(markTick,pose,opacity,surface==2?Wake.Gravel:Wake.Grass);
                else
                {
                    float heat=Mathf.SmoothStep(.39f,.88f,patch.Scrub)*Mathf.SmoothStep(4,23,contact.Speed);
                    livePlume.Emit(markTick,pose,heat*Math.Min(1,relative+.16f),patch.Water>.12f?Wake.Spray:Wake.Smoke);
                }
                if(practice==null && !recordRace) liveTape?.Stamp(new(markTick,pose,opacity,surface));
                mm.VisibleInstanceCount=Math.Max(mm.VisibleInstanceCount,mark+1);
                mark=(mark+1)%MarkLimit;
                lastMarkTick=markTick;
            }
            lastPatch[i]=b;
            lastSurface[i]=patch.Surface;
        }
        stamping=patchMask!=0;
        livePlume.ShowAt(markTick);
    }
}
