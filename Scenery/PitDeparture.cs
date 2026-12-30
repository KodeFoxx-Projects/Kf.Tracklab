using System;
using System.Collections.Generic;
using Godot;

namespace TrackLab;

public partial class RaceCar
{
    sealed partial class ServiceTeam
    {
        public int Stop { get; private set; }=-1;
        int variation,release=-1,walking=-1;
        Transform3D parked;
        readonly List<ReturnTrip> home=new(17);
        bool settled;
        int lastIdle=-1;

        // Keep the crew in the original bay, including while a manual driver
        // waits on green. Only cross the lane once the whole car has cleared it.
        public void Depart(PitService work,int side,int tick,float bayOffset)
        {
            if(release<0)
            {
                release=tick;
                PositionTeam(work.Duration,0,0,side,-1);
                for(int i=0;i<4;i++)
                {
                    car._wheels[i].Layers=layers[i];
                    incoming[i].Hide();
                }
                PlanReturn(side,bayOffset);
            }
            float distance=car.Position.DistanceSquaredTo(parked.Origin);
            // Idle between visits. Keep the same people and equipment, but
            // stop drawing and solving the rigs out on the circuit.
            if(settled && !PitWall.Visible)
            {
                if(Root.Visible) Root.Hide();
                return;
            }
            Root.Transform=car.Transform.AffineInverse()*parked;
            if(!Root.Visible) Root.Show();
            if(settled && tick-lastIdle<6) return;
            lastIdle=tick;
            if(walking<0 && distance>10*10) walking=tick;
            float elapsed=walking<0?0:(tick-walking)/120f;
            float clock=work.Duration+(tick-release)/120f;
            settled=true;
            foreach(var trip in home)
                settled&=trip.Sample(this,elapsed,clock,side);
        }

        void PlanReturn(int side,float bayOffset)
        {
            // The open garage is 10 m wide and begins 10.5 m from the
            // centre of the pit lane. Finish inside, short of the benches.
            void Send(Mechanic person,float depth,float slot,Node3D? gear=null,int wheel=-1)
            {
                var goal=new Vector3(side*(depth-bayOffset),0,slot);
                int take=person==marshal?variation+2:Array.IndexOf(receivers,person)>=0?variation+1:variation;
                home.Add(new(person,goal,gear,wheel,take,side,home.Count));
            }
            for(int i=0;i<4;i++)
            {
                int end=i<2?-1:1;
                bool inside=Math.Sign(car._wheelStates[i].Seat.X)==side;
                Send(guns[i],inside?13.85f:11.55f,end*1.65f,tools[i]);
                var receiver=receivers[i/2];
                bool relay=receiver!=null && inside;
                if(fitters[i].Visible) Send(fitters[i],inside?13.5f:11.25f,end*.53f);
                // Allow space for a rolling tyre ahead of each handler.
                Send(removers[i],inside?relay?12.96f:13.6f:11.03f,end*2.78f,relay?null:outgoing[i],i);
                if(relay) Send(receiver!,13.65f,end*2.78f,outgoing[i],i);
            }
            Send(operators[0],12.85f,-3.94f,jacks[0]);
            Send(operators[1],12.85f,3.94f,jacks[1]);
            Send(marshal,11.3f,-3.94f);
        }

        sealed class ReturnTrip
        {
            readonly Mechanic person;
            readonly Node3D? gear;
            readonly Transform3D grip;
            readonly Vector3 start,goal,tyreOffset;
            readonly float facing,turn,delay,travel,arc,rest,turnTime;
            readonly int wheel,style;
            const int Rate=24;

            public ReturnTrip(Mechanic worker,Vector3 destination,Node3D? item,int tyre,int take,int side,int index)
            {
                person=worker;
                gear=item?.Visible==true?item:null;
                wheel=tyre;
                style=take;
                if(gear!=null) grip=person.Transform.AffineInverse()*gear.Transform;
                start=person.Position;
                if(wheel>=0 && gear!=null) tyreOffset=(gear.Position-start).Slide(Vector3.Up);
                goal=destination;
                facing=person.Rotation.Y;
                turn=Mathf.AngleDifference(facing,-side*Mathf.Pi/2);
                turnTime=Math.Abs(start.Z)>5?1.18f:.72f;
                // Give the inside row a head start. Far-side workers follow
                // through the vacant box in the same lanes.
                float phase=index*2.4f+take*2.09f;
                delay=(side*start.X<0?1.1f:0)+.34f*(1+MathF.Sin(phase));
                // Let the receiver roll the tyre clear before following.
                if(gear==null && wheel>=0) delay+=.42f;
                if(worker.Member>=12) delay+=gear==null?1.6f:.95f;
                travel=start.DistanceTo(goal)/(1.46f+.16f*MathF.Cos(phase));
                arc=.15f*MathF.Sin(phase+1);
                rest=gear!=null?.07f*MathF.Cos(phase):-side*Mathf.Pi+.45f*MathF.Cos(phase);
                for(int i=0;i<=Mathf.CeilToInt((travel+1.6f)*Rate);i++)
                {
                    var (p,yaw)=At(i/(float)Rate);
                    worker.PlanStep(p,yaw,0,take,i==0);
                }
            }

