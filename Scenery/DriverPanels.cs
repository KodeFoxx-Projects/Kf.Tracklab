using Godot;
using System;
using System.Collections.Generic;

namespace TrackLab;

public partial class RaceCar
{
    // Each removable part retains its original model-space coordinates. Painted
    // patterns therefore meet at the seams and survive separation unchanged.
    private sealed class Panel(MeshInstance3D mesh, Mesh original, int side, bool rear, int corner=-1)
    {
        public readonly MeshInstance3D Mesh = mesh;
        public readonly Mesh Intact = original;
        public Mesh Current { get; private set; } = original;
        public Vector3 Centre = mesh.GetAabb().GetCenter();
        public Vector3 Extent = mesh.GetAabb().Size * .5f;
        public void Shape(Mesh shape)
        {
            Mesh.Mesh=shape;
            Current=shape;
            Centre=shape.GetAabb().GetCenter();
            Extent=shape.GetAabb().Size*.5f;
        }
        public readonly int Side = side;
        public readonly bool Rear = rear;
        public readonly int Corner = corner;
        public bool Detached, Resting;
        public float PartialStep;
        public Transform3D Origin;
        public Vector3 Offset, Velocity, Spin;
        public Basis Rotation;
    }

    private Mesh? _windowShape;
    private readonly List<Panel> _parts = new(8);
    public int DetachedPartCount { get; private set; }

    private MeshInstance3D Install(Node3D owner, string name, Coachwork data, Material? material=null)
    {
        var shape=data.Mesh();
        if(_pilot is {} driver && (owner==driver || owner==_head))
        {
            driver.Surfaces.Add(shape);
            if(material!=null) driver.Visor=material;
        }
        return Install(owner,name,shape,material);
    }

    private MeshInstance3D Install(Node3D owner, string name, Mesh shape, Material? material=null)
    {
        var item = new MeshInstance3D { Name=name, Mesh=shape, MaterialOverride=material ?? _paint };
        owner.AddChild(item);
        return item;
    }

    private void FitPanels(Coachwork data)
    {
        DetachedPartCount=0;
        // Keep the managed mesh from creation through repair. Fetching it
        // back from the native node can race wrapper finalization (#194).
        _originalBody=_currentBody=data.Mesh();
        _chassis=Install(this,"Chassis",_originalBody);
        _glazing=null;
        _windowPaint=null;
        _windowShape=null;
        void Fit(string name,Coachwork part,int side=0,bool rear=false,int corner=-1)
        {
            var shape=part.Mesh();
            _parts.Add(new Panel(Install(this,name,shape),shape,side,rear,corner));
        }
        Fit("Front",data.Front);
        Fit("Rear",data.Rear,rear:true);
        LeftReflector=data.Mirror(-1).PrepareReflector();
        data.Mirror(1).PrepareReflector();
        Fit("LeftMirror",data.Mirror(-1),-1);
        Fit("RightMirror",data.Mirror(1),1);
        for(int i=0;i<4;i++)
        {
            var links=data.Linkage(i);
            int side=(i&1)==0?-1:1;
            if(links.Empty)
            {
                // In the covered cars the control arms sit behind the arch.
                // Keep both mounts inside the wheel well on the narrower GTs.
                var hub=_wheelStates[i].Seat;
                var joint=hub+new Vector3(-side*.108f,-.09f,0);
                for(int s=-1;s<=1;s+=2)
                    links.Beam(hub+new Vector3(-side*.52f,-.14f,s*.24f),joint,.036f,Carbon);
                links.Beam(joint,hub+new Vector3(-side*.32f,.19f,.04f),.042f,Alloy);
            }
            Fit("Suspension"+i,links,side,i>=2,i);
        }
        if(data.Windows.Empty) return;

        // Glazing is a separate transparent surface. Opaque paint, side mirrors
        // and the driver all write depth before it, including in the garage.
        var glass = new ShaderMaterial { Shader = SharedShader("_tracklab_car_glass", """
            shader_type spatial;
            render_mode unshaded, cull_disabled, depth_draw_never, blend_mix;
            uniform bool interior_view = false;
            void fragment() {
                vec3 n = normalize(mat3(INV_VIEW_MATRIX) * NORMAL);
                vec3 v = normalize(mat3(INV_VIEW_MATRIX) * VIEW);
                float grazing = pow(clamp(1.0-abs(dot(v,n)),0.0,1.0),2.0);
                float sky = smoothstep(-0.15,0.65,reflect(-v,n).y);
                vec3 tint = mix(vec3(0.06,0.13,0.20), vec3(0.29,0.56,0.70),sky);
                ALBEDO = OUTPUT_IS_SRGB ? tint : pow(tint,vec3(2.2));
                ALPHA = interior_view ? 0.04+0.06*grazing : 0.19+0.31*grazing+0.07*sky;
            }
            """) };
        _windowPaint=glass;
        _windowShape=data.Windows.Mesh();
        var panes=Install(this,"Windows",_windowShape,glass);
        _glazing=panes;
        panes.CastShadow=GeometryInstance3D.ShadowCastingSetting.Off;
    }

