using Godot;
using System;
using System.Collections.Generic;
using V = System.Numerics.Vector2;

namespace TrackLab;

public partial class RaceCar
{
    private class RollingPart(Vector3 seat,float width)
    {
        public readonly Vector3 Seat=seat;
        public readonly float Width=width;
        public MeshInstance3D? Shadow;
        public bool Resting;
        public float Phase, Age, Yaw, Lean, RollSpeed;
        public Vector3 Velocity, FloorPoint, Normal;
    }

    private sealed class WheelState(Vector3 seat,float width,Mesh original) : RollingPart(seat,width)
    {
        public readonly Mesh Original=original;
        public MeshInstance3D? Hub, LooseHub, Stub, Link;
        public Mesh? Shredded;
        public bool Torn, Detached, CasingClear;
        public WheelDamage Stage;
        public float Camber, Impact;
        public LoosePiece? Casing, Chip;
        public RimStrike Spark;
    }
    private sealed class LoosePiece(Vector3 seat,float width,MeshInstance3D mesh) : RollingPart(seat,width)
    {
        public readonly MeshInstance3D Mesh=mesh;
    }

    private readonly List<WheelState> _wheelStates=new(4);
    private MeshInstance3D _chassis=null!;
    private MeshInstance3D? _glazing;
    private Mesh _originalBody=null!,_currentBody=null!;
    private Transform3D _seatHome;
    private Node3D? _seatedDriver;

    /// <summary>Optional surface sampler for wheels leaving the impact plane on a hill.</summary>
    public Func<V,float>? DebrisHeight { get; set; }
    internal HotLap? DebrisTrack { get; set; }
    internal int LooseTyreCount { get; private set; }
    internal int BrokenRimCount { get; private set; }
    internal int HangingCount { get; private set; }
    public int DetachedWheelCount { get; private set; }
    public int TornTyreCount { get; private set; }
    public int DetachedLinkCount { get; private set; }
    public int DetachedHubCount { get; private set; }
    public float CrushAmount { get; private set; }

    // Keep the source meshes and their shared materials alive across axle changes.
    // A replay can request the same rim as the live car during a collection.
    readonly Dictionary<string,(Mesh Mesh,Material[] Materials)> _damageSources=new();
    readonly Dictionary<(string,float),ArrayMesh> _damageMeshes=new();
    void LoadDamageSources()
    {
        // Each car owns its wrappers, including when a previous car is retiring.
        using var scene=ResourceLoader.Load<PackedScene>("res://Assets/WheelDamage.glb",
            cacheMode:ResourceLoader.CacheMode.Ignore);
        var root=scene.Instantiate<Node3D>();
        try
        {
            foreach(MeshInstance3D part in root.FindChildren("*","MeshInstance3D",true,false))
            {
                var source=part.Mesh;
                var materials=new Material[source.GetSurfaceCount()];
                for(int i=0;i<materials.Length;i++) materials[i]=source.SurfaceGetMaterial(i);
                _damageSources.Add(part.Name.ToString(),(source,materials));
            }
        }
        finally { root.Free(); }
    }

    Mesh WheelPart(string name,float width)
    {
        if(_damageMeshes.TryGetValue((name,width),out var mesh)) return mesh;
        if(_damageSources.Count==0) LoadDamageSources();
        var (source,materials)=_damageSources[name];
        // Scale the rim mesh only. The brake disc is a child of the wheel.
        var scale=new Transform3D(Basis.FromScale(new Vector3(width,_radius,_radius)),Vector3.Zero);
        mesh=new ArrayMesh();
        for(int i=0;i<materials.Length;i++)
        {
            using var surface=new SurfaceTool();
            surface.AppendFrom(source,i,scale);
            surface.SetMaterial(materials[i]);
            surface.Commit(mesh);
        }
        return _damageMeshes[(name,width)]=mesh;
    }

    // The simulation integrates tread travel in metres. Convert once using
    // this variant's real radius, then interpolate through the angle wrap.
    internal Vector4 WheelAngles(HotLap race)
    {
        float Angle(int corner)=>(float)(-race.WheelTravel(corner)/_radius%Math.Tau);
        return new(Angle(0),Angle(1),Angle(2),Angle(3));
    }

    Vector4? patchRoll;
    internal Vector4 ApplyRecordedSpin(Vector4 from,Vector4 to,float amount)
    {
        Vector4 angles=default;
        for(int i=0;i<4;i++)
        {
            angles[i]=amount==0?from[i]:Mathf.LerpAngle(from[i],to[i],amount);
            if(_wheelStates[i].Stage!=WheelDamage.Intact) continue;
            _wheels[i].Basis*=new Basis(Vector3.Right,angles[i]-_spin);
        }
        patchRoll=angles;
        return angles;
    }

