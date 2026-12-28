using Godot;
using System;
using V=System.Numerics.Vector2;

namespace TrackLab;

public partial class CircuitWorld
{
    CircuitWheel? _circuitWheel;
    const uint WheelRed=0xd51b33, WheelWhite=0xf5f2e8;

    void DrawSuzuka(Circuit c,Layout layout,bool low)
    {
        if(_circuitWheel!=null) _circuitWheel.Visible=false;
        if(c.VenueId!=Suzuka.Id || layout.Road.Length<3) return;
        // Venue plan anchors. Keep the park across the road from pit entry
        // and leave the final corner open towards the wheel.
        V park=Suzuka.Point(581,255),f=V.Normalize(new V(.53f,.85f));
        if(_clearance.Fits(park,f,65,56) && ClearOfProps(park,f,65,56))
        {
            _landmarkCentre=park;
            _landmarkRadius=59;
            float deck=HeightAt(park);
            for(int i=0;i<12;i++)
                deck=Math.Max(deck,HeightAt(park+Axis(i,12)*40));
            _batch.Align(new Sample { Height=deck+.2f });
            DrawCircuitPark(park,f,low);
            SetFlyoverSite("Circuit Wheel",park,50);
        }
        // Open seating at the hairpin, 130R and the Casio Triangle.
        void Terrace(float x,float y,float side,string section)
        {
            var near=SurfaceMap.Project(layout.Road,Suzuka.Point(x,y));
            if(Math.Abs(near.Offset)>50) return;
            V axis=near.Forward,front=Right(axis)*side;
            V p=SurfaceMap.AtDistance(layout.Road,near.Distance)-front*43;
            if(!_clearance.Fits(p,axis,54,23) || !ClearOfProps(p,axis,54,23)) return;
            foreach(var centre in MainStands)
                if(V.DistanceSquared(p,centre)<54*54) return;
            _batch.Align(new Sample { Height=HeightAt(p) });
            MainStands.Add(p);
            RegisterSeats(p,axis,front,StandType.Main,false);
            for(int i=0;i<9;i++)
            {
                V step=p+front*(7-i*1.6f);
                float y0=1+i*.86f;
                Box(step,axis,50,1.61f,-3,y0,0xaab3b3);
                for(int j=-2;j<=2;j++)
                    _batch.Flat(step+axis*j*9.4f,axis,8.5f,1.16f,y0+.05f,j==0?WheelWhite:0x376d9b);
            }
            Box(p-front*8,axis,50,.6f,7.8f,10.2f,WheelRed);
            Stencil(p-front*7.68f,-front,8.45f,1.4f,section,WheelWhite);
            for(int i=-1;i<=1;i+=2)
            {
                V pole=p-front*8+axis*(i*22);
                Box(pole,axis,.14f,.14f,8,15.2f,Alloy);
                VenueFlag(pole,15,3.8f,CircuitFlag.Japan);
            }
        }
        Terrace(314,293,-1,"I");
        Terrace(430,366,-1,"G");
        Terrace(482,298,1,"Q");
        Terrace(523,282,1,"R");
        Terrace(551,279,1,"S");
        _batch.Align(default);
    }

    void DrawCircuitPark(V p,V f,bool low)
    {
        V r=Right(f);
        const float hub=CircuitWheel.Hub;
        // Four splayed trestles stand outside the two rims. The loading
        // platform sits under the cabins, which hang below their pivots.
        Box(p,f,62,53,-12,0,0x939187);
        _batch.Flat(p+r*20,f,62,4,.02f,0xb6b0a1);
        for(int s=-1;s<=1;s+=2)
        {
            V walk=p+f*(s*22);
            _batch.Flat(walk,r,34,4,.02f,0xb6b0a1);
            Box(walk+r*20,r,.2f,.2f,0,10,Alloy);
            VenueFlag(walk+r*20,10,3.8f,CircuitFlag.Japan);
            for(int j=-1;j<=1;j++)
            {
                V island=walk+f*(s*5)+r*(j*9);
                Band(island,0,.7f,2,2,0xd1cdc3,8);
                Band(island,.7f,1.3f,1.85f,1.4f,0x59804e,8);
                Band(island,1.3f,1.56f,1.4f,0,0x7d9957,8);
            }
        }
        Box(p,f,25,15,0,2.1f,0x4c5560);
        Box(p,f,25.4f,15.4f,2.1f,2.23f,WheelWhite);
        for(int s=-1;s<=1;s+=2)
        {
            V cap=p+r*(3.25f*s);
            for(int j=-1;j<=1;j+=2)
            {
                V foot=p+f*(10*j)+r*(8*s);
                Brace(foot,0,cap,hub,1.15f,WheelRed);
                Box(foot,f,2.4f,2.4f,0,1.35f,0xd3cfc5);
                foreach(float t in new[]{.22f,.48f,.78f})
                {
                    V corner=V.Lerp(foot,cap,t);
                    float h=hub*t;
                    Brace(corner,h,corner-f*(j*10*(1-t)),h+.72f,.42f,WheelRed);
                    Brace(corner,h,corner-r*(s*(8-4.75f*t)),h+.72f,.42f,WheelRed);
                }
            }
            V sign=cap+r*(s*.56f);
            Box(sign,f,7.2f,.74f,hub-3.5f,hub+3.5f,WheelRed);
            Stencil(sign+r*(s*.39f),-r*s,hub-.68f,1.38f,"SUZUKA",WheelWhite);
            Box(sign+r*(s*.4f),f,5.95f,.04f,hub-1.42f,hub-1.23f,WheelWhite);
        }
        // Queue canopies, kiosks and the park concourse.
        for(int i=-2;i<=2;i++)
        {
            V tent=p+f*(i*10)-r*18;
            Box(tent,f,7,5,0,3.1f,0x537186);
            Box(tent,f,7.4f,5.4f,2.85f,3.45f,WheelWhite);
            Band(tent,3.45f,6.1f,4.7f,0,i%2==0?WheelRed:0x20728e,8);
            if(low) continue;
            Box(tent+r*2.7f,f,6,1,1.14f,1.32f,WheelWhite);
            Box(tent+r*2.8f,f,7.4f,1.3f,2.65f,2.86f,WheelRed);
        }
        if(!low)
            for(int i=-3;i<=3;i++)
            {
                V rail=p+f*(i*2.5f)+r*15;
                Box(rail,r,11,.12f,.97f,1.05f,Alloy);
                for(int j=-2;j<=2;j++) Box(rail+r*(j*2.7f),f,.11f,.11f,0,1,Alloy);
            }
        if(_circuitWheel==null)
        {
            _circuitWheel=new CircuitWheel { Name="CircuitWheel" };
            _circuitWheel.Build(_finish);
            AddChild(_circuitWheel);
        }
        _circuitWheel.Transform=new Transform3D(new Basis(At(f,0),Vector3.Up,At(r,0)),_batch.Aligned(p,hub));
        _circuitWheel.Visible=true;
    }

