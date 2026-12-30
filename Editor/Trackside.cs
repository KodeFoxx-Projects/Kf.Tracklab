using Godot;
using System;
using System.Collections.Generic;
using V = System.Numerics.Vector2;

namespace TrackLab;

/// <summary>Road-relative placement of the CC0 Kenney circuit props. Shares one mesh per model.</summary>
public partial class Trackside : Node3D
{
    public override void _Ready()
    {
        // Imported models use standard materials. The procedural landscape and cars
        // supply their own lighting, so this key light only affects the kit.
        AddChild(new DirectionalLight3D
        {
            RotationDegrees=new Vector3(-52,-38,0), LightEnergy=1.15f,
            LightColor=new Color("fff5df")
        });
    }
    readonly Dictionary<string,Group> groups = new();
    CircuitWorld terrain=null!;
    readonly ClearanceMap clear = new();
    readonly List<Vector3> crowds = new();
    sealed class Group
    {
        public readonly List<(MultiMesh mesh,Transform3D local)> Parts=new();
        public readonly List<Transform3D> Instances=new();
        public Aabb Bounds;
        float[] buffer=[];
        public void Flush()
        {
            int count=Instances.Count;
            foreach (var (mesh,local) in Parts)
            {
                if (mesh.InstanceCount<count) mesh.InstanceCount=count;
                mesh.VisibleInstanceCount=count;
                if(count==0) continue;
                int needed=mesh.InstanceCount*12;
                if(buffer.Length!=needed) buffer=new float[needed];
                for (int i=0;i<count;i++)
                {
                    var t=Instances[i]*local;
                    int o=i*12;
                    var b=t.Basis;
                    buffer[o]=b.X.X; buffer[o+1]=b.Y.X; buffer[o+2]=b.Z.X; buffer[o+3]=t.Origin.X;
                    buffer[o+4]=b.X.Y; buffer[o+5]=b.Y.Y; buffer[o+6]=b.Z.Y; buffer[o+7]=t.Origin.Y;
                    buffer[o+8]=b.X.Z; buffer[o+9]=b.Y.Z; buffer[o+10]=b.Z.Z; buffer[o+11]=t.Origin.Z;
                }
                mesh.Buffer=buffer;
            }
            Instances.Clear();
        }
    }

    // Keep a bright sun from clipping the kit's painted walls. Match the
    // circuit's bounded fill and sun response while retaining cast shadows.
    readonly Shader kitLight=new() { Code="""
        shader_type spatial;
        render_mode ambient_light_disabled, fog_disabled;
        uniform vec4 paint : source_color;
        uniform bool coloured;
        uniform sampler2D decal : source_color, hint_default_white;
        uniform float haze;
        uniform float cloud;
        uniform float darkness;
        void fragment() {
            // Compatibility applies environment fog again in the light pass.
            // Blend one layer, at the same distance as the adjoining circuit.
            float mist=PROJECTION_MATRIX[3][3]>.5 ? 0. : 1.-exp(-max(0.,length(VERTEX)-12.)*haze);
            vec3 veil=vec3(.697,.704,.772);
            vec3 base=paint.rgb*texture(decal,UV).rgb;
            if(coloured) base*=OUTPUT_IS_SRGB?pow(COLOR.rgb,vec3(1./2.2)):COLOR.rgb;
            ALBEDO=mix(base,OUTPUT_IS_SRGB?veil:pow(veil,vec3(2.2)),mist);
            ALBEDO*=mix(vec3(1.),vec3(.26,.35,.53),darkness);
        }
        void light() {
            if(LIGHT_IS_DIRECTIONAL) {
                float direct=clamp(dot(normalize(NORMAL),LIGHT),0.,1.)*ATTENUATION;
                vec3 light=vec3(.43,.5,.61)+vec3(.48,.39,.25)*direct;
                light=mix(light,vec3(.67,.73,.81),cloud);
                DIFFUSE_LIGHT+=OUTPUT_IS_SRGB?light:pow(light,vec3(2.2));
            }
        }
        """ };
    readonly Dictionary<(bool Coloured,Color Paint,Texture2D? Decal),ShaderMaterial> sharedPropPaint=new();
    Mesh TracksideMesh(Mesh source,bool coloured=false)
    {
        var mesh=(Mesh)source.Duplicate();
        for(int i=0;i<mesh.GetSurfaceCount();i++)
        {
            if(mesh.SurfaceGetMaterial(i) is not StandardMaterial3D original) continue;
            var linear=original.AlbedoColor.SrgbToLinear();
            var key=(coloured,linear,original.AlbedoTexture);
            if(!sharedPropPaint.TryGetValue(key,out var paint))
            {
                paint=new ShaderMaterial { Shader=kitLight };
                if(coloured) paint.SetShaderParameter("coloured",true);
                propPaint.Add(paint);
                paint.SetShaderParameter("haze",propHaze);
                paint.SetShaderParameter("cloud",propCloud);
                paint.SetShaderParameter(CircuitWorld.DarknessParam,propDarkness);
                paint.SetShaderParameter("paint",linear);
                if(original.AlbedoTexture!=null) paint.SetShaderParameter("decal",original.AlbedoTexture);
                sharedPropPaint[key]=paint;
            }
            mesh.SurfaceSetMaterial(i,paint);
        }
        return mesh;
    }
    readonly List<ShaderMaterial> propPaint=new();
    float propHaze,propCloud,propDarkness;
    public override void _Process(double delta)
    {
        if(terrain==null || !Visible) return;
        if(propDarkness!=terrain.Darkness)
        {
            propDarkness=terrain.Darkness;
            foreach(var paint in propPaint) paint.SetShaderParameter(CircuitWorld.DarknessParam,propDarkness);
        }
        if(Math.Abs(terrain.StandCloud-propCloud)<.01f) return;
        propCloud=terrain.StandCloud;
        foreach(var paint in propPaint) paint.SetShaderParameter("cloud",propCloud);
    }