    internal void MatchWheel(int index,WheelDamage next,bool bare,bool cracked,float speed,BarrierImpact hit)
    {
        var state=_wheelStates[index];
        if(next<=state.Stage) return;
        var wheel=_wheels[index];
        int side=Math.Sign(state.Seat.X);
        var frame=IsInsideTree()?GlobalTransform:Transform;
        var arm=frame.Basis*wheel.Position;
        var pointSpeed=hit.PointVelocity(new(arm.X,arm.Z));
        float treadSpeed=pointSpeed.Length()>1?pointSpeed.Length():speed;
        var normal=hit.Normal;
        // Resolve only the component into the wall. Preserve tangential motion,
        // including the opposite yaw contribution at the front and rear axles.
        pointSpeed-=normal*(1.28f*Math.Min(0,V.Dot(pointSpeed,normal)));
        var push=frame.Basis.X*side;
        Vector3 Release(float gain,float lift)
        {
            var motion=new Vector3(pointSpeed.X,0,pointSpeed.Y)*gain+push*2;
            var n=new Vector3(normal.X,0,normal.Y);
            motion-=n*Math.Min(0,motion.Dot(n));
            motion.Y=lift;
            return motion;
        }
        LoosePiece ShedPart(string name,LoosePiece? piece,bool chip)
        {
            if(piece==null)
            {
                var part=new MeshInstance3D { Name=name+index,Mesh=WheelPart(name,state.Width),TopLevel=true };
                AddChild(part);
                piece=new(state.Seat,chip?_radius*.12f:state.Width,part);
                if(!chip) piece.Shadow=LooseWheelShadow(index);
            }
            piece.Mesh.Show();
            piece.Mesh.Transform=frame*wheel.Transform;
            piece.Shadow?.Show();
            if(piece.Shadow!=null) piece.Shadow.Position=piece.Mesh.Position-Vector3.Up*(_radius-.04f);
            piece.Phase=patchRoll?[index]??_spin;
            piece.Yaw=MathF.Atan2(frame.Basis.Z.X,frame.Basis.Z.Z);
            piece.Lean=piece.Age=0;
            piece.Resting=false;
            piece.FloorPoint=frame.Origin;
            piece.Normal=frame.Basis.Y;
            piece.Velocity=Release(chip?.32f:.64f,chip?2.36f:1.55f+Math.Min(3,speed*.08f));
            piece.RollSpeed=chip?29:-treadSpeed/_radius;
            return piece;
        }
        if(state.Stage==WheelDamage.Hanging)
        {
            state.Link?.Hide();
            HangingCount--;
        }
        if(next==WheelDamage.Punctured)
        {
            wheel.Position=state.Seat-Vector3.Up*(.11f*_radius);
            state.Camber=side*.095f;
        }
        else if(next==WheelDamage.Hanging)
        {
            HangingCount++;
            state.Age=0;
            state.Camber=side*.54f;
            if(state.Link==null)
            {
                var link=new Coachwork();
                link.Beam(Vector3.Zero,Vector3.Back,.016f,Carbon,7);
                state.Link=Install(this,"RetainedLink"+index,link);
            }
            state.Link.Show();
            Hang(index,state,0);
        }
        if(bare && !state.Torn)
        {
            state.Casing=ShedPart("LooseTyre",state.Casing,false);
            LooseTyreCount++;
            DamageWheel(index,false,speed);
        }
        if(cracked && state.Stage!=WheelDamage.Cracked)
        {
            state.Chip=ShedPart("RimChip",state.Chip,true);
            Strike(state,frame*wheel.Position,state.Chip.Velocity);
            BrokenRimCount++;
            wheel.Mesh=WheelPart("CrackedRim",state.Width);
            wheel.MaterialOverride=null;
            state.Camber=side*.23f;
        }
        if(next==WheelDamage.Detached)
        {
            DamageWheel(index,true,speed);
            if(hit.ClosingSpeed>0)
            {
                state.Velocity=Release(.74f,Math.Min(7,1.5f+.09f*speed));
                state.RollSpeed=-treadSpeed/(_radius*(bare?.713f:1));
            }
        }
        state.Stage=next;
        state.Impact=speed;
        SetStance();
    }

