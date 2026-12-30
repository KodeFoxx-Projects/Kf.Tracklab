using Godot;
using System;
using System.Collections.Generic;

namespace TrackLab;

public partial class RaceCar
{
    internal const float GarageRepairTime=2.4f;

    // Sample after the carrier has set the car down. The recovery timeline
    // owns the actual repair, including instantaneous skips.
    internal void GarageRepair(int side,bool low,float seconds,bool speaking,bool damaged) =>
        GetTeam(low).GarageWork(side,seconds,speaking,damaged);

    sealed partial class ServiceTeam
    {
        readonly BodyExchange?[] bodywork=new BodyExchange?[2];
        readonly bool[] checkHub=new bool[4];
        float repairStart,repairSpan,extra;
        List<Node3D>? stowed;

        public void GarageWork(int side,float seconds,bool speaking,bool damaged)
        {
            if(stowed==null)
            {
                Finish();
                // Borrow the existing roster. Keep the spare wheels, jacks
                // and release board off the apron during a garage inspection.
                stowed=new();
                foreach(Node3D child in Root.GetChildren())
                    if(child.Visible) { stowed.Add(child); child.Hide(); }
                Root.Show();
                PitWall.Transform=car.GlobalTransform;
                PitWall.Show();
                analyst.Hide();
                desk.Hide();
                Dress(engineer);
                engineer.Position=new(side*3.25f,0,0);
                engineer.Rotation=new(0,side*Mathf.Pi/2,0);
                if(damaged && seconds<GarageRepairTime) PrepareBodywork(side);
                for(int i=0;i<4;i++)
                {
                    Dress(guns[i]);
                    guns[i].Show();
                    tools[i].Visible=damaged;
                    if(damaged) guns[i].DressTool(tools[i]);
                    for(int frame=0;frame<=84;frame++) GarageCorner(i,frame/24f,damaged,frame);
                }
            }
            engineer.Gesture(seconds,speaking);
            if(seconds>=GarageRepairTime) ClearRepair();
            else foreach(var pair in bodywork)
                pair?.Sample(seconds/GarageRepairTime,0,seconds,car.ServiceVariation);
            for(int i=0;i<4;i++) GarageCorner(i,seconds,damaged,-1);
        }

        void GarageCorner(int i,float seconds,bool damaged,int frame)
        {
            var wheel=car._wheelStates[i];
            var hub=wheel.Seat;
            int side=Math.Sign(hub.X);
            float yaw=side*Mathf.Pi/2;
            var person=guns[i];
            int take=(car.ServiceVariation+i)%3;
            float t=seconds-.085f*((i+car.ServiceVariation)%4);
            float bend=Ramp(t,0,.68f)*(1-Ramp(t,2.25f,3.1f));
            // Withdraw the socket briefly to check the seating before the
            // tightening pulse. A healthy return gets a hands-only check.
            float check=Ramp(t,1.08f,1.36f)*(1-Ramp(t,1.42f,1.78f));
            float reach=bend*(1-.38f*check);
            float distance=(damaged?.9f:.64f)+.68f*(1-bend);
            var outside=Vector3.Right*side;
            var place=new Vector3(hub.X+side*(wheel.Width*.5f+distance),0,hub.Z);
            if(frame>=0)
            {
                person.PlanStep(place,yaw,bend,take,frame==0);
                return;
            }
            person.Position=place;
            person.Rotation=new(0,yaw,0);
            person.Pose("clear",damaged?"reach":"lift",bend);
            float idle=Ramp(t,3.1f,3.24f);
            person.Walk(seconds*24,waiting:idle,seconds:seconds);
            person.Act(seconds,take,hub,reach,waiting:idle,parked:idle,handsFree:!damaged);
            if(damaged)
            {
                var tool=tools[i];
                tool.Position=place-outside*(.64f+.26f*reach)+Vector3.Up*Mathf.Lerp(.98f,hub.Y,reach);
                tool.Rotation=new(0,yaw,0);
                person.AimGun(tool,seconds,take,reach,t+.5f*Ramp(t,1,1.78f));
                person.HoldGun(tool);
            }
            else person.HoldWheel(car._wheels[i],wheel.Width,car._radius,reach);
        }