    /// <summary>Separate panels on impact. Side is negative left, positive right. Speed is m/s.</summary>
    public void BreakParts(float side,float speed)=>BreakParts(side,speed,true,speed>=27);

    public void BreakParts(float side,float speed,bool front,bool rear)
    {
        if(!float.IsFinite(side) || !float.IsFinite(speed) || speed<=0) return;
        int hit = Math.Abs(side)<.16f ? 0 : Math.Sign(side);
        // Generated fragments are never fractured again.
        for(int i=0;i<_intactCount;i++)
        {
            var part=_parts[i];
            if(part.Corner>=0 || part.Detached || (part.Side!=0 && hit!=0 && part.Side!=hit)) continue;
            if(part.Side==0 && (part.Rear?!rear:!front)) continue;
            if(part.Side==0 && speed>=(_model==CarClass.Formula?25:34))
                SplitAero(part,hit,speed);
            Detach(part,hit,speed);
        }
    }

    private void Detach(Panel part,int hit,float speed)
    {
        float energy=Math.Clamp(Math.Abs(speed)/60f,.18f,1.3f);
        part.Detached=true;
        DetachedPartCount++;
        part.Resting=false;
        part.PartialStep=0;
        part.Origin=IsInsideTree() ? part.Mesh.GlobalTransform : Transform*part.Mesh.Transform;
        part.Offset=part.Centre;
        part.Rotation=Basis.Identity;
        int sign=part.Side!=0 ? part.Side : Math.Abs(part.Centre.X)>.13f?
            Math.Sign(part.Centre.X):(part.Rear ? -1 : 1)*(hit==0?1:hit);
        float light=part.Corner>=0 ? .71f : part.Side!=0 ? 1.32f : 1;
        part.Velocity=new Vector3(sign*(1.9f+3.1f*energy)*light,
            (1.55f+3.36f*energy)*light,-(part.Rear?8:16)*energy);
        part.Spin=new Vector3(part.Rear?4.71f:-6.13f,sign*4.44f,sign*3.1f)*light;
        if(DebrisTrack?.LastBarrierHit is { ClosingSpeed:>0 } strike)
        {
            var arm=part.Origin.Basis*part.Centre;
            var travel=strike.PointVelocity(new(arm.X,arm.Z));
            // Retain tangential momentum along the rail. A panel leaving
            // the nose may already overhang it on the contact tick.
            travel-=strike.Normal*System.Numerics.Vector2.Dot(travel,strike.Normal);
            var carry=new Vector3(travel.X,0,travel.Y)*.49f;
            part.Velocity+=part.Origin.Basis.Transposed()*carry;
            SweepPanel(part,part.Origin.Origin);
        }
        part.Mesh.TopLevel=true;
        part.Mesh.Transform=part.Origin*new Transform3D(Basis.Identity,part.Offset-part.Centre);
    }

