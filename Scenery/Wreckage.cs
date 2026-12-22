using Godot;
using System;
using System.Collections.Generic;
using V = System.Numerics.Vector2;

namespace TrackLab;

public partial class RaceCar
{
    private sealed class WheelState(Vector3 seat,float width,Mesh original)
    {
        public readonly Vector3 Seat=seat;
        public readonly float Width=width;
        public readonly Mesh Original=original;
        public MeshInstance3D? Hub, Shadow, LooseHub, Stub;
        public Mesh? Shredded;
        public bool Torn, Detached, Resting;
        public float Phase, Age, Yaw, Lean, RollSpeed, Camber;
        public Vector3 Velocity, FloorPoint, Normal;
    }

    private readonly List<WheelState> _wheelStates=new(4);
    private MeshInstance3D _chassis=null!;
    private MeshInstance3D? _glazing;
    private Mesh _originalBody=null!;
    private Transform3D _seatHome;
    private Node3D? _seatedDriver;

    /// <summary>Optional surface sampler for wheels leaving the impact plane on a hill.</summary>
    public Func<V,float>? DebrisHeight { get; set; }
    public int DetachedWheelCount { get; private set; }
    public int TornTyreCount { get; private set; }
    public int DetachedLinkCount { get; private set; }
    public int DetachedHubCount { get; private set; }
    public float CrushAmount { get; private set; }

    private void InitDamage()
    {
        _originalBody=_chassis.Mesh;
        _seatedDriver=_pilot;
        _seatHome=_pilot!.Transform;
        DetachedHubCount=DetachedWheelCount=TornTyreCount=DetachedLinkCount=0;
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
            if(!state.Torn) state.Phase=_spin;
            state.Lean=0;
            var at=frame*wheel.Transform;
            wheel.TopLevel=true;
            wheel.Transform=at;
            // Lower loads can strip a wheel off a retained upright. A heavy
            // hit takes the brake, hub and outer joint with the wheel.
            if(impact>=(_model==CarClass.Formula?38:48))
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

    // Suspension collapses at the damaged corner. Wheels that still have
    // contact retain their own road height while body, cockpit and hubs lean.
    private void SetStance()
    {
        float Loss(int i) => _wheelStates[i].Detached?1:
            Math.Max(_wheelStates[i].Torn?.58f:0,Math.Abs(_wheelStates[i].Camber));
        float fl=Loss(0),fr=Loss(1),rl=Loss(2),rr=Loss(3);
        float pitch=(rl+rr-fl-fr)*.036f;
        float roll=(fl+rl-fr-rr)*.079f;
        float drop=_radius*.108f*(fl+fr+rl+rr);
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
            if(!part.Detached) part.Mesh.Transform=pose;
        foreach(var state in _wheelStates)
            if(state.Hub!=null) state.Hub.Transform=pose;
    }

    private void RollWheels(float delta)
    {
        int substeps=Math.Max(1,(int)MathF.Ceiling(delta*90));
        float dt=delta/substeps;
        for(int i=0;i<_wheelStates.Count;i++)
        {
            var w=_wheelStates[i];
            if(!w.Detached || w.Resting) continue;
            var wheel=_wheels[i];
            var point=wheel.Position;
            float radius=w.Torn?_radius*.713f:_radius;
            float ground=0;
            for(int j=0;j<substeps;j++)
            {
                w.Age+=dt;
                w.Velocity.Y-=9.81f*dt;
                point+=w.Velocity*dt;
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
                // Lowest point of a tilted cylinder, from upright tread to flat hub.
                float hub=w.LooseHub?.Visible==true?w.Width*.28f+.107f:0;
                float support=Math.Abs(MathF.Cos(w.Lean))*radius+Math.Abs(MathF.Sin(w.Lean))*Math.Max(hub,.5f*w.Width);
                float floor=ground+.014f+support;
                if(point.Y<floor)
                {
                    point.Y=floor;
                    if(w.Velocity.Y<-.88f)
                    {
                        w.Velocity.Y*=-.47f;
                        w.Velocity.X*=.87f;
                        w.Velocity.Z*=.88f;
                    }
                    else w.Velocity.Y=0;
                    float brake=MathF.Exp(-dt*(.74f+fall*4));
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
            w.Shadow!.Position=new Vector3(point.X,ground+.046f,point.Z);
            float area=.63f+.31f*Math.Abs(MathF.Sin(w.Lean));
            w.Shadow.Scale=new Vector3(area,1,area);
        }
    }

    /// <summary>Clear the crash scene while keeping missing components off the recovered car.</summary>
    public void ClearDebris()
    {
        foreach(var part in _parts)
            if(part.Detached) part.Mesh.Hide();
        for(int i=0;i<_wheelStates.Count;i++)
        {
            var state=_wheelStates[i];
            if(!state.Detached) continue;
            state.Resting=true;
            _wheels[i].Hide();
            state.Shadow!.Hide();
        }
    }

    private void RestoreDamage()
    {
        if(_wheelStates.Count!=4) return;
        for(int i=0;i<_wheelStates.Count;i++)
        {
            var state=_wheelStates[i];
            if(!state.Detached && !state.Torn && state.Camber==0) continue;
            state.Camber=0;
            state.Torn=state.Detached=false;
            state.Hub?.Hide();
            state.LooseHub?.Hide();
            state.Stub?.Hide();
            state.Shadow?.Hide();
            var wheel=_wheels[i];
            wheel.TopLevel=false;
            wheel.Transform=new Transform3D(new Basis(Vector3.Right,_spin),state.Seat);
            wheel.Mesh=state.Original;
            wheel.Show();
        }
        _chassis.Mesh=_originalBody;
        foreach(var (lens,_) in _lamps) lens.Restore();
        CrushAmount=0;
        DetachedHubCount=TornTyreCount=DetachedWheelCount=DetachedLinkCount=0;
        SetStance();
    }
}
