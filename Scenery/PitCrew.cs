using System;
using Godot;

namespace TrackLab;

public partial class RaceCar
{
    ServiceTeam? _service;
    private bool RelayCrew=>_model is CarClass.Formula or CarClass.Truck or CarClass.MonsterTruck;
    internal int ServiceVariation { get; set; }
    internal Mechanic.Library? PitAssets { get; set; }
    internal Garage? CrewGarage { get; set; }
    internal Vector3 ServiceWheel(int side)=>_wheelStates[side<0?0:1].Seat;

    internal void DeflectCrew(Vector3 from,ref Vector3 point,ref Vector3 velocity,float radius)
    {
        _service?.Deflect(from,ref point,ref velocity,radius);
    }

    // Sample the simulation clock after PlaceCar. No animation clock runs
    // during pause, and a skipped frame cannot leave an empty hub at release.
    internal void ServicePose(PitService work,float remaining,int pitSide,bool low,
        int stops=-1,int tick=0,float bayOffset=0)
    {
        if(remaining<=0)
        {
            if(_service==null) return;
            if(_service.Stop>=0 && stops==_service.Stop+1)
                _service.Depart(work,pitSide,tick,bayOffset);
            else _service.Finish();
            return;
        }
        GetTeam(low).Sample(work,remaining,pitSide,stops);
    }

    internal void CancelService()=>_service?.Finish();

    internal void StageService(Transform3D bay,int side,bool low,TyreCompound set,float seconds=0) =>
        GetTeam(low).WaitAt(bay,side,set,seconds);

    // Build the real roster while the venue is loading. Keep the waiting
    // pose out of gameplay until the driver reaches the 80 m approach.
    internal void WarmService(int side,bool low)
    {
        var team=GetTeam(low);
        team.WaitAt(Transform,side,Compound);
        team.Finish();
        team.WarmMaterials();
    }