    void Hang(int index,WheelState state,float dt)
    {
        state.Age+=dt;
        float side=Math.Sign(state.Seat.X);
        float swing=MathF.Sin(14*state.Age)*MathF.Exp(-1.85f*state.Age);
        state.Camber=side*(.83f+.29f*swing);
        var start=state.Seat+new Vector3(-side*.29f,.08f,-.08f);
        var hub=state.Seat+new Vector3(side*(.15f+.045f*swing),.023f,.12f+.09f*swing);
        // A retained link swings through a fixed radius at the inboard joint.
        var rod=(hub-start).Normalized()*.485f;
        hub=start+rod;
        _wheels[index].Position=hub;
        state.Link!.Transform=new(Basis.LookingAt(-rod,Vector3.Up)*Basis.FromScale(new(1,1,rod.Length())),start);
    }

    // A fixed-size pose ring in Studio owns the recording. Keep only transforms
    // here, never a reference to a live node or a second physics simulation.
    internal readonly record struct WheelPose(WheelDamage Stage,float Impact,bool Bare,bool Cracked,
        Transform3D Wheel,Transform3D Link,Transform3D Tyre,Transform3D Chip,Transform3D Shadow,Transform3D TyreShadow,
        RimStrike Spark);

    // Keep an ordered collision history with each car, including the recovery
    // double. A clip may start after either end of the chassis has been hit.
    internal readonly record struct ShellStrike(float Side,float Speed,int Corner,bool Break,bool Front=false,
        bool Rear=false,int Suspension=-1,bool Broken=false,float LinkSpeed=0);
    internal const int StrikeLimit=8, PanelLimit=14; // eight originals plus up to six fragments
    readonly ShellStrike[] shellStrikes=new ShellStrike[StrikeLimit];
    int strikeCount;
    internal ReadOnlySpan<ShellStrike> ShellStrikes=>shellStrikes.AsSpan(0,strikeCount);

    // A ninth hit can evict an older one without changing the count.
    // Share an immutable copy between recovery poses until the next impact.
    ShellStrike[]? retainedHits;
    internal ReadOnlyMemory<ShellStrike> StrikeSnapshot=>strikeCount==0?default:retainedHits??=ShellStrikes.ToArray();

    internal void StrikeShell(in ShellStrike hit)
    {
        if(hit.Break)
            BreakParts(_model==CarClass.Formula && hit.Speed>=40?0:hit.Side,hit.Speed,hit.Front,hit.Rear);
        Crush(hit.Side,hit.Speed,hit.Corner);
        if(hit.Suspension>=0) DamageSuspension(hit.Suspension,hit.Broken,hit.LinkSpeed);
        if(strikeCount==StrikeLimit)
        {
            // Prioritise actual panel and suspension loss over cosmetic scrapes.
            int drop=0;
            while(drop<strikeCount && (shellStrikes[drop].Break || shellStrikes[drop].Suspension>=0)) drop++;
            if(drop==strikeCount)
            {
                if(!hit.Break && hit.Suspension<0) return;
                drop=0;
            }
            Array.Copy(shellStrikes,drop+1,shellStrikes,drop,--strikeCount-drop);
        }
        shellStrikes[strikeCount++]=hit;
        retainedHits=null;
    }

    internal void RecordPanels(Span<Transform3D> poses)
    {
        poses.Clear();
        if(DetachedPartCount==0) return;
        for(int i=0;i<_parts.Count;i++)
            if(_parts[i] is {Detached:true,Mesh.Visible:true} part) poses[i]=part.Mesh.Transform;
    }

    internal void ReplayPanels(ReadOnlySpan<Transform3D> poses)
    {
        if(DetachedPartCount==0) return;
        for(int i=0;i<_parts.Count;i++)
        {
            var part=_parts[i];
            if(!part.Detached) continue;
            part.Mesh.Visible=poses[i]!=default;
            if(part.Mesh.Visible) part.Mesh.Transform=poses[i];
        }
    }

    internal void RecordWheels(Span<WheelPose> poses)
    {
        for(int i=0;i<4;i++)
        {
            var state=_wheelStates[i];
            poses[i]=state.Stage==WheelDamage.Intact ? default :
                new(state.Stage,state.Impact,state.Torn,state.Chip?.Mesh.Visible==true,_wheels[i].Transform,
                    state.Link?.Visible==true?state.Link.Transform:default,
                    state.Casing?.Mesh.Visible==true?state.Casing.Mesh.Transform:default,
                    state.Chip?.Mesh.Visible==true?state.Chip.Mesh.Transform:default,
                    state.Shadow?.Visible==true?state.Shadow.Transform:default,
                    state.Casing?.Shadow?.Visible==true?state.Casing.Shadow.Transform:default,state.Spark);
        }
    }

