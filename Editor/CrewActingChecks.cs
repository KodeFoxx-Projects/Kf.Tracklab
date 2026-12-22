using Godot;
using System;
using System.Linq;

namespace TrackLab;

public partial class Studio
{
    static void CheckCrewActing(RaceCar car,Node3D crew,float scale,Action<float> pose,Action<bool,string> check,
        ref float peakGrip)
    {
        var team=Enumerable.Range(0,4).Select(i=>
        {
            var person=crew.GetNode<Mechanic>("Gunner"+i);
            var rigs=person.FindChildren("*","Skeleton3D",true,false);
            return (Person:person,Gun:crew.GetNode<Node3D>("Gun"+i),Rig:(Skeleton3D)rigs.Single());
        }).ToArray();
        var (gunner,gun,skeleton)=team[0];
        Transform3D Bone(string name)=>skeleton.GetBoneGlobalPose(skeleton.FindBone(name));
        (Transform3D Head,Transform3D Body,Transform3D Hand,Transform3D Gun) Sample(int take,float time)
        {
            if(car.ServiceVariation!=take) pose(4*scale);
            car.ServiceVariation=take;
            pose(time*scale);
            return (Bone("Head"),Bone("Chest"),Bone("HandR"),gun.Transform);
        }
        float error=0;
        void CheckGun(bool seated=true,bool kneel=false)
        {
            if(seated) check(gun.Basis.Z.Dot(gunner.Basis.Z)>.99999f,"seated gun axis");
            for(int i=0;i<team.Length;i++)
            {
                var (_,tool,rig)=team[i];
                Vector3 Joint(string name)=>rig.ToGlobal(rig.GetBoneGlobalPose(rig.FindBone(name)).Origin);
                void Contact(string name,Vector3 handle)
                {
                    float gap=Joint(name).DistanceTo(tool.ToGlobal(handle));
                    error=Math.Max(error,gap);
                    check(gap<.002f,"moving gun contact "+i+" "+name);
                }
                Contact("HandL",new(-.08f,-.045f,.1f));
                Contact("HandR",new(0,-.10f,.205f));
                if(!seated) continue;
                // Measure in apron space with the operator's height factored out.
                // The pad extends 78–96 mm below the joint, depending on leg and mesh.
                float Height(string name)=>crew.ToLocal(Joint(name)).Y/rig.GlobalBasis.X.Length();
                float l=Height("ShinL"),r=Height("ShinR");
                if(!kneel) { check(Math.Min(l,r)>.11f,"raised lunge "+i); continue; }
                check(Math.Min(l,r) is >=.077f and <=.097f && Math.Abs(l-r)>.24f,"supported knee "+i);
                check(Math.Abs(Height(l<r?"BootR":"BootL")-.105f)<.001f,"opposite boot "+i);
            }
        }
        var first=Sample(0,.8f);
        CheckGun();
        var away=Sample(0,1.55f);
        CheckGun(false);
        check(away.Gun.Basis.Z.Dot(gunner.Basis.Z)<.995f,"gun carried off axis");
        var tighten=Sample(0,2.52f);
        CheckGun();
        check(first.Gun.Basis.X.Y<0 && tighten.Gun.Basis.X.Y>0,"opposing gun torque reactions");
        Sample(0,3.44f);
        CheckGun(false);
        var second=Sample(1,.8f);
        CheckGun(kneel:true);
        Sample(1,2.52f);
        CheckGun(kneel:true);
        for(int take=0;take<3;take++)
        {
            Sample(take,0);
            CheckGun(false);
            Sample(take,3.88f);
            CheckGun(false);
        }
        var third=Sample(2,.8f);
        CheckGun();
        var again=Sample(0,.8f);
        check(first.Head.IsEqualApprox(again.Head) && first.Body.IsEqualApprox(again.Body) &&
            first.Hand.IsEqualApprox(again.Hand) && first.Gun.IsEqualApprox(again.Gun),"reproducible service pose");
        static bool Distinct(Basis a,Basis b,Basis c)=>!a.IsEqualApprox(b) && !b.IsEqualApprox(c) && !a.IsEqualApprox(c);
        check(Distinct(first.Head.Basis,second.Head.Basis,third.Head.Basis) &&
            Distinct(first.Body.Basis,second.Body.Basis,third.Body.Basis) &&
            Distinct(first.Hand.Basis,second.Hand.Basis,third.Hand.Basis),"three distinct working poses");
        peakGrip=Math.Max(peakGrip,error);
    }
}