    // Rotation changes the projected extent every step. Sweep a conservative
    // bounding sphere, then reflect only the inward velocity in world space.
    // This is a visual response and cannot cause another damage event.
    void SweepPanel(Panel part,Vector3 from)
    {
        var next=part.Origin*part.Offset;
        if(!DebrisTrack!.DebrisContact(new(from.X,from.Z),new(next.X,next.Z),
            part.Extent.Length(),out var normal,out var clear)) return;
        var inverse=part.Origin.Basis.Transposed();
        part.Offset+=inverse*new Vector3(clear.X-next.X,0,clear.Y-next.Z);
        var n=inverse*new Vector3(normal.X,0,normal.Y);
        part.Velocity-=n*(1.24f*Math.Min(0,n.Dot(part.Velocity)));
        part.Spin*=.81f;
    }

    /// <summary>Advance only while driving. Tumble on the same clock as impacts and replays.</summary>
    public void TickDebris(float delta,bool wheels=true)
    {
        if(delta<=0) return;
        if(wheels) RollWheels(delta);
        if(DetachedPartCount==0) return;
        foreach(var part in _parts)
        {
            if(!part.Detached || part.Resting || !part.Mesh.Visible) continue;
            const float dt=1f/120;
            part.PartialStep+=delta*120;
            int steps=(int)part.PartialStep;
            part.PartialStep-=steps;
            // Dense suspension arms carry further than fluttering shell
            // fragments and mirrors. Drag grows with the square of speed.
            float drag=part.Corner>=0 ? .009f : part.Side!=0 ? .07f : .026f;
            var up=DebrisHeight==null ? Vector3.Up : part.Origin.Basis.Transposed()*Vector3.Up;
            for(int i=0;i<steps;i++)
            {
                part.Velocity/=1+drag*part.Velocity.Length()*dt;
                part.Velocity-=up*(9.81f*dt);
                var previous=part.Offset;
                part.Offset+=part.Velocity*dt;
                if(DebrisTrack!=null) SweepPanel(part,part.Origin*previous);
                part.Rotation=Basis.FromEuler(part.Spin*dt)*part.Rotation;
                // Support the lowest rotated corner on the actual terrain.
                // Hold settled parts until the track is cleared or repaired.
                var rot=part.Origin.Basis*part.Rotation;
                float floor=.015f+part.Extent.Dot(new Vector3(rot.X.Y,rot.Y.Y,rot.Z.Y).Abs());
                var position=part.Origin*part.Offset;
                float depth=DebrisHeight==null ? floor-part.Offset.Y :
                    DebrisHeight(new(position.X,position.Z))+floor-position.Y;
                if(depth<=0) continue;
                part.Offset+=up*depth;
                float impact=-part.Velocity.Dot(up);
                if(impact<=0) continue;
                var (bounce,braking)=DebrisTrack?.DebrisSurface(new(position.X,position.Z)) switch
                {
                    Surface.Gravel => (.05f,17f),
                    Surface.Grass => (.14f,9f),
                    _ => (.31f,5.5f)
                };
                // Lose speed on each landing, then skid until friction
                // brings the fragment to rest. Never freeze in mid-air.
                part.Velocity+=up*impact;
                float loss=braking*(dt+Math.Max(0,impact-.72f)*.075f);
                part.Velocity*=Math.Max(0,1-loss/Math.Max(.001f,part.Velocity.Length()));
                part.Spin/=1+.7f*loss;
                if(impact>.72f) part.Velocity+=up*(impact*bounce);
                if(part.Velocity.LengthSquared()<.01f && part.Spin.LengthSquared()<.01f)
                {
                    part.Resting=true;
                    break;
                }
            }
            var tumble = new Transform3D(part.Rotation,part.Offset-part.Rotation*part.Centre);
            part.Mesh.Transform=part.Origin*tumble;
        }
    }

    public void Repair()
    {
        RestoreShell();
        foreach(var part in _parts)
        {
            if(part.Current!=part.Intact) part.Shape(part.Intact);
            if(!part.Detached) continue;
            part.Detached=false;
            part.Mesh.TopLevel=false;
            part.Mesh.Transform=Transform3D.Identity;
            part.Mesh.Show();
        }
        DetachedPartCount=0;
        RestoreDamage();
        ResetBrakes();
    }
}