    internal void ReplayWheels(ReadOnlySpan<WheelPose> poses)
    {
        for(int i=0;i<4;i++)
        {
            var pose=poses[i];
            if(pose.Stage==WheelDamage.Intact) continue;
            MatchWheel(i,pose.Stage,pose.Bare,pose.Cracked,pose.Impact,default);
            var state=_wheelStates[i];
            _wheels[i].Transform=pose.Wheel;
            if(state.Detached)
            {
                _wheels[i].Visible=state.Shadow!.Visible=pose.Shadow!=default;
                if(pose.Shadow!=default) state.Shadow.Transform=pose.Shadow;
            }
            if(pose.Stage==WheelDamage.Hanging) state.Link!.Transform=pose.Link;
            if(state.Casing is {} casing)
            {
                casing.Mesh.Visible=casing.Shadow!.Visible=pose.Bare && pose.Tyre!=default;
                if(casing.Mesh.Visible)
                {
                    casing.Mesh.Transform=pose.Tyre;
                    casing.Shadow.Transform=pose.TyreShadow;
                }
            }
            if(state.Chip is {} chip)
            {
                chip.Mesh.Visible=pose.Cracked;
                if(pose.Cracked) chip.Mesh.Transform=pose.Chip;
            }
            state.Spark=pose.Spark;
        }
        DrawRimSparks();
    }

    private void InitDamage()
    {
        strikeCount=0;
        _suspensionPitch=CabRoll=Compression=0;
        _seatedDriver=_pilot;
        _seatHome=_pilot!.Transform;
        DetachedHubCount=DetachedWheelCount=TornTyreCount=DetachedLinkCount=0;
        LooseTyreCount=BrokenRimCount=HangingCount=0;
        patchRoll=null;
        _damageMeshes.Clear();
        _sparks=null;
        DebrisTrack=null;
        _intactCount=_parts.Count;
        _frontBay=_rearBay=null;
        CrushAmount=0;
    }

    /// <summary>A bent arm leaves the wheel attached. A fracture sheds the wishbones.</summary>
    public void DamageSuspension(int index,bool broken,float speed)
    {
        if((uint)index>=_wheelStates.Count || !float.IsFinite(speed)) return;
        var state=_wheelStates[index];
        var links=_parts.Find(p=>p.Corner==index);
        if(links==null || links.Detached) return;
        int side=Math.Sign(state.Seat.X);
        if(broken)
        {
            Detach(links,side,speed);
            DetachedLinkCount++;
        }
        if(!state.Detached)
        {
            state.Camber=side*(broken?.71f:.21f);
            _wheels[index].Position=state.Seat+new Vector3(side*(broken?.106f:.024f),
                state.Torn?-.287f*_radius:0,broken?.157f:.026f);
        }
        SetStance();
    }

    /// <summary>Wheel indices are front left, front right, rear left, rear right. Speed is m/s.</summary>
    public void DamageWheel(int index,bool detached,float speed,Vector3 wallNormal=default)
    {
        if((uint)index>=_wheels.Count || !float.IsFinite(speed)) return;
        var state=_wheelStates[index];
        if(state.Detached || state.Torn && !detached) return;
        var wheel=_wheels[index];
        state.Stage=detached?WheelDamage.Detached:WheelDamage.Torn;
        state.Impact=speed;
        if(!detached)
        {
            state.Torn=true;
            TornTyreCount++;
            state.Phase=_spin;
            wheel.Mesh=state.Shredded ??= Tire(_radius,state.Width,true,model:_model);
            wheel.Position=state.Seat with { Y=_radius*.713f };
        }
        else
        {
            if(state.Torn) TornTyreCount--;
            state.Detached=true;
            DamageSuspension(index,true,speed);
            _discs[index].Hide();
            state.Resting=false;
            state.Age=0;
            DetachedWheelCount++;
            var frame=IsInsideTree() ? GlobalTransform : Transform;
            state.FloorPoint=frame.Origin;
            state.Normal=frame.Basis.Y.Normalized();
            int side=Math.Sign(state.Seat.X);
            float impact=Math.Clamp(Math.Abs(speed),4,90);
            float gain=index<2?1:.73f;
            state.Velocity=frame.Basis*new Vector3(side*(2.1f+.119f*impact),
                (1.69f+.084f*impact)*gain,-(1.7f+.54f*impact)*gain);
            // A staged barrier strike can supply the wall plane explicitly.
            // Send the separating wheel back towards the gravel.
            if(wallNormal.IsNormalized())
                state.Velocity-=wallNormal*(1.38f*Math.Max(0,state.Velocity.Dot(wallNormal)));
            state.Yaw=MathF.Atan2(frame.Basis.Z.X,frame.Basis.Z.Z);
            state.RollSpeed=-impact/_radius;
            if(!state.Torn) state.Phase=patchRoll?[index]??_spin;
            state.Lean=0;
            var at=frame*wheel.Transform;
            wheel.TopLevel=true;
            wheel.Transform=at;
            // Lower loads can strip a wheel off a retained upright. A heavy
            // hit takes the brake, hub and outer joint with the wheel.
            if(!state.Torn && impact>=(_model==CarClass.Formula?38:48))
            {
                DetachedHubCount++;
                state.LooseHub ??= LooseHub(wheel,state);
                state.LooseHub.Show();
                state.Stub ??= BrokenMount(index,state);
                state.Stub.Show();
            }
            else
            {
                state.Hub ??= ExposedHub(index,state);
                state.Hub.Show();
            }
            state.Shadow ??= LooseWheelShadow(index);
            state.Shadow.Show();
            state.Shadow.Position=new Vector3(at.Origin.X,frame.Origin.Y+.053f,at.Origin.Z);
        }
        SetStance();
    }