    Group Read(string name)
    {
        if (groups.TryGetValue(name,out var cached)) return cached;
        var scene=GD.Load<PackedScene>($"res://Assets/Trackside/{name}.glb").Instantiate<Node3D>();
        var group=groups[name]=new Group();
        void Collect(Node3D node,Transform3D parent)
        {
            var local=parent*node.Transform;
            if (node is MeshInstance3D part)
            {
                var bounds=local*part.GetAabb();
                group.Bounds=group.Parts.Count==0 ? bounds : group.Bounds.Merge(bounds);
                var mesh=new MultiMesh {TransformFormat=MultiMesh.TransformFormatEnum.Transform3D, Mesh=TracksideMesh(part.Mesh)};
                group.Parts.Add((mesh,local));
                var instance=new MultiMeshInstance3D{ Multimesh=mesh, Name=name };
                AddChild(instance);
            }
            foreach (var child in node.GetChildren()) if (child is Node3D m) Collect(m,local);
        }
        Collect(scene,Transform3D.Identity);
        scene.Free();
        return group;
    }
    static Vector3 Point(V p,float y=0) => new(p.X,y,p.Y);
    void Place(string id,V p,V front,float width,float height,float depth,float lift=0)
    {
        var group=Read(id);
        var bounds=group.Bounds;
        var basis=new Basis(Point(-SurfaceMap.Right(front)),Vector3.Up,Point(front))
            .ScaledLocal(new Vector3(width,height,depth)/bounds.Size);
        var origin=Point(p,terrain.HeightAt(p)-.47f+lift) - basis*(bounds.GetCenter()-new Vector3(0,bounds.Size.Y/2,0));
        group.Instances.Add(new Transform3D(basis,origin));
    }
    internal float Attendance=>terrain?.Attendance??.72f;
    public float CrowdGain(V position)
    {
        float nearest=float.PositiveInfinity;
        foreach(var c in crowds) nearest=Math.Min(nearest,V.DistanceSquared(position,new V(c.X,c.Z)));
        return 1/(1+nearest/2900);
    }

