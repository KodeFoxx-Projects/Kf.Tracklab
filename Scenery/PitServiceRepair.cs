using Godot;
using System;

namespace TrackLab;

public partial class RaceCar
{
    sealed partial class ServiceTeam
    {
        readonly BodyExchange?[] bodywork=new BodyExchange?[2];
        readonly bool[] checkHub=new bool[4];
        float repairStart,repairSpan,extra;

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
            for(int end=0;end<2;end++)
            {
                var panel=car._parts[end];
                if(!panel.Detached && panel.Mesh.Mesh==panel.Intact) continue;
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
            foreach(var pair in bodywork) pair?.Sample(phase,lift);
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
            readonly bool relay;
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
                relay=team.car._model is CarClass.Formula or CarClass.Truck;
                string prefix=panel.Rear?"Tail":"Nose";
                Mechanic Worker(string role,int member)
                {
                    var person=new Mechanic{Name=prefix+role,Assets=team.car.PitAssets,Visible=false};
                    team.Root.AddChild(person);
                    person.SetMember(member);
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

            // Fit to actual mesh vertices near the outer lip on this
            // model, including the compact nose on vintage single-seaters.
            (Vector3 Left,Vector3 Right) Sockets(Mesh mesh,int side)
            {
                var box=mesh.GetAabb();
                var vertices=mesh.GetFaces();
                Vector3 Grip(int hand)
                {
                    float x=side*Math.Min(.55f,box.Size.X*.28f)+hand*end*Math.Min(.17f,box.Size.X*.23f);
                    var target=new Vector3(x,box.Position.Y+.09f,box.GetCenter().Z+end*box.Size.Z*.5f);
                    float best=float.MaxValue;
                    var nearest=target;
                    foreach(var vertex in vertices)
                    {
                        float distance=vertex.DistanceSquaredTo(target);
                        if(distance>=best) continue;
                        best=distance;
                        nearest=vertex;
                    }
                    return nearest;
                }
                return (Grip(-1),Grip(1));
            }

            public void Begin(int pitSide)
            {
                active=true;
                pit=pitSide;
                layers=panel.Mesh.Layers;
                attached=!panel.Detached;
                if(attached)
                {
                    oldPart.Mesh=panel.Mesh.Mesh;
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

            public void Sample(float phase,float lift)
            {
                if(!active) return;
                float exchange=attached?phase:phase*.5f+.5f;
                bool removed=exchange>=.19f;
                if(attached)
                {
                    panel.Mesh.Layers=removed?0u:layers;
                    oldPart.Visible=removed;
                    Carry(oldPart,Remove,oldGrip,pit,Ramp(exchange,.19f,.52f),
                        1-Ramp(exchange,0,.18f),Ramp(exchange,.08f,.18f),lift);
                }
                newPart.Show();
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
                float raised=(relay?1.60f:1.04f)-box.Position.Y;
                float offset=relay?.23f:Math.Max(.35f,2.94f-end*box.GetCenter().Z+box.Size.Z*.5f);
                part.Position=new Vector3(side*2.35f*slide,Mathf.Lerp(lift,raised,raise),
                    end*offset*raise);
                var centre=part.Position+(grip.Left+grip.Right)*.5f;
                var reach=Mathf.SmoothStep(.49f,1,centre.Y);
                float across=Math.Max(.52f,side*centre.X);
                worker.Position=new Vector3(side*(across+.24f*stepBack),0,
                    centre.Z+end*(.58f-.17f*reach+.82f*stepBack));
                worker.Show();
                if(centre.Y>1) worker.Pose("carry","clear",Mathf.SmoothStep(1,1.45f,centre.Y));
                else worker.Pose("kneel","carry",reach);
                worker.HoldPanel(part.Position+grip.Left,part.Position+grip.Right,weight);
            }
        }
    }
}