    private MeshInstance3D LooseHub(MeshInstance3D wheel,WheelState state)
    {
        var m=new Coachwork();
        float side=Math.Sign(state.Seat.X);
        Vector3 Axle(float d)=>new(-side*(state.Width*.28f+d),0,0);
        m.Beam(Axle(-.028f),Axle(.029f),_radius*.48f,Alloy,24);
        m.Beam(Axle(.029f),Axle(.046f),_radius*.32f,Ink,12);
        m.Beam(Axle(.046f),Axle(.107f),_radius*.18f,Alloy,8);
        m.Box(Axle(.004f).X,.04f,_radius*.424f,.101f,_radius*.53f,.068f,0xb53627);
        for(int j=0;j<12;j++)
        {
            float angle=j*MathF.Tau/12;
            var offset=new Vector3(0,MathF.Cos(angle),MathF.Sin(angle))*(_radius*.399f);
            m.Beam(Axle(.028f)+offset,Axle(.031f)+offset,.009f,Black,5);
        }
        return Install(wheel,"Upright",m);
    }

    private MeshInstance3D BrokenMount(int index,WheelState state)
    {
        var m=new Coachwork();
        float s=Math.Sign(state.Seat.X);
        Vector3 P(float x,float y,float z)=>state.Seat+new Vector3(-s*x,y,z);
        m.Beam(P(.56f,.08f,-.21f),P(.23f,.017f,-.074f),.027f,Alloy);
        m.Beam(P(.57f,-.13f,.26f),P(.182f,-.18f,.15f),.035f,Carbon);
        m.Beam(P(.183f,-.18f,.15f),P(.142f,-.137f,.173f),.024f,Alloy);
        m.Beam(P(.47f,.09f,.12f),P(.215f,-.016f,.103f),.013f,Black);
        m.Beam(P(.215f,-.016f,.103f),P(.174f,-.19f,.041f),.013f,Black);
        return Install(_chassis,"ShearedArm"+index,m);
    }

    // Retain the brake assembly on a bent upright when the wheel departs.
    private MeshInstance3D ExposedHub(int index,WheelState state)
    {
        var m=new Coachwork();
        float s=Math.Sign(state.Seat.X);
        var centre=state.Seat-new Vector3(s*.056f,.036f,0);
        Vector3 Axle(float x) => centre+new Vector3(x*s,-.21f*x,.108f*x);
        m.Beam(Axle(-.37f),Axle(.088f),.055f,Carbon);
        m.Beam(Axle(-.043f),Axle(.016f),_radius*.481f,Ink,24);
        m.Beam(Axle(.016f),Axle(.044f),_radius*.475f,Alloy,24);
        m.Beam(Axle(.043f),Axle(.075f),_radius*.249f,Carbon,16);
        m.Beam(Axle(.074f),Axle(.106f),_radius*.103f,Alloy,6);
        for(int i=0;i<10;i++)
        {
            float angle=i*MathF.Tau/10;
            var offset=new Vector3(0,MathF.Cos(angle),MathF.Sin(angle))*(_radius*.37f);
            m.Beam(Axle(.044f)+offset,Axle(.048f)+offset,.009f,Black,5);
        }
        m.Box(centre.X,centre.Y+.043f,centre.Z+_radius*.432f,.125f,_radius*.54f,.091f,0xb33e23);
        m.Beam(Axle(-.038f),centre+new Vector3(-s*.302f,.147f,.085f),.032f,Alloy);
        m.Beam(Axle(-.038f),centre+new Vector3(-s*.265f,-.076f,-.137f),.035f,Ink);
        return Install(this,"ExposedBrake"+index,m);
    }

