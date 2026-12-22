using System;
using Godot;

namespace TrackLab;

internal partial class Mechanic
{
    bool acted;

    // Sample the stop clock directly. Repeated stops change the lead hand,
    // breathing and glance timing without accumulating motion across frames.
    float Phase(int variation)=>member*2.39996f+variation*2.0944f;

    public void Act(float seconds,int variation,Vector3 focus,float work=0,bool panel=false)
    {
        acted=true;
        var target=(Transform*rigSpace).AffineInverse()*focus;
        float phase=Phase(variation);
        float breath=MathF.Sin(seconds*(2.15f+.09f*(member%5))+phase);
        float glance=MathF.Sin(seconds*3.1f+phase);
        float brace=Mathf.SmoothStep(0,1,work);
        float lead=MathF.Sin(phase+.7f);
        int spine=skeleton.GetBoneParent(head);
        var chest=skeleton.GetBoneGlobalPose(spine);
        var point=target-chest.Origin;
        float turn=-MathF.Atan2(point.X,Math.Max(.38f,-point.Z));
        float twist=.16f*turn+.045f*lead+.025f*glance;
        float pitch=.019f*breath-.044f*brace;
        float roll=.024f*lead+.021f*glance;
        // A wide panel can use the entire arm span. Keep the two shoulder
        // sockets and helmet clearance fixed when both palms are loaded.
        float freedom=panel?1-brace:1;
        chest.Basis=Basis.FromEuler(new Vector3(pitch,twist,roll)*freedom)*chest.Basis;
        skeleton.SetBoneGlobalPose(spine,chest);

        // The visor follows the working point independently of the chest.
        // Share the look with the eyes and limit neck travel near the hub.
        var helmet=skeleton.GetBoneGlobalPose(head);
        var look=target-helmet.Origin;
        float yaw=-MathF.Atan2(look.X,Math.Max(.28f,-look.Z));
        float down=MathF.Atan2(look.Y,Math.Max(.32f,look.Slide(Vector3.Up).Length()));
        var facing=helmet.Basis*Vector3.Forward;
        float aim=Math.Clamp(down-Mathf.Asin(Math.Clamp(facing.Y,-1,1)),-.5f,.38f);
        float search=1-.76f*brace;
        helmet.Basis=Basis.FromEuler(new((.71f*aim+.036f*breath)*freedom,0,.052f*lead*freedom))
            *helmet.Basis*new Basis(Vector3.Up,.52f*yaw+.12f*search*glance);
        skeleton.SetBoneGlobalPose(head,helmet);

        // Lead with one elbow and roll the wrists into the grip. Keep the
        // palm origins and bone lengths intact for the subsequent IK pass.
        void Ready(int hand,float side)
        {
            int arm=skeleton.GetBoneParent(skeleton.GetBoneParent(hand));
            var upper=skeleton.GetBonePose(arm);
            upper.Basis=Basis.FromEuler(new(.047f*glance,.075f*side*lead,
                side*(.036f*breath+.082f*brace)))*upper.Basis;
            skeleton.SetBonePose(arm,upper);
            var palm=skeleton.GetBonePose(hand);
            palm.Basis*=new Basis(Vector3.Up,side*(.21f*brace+.09f*lead+.053f*glance));
            skeleton.SetBonePose(hand,palm);
        }
        Ready(leftHand,-1);
        Ready(rightHand,1);
    }

    // Carry at an angle, square up to the hub, then absorb torque about
    // the drive axis. The socket never drifts or tips once seated.
    public void AimGun(Node3D gun,float seconds,int variation,float reach,float t)
    {
        float phase=Phase(variation);
        // Bring the heavy gun close to the chest as the knees flex. A
        // straight line from the standing pose to the hub can otherwise put
        // the front handle beyond the shorter technician's reach mid-step.
        if(lastPose.From=="clear")
        {
            float tuck=4*lastPose.Weight*(1-lastPose.Weight);
            // A taller standing worker carries the gun higher while walking.
            float carry=.024f*Mathf.SmoothStep(1.76f,1.89f,Stature)*(1-lastPose.Weight);
            gun.Position+=(Vector3.Up+gun.Basis.Z)*carry;
            gun.Position+=(Vector3.Up*.098f+gun.Basis.Z*.074f)*tuck;
        }
        float free=1-Mathf.SmoothStep(.08f,.94f,reach);
        float tilt=.19f+.065f*MathF.Sin(phase+seconds*2.3f);
        float cant=.26f*MathF.Sin(phase+.7f);
        // Opposing reactions at the same two service cues as PitClock.
        // Let the tool settle during any additional mechanical repairs.
        static float Pulse(float since,float span)=>Mathf.SmoothStep(0,.045f,since)
            *(1-Mathf.SmoothStep(span*.58f,span,since));
        float torque=(Pulse(t-2.38f,.37f)-Pulse(t-.72f,.22f))*
            (.105f+.052f*MathF.Sin(seconds*27+phase)+.025f*MathF.Sin(seconds*47+phase));
        gun.Basis*=Basis.FromEuler(new(-tilt*free,.12f*free*MathF.Cos(phase),Mathf.Lerp(torque,cant,free)));
    }
}