    ServiceTeam GetTeam(bool low)
    {
        if(_service==null || _service.Low!=low)
        {
            if(_service!=null)
            {
                _service.Finish();
                _service.Root.Free();
                _service.PitWall.Free();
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
        readonly Mechanic marshal,engineer,analyst;
        readonly Node3D[] tools=new Node3D[4], jacks=new Node3D[2];
        readonly MeshInstance3D[] incoming=new MeshInstance3D[4], outgoing=new MeshInstance3D[4];
        readonly ShaderMaterial fresh,used;
        readonly uint[] layers=new uint[4];
        readonly bool[] hasWheel=new bool[4];
        bool repaired,waiting;
        TyreCompound stagedSet;

        public void Deflect(Vector3 from,ref Vector3 point,ref Vector3 velocity,float radius)
        {
            if(PitWall.Visible)
            {
                Deflect(engineer,from,ref point,ref velocity,radius);
                Deflect(analyst,from,ref point,ref velocity,radius);
            }
            if(!Root.Visible) return;
            Deflect(guns,from,ref point,ref velocity,radius);
            Deflect(removers,from,ref point,ref velocity,radius);
            Deflect(fitters,from,ref point,ref velocity,radius);
            Deflect(operators,from,ref point,ref velocity,radius);
            Deflect(receivers,from,ref point,ref velocity,radius);
            Deflect(marshal,from,ref point,ref velocity,radius);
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
            car.AddChild(PitWall);
            fresh=(ShaderMaterial)car._paint.Duplicate();
            used=(ShaderMaterial)car._paint.Duplicate();
            var shade=car.GetNode<MeshInstance3D>("Contact").MaterialOverride;
            var footprint=new PlaneMesh{Size=new Vector2(1.1f,1.58f)};
            T Child<T>(T node,string name,Node3D? parent=null) where T:Node3D
            {
                node.Name=name;
                (parent??Root).AddChild(node);
                if(node is Mechanic person)
                {
                    person.Assets=assets;
                    node.AddChild(new MeshInstance3D{Mesh=footprint,MaterialOverride=shade,
                        Position=Vector3.Up*.051f,CastShadow=GeometryInstance3D.ShadowCastingSetting.Off});
                }
                return node;
            }
            marshal=Child(new Mechanic(),"Lollipop");
            marshal.SetMember(12);
            engineer=Child(new Mechanic(),"Engineer",PitWall);
            engineer.SetMember(CrewLook.Engineer);
            analyst=Child(new Mechanic(),"Analyst",PitWall);
            analyst.SetMember(CrewLook.Analyst);
            PitWall.AddChild(desk);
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
                if(car.RelayCrew)
                {
                    receivers[i]=Child(new Mechanic(),"Receiver"+i);
                    receivers[i].SetMember(5+i);
                }
                jacks[i]=Child(assets.Tool("Jack",low),"Jack"+i);
            }
        }

        public void WarmMaterials()
        {
            if(RenderingServer.GetCurrentRenderingMethod()!="gl_compatibility") return;
            MaterialWarmup.SubmitMesh(car,(MeshInstance3D)tools[0]);
            MaterialWarmup.SubmitMesh(car,(MeshInstance3D)jacks[0]);
            // Compile the marshal's unshaded sign and lit pole before the
            // crew becomes visible on the 80 m approach.
            MaterialWarmup.SubmitMesh(car,marshal.GetNode<MeshInstance3D>("PitSignal"));
            MaterialWarmup.SubmitMesh(car,marshal.GetNode<MeshInstance3D>("PitPole"));
            // A plain mesh proxy misses the skinning shader. Use the same
            // rig and suit as a gunner, clipped below all camera planes.
            var proxy=new Mechanic { Assets=car.PitAssets, Position=Vector3.Down*20000 };
            car.AddChild(proxy);
            proxy.Setup(Low,car._primary,car._secondary,car._detail);
            foreach(MeshInstance3D mesh in proxy.FindChildren("*","MeshInstance3D",true,false))
            {
                mesh.CastShadow=GeometryInstance3D.ShadowCastingSetting.Off;
                RenderingServer.InstanceSetIgnoreCulling(mesh.GetInstance(),true);
            }
            RenderingServer.Singleton.Connect(RenderingServer.SignalName.FramePostDraw,
                new Callable(proxy,Node.MethodName.QueueFree),(uint)GodotObject.ConnectFlags.OneShot);
        }

        void Begin(PitService work,int pitSide)
        {
            repaired=false;
            variation=car.ServiceVariation;
            PaintTyre(used,work.OldSet);
            PaintTyre(fresh,work.NewSet);
            Repaint();
            for(int i=0;i<4;i++)
            {
                incoming[i].Show();
                layers[i]=car._wheels[i].Layers;
                outgoing[i].Mesh=car._wheels[i].Mesh;
                outgoing[i].MaterialOverride=car._wheelStates[i].Stage==WheelDamage.Cracked?null:used;
                hasWheel[i]=!car._wheelStates[i].Detached;
            }
            PrepareRepair(work,pitSide);
            // Plan each boot contact once per stop from the same paths used
            // by the crew. Include the repair interval and the final retreat.
            int frames=Mathf.CeilToInt(work.Duration*24);
            sampleRate=frames/work.Duration;
            for(int frame=0;frame<=frames;frame++)
            {
                float seconds=frame/sampleRate;
                PositionTeam(seconds,work.Duration-seconds,0,pitSide,frame);
            }
            Root.Show();
        }

        void Dress(Mechanic person)
        {
            person.SetLook(car.CrewGarage?.Crew(person.Member)??CrewLook.Default(person.Member));
            person.Setup(Low,car._primary,car._secondary,car._detail);
        }

        public void Repaint()
        {
            Dress(marshal);
            Dress(engineer);
            Dress(analyst);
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
            if(!Root.Visible && release<0) return;
            Root.Hide();
            ClearRepair();
            if(stowed!=null)
            {
                foreach(var child in stowed) child.Show();
                stowed=null;
                PitWall.Hide();
                analyst.Show();
                desk.Show();
                lastUpdate=-1;
                // Recovery never hides the mounted wheels. Restoring the
                // layers saved by a previous tyre change could hide them.
                return;
            }
            Stop=-1;
            release=-1;
            walking=-1;
            settled=false;
            lastIdle=-1;
            home.Clear();
            waiting=false;
            Root.Transform=Transform3D.Identity;
            for(int i=0;i<4;i++) car._wheels[i].Layers=layers[i];
        }

        // The crew waits at the bay while the car approaches. The driver
        // can still change the spare set right up to the service lock.
        public void WaitAt(Transform3D bay,int side,TyreCompound set,float seconds=0)
        {
            if(release>=0) Finish();
            float routine=PitService.RoutineSeconds(car._model);
            if(!waiting)
            {
                Sample(new(PitWork.Routine,routine,0,0,0,car.Compound,set),routine,side);
                waiting=true;
                stagedSet=set;
            }
            if(stagedSet!=set) PaintTyre(fresh,stagedSet=set);
            Root.Transform=car.Transform.AffineInverse()*bay;
            if(seconds>0) PositionTeam(0,routine,0,side,-1,seconds);
        }

        static float Ramp(float t,float start,float end)=>Mathf.SmoothStep(start,end,t);

        public void Sample(PitService work,float remaining,int pitSide,int stops=-1)
        {
            if(waiting || release>=0 || stowed!=null) Finish();
            if(!Root.Visible) Begin(work,pitSide);
            Stop=stops;
            parked=car.Transform;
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
            PositionTeam(t*scale,remaining*scale,lift,pitSide,-1);
        }

        float sampleRate;
        void PositionTeam(float seconds,float remaining,float lift,int pitSide,int frame,float idleTime=-1)
        {
            float scale=PitService.RoutineSeconds(car._model)/4;
            float t=seconds/scale;
            remaining/=scale;
            float idle=idleTime>=0?1:0,clock=idleTime>=0?idleTime:seconds;
            // Both jacks and wheel teams must be out of the corridor before the
            // board rises. The service lock still holds the car for the green.
            float retreat=1-Ramp(remaining,.4f,.98f);
            var station=new Vector3(-pitSide*(2.7f+.46f*retreat),0,-5.62f);
            if(frame>=0) marshal.PlanStep(station,Mathf.Pi,0,variation,frame==0);
            else
            {
                marshal.Position=station;
                marshal.Rotation=new(0,Mathf.Pi,0);
                marshal.Pose("clear","clear",0);
                marshal.Walk(seconds*sampleRate,waiting:idle,seconds:clock);
                marshal.Act(clock,variation,Vector3.Up,waiting:idle);
                marshal.Signal(Mathf.Clamp((.4f-remaining)/.37f,0,1),pitSide);
            }
            for(int i=0;i<2;i++)
            {
                float end=i==0?-1:1;
                float length=car._model switch {
                    CarClass.Formula=>i==0?2.63f:2.24f, CarClass.Truck=>2.79f,
                    CarClass.MonsterTruck=>2.79f,
                    CarClass.ClioCup=>2.02f, _=>2.3f };
                // Front jack is already waiting beyond the nose. Only the
                // rear operator crosses in after the car has passed.
                float move=i==0?retreat:Math.Max(retreat,1-Ramp(t,0,.58f));
                float lateral=pitSide*move*(car._model switch {
                    CarClass.Truck=>1.82f,CarClass.MonsterTruck=>2.52f,_=>1.55f});
                var saddle=new Vector3(lateral,.125f+lift,end*(length+.36f*move));
                var place=new Vector3(lateral,0,saddle.Z+end*1.68f);
                float yaw=i==0?MathF.PI:0;
                if(frame>=0)
                {
                    operators[i].PlanStep(place,yaw,1-move,variation,frame==0);
                    continue;
                }
                jacks[i].Position=saddle;
                operators[i].Position=place;
                operators[i].Rotation=jacks[i].Rotation=new(0,i==0?MathF.PI:0,0);
                operators[i].Pose("brace","lift",.2f*lift/.085f);
                operators[i].Walk(seconds*sampleRate,waiting:idle,seconds:clock);
                operators[i].Act(clock,variation,saddle,1-move,waiting:idle);
                operators[i].HoldJack(jacks[i]);
            }
            for(int i=0;i<4;i++) Corner(i,t-.03f*((i+variation)%4),remaining,lift,pitSide,seconds,frame,clock,idle);
        }

        void Corner(int i,float t,float remaining,float lift,int pitSide,float seconds,int frame,float clock,float idle)
        {
            var state=car._wheelStates[i];
            var hub=state.Seat+Vector3.Up*lift;
            int side=Math.Sign(hub.X),end=i<2?-1:1;
            var outwards=Vector3.Right*side;
            float clear=1-Ramp(remaining,.4f,.98f);
            float inPlace=Ramp(t,0,.56f)*(1-clear);
            float pull=Ramp(t,1,1.53f);
            float fit=Ramp(t,1.53f,2.15f);
            float gap=Ramp(t,.86f,1.18f)*(1-Ramp(t,2.04f,2.38f));
            float reach=inPlace*(1-gap);
            if(checkHub[i]) reach*=1-.37f*Inspection((t-2.57f)*PitService.RoutineSeconds(car._model)/4);
            var technician=guns[i];
            float yaw=side*MathF.PI/2;
            bool single=!car.RelayCrew, monster=car._model==CarClass.MonsterTruck;
            bool stadium=car._model==CarClass.StadiumTruck;
            float space=single?1.86f:monster?2.22f:car._model==CarClass.Truck?1.17f:.88f;
            float sample=seconds*sampleRate;
            float ready=Ramp(t,0,.50f)*(1-clear);
            float withdraw=gap*(single?.74f:.44f);
            float bend=ready*(1-withdraw);
            var gunPosition=new Vector3(hub.X+side*(state.Width*.5f+.9f+space*(1-reach)),0,hub.Z);
            if(monster) gunPosition.Z+=end*.44f*Ramp(1-inPlace*(1-gap),0,.22f);
            // A shorter gunner needs a closer stance at the low Fun Cup hub.
            // Keep the socket on the hub and plan the feet at the same offset.
            var stance=gunPosition;
            if(car._model==CarClass.FunCup)
                stance-=outwards*(.018f*reach*(1-Mathf.SmoothStep(1.63f,1.70f,technician.Stature)));
            if(frame>=0) technician.PlanStep(stance,yaw,bend,variation,frame==0);
            else
            {
                technician.Position=stance;
                technician.Rotation=new(0,yaw,0);
                if(ready<1) technician.Pose("clear","reach",ready);
                else technician.Pose("brace","reach",Mathf.Lerp(.18f,1,reach));
                tools[i].Position=gunPosition-outwards*(.64f+.26f*reach)
                    +Vector3.Up*Mathf.Lerp(Mathf.Lerp(.98f,.6f,ready),hub.Y,reach);
                tools[i].Rotation=new(0,yaw,0);
                technician.Walk(sample,waiting:idle,seconds:clock);
                technician.AimGun(tools[i],clock,variation,reach,t);
                technician.Act(clock,variation,hub,reach,waiting:idle);
                technician.HoldGun(tools[i]);
                // Hide only the tyre mesh. Its brake rotor stays at the hub.
                car._wheels[i].Layers=t>=1?0u:layers[i];
                outgoing[i].Visible=hasWheel[i] && t>=1;
            }
            var along=Vector3.Back*end;
            bool truck=monster || car._model==CarClass.Truck;
            float offset=monster?1.79f:truck?1.26f:1.01f;
            // Pull clear of the hub before rolling along the apron. The
            // spare waits wider so the two tyre cylinders never cross.
            bool relay=!single && side==pitSide;
            float delay=.075f*((variation+i)%3);
            float pass=Ramp(t,1.64f+delay,2.4f+delay);
            float returnToBox=Ramp(t,2.35f+delay,3.54f+delay);
            float distance=offset*Ramp(t,1.18f,1.74f)+pass*(single?.17f:.29f);
            var old=hub+outwards*(pull*(monster?1.17f:.75f)+pass*(single?.64f:.82f))+along*distance;
            // Stagger the tall tyres across two lanes until the old tread
            // clears. Leave the front and rear spares on opposite sides of centre.
            float waiting=single?.94f:monster?2.36f:truck?1.22f:1.15f;
            float spareGap=single?.92f:monster?.98f:truck?1f:.90f;
            var next=hub+outwards*((1-fit)*waiting)-along*(spareGap*(1-Ramp(t,1.37f,1.92f)));
            old.Y-=lift*pull;
            next.Y-=lift*(1-fit);
            float roll=relay?returnToBox*(.98f+.11f*variation):0;
            var remove=removers[i];
            var install=fitters[i];
            float removeYaw=end<0?MathF.PI:0,installYaw=end<0?0:MathF.PI;
            float take=Ramp(t,.81f,1.18f);
            float stepBack=.66f*Ramp(t,2.24f+delay,2.5f+delay);
            Vector3 remover,fitter=default;
            if(single)
            {
                // One handler sets the old wheel down, plants and turns to
                // meet the new tyre. The stance follows the same turn.
                var grip=old.Lerp(next,Ramp(t,1.25f,1.83f));
                float standBack=1-Ramp(t,.82f,1.14f)+Ramp(t,1.99f,2.38f);
                // Walk around the spare on the way in, then step back
                // inside the deposited tyre on the way out.
                float around=Ramp(t,.88f,1.32f)*(1-Ramp(t,1.95f,2.14f));
                float step=stadium?.62f+.07f*Ramp(t,2.2f,2.42f):.55f;
                remover=grip+outwards*(step+clear*.5f+.16f*around)-Vector3.Up*grip.Y
                    +along*(standBack*(stadium?.83f:.95f)-.48f*Ramp(t,2.12f,2.62f));
                removeYaw=yaw-side*end*standBack*.89f;
            }
            else
            {
                // In the relay, turn into the wheel shoulder. A straight
                // reach puts the operator's knees in the rolling tread.
                float arm=monster?.84f:truck?.46f:.53f;
                float standBack=monster?1.28f:truck?.74f+.20f*pull-.10f*pass:.76f;
                // Stay within reach of the far shoulder as the receiver turns the tyre.
                if(relay) standBack-=(truck?.03f:.05f)*pass;
                remover=new(old.X+side*(arm*(1-pull)+.72f*(1-inPlace)-.30f*pass),0,
                    old.Z+end*(standBack+.65f*(1-take)+stepBack));
                removeYaw+=side*end*(.35f*(1-pull)-(truck?.32f:0)*pass);
                float back=Ramp(t,2.05f,2.59f);
                float stature=Mathf.SmoothStep(1.63f,1.89f,install.Stature);
                float stand=monster?Mathf.Lerp(1.015f,1.085f,stature):truck?Mathf.Lerp(.66f,.73f,stature):.49f+.07f*fit;
                fitter=new(next.X+side*(stand+.77f*back),0,
                    next.Z-end*((truck?.46f:.45f)+.48f*back+.29f*Ramp(t,1.88f,2.25f)));
                installYaw-=side*end*(monster?1.14f:truck?.88f:.76f);
            }
            var receiver=receivers[i/2];
            float apron=monster?Mathf.Lerp(3.21f,3.29f,Mathf.SmoothStep(1.63f,1.89f,receiver.Stature)):truck?2.43f:2.33f;
            var point=(hub+outwards*(apron+roll)+along*(offset+.29f)) with {Y=0};
            float release=single?Ramp(t,2.14f,2.87f):Ramp(t,2.4f+delay,3.2f+delay);
            float crouch=Ramp(t,.06f+delay,.75f)*(1-release);
            float fitBend=Ramp(t,.14f+delay,1.01f)*(1-Ramp(t,2.14f,2.87f));
            float collect=Ramp(t,1+delay,1.89f+delay);
            // The truck tread comes up to waist height.
            if(monster) { crouch*=.14f; fitBend*=.12f; collect*=.14f; }
            else if(truck) { crouch*=.68f; fitBend*=.58f; collect*=.62f; }
            if(frame>=0)
            {
                remove.PlanStep(remover,removeYaw,crouch,variation,frame==0);
                if(!single) install.PlanStep(fitter,installYaw,fitBend,variation,frame==0);
                if(relay) receiver.PlanStep(point,yaw,collect,variation+1,frame==0);
                return;
            }
            // The bay is tangent to the road at its centre. Follow the
            // curved surface as large spares roll away from the raised hub.
            Vector3 Ground(Vector3 centre,float free)
            {
                if(!monster || free==0 || car.DebrisHeight is not {} ground) return centre;
                var contact=Root.ToGlobal(centre-Vector3.Up*centre.Y);
                float error=ground(new(contact.X,contact.Z))-contact.Y;
                return centre+Vector3.Up*(error*Root.GlobalBasis.Y.Y*free);
            }
            outgoing[i].Position=Ground(old+outwards*roll,pull);
            float turn=relay?Ramp(t,2.04f+delay,2.49f+delay):0;
            outgoing[i].Basis=new Basis(Vector3.Up,side*end*turn*MathF.PI/2)*
                new Basis(Vector3.Right,end*(distance+roll)/car._radius);
            incoming[i].Position=Ground(next,1-fit);
            incoming[i].Rotation=new(end*spareGap*(Ramp(t,1.37f,1.92f)-1)/car._radius,0,0);
            remove.Position=remover;
            remove.Rotation=new(0,removeYaw,0);
            remove.Pose("clear","lift",crouch);
            remove.Walk(sample,waiting:idle,seconds:clock);
            remove.Act(clock,variation,single?old.Lerp(next,Ramp(t,1.25f,1.83f)):old,crouch,waiting:idle);
            if(relay)
            {
                receiver.Position=point;
                receiver.Rotation=new(0,yaw,0);
                receiver.Pose("clear","lift",collect);
                receiver.Walk(sample,waiting:idle,seconds:clock);
                receiver.Act(clock,variation+1,outgoing[i].Position,collect,waiting:idle);
                receiver.HoldWheel(outgoing[i],state.Width,car._radius,hasWheel[i]?Ramp(t,1.93f+delay,2.29f+delay):0);
            }
            if(single)
            {
                install.Hide();
                float grasp=t<1.53f?(hasWheel[i]?take*(1-Ramp(t,1.26f,1.55f)):0):
                    Ramp(t,1.55f,1.8f)*(1-Ramp(t,2.03f,2.26f));
                remove.HoldWheel(t<1.53f?outgoing[i]:incoming[i],state.Width,car._radius,grasp);
            }
            else
            {
                install.Position=fitter;
                install.Rotation=new(0,installYaw,0);
                install.Pose("clear","lift",fitBend);
                install.Walk(sample,waiting:idle,seconds:clock);
                install.Act(clock,variation,next,fitBend,waiting:idle);
                float grasp=hasWheel[i]?take*(1-Ramp(t,2.24f+delay,2.49f+delay)):0;
                remove.HoldWheel(outgoing[i],state.Width,car._radius,grasp);
                install.HoldWheel(incoming[i],state.Width,car._radius,Ramp(t,.4f,1.01f)*(1-Ramp(t,1.88f,2.25f)));
            }
        }
    }
}