    private MeshInstance3D LooseWheelShadow(int index)
    {
        using var contact=new NodePath("Contact");
        var shade=new MeshInstance3D
        {
            Name="LooseShadow"+index,TopLevel=true,
            Mesh=new PlaneMesh { Size=new Vector2(_radius*3,_radius*3) },
            CastShadow=GeometryInstance3D.ShadowCastingSetting.Off,
            MaterialOverride=GetNode<MeshInstance3D>(contact).MaterialOverride
        };
        AddChild(shade);
        return shade;
    }

    // Visual pitch in radians per unit of longitudinal load transfer.
    // At 20% transfer the off-road bodies move 12 and 8.5 cm per axle.
    private float _suspensionPitch;
    internal float SuspensionPitch=>_suspensionPitch;
    internal float CabRoll { get; private set; }
    internal float Compression { get; private set; }
    internal static float SuspensionPitchFor(CarClass type,float pitchLoad)
    {
        float travel=type switch { CarClass.Truck=>.11f, CarClass.Formula=>.025f,
            CarClass.MonsterTruck=>.32f, CarClass.StadiumTruck=>.29f, _=>.065f };
        return Math.Clamp(pitchLoad,-.25f,.25f)*travel;
    }

    internal void PoseSuspension(float pitchLoad,float roll,float compression=0) =>
        ReplaySuspension(SuspensionPitchFor(_model,pitchLoad),roll,compression);

    internal void ReplaySuspension(float pitch,float roll,float compression=0)
    {
        if(Math.Abs(pitch-_suspensionPitch)<.0001f && Math.Abs(roll-CabRoll)<.0001f && Math.Abs(compression-Compression)<.0001f) return;
        Compression=compression;
        _suspensionPitch=pitch;
        CabRoll=roll;
        SetStance();
    }

    // Suspension collapses at the damaged corner. Wheels that still have
    // contact retain their own road height while body, cockpit and hubs lean.
    private void SetStance()
    {
        float Loss(int i) => _wheelStates[i].Detached?1:
            Math.Max(_wheelStates[i].Torn?.58f:0,Math.Abs(_wheelStates[i].Camber));
        float fl=Loss(0),fr=Loss(1),rl=Loss(2),rr=Loss(3);
        float pitch=_suspensionPitch+(rl+rr-fl-fr)*.036f;
        float roll=CabRoll+(fl+rl-fr-rr)*.079f;
        float drop=Compression+_radius*.108f*(fl+fr+rl+rr);
        bool longTravel=_model is CarClass.MonsterTruck or CarClass.StadiumTruck;
        if(longTravel)
        {
            var (min,max)=Vehicle.CompressionRange(_model);
            float reserve=Math.Max(0,Math.Min(Compression-min,max-Compression));
            if(_model==CarClass.StadiumTruck) reserve*=6f/7;
            // Reserve travel for roll and dive until the bump stops are reached.
            var spec=Vehicle.For(_model);
            float demand=Math.Abs(_suspensionPitch)*spec.Wheelbase*.5f+Math.Abs(CabRoll)*spec.HalfTrack;
            float trim=demand>0?1-Math.Min(1,reserve/demand):0;
            pitch-=_suspensionPitch*trim;
            roll-=CabRoll*trim;
            // Stadium front and rear move 6/7 and 8/7 of the mean travel.
            if(_model==CarClass.StadiumTruck) pitch+=Compression/(7*1.47f);
        }
        var pose=new Transform3D(Basis.FromEuler(new Vector3(pitch,0,roll)),Vector3.Down*drop);
        _chassis.Transform=pose;
        if(_glazing!=null) _glazing.Transform=pose;
        if(_pilot!=null)
        {
            if(_pilot!=_seatedDriver)
            {
                _seatedDriver=_pilot;
                _seatHome=_pilot.Transform;
            }
            _pilot.Transform=pose*_seatHome;
        }
        foreach(var part in _parts)
            if(!part.Detached) part.Mesh.Transform=longTravel && part.Corner>=0?LinkPose(part.Corner,pose):pose;
        foreach(var state in _wheelStates)
            if(state.Hub!=null) state.Hub.Transform=pose;
    }

