using Godot;
using System;
using V = System.Numerics.Vector2;

namespace TrackLab;
public partial class Studio
{
    readonly MeshInstance3D route = new() { Visible=false, Name="RacingLine" };
    readonly ImmediateMesh trace = new();
    readonly MultiMeshInstance3D rubber = new() { Name="TyreMarks" };
    const int MarkLimit=4096;
    int mark;
    V oldTyres, oldRight;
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
        route.Mesh=trace;
        route.CastShadow=GeometryInstance3D.ShadowCastingSetting.Off;
        route.MaterialOverride=new ShaderMaterial { Shader=new Shader { Code="""
            shader_type spatial;
            render_mode unshaded, cull_disabled, depth_draw_never;
            void fragment() {
                ALBEDO=OUTPUT_IS_SRGB?COLOR.rgb:pow(COLOR.rgb,vec3(2.2));
                // Leave plan and sector bars solid. In chase view let the
                // asphalt show through under the car and outline the path
                // ahead. Keep brake and coast cues stronger than green.
                float opacity=1.;
                if(PROJECTION_MATRIX[3][3]<.5 && UV.y<1.5) {
                    float metres=length(VERTEX);
                    float near_fade=smoothstep(2.8,11.,metres);
                    float far_fill=smoothstep(12.,36.,metres);
                    float edge=abs(UV.x);
                    float rail=smoothstep(.48,.71,edge)*(1.-smoothstep(.76,1.,edge));
                    float fill=.26+.19*UV.y+.32*rail;
                    opacity=near_fade*mix(fill,.76+.14*UV.y,far_fill);
                }
                ALPHA=opacity;
            }
            """ }};
        AddChild(comparisonMesh);
        comparisonMesh.Multimesh=new MultiMesh
        {
            TransformFormat=MultiMesh.TransformFormatEnum.Transform3D, UseColors=true,
            Mesh=new PlaneMesh { Size=Vector2.One, Material=Paint() }
        };
        AddChild(rubber);
        rubber.Multimesh=new MultiMesh
        {
            TransformFormat=MultiMesh.TransformFormatEnum.Transform3D, UseColors=true,
            Mesh=new PlaneMesh { Size=Vector2.One, Material=Paint(true) },
            InstanceCount=MarkLimit, VisibleInstanceCount=0
        };
        MaterialWarmup.Submit(this,rubber.Multimesh);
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
    V[]? displayedLine;
    void DrawRoute(V[] p)
    {
        if(guide==null) return;
        displayedLine=p;
        var car=Vehicle.For(carClass);
        brakeSpeeds=HotLap.BrakingFor(car).Estimate(layout,p,car.Power,car.DriveForce,car.Mass+.5f*car.FuelMass);
        trace.ClearSurfaces();
        trace.SurfaceBegin(Mesh.PrimitiveType.Triangles);
        void Point(V pos,Color c,float height,float side,float zone)
        {
            trace.SurfaceSetColor(c);
            trace.SurfaceSetUV(new(side,zone));
            trace.SurfaceAddVertex(World(pos,height+.065f));
        }
        void Quad(V a,V b,V c,V d,Color color,float start,float end,float left,float right,float zone)
        {
            Point(a,color,start-left,-1,zone); Point(b,color,start+left,1,zone); Point(c,color,end+right,1,zone);
            Point(a,color,start-left,-1,zone); Point(c,color,end+right,1,zone); Point(d,color,end-right,-1,zone);
        }
        for (int i=0;i<p.Length-1;i++)
        {
            var a=layout.Road[i]; var b=layout.Road[i+1];
            if (i%5==4) continue;
            float acc=(brakeSpeeds[i+1]-brakeSpeeds[i])*brakeSpeeds[i]/Math.Max(.1f,b.Distance-a.Distance);
            Color tint=acc< -2? SlowColor : acc<1 && brakeSpeeds[i]<50 ? CoastColor : GoColor;
            V r1=SurfaceMap.Right(a.Tangent)*.54f, r2=SurfaceMap.Right(b.Tangent)*.54f;
            float da=CircuitWorld.BankGrade(a),db=CircuitWorld.BankGrade(b);
            Quad(p[i]-r1,p[i]+r1,p[i+1]+r2,p[i+1]-r2,tint,
                a.Height+V.Dot(p[i]-a.Position,SurfaceMap.Right(a.Tangent))*da,
                b.Height+V.Dot(p[i+1]-b.Position,SurfaceMap.Right(b.Tangent))*db,da*.54f,db*.54f,tint==GoColor?0:1);
        }
        for(int i=0;i<guide.Sectors.Length;i++)
        {
            float d=guide.Sectors[i];
            var a=OnLap(layout.StartDistance+d);
            var b=OnLap(layout.StartDistance+d+1);
            V r=SurfaceMap.Right(b-a)*(track.Width*.5f+1);
            Quad(a-r,a+r,b+r,b-r,SectorColours[i+1],Geometry.HeightAt(layout,layout.StartDistance+d),
                Geometry.HeightAt(layout,layout.StartDistance+d+1),
                -r.Length()*MathF.Tan(Mathf.DegToRad(Geometry.BankingAt(layout,layout.StartDistance+d))),
                -r.Length()*MathF.Tan(Mathf.DegToRad(Geometry.BankingAt(layout,layout.StartDistance+d+1))),2);
        }
        trace.SurfaceEnd();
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
        if (contact.Scrub<.24f || race.Surface is Surface.Grass or Surface.Gravel or Surface.Pit)
        { stamping=false; return; }
        var dir=race.Forward;
        V right=SurfaceMap.Right(dir)*(carClass==CarClass.Truck?1f:.82f);
        V tyres=race.Position-dir*(carClass switch {CarClass.Truck=>1.8f,CarClass.ClioCup=>1.29f,CarClass.M2CS=>1.35f,_=>1.38f});
        if (stamping && V.DistanceSquared(oldTyres,tyres)<.16f) return;
        if (stamping && V.DistanceSquared(oldTyres,tyres)<64)
        {
            var mm=rubber.Multimesh;
            for (int side=-1;side<=1;side+=2)
            {
                V a=oldTyres+oldRight*side,b=tyres+right*side;
                V delta=b-a;
                if (delta.LengthSquared()<.0001f) continue;
                V x=V.Normalize(SurfaceMap.Right(delta))*(carClass==CarClass.Truck?.43f:.31f);
                float h1=world.HeightAt(a), h2=world.HeightAt(b);
                var basis=new Basis(World(x,world.HeightAt(a+x)-h1),Vector3.Up,World(-delta,h1-h2)*1.06f);
                mm.SetInstanceTransform(mark,new Transform3D(basis,World((a+b)*.5f,.108f+(h1+h2)*.5f)));
                mm.SetInstanceColor(mark,new Color(.035f,.04f,.05f,Math.Clamp(.25f+race.Slip*.5f+race.Brake*.22f,.2f,.85f)));
                mm.VisibleInstanceCount=Math.Max(mm.VisibleInstanceCount,mark+1);
                mark=(mark+1)%MarkLimit;
            }
        }
        oldTyres=tyres; oldRight=right; stamping=true;
    }
}
