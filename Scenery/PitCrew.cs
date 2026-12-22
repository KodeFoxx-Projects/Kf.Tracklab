using System;
using Godot;

namespace TrackLab;

public partial class RaceCar
{
    ServiceTeam? _service;
    internal int ServiceVariation { get; set; }
    internal Mechanic.Library? PitAssets { get; set; }
    internal Vector3 ServiceWheel(int side)=>_wheelStates[side<0?0:1].Seat;

    internal void DeflectCrew(Vector3 from,ref Vector3 point,ref Vector3 velocity,float radius)
    {
        if(_service?.Root.Visible==true) _service.Deflect(from,ref point,ref velocity,radius);
    }

    // Sample the simulation clock after PlaceCar. No animation clock runs
    // during pause, and a skipped frame cannot leave an empty hub at release.
    internal void ServicePose(PitService work,float remaining,int pitSide,bool low)
    {
        if(remaining<=0)
        {
            if(_service?.Root.Visible==true) _service.Finish();
            return;
        }
        GetTeam(low).Sample(work,remaining,pitSide);
    }

    internal void StageService(Transform3D bay,int side,bool low,TyreCompound set) =>
        GetTeam(low).WaitAt(bay,side,set);

    ServiceTeam GetTeam(bool low)
    {
        if(_service==null || _service.Low!=low)
        {
            if(_service!=null)
            {
                _service.Finish();
                _service.Root.Free();
            }
            _service=new ServiceTeam(this,low);
        }
        return _service;
    }

    sealed partial class ServiceTeam
    {
        readonly RaceCar car;
        public readonly bool Low;
        public readonly Node3D Root=new(){Name="PitCrew",Visible=false};
        readonly Mechanic[] guns=new Mechanic[4], removers=new Mechanic[4], fitters=new Mechanic[4], operators=new Mechanic[2];
        readonly Mechanic[] receivers=new Mechanic[2];
        readonly Node3D[] tools=new Node3D[4], jacks=new Node3D[2];
        readonly MeshInstance3D[] incoming=new MeshInstance3D[4], outgoing=new MeshInstance3D[4];
        readonly ShaderMaterial fresh,used;
        readonly uint[] layers=new uint[4];
        readonly bool[] hasWheel=new bool[4];
        bool repaired,waiting;
        TyreCompound stagedSet;

        public void Deflect(Vector3 from,ref Vector3 point,ref Vector3 velocity,float radius)
        {
            Deflect(guns,from,ref point,ref velocity,radius);
            Deflect(removers,from,ref point,ref velocity,radius);
            Deflect(fitters,from,ref point,ref velocity,radius);
            Deflect(operators,from,ref point,ref velocity,radius);
            Deflect(receivers,from,ref point,ref velocity,radius);
            foreach(var pair in bodywork)
            {
                if(pair==null) continue;
                Deflect(pair.Remove,from,ref point,ref velocity,radius);
                Deflect(pair.Install,from,ref point,ref velocity,radius);
            }
        }

        static void Deflect(Mechanic[] people,Vector3 from,ref Vector3 point,ref Vector3 velocity,float radius)
        {
            foreach(var person in people)
                Deflect(person,from,ref point,ref velocity,radius);
        }

        static void Deflect(Mechanic? person,Vector3 from,ref Vector3 point,ref Vector3 velocity,float radius)
        {
            if(person?.Visible==true)
                StopLoosePart(from,ref point,ref velocity,radius,person.GlobalPosition,.32f,1.76f);
        }