    // FL, FR, RL, RR contacts. This is separate from the visual spark
    // lifetime, which may extend beyond the actual touch.
    internal int RimContacts { get; private set; }
    internal void RollWheels(float delta)
    {
        RimContacts=0;
        if(delta<=0 || DetachedWheelCount+LooseTyreCount+BrokenRimCount+HangingCount==0) return;
        int substeps=Math.Max(1,(int)MathF.Ceiling(delta*120));
        float dt=delta/substeps;
        var car=IsInsideTree()?GlobalTransform:Transform;
        for(int i=0;i<_wheelStates.Count;i++)
        {
            var w=_wheelStates[i];
            if(w.Spark.Velocity!=Vector3.Zero)
            {
                float age=w.Spark.Age+delta;
                w.Spark=age>=SparkLifetime?default:w.Spark with { Age=age };
            }
            if(w.Stage==WheelDamage.Hanging) Hang(i,w,delta);
            if(w.Detached) Roll(i,w,_wheels[i],w.Torn?_radius*.713f:_radius);
            else if(w.Torn && DebrisTrack is { Speed:>5 } race)
            {
                var rim=car*_wheels[i].Position;
                var at=new V(rim.X,rim.Z);
                if(race.DebrisSurface(at) is not (Surface.Grass or Surface.Gravel))
                {
                    float floor=DebrisHeight?.Invoke(at)??car.Origin.Y;
                    if(rim.Y-floor<_radius*.8f)
                    {
                        RimContacts|=1<<i;
                        Strike(w,new(rim.X,floor+.015f,rim.Z),car.Basis.Z*race.Speed);
                    }
                }
            }
            if(w.Casing is {Resting:false} tyre) Roll(i,tyre,tyre.Mesh,_radius);
            if(w.Detached && w.Casing is { Mesh.Visible:true } rubber) SeparateRim(i,w,rubber);
            if(w.Chip is {Resting:false} chip) Roll(i,chip,chip.Mesh,_radius*.2f);
        }
        DrawRimSparks();

        void Roll(int i,RollingPart w,MeshInstance3D wheel,float radius)
        {
            if(w.Resting) return;
            var point=wheel.Position;
            float ground=0;
            for(int j=0;j<substeps;j++)
            {
                w.Age+=dt;
                w.Velocity.Y-=9.81f*dt;
                var from=point;
                var previous=new V(point.X,point.Z);
                point+=w.Velocity*dt;
                if(DebrisTrack!=null) ClearOccupants(from,ref point,ref w.Velocity,radius,car);
                if(DebrisTrack!=null && DebrisTrack.DebrisContact(previous,new(point.X,point.Z),radius,out var n,out var contact))
                {
                    point.X=contact.X; point.Z=contact.Y;
                    var inward=new Vector3(n.X,0,n.Y);
                    w.Velocity-=inward*(1.34f*Math.Min(0,w.Velocity.Dot(inward)));
                }
                ground=DebrisHeight?.Invoke(new V(point.X,point.Z)) ??
                    w.FloorPoint.Y-((point.X-w.FloorPoint.X)*w.Normal.X+(point.Z-w.FloorPoint.Z)*w.Normal.Z)/Math.Max(.1f,w.Normal.Y);
                var planar=new Vector2(w.Velocity.X,w.Velocity.Z);
                float pace=planar.Length();
                float turn=MathF.Atan2(-planar.X,-planar.Y);
                float sign=Math.Sign(w.Seat.X);
                float fall=Mathf.SmoothStep(1.35f,3.54f,w.Age);
                float wobble=(.04f+.138f*fall)*MathF.Sin(11*w.Age+i);
                w.Yaw=Mathf.LerpAngle(w.Yaw,turn,Math.Min(1,dt*6));
                w.Lean=sign*Mathf.Lerp(.119f+wobble,MathF.PI*.5f,fall);
                // Project the axle onto the local road normal. An upright
                // wheel on banking rests on the uphill shoulder of the tread.
                float hub=w is WheelState {LooseHub.Visible:true}?w.Width*.28f+.107f:0;
                var normal=w.Normal;
                if(DebrisHeight is {} height)
                {
                    float dx=height(new(point.X+radius,point.Z))-ground;
                    float dz=height(new(point.X,point.Z+radius))-ground;
                    normal=new Vector3(-dx,radius,-dz).Normalized();
                }
                float tilt=MathF.Cos(w.Lean);
                var axle=new Vector3(MathF.Cos(w.Yaw)*tilt,MathF.Sin(w.Lean),-MathF.Sin(w.Yaw)*tilt);
                float projection=Math.Min(1,Math.Abs(axle.Dot(normal)));
                float support=MathF.Sqrt(1-projection*projection)*radius+projection*Math.Max(hub,.5f*w.Width);
                float floor=ground+.014f+support/Math.Max(.72f,normal.Y);
                if(point.Y<floor)
                {
                    point.Y=floor;
                    if(w.Velocity.Y<-.88f)
                    {
                        w.Velocity.Y*=-.47f;
                        w.Velocity.X*=.87f;
                        w.Velocity.Z*=.88f;
                    }
                    // The initial lean can lift the supported tread above its
                    // release point. Correct the pose without cancelling lift.
                    else if(w.Velocity.Y<0) w.Velocity.Y=0;
                    var surface=DebrisTrack?.DebrisSurface(new(point.X,point.Z));
                    if(w is WheelState { Torn:true } rim && surface is not (Surface.Grass or Surface.Gravel))
                    {
                        if(pace>4) RimContacts|=1<<i;
                        Strike(rim,new(point.X,ground+.015f,point.Z),w.Velocity);
                    }
                    float friction=surface switch
                    {
                        Surface.Gravel=>2.8f, Surface.Grass=>1.48f, Surface.Kerb=>.94f, _=>.74f
                    };
                    float brake=MathF.Exp(-dt*(friction+fall*4));
                    w.Velocity.X*=brake;
                    w.Velocity.Z*=brake;
                    w.RollSpeed=Mathf.Lerp(w.RollSpeed,-pace/radius,Math.Min(1,dt*22));
                }
                else w.RollSpeed*=MathF.Exp(-.33f*dt);
                w.Phase=(w.Phase+dt*w.RollSpeed)%MathF.Tau;
                if(fall>=1 && pace<.18f && point.Y<=floor+.01f)
                {
                    w.Resting=true;
                    break;
                }
            }
            var rotation=new Basis(Vector3.Up,w.Yaw)*new Basis(Vector3.Back,w.Lean)*new Basis(Vector3.Right,w.Phase);
            wheel.Transform=new Transform3D(rotation,point);
            if(w.Shadow==null) return;
            w.Shadow.Position=new Vector3(point.X,ground+.046f,point.Z);
            float area=.63f+.31f*Math.Abs(MathF.Sin(w.Lean));
            w.Shadow.Scale=new Vector3(area,1,area);
        }
    }