        void PrepareRepair(PitService work,int pitSide)
        {
            float routine=PitService.RoutineSeconds(car._model);
            extra=work.Duration-routine;
            Array.Clear(checkHub);
            if(extra<=0) return;
            // Keep the gun tests between the initial tightening and the
            // mechanical repair. Only a damaged corner gets rechecked.
            repairStart=.48f*routine;
            repairSpan=work.Duration-.2625f*routine-repairStart;
            for(int i=0;i<4;i++)
            {
                var wheel=car._wheelStates[i];
                checkHub[i]=wheel.Stage!=WheelDamage.Intact || wheel.Camber!=0 || car._parts[4+i].Detached;
            }
            PrepareBodywork(pitSide);
        }

        void PrepareBodywork(int pitSide)
        {
            for(int end=0;end<2;end++)
            {
                var panel=car._parts[end];
                if(!panel.Detached && panel.Current==panel.Intact) continue;
                var pair=bodywork[end]??=new BodyExchange(this,panel);
                pair.Begin(pitSide);
            }
        }

        float Inspection(float seconds)
        {
            if(seconds<=0 || seconds>=extra) return 0;
            int cycles=Math.Max(2,(int)MathF.Round(extra/.88f));
            float wave=MathF.Sin(MathF.PI*cycles*seconds/extra);
            return wave*wave;
        }

        void SampleRepair(float elapsed,float lift)
        {
            if(extra<=0) return;
            float phase=Math.Clamp((elapsed-repairStart)/repairSpan,0,1);
            foreach(var pair in bodywork) pair?.Sample(phase,lift,elapsed,car.ServiceVariation);
        }

        void ClearRepair()
        {
            foreach(var pair in bodywork) pair?.Finish();
        }

        // Two workers use the actual folded and intact panels. Both keep
        // their original object-space coordinates and sponsor paint. A
        // part lost on track cannot also be carried away from the car.
        sealed class BodyExchange
        {
            readonly Panel panel;
            readonly int end;
            readonly bool relay,formulaWing,funCupWing,monster,stadium;
            readonly float rearClearance;
            readonly MeshInstance3D oldPart,newPart;
            internal readonly Mechanic Remove,Install;
            bool active,attached;
            int pit;
            uint layers;
            (Vector3 Left,Vector3 Right) oldGrip,newGrip;

            public BodyExchange(ServiceTeam team,Panel target)
            {
                panel=target;
                end=panel.Rear?1:-1;
                relay=team.car.RelayCrew;
                monster=team.car._model==CarClass.MonsterTruck;
                stadium=team.car._model==CarClass.StadiumTruck;
                formulaWing=panel.Rear && team.car._model==CarClass.Formula && team.car._variant==0;
                funCupWing=panel.Rear && team.car._model==CarClass.FunCup;
                // A short tail needs room for a bent knee behind the fitted tyre.
                if(panel.Rear && relay) rearClearance=team.car._wheelStates[2].Seat.Z+team.car._radius+.48f;
                string prefix=panel.Rear?"Tail":"Nose";
                Mechanic Worker(string role,int member)
                {
                    var person=new Mechanic{Name=prefix+role,Assets=team.car.PitAssets,Visible=false};
                    team.Root.AddChild(person);
                    person.SetMember(member);
                    if(team.car.CrewGarage is {} garage) person.SetLook(garage.Crew(person.Member));
                    person.Setup(team.Low,team.car._primary,team.car._secondary,team.car._detail);
                    person.Rotation=new(0,end<0?MathF.PI:0,0);
                    var shade=team.car.GetNode<MeshInstance3D>("Contact").MaterialOverride;
                    person.AddChild(new MeshInstance3D{Mesh=new PlaneMesh{Size=new Vector2(1.1f,1.58f)},
                        MaterialOverride=shade,Position=Vector3.Up*.051f,
                        CastShadow=GeometryInstance3D.ShadowCastingSetting.Off});
                    return person;
                }
                MeshInstance3D Part(string role)
                {
                    var part=new MeshInstance3D{Name=prefix+role,MaterialOverride=team.car._paint,Visible=false};
                    team.Root.AddChild(part);
                    return part;
                }
                Remove=Worker("Removal",8);
                Install=Worker("Fitter",5);
                oldPart=Part("Damaged");
                newPart=Part("Replacement");
            }