        public ServiceTeam(RaceCar owner,bool low)
        {
            car=owner;
            Low=low;
            var assets=car.PitAssets??=new();
            car.AddChild(Root);
            fresh=(ShaderMaterial)car._paint.Duplicate();
            used=(ShaderMaterial)car._paint.Duplicate();
            var shade=car.GetNode<MeshInstance3D>("Contact").MaterialOverride;
            var footprint=new PlaneMesh{Size=new Vector2(1.1f,1.58f)};
            T Child<T>(T node,string name) where T:Node3D
            {
                node.Name=name;
                Root.AddChild(node);
                if(node is Mechanic person)
                {
                    person.Assets=assets;
                    node.AddChild(new MeshInstance3D{Mesh=footprint,MaterialOverride=shade,
                        Position=Vector3.Up*.051f,CastShadow=GeometryInstance3D.ShadowCastingSetting.Off});
                }
                return node;
            }
            for(int i=0;i<4;i++)
            {
                guns[i]=Child(new Mechanic(),"Gunner"+i);
                removers[i]=Child(new Mechanic(),"Removal"+i);
                fitters[i]=Child(new Mechanic(),"Fitter"+i);
                guns[i].SetMember(i);
                removers[i].SetMember(4+i);
                fitters[i].SetMember(8+i);
                tools[i]=Child(assets.Tool("WheelGun",low),"Gun"+i);
                incoming[i]=Child(new MeshInstance3D{Mesh=car._wheelStates[i].Original,MaterialOverride=fresh},"Incoming"+i);
                outgoing[i]=Child(new MeshInstance3D{MaterialOverride=used},"Outgoing"+i);
                if(i>=2) continue;
                operators[i]=Child(new Mechanic(),"Operator"+i);
                operators[i].SetMember(12+i);
                if(car._model is CarClass.Formula or CarClass.Truck)
                {
                    receivers[i]=Child(new Mechanic(),"Receiver"+i);
                    receivers[i].SetMember(5+i);
                }
                jacks[i]=Child(assets.Tool("Jack",low),"Jack"+i);
            }
        }

        void Begin(PitService work,int pitSide)
        {
            repaired=false;
            PaintTyre(used,work.OldSet);
            PaintTyre(fresh,work.NewSet);
            Repaint();
            for(int i=0;i<4;i++)
            {
                layers[i]=car._wheels[i].Layers;
                outgoing[i].Mesh=car._wheels[i].Mesh;
                outgoing[i].MaterialOverride=car._wheelStates[i].Stage==WheelDamage.Cracked?null:used;
                hasWheel[i]=!car._wheelStates[i].Detached;
            }
            PrepareRepair(work,pitSide);
            Root.Show();
        }

        public void Repaint()
        {
            void Dress(Mechanic person)=>person.Setup(Low,car._primary,car._secondary,car._detail);
            foreach(var pair in bodywork)
                if(pair!=null) { Dress(pair.Remove); Dress(pair.Install); }
            for(int i=0;i<4;i++)
            {
                Dress(guns[i]);
                Dress(removers[i]);
                Dress(fitters[i]);
                guns[i].DressTool(tools[i]);
                if(i>=2) continue;
                Dress(operators[i]);
                if(receivers[i]!=null) Dress(receivers[i]);
                operators[i].DressTool(jacks[i]);
            }
        }

        public void Finish()
        {
            if(!Root.Visible) return;
            Root.Hide();
            ClearRepair();
            waiting=false;
            Root.Transform=Transform3D.Identity;
            for(int i=0;i<4;i++) car._wheels[i].Layers=layers[i];
        }

        // The crew waits at the bay while the car approaches. The driver
        // can still change the spare set right up to the service lock.
        public void WaitAt(Transform3D bay,int side,TyreCompound set)
        {
            if(!waiting)
            {
                float routine=PitService.RoutineSeconds(car._model);
                Sample(new(PitWork.Routine,routine,0,0,0,car.Compound,set),routine,side);
                waiting=true;
                stagedSet=set;
            }
            if(stagedSet!=set) PaintTyre(fresh,stagedSet=set);
            Root.Transform=car.Transform.AffineInverse()*bay;
        }

        static float Ramp(float t,float start,float end)=>Mathf.SmoothStep(start,end,t);