            (Vector3 Position,float Yaw) At(float seconds)
            {
                float t=Math.Clamp((seconds-.75f)/travel,0,1);
                // Short eased strides at each end, a steady pace across the apron.
                float advance=t<.1f?5*t*t:t>.9f?.9f-5*(1-t)*(1-t):t-.05f;
                float fraction=advance/.9f;
                var point=start.Lerp(goal,fraction);
                // Line up before reaching the garage posts, including with a long jack.
                float lane=Mathf.Lerp(start.Z,Math.Clamp(start.Z,-3.96f,3.96f),Ramp(seconds,0,turnTime));
                point.Z=Mathf.Lerp(lane,goal.Z,fraction)+arc*MathF.Sin(Mathf.Pi*fraction);
                float yaw=facing+turn*Ramp(seconds,0,turnTime)+rest*Ramp(seconds-travel,.54f,1.52f);
                return (point,yaw);
            }

            public bool Sample(ServiceTeam team,float elapsed,float clock,int side)
            {
                float time=Math.Max(0,elapsed-delay);
                var (p,yaw)=At(time);
                float forward=Ramp(time,0,turnTime);
                float parked=Ramp(time-travel,.54f,1.52f);
                float idle=Math.Max(1-forward,parked);
                person.Position=p;
                person.Rotation=new(0,yaw,0);
                bool jack=gear!=null && wheel<0 && person.Member>=12;
                // Park rolling equipment before releasing the grip and
                // rising to the relaxed standing pose.
                float stand=Ramp(parked,.4f,1);
                float hold=1-Ramp(parked,.08f,.52f);
                if(wheel>=0 && gear!=null)
                    person.Pose("clear","lift",forward*(team.car._model switch {
                        CarClass.MonsterTruck=>.14f,CarClass.Truck=>.59f,_=>1f})*(1-stand));
                else person.Pose(jack?"brace":"clear","clear",stand);
                person.Walk(time*Rate,waiting:idle,seconds:clock,returning:true);
                person.Act(clock,style,p-person.Basis.Z*3+Vector3.Up*1.3f,waiting:idle,parked:parked,
                    handsFree:(gear==null || stand>0) && person!=team.marshal);
                if(gear==null)
                {
                    if(person==team.marshal) person.Signal(1,side,forward,parked);
                }
                else
                {
                    gear.Transform=person.Transform*grip;
                    if(jack) person.HoldJack(gear,hold);
                    else if(wheel<0)
                    {
                        gear.Position+=(person.Basis.Z*.04f+Vector3.Up*.025f)*forward;
                        person.HoldGun(gear);
                    }
                    else
                    {
                        var tyre=(MeshInstance3D)gear;
                        float radius=team.car._radius;
                        // Keep the tread ahead of the boots, with extra clearance
                        // for the turn. A solo handler starts beside the tyre and
                        // rolls it around their legs, a receiver starts behind it.
                        float reach=radius+.46f+.07f*Mathf.SmoothStep(1.63f,1.89f,person.Stature)
                            +.34f*MathF.Sin(forward*Mathf.Pi);
                        if(team.car.RelayCrew)
                            tyre.Position=tyre.Position.Lerp(p-person.Basis.Z*reach+Vector3.Up*radius,forward);
                        else
                            tyre.Position=p+tyreOffset.Slerp(Vector3.Right*side*reach,forward)+Vector3.Up*radius;
                        tyre.Basis=tyre.Basis.Slerp(person.Basis,forward)*
                            new Basis(Vector3.Right,-start.DistanceTo(p)/radius);
                        person.HoldWheel(tyre,team.car._wheelStates[wheel].Width,radius,forward*hold);
                    }
                }
                return parked>=1;
            }
        }
    }
}