    /// <summary>Clear the crash scene while keeping missing components off the recovered car.</summary>
    public void ClearDebris()
    {
        RimContacts=0;
        foreach(var part in _parts)
            if(part.Detached) part.Mesh.Hide();
        for(int i=0;i<_wheelStates.Count;i++)
        {
            var state=_wheelStates[i];
            state.Spark=default;
            ClearPiece(state.Casing);
            ClearPiece(state.Chip);
            if(!state.Detached) continue;
            state.Resting=true;
            _wheels[i].Hide();
            state.Shadow!.Hide();
        }
        DrawRimSparks();
    }

    static void ClearPiece(LoosePiece? piece)
    {
        if(piece==null) return;
        piece.Resting=true;
        piece.Mesh.Hide();
        piece.Shadow?.Hide();
    }

    private void RestoreDamage()
    {
        RimContacts=0;
        strikeCount=0;
        if(_wheelStates.Count!=4) return;
        for(int i=0;i<_wheelStates.Count;i++)
        {
            var state=_wheelStates[i];
            state.Spark=default;
            if(!state.Detached && !state.Torn && state.Camber==0) continue;
            state.Camber=0;
            state.Stage=WheelDamage.Intact;
            state.Link?.Hide();
            ClearPiece(state.Casing);
            ClearPiece(state.Chip);
            state.Torn=state.Detached=state.CasingClear=false;
            state.Hub?.Hide();
            state.LooseHub?.Hide();
            state.Stub?.Hide();
            state.Shadow?.Hide();
            var wheel=_wheels[i];
            wheel.TopLevel=false;
            wheel.Transform=new Transform3D(new Basis(Vector3.Right,_spin),state.Seat);
            wheel.Mesh=state.Original;
            wheel.MaterialOverride=_paint;
            wheel.Show();
        }
        _chassis.Mesh=_originalBody;
        _currentBody=_originalBody;
        foreach(var (lens,_) in _lamps) lens.Restore();
        CrushAmount=0;
        DetachedHubCount=TornTyreCount=DetachedWheelCount=DetachedLinkCount=0;
        LooseTyreCount=BrokenRimCount=HangingCount=0;
        DebrisTrack=null;
        DrawRimSparks();
        _suspensionPitch=CabRoll=Compression=0;
        SetStance();
    }
}