        public void Sample(PitService work,float remaining,int pitSide)
        {
            if(waiting) Finish();
            if(!Root.Visible) Begin(work,pitSide);
            float scale=PitService.RoutineSeconds(car._model)/4;
            float t=(work.Duration-remaining)/scale;
            remaining/=scale;
            float lift=.085f*Ramp(t,.25f,.63f)*Ramp(remaining,.48f,.78f);
            car.Position+=car.Basis.Y*lift;
            Root.Position=Vector3.Down*lift;
            SampleRepair(work.Duration-remaining*scale,lift);
            // Finish mechanical repairs while the car is still supported.
            if(!repaired && remaining<=1.05f)
            {
                ClearRepair();
                car.Repair();
                repaired=true;
            }
            for(int i=0;i<2;i++)
            {
                float end=i==0?-1:1;
                float length=car._model switch {
                    CarClass.Formula=>i==0?2.63f:2.24f, CarClass.Truck=>2.79f,
                    CarClass.ClioCup=>2.02f, _=>2.3f };
                // Front jack is already waiting beyond the nose. Only the
                // rear operator crosses in after the car has passed.
                float move=i==0?1-Ramp(remaining,0,.85f):1-Ramp(t,0,.58f);
                float lateral=pitSide*move*(car._model==CarClass.Truck?1.82f:1.55f);
                var saddle=new Vector3(lateral,.125f+lift,end*(length+.36f*move));
                jacks[i].Position=saddle;
                operators[i].Position=new(lateral,0,saddle.Z+end*1.68f);
                operators[i].Rotation=jacks[i].Rotation=new(0,i==0?MathF.PI:0,0);
                operators[i].Pose("brace","lift",.2f*lift/.085f);
                operators[i].HoldJack(jacks[i]);
            }
            for(int i=0;i<4;i++) Corner(i,t-.03f*((i+car.ServiceVariation)%4),remaining,lift,pitSide);
        }