            // Project onto the mesh edges, including between widely spaced
            // vertices on long wing blades. Folded skins use their own lip.
            (Vector3 Left,Vector3 Right) Sockets(Mesh mesh,int side)
            {
                var box=mesh.GetAabb();
                var vertices=mesh.GetFaces();
                Vector3 Grip(int hand)
                {
                    float x=side*Math.Min(.55f,box.Size.X*.28f)+hand*end*Math.Min(.17f,box.Size.X*.23f);
                    // The Fun Cup wing overhangs its diffuser. Grip the trailing
                    // edge so the fitter can reach it while keeping the visor clear.
                    float y=funCupWing?box.End.Y-.04f:box.Position.Y+(monster?.04f:.14f);
                    var target=new Vector3(x,y,box.GetCenter().Z+end*box.Size.Z*.5f);
                    float best=float.MaxValue;
                    var nearest=target;
                    for(int i=0;i<vertices.Length;i++)
                    {
                        var a=vertices[i];
                        var axis=vertices[i%3==2?i-2:i+1]-a;
                        float t=Math.Clamp((target-a).Dot(axis)/Math.Max(.000001f,axis.LengthSquared()),0,1);
                        var point=a+t*axis;
                        float distance=point.DistanceSquaredTo(target);
                        // Prefer the rear lip over the inset support. With
                        // the visor clear, a short worker cannot reach around
                        // the whole depth of a multi-plane Formula wing.
                        if(formulaWing) distance+=1.3f*(point.Z-target.Z)*(point.Z-target.Z);
                        if(distance>=best) continue;
                        best=distance;
                        nearest=point;
                    }
                    return nearest;
                }
                return (Grip(-1),Grip(1));
            }

            public void Begin(int pitSide)
            {
                active=true;
                planSteps=false;
                pit=pitSide;
                layers=panel.Mesh.Layers;
                attached=!panel.Detached;
                if(attached)
                {
                    oldPart.Mesh=panel.Current;
                    oldGrip=Sockets(oldPart.Mesh,pit);
                }
                newPart.Mesh=panel.Intact;
                newGrip=Sockets(newPart.Mesh,-pit);
            }

            public void Finish()
            {
                if(!active) return;
                active=false;
                panel.Mesh.Layers=layers;
                oldPart.Hide();
                newPart.Hide();
                Remove.Hide();
                Install.Hide();
                oldPart.Mesh=null;
            }

            bool planSteps;
            float clock,sample;
            int variant;
            const int Intervals=64;

            public void Sample(float phase,float lift,float elapsed,int variation)
            {
                if(!active) return;
                variant=variation;
                clock=elapsed;
                if(!planSteps)
                {
                    for(int i=0;i<=Intervals;i++)
                    {
                        sample=i;
                        Position(i/(float)Intervals,lift);
                    }
                    planSteps=true;
                }
                sample=phase*Intervals;
                Position(phase,lift);
            }