    // The microphone hears all stands. Blend their bearings by intensity so
    // the stereo field cannot flip when two blocks are equally close.
    public (float Gain,float Pan) StandMix(Vector3 listener,Vector3 right)
    {
        float total=0,bearing=0,peak=0;
        foreach(var c in crowds)
        {
            var delta=c-listener;
            float distance2=delta.LengthSquared();
            float level=1/(1+distance2/2900);
            float power=level*level;
            peak=Math.Max(peak,level);
            total+=power;
            bearing+=power*delta.Dot(right)/MathF.Sqrt(distance2+16*16);
        }
        return (peak,.74f*bearing/Math.Max(.0001f,total));
    }
    public void Build(Circuit c,Layout layout,CircuitWorld terrain)
    {
        this.terrain=terrain;
        Visible=true;
        float haze=c.VenueId==Antwerp.Id ? .00155f : c.Forest ? .0034f : .0026f;
        if(propHaze!=haze)
        {
            propHaze=haze;
            foreach(var paint in propPaint) paint.SetShaderParameter("haze",haze);
        }
        crowds.Clear();
        terrain.BeginOuterStands();
        foreach(var g in groups.Values) g.Instances.Clear();
        if (layout.Pit.Length>1)
        {
            clear.Build(layout,c.Width*.5f,c.Forest,c.VenueId==Antwerp.Id);
            Arrange(c,layout);
        }
        BuildEquipment(c,layout);
        foreach(var g in groups.Values) g.Flush();
    }
    void Arrange(Circuit c,Layout l)
    {
        var pit=l.Pit;
        float len=pit[^1].Distance;
        var center=SurfaceMap.AtDistance(pit,len*.5f);
        var forward=pit[0].Tangent;
        var side=SurfaceMap.Right(forward)*l.PitSide;
        int bays=Math.Min(18,(int)(len*.46f/12));
        float half=bays*6;
        foreach(var p in terrain.MainStands) crowds.Add(Point(p,terrain.HeightAt(p)+4));
        if(c.VenueId is Snetterton.Id or Kyalami.Id or Fiorano.Id or Lommel.Id or Daytona.Id) return; // Fixed sites around the pits and stands.
        // Keep a gap beside the active service bay and its approach.
        if (len>145 && c.VenueId!=Indianapolis.Id)
        {
            for(int i=-1;i<=1;i+=2)
            {
                if(i<0 && terrain.HasZolderControl) continue;
                V office=center+forward*((half+21)*i)+side*19;
                if (!clear.Fits(office,forward,31,20)) continue;
                Place(i<0?"pitsoffice":"pitsgarage",office,-side,28,i<0?14:10,18);
                if (i<0) Place("radarequipment",office,-side,6,6,5,14);
                Place("flagcheckers",office-side*11,-side,2.4f,11,.42f);
                Place("lightpostlarge",office+forward*11-side*11,-side,5,12,1.3f);
            }
            for(int i=-2;i<=2;i++)
            {
                V p=center+forward*(i*19)+side*43;
                if(clear.Fits(p,forward,19,11))
                    Place(i%2==0?"tentclosedlong":"tent",p,-side,i%2==0?18:9,6,9);
            }
        }
        // Quayside spectators and buildings are already in the city mesh.
        if(c.VenueId==Antwerp.Id) return;
        float spacing=c.Forest && l.Length>8500 ? 1050:260;
        int number=0;
        float nextSite=80;
        var road=l.Road;
        for(int i=14;i<road.Length-14;i+=6)
        {
            var s=road[i];
            if (s.Distance<nextSite || s.Segment==l.PitSegment) continue;
            if (V.Dot(road[i-14].Tangent,road[i+14].Tangent)<.992f) continue;
            if (Math.Abs(V.Dot(center-s.Position,forward))<half+105 && Math.Abs(V.Dot(center-s.Position,side))<120) continue;
            for (int j=0;j<2;j++)
            {
                int sign=(number+j)%2==0?1:-1;
                V outwards=SurfaceMap.Right(s.Tangent)*sign;
                V p=s.Position+outwards*(c.Width/2+21);
                if(c.VenueId==Indianapolis.Id && terrain.RaceControl is V tower && V.DistanceSquared(p,tower)<75*75) continue;
                if (!terrain.ClearOfProps(p,s.Tangent,91,31)) continue;
                if (!clear.Fits(p,s.Tangent,91,31) || clear.Gravel(i,sign).stop>0 ||
                    clear.Gravel(i-14,sign).stop>0 || clear.Gravel(i+14,sign).stop>0) continue;
                bool stand=number%3!=1;
                if (stand)
                {
                    for(int k=-1;k<=1;k++)
                    {
                        V seats=p+s.Tangent*20*k;
                        crowds.Add(Point(seats,terrain.HeightAt(seats)+5));
                        terrain.AddOuterStand(seats,-outwards,number%2==0);
                    }
                }
                else
                {
                    for(int k=-2;k<=2;k++)
                        Place(k%2==0?"tent":"tentclosedlong",p+s.Tangent*13*k,-outwards,k%2==0?9:16,6.4f,9);
                    Place("bannertowerred",p-s.Tangent*36,-outwards,4,16,4);
                }
                for(int k=-1;k<=1;k++)
                {
                    V pos=p-outwards*10+s.Tangent*k*12;
                    Place(k<0?"flaggreen":k>0?"flagred":"flagcheckers",pos,-outwards,2.1f,9,.45f);
                }
                Place("lightpostlarge",p+s.Tangent*34-outwards*6,-outwards,5.6f,13,1.3f);
                nextSite=s.Distance+spacing;
                number++;
                break;
            }
        }
    }
}