    // One cached rim mesh and one instanced cabin mesh, independent of
    // editor rebuilds. Only the rim spins. The glass pods stay upright.
    private partial class CircuitWheel : Node3D
    {
        internal const float Hub=27.2f;
        const int Count=36;
        const float Radius=22.5f;
        MeshInstance3D _rim=null!;
        MultiMesh _pods=null!;
        float _phase,_elapsed;

        public void Build(Material material)
        {
            var frame=new Batch();
            Vector3 Spoke(int i,float radius,float z)
            {
                V d=Axis(i,Count);
                return new(d.X*radius,d.Y*radius,z);
            }
            void Bar(Vector3 a,Vector3 b,float width,uint ink)
            {
                var side=Vector3.Back.Cross(b-a).Normalized()*(width*.5f);
                var edge=Vector3.Back*(width*.5f);
                frame.Quad(a-side,a+side,b+side,b-side,ink);
                frame.Quad(a-edge,a+edge,b+edge,b-edge,ink,shade:.77f);
            }
            for(int i=0;i<Count;i++)
            {
                for(int s=-1;s<=1;s+=2)
                {
                    var pivot=Spoke(i,Radius,1.48f*s);
                    Bar(Spoke(i,1,1.84f*s),pivot,.15f,WheelWhite);
                    Bar(Spoke(i,2,1.84f*s),Spoke(i+1,20.7f,1.52f*s),.085f,0xd4dce1);
                    for(int j=1;j<=3;j++)
                    {
                        float radius=6.9f*j;
                        Bar(Spoke(i,radius,1.52f*s),Spoke(i+1,radius,1.52f*s),
                            j==3?.32f:.10f,j==3?WheelWhite:0xc2cbd4);
                    }
                }
                var cross=Spoke(i,Radius,0);
                frame.Quad(cross+new Vector3(-.12f,0,-1.6f),cross+new Vector3(.12f,0,-1.6f),
                    cross+new Vector3(.12f,0,1.6f),cross+new Vector3(-.12f,0,1.6f),WheelWhite);
            }
            _rim=new MeshInstance3D { Mesh=frame.Flush(), MaterialOverride=material };
            AddChild(_rim);
            var pod=new Batch();
            for(int i=0;i<16;i++)
            {
                Vector3 A(float radius,float y)=>At(Axis(i,16)*radius,y);
                Vector3 B(float radius,float y)=>At(Axis(i+1,16)*radius,y);
                void Ring(float lo,float hi,float r0,float r1,uint ink) =>
                    pod.Quad(A(r0,lo),B(r0,lo),B(r1,hi),A(r1,hi),ink,shade:.86f+.14f*Axis(i,16).X);
                Ring(-2.39f,-2.14f,0,1,0x8e1425);
                Ring(-2.14f,-1.67f,1,1.09f,WheelRed);
                Ring(-1.67f,-.5f,1.09f,1.01f,i%4==0?0x7295a8u:0x2d475d);
                Ring(-.5f,-.28f,1.01f,.75f,WheelRed);
                Ring(-.28f,0,.75f,0,WheelRed);
                var frameEdge=At(Right(Axis(i,16))*.09f,0);
                if(i%2==0) pod.Quad(A(1.1f,-1.67f),A(1.02f,-.5f),A(1.02f,-.5f)+frameEdge,
                    A(1.1f,-1.67f)+frameEdge,WheelRed);
            }
            _pods=new MultiMesh { TransformFormat=MultiMesh.TransformFormatEnum.Transform3D,
                Mesh=pod.Flush(), InstanceCount=Count };
            AddChild(new MultiMeshInstance3D { Multimesh=_pods, MaterialOverride=material });
            Pose();
        }

        public override void _Process(double delta)
        {
            if(!IsVisibleInTree()) return;
            _elapsed+=(float)delta;
            if(_elapsed<.05f) return;
            _phase=(_phase+_elapsed*MathF.Tau/600)%MathF.Tau;
            _elapsed=0;
            Pose();
        }

        void Pose()
        {
            _rim.Rotation=new(0,0,_phase);
            for(int i=0;i<Count;i++)
            {
                var (y,x)=MathF.SinCos(i*MathF.Tau/Count+_phase);
                _pods.SetInstanceTransform(i,new Transform3D(Basis.Identity,new Vector3(x*Radius,y*Radius,0)));
            }
        }
    }
}