            void Position(float phase,float lift)
            {
                float exchange=attached?phase:phase*.5f+.5f;
                bool removed=exchange>=.19f;
                if(attached)
                {
                    if(planSteps)
                    {
                        panel.Mesh.Layers=removed?0u:layers;
                        oldPart.Visible=removed;
                    }
                    Carry(oldPart,Remove,oldGrip,pit,Ramp(exchange,.19f,.52f),
                        1-Ramp(exchange,0,.18f),Ramp(exchange,.08f,.18f),lift);
                }
                if(planSteps) newPart.Show();
                Carry(newPart,Install,newGrip,-pit,1-Ramp(exchange,.50f,.82f),
                    Ramp(exchange,.84f,1),1-Ramp(exchange,.84f,.95f),lift);
            }

            void Carry(MeshInstance3D part,Mechanic worker,(Vector3 Left,Vector3 Right) grip,int side,
                float travel,float stepBack,float weight,float lift)
            {
                // Raise the part first, then move outboard of the jack
                // handle before walking back. Reverse this for installation.
                float raise=Ramp(travel,0,.31f);
                float slide=Ramp(travel,.2f,.85f);
                var box=part.Mesh.GetAabb();
                // The relay handlers retreat past the bumper. The single
                // wheel handler stays closer to the axle, so pass outside
                // that row. Lift over a crouching technician on the way.
                // A shorter rear fitter has lower shoulders and less reach.
                // Lower the carry height only, keeping the installed pose.
                float height=monster?1.36f:relay?1.60f:1.04f;
                if(relay && !monster && end>0) height-=1.62f*Math.Max(0,1.89f-worker.Stature);
                // Carry the high wing at shoulder height, with the diffuser below.
                float raised=funCupWing ? 1.46f-(grip.Left.Y+grip.Right.Y)*.5f : height-box.Position.Y;
                float offset=relay?.23f:Math.Max(.35f,(stadium?3.27f:2.94f)-end*box.GetCenter().Z+box.Size.Z*.5f);
                // Pass the relay wheels beyond their row before walking across.
                if(relay) offset+=(monster?2.16f:1.55f)*Ramp(slide,0,.65f);
                var location=new Vector3(side*2.35f*slide,Mathf.Lerp(lift,raised,raise),
                    end*offset*raise);
                var centre=location+(grip.Left+grip.Right)*.5f;
                var reach=Mathf.SmoothStep(.56f,1.14f,centre.Y);
                float across=Math.Max(.33f,side*centre.X);
                float lip=end*(location.Z+box.GetCenter().Z)+box.Size.Z*.5f;
                var station=new Vector3(side*(across+.24f*stepBack),0,
                    end*(Math.Max(end*centre.Z+.53f-.21f*reach,lip+.31f)+.82f*stepBack));
                if(end>0) station.Z=Math.Max(station.Z,rearClearance);
                if(!planSteps)
                {
                    worker.PlanStep(station,worker.Rotation.Y,1-reach,variant,sample==0);
                    return;
                }
                part.Position=location;
                worker.Position=station;
                worker.Show();
                if(centre.Y>1.14f) worker.Pose("carry","clear",Mathf.SmoothStep(1.14f,1.45f,centre.Y));
                else if(centre.Y<.56f) worker.Pose("reach","kneel",Mathf.SmoothStep(.32f,.56f,centre.Y));
                else worker.Pose("kneel","carry",reach);
                worker.Walk(sample,weight);
                worker.Act(clock,variant,centre,weight,panel:true);
                // Preserve space for shell and visor even when the mechanic
                // leans over a tall bumper. Step back before solving the arms.
                var helmet=worker.HelmetCentre-part.Position-box.GetCenter();
                float vertical=Math.Max(0,Math.Abs(helmet.Y)-box.Size.Y*.5f);
                float space=Mathf.Sqrt(Math.Max(0,.202f*.202f-vertical*vertical));
                worker.Position+=Vector3.Back*end*Math.Max(0,box.Size.Z*.5f+space-end*helmet.Z);
                worker.HoldPanel(part.Position+grip.Left,part.Position+grip.Right,weight);
            }
        }
    }
}