        void Corner(int i,float t,float remaining,float lift,int pitSide)
        {
            var state=car._wheelStates[i];
            var hub=state.Seat+Vector3.Up*lift;
            int side=Math.Sign(hub.X),end=i<2?-1:1;
            var outwards=Vector3.Right*side;
            float clear=1-Ramp(remaining,.24f,.98f);
            float inPlace=Ramp(t,0,.56f)*(1-clear);
            float pull=Ramp(t,1,1.53f);
            float fit=Ramp(t,1.53f,2.15f);
            float gap=Ramp(t,.86f,1.18f)*(1-Ramp(t,2.04f,2.38f));
            float reach=inPlace*(1-gap);
            if(checkHub[i]) reach*=1-.37f*Inspection((t-2.57f)*PitService.RoutineSeconds(car._model)/4);
            var technician=guns[i];
            float yaw=side*MathF.PI/2;
            bool single=car._model is CarClass.GT or CarClass.ClioCup or CarClass.M2CS;
            float space=single?1.86f:car._model==CarClass.Truck?1.17f:.88f;
            technician.Position=new(hub.X+side*(state.Width*.5f+.9f+space*(1-reach)),0,hub.Z);
            technician.Rotation=new(0,yaw,0);
            technician.Pose("kneel","reach",reach);
            tools[i].Position=technician.Position-outwards*(.64f+.26f*reach)
                +Vector3.Up*Mathf.Lerp(.6f,hub.Y,reach);
            tools[i].Rotation=new(0,yaw,0);
            technician.HoldGun(tools[i]);

            var wheel=car._wheels[i];
            // Hide only the tyre mesh. Its brake rotor stays at the hub.
            wheel.Layers=t>=1?0u:layers[i];
            outgoing[i].Visible=hasWheel[i] && t>=1;
            var along=Vector3.Back*end;
            float offset=car._model==CarClass.Truck?1.26f:1.01f;
            // Pull clear of the hub before rolling along the apron. The
            // spare waits wider so the two tyre cylinders never cross.
            bool relay=!single && side==pitSide;
            float delay=.075f*((car.ServiceVariation+i)%3);
            float pass=Ramp(t,1.64f+delay,2.4f+delay);
            float returnToBox=Ramp(t,2.35f+delay,3.54f+delay);
            float distance=offset*Ramp(t,1.18f,1.74f)+pass*(single?.17f:.29f);
            var old=hub+outwards*(pull*.75f+pass*(single?.64f:.82f))+along*distance;
            float waiting=single?.94f:car._model==CarClass.Truck?1.22f:1.15f;
            float spareGap=single?.92f:car._model==CarClass.Truck?.78f:.67f;
            var next=hub+outwards*((1-fit)*waiting)-along*(spareGap*(1-Ramp(t,1.37f,1.92f)));
            old.Y-=lift*pull;
            next.Y-=lift*(1-fit);
            float roll=relay?returnToBox*(.98f+.11f*car.ServiceVariation):0;
            outgoing[i].Position=old+outwards*roll;
            float turn=relay?Ramp(t,2.04f+delay,2.49f+delay):0;
            outgoing[i].Basis=new Basis(Vector3.Up,side*end*turn*MathF.PI/2)*
                new Basis(Vector3.Right,end*(distance+roll)/car._radius);
            incoming[i].Position=next;
            incoming[i].Rotation=new(end*spareGap*(Ramp(t,1.37f,1.92f)-1)/car._radius,0,0);
            var remove=removers[i];
            var install=fitters[i];
            remove.Rotation=new(0,end<0?MathF.PI:0,0);
            install.Rotation=new(0,end<0?0:MathF.PI,0);
            float take=Ramp(t,.81f,1.18f);
            float stepBack=.66f*Ramp(t,2.24f+delay,2.5f+delay);
            remove.Position=new(old.X+side*(.58f*(1-pull)+.72f*(1-inPlace)-.30f*pass),0,
                old.Z+end*(.59f+.65f*(1-take)+stepBack));
            float back=Ramp(t,2.05f,2.59f);
            install.Position=new(next.X+side*(.56f*fit+.77f*back),0,next.Z-end*(.58f+.48f*back+.29f*Ramp(t,1.88f,2.25f)));
            remove.Pose("kneel","lift",Ramp(t,.6f,1.15f));
            install.Pose("lift","retreat",Ramp(t,2.14f,2.87f));
            if(relay)
            {
                var receiver=receivers[i/2];
                var point=hub+outwards*(2.18f+roll)+along*(offset+.29f);
                receiver.Position=point with {Y=0};
                receiver.Rotation=new(0,yaw,0);
                receiver.Pose("lift","carry",.3f*(1-Ramp(t,1.75f,2.35f)));
                receiver.HoldWheel(outgoing[i],state.Width,car._radius,hasWheel[i]?Ramp(t,1.93f+delay,2.29f+delay):0);
                if(t>=2.4f+delay) remove.Pose("lift","clear",Ramp(t,2.4f+delay,3.2f+delay));
            }
            // GT crews use one handler per corner. Set the used wheel down
            // before stepping around the gun to pick up its replacement.
            if(single)
            {
                install.Hide();
                float swap=Ramp(t,1.25f,1.83f);
                // Stand outboard of the two sets and turn towards the hub.
                // Keep a clear corridor between the tyres and withdrawn gun.
                var grip=old.Lerp(next,swap);
                float standBack=1-Ramp(t,.82f,1.14f)+Ramp(t,1.99f,2.38f);
                remove.Position=grip+outwards*(.55f+clear*.5f)-Vector3.Up*grip.Y
                    +along*(standBack*.95f);
                remove.Rotation=new(0,yaw-side*end*standBack*.89f,0);
                remove.Pose("lift","retreat",Ramp(t,2.14f,2.87f));
                float grasp=t<1.53f?(hasWheel[i]?take*(1-Ramp(t,1.26f,1.55f)):0):
                    Ramp(t,1.55f,1.8f)*(1-Ramp(t,2.03f,2.26f));
                remove.HoldWheel(t<1.53f?outgoing[i]:incoming[i],state.Width,car._radius,grasp);
            }
            else
            {
                float grasp=hasWheel[i]?take*(1-Ramp(t,2.24f+delay,2.49f+delay)):0;
                remove.HoldWheel(outgoing[i],state.Width,car._radius,grasp);
                install.HoldWheel(incoming[i],state.Width,car._radius,1-Ramp(t,1.88f,2.25f));
            }
        }
    }
}
