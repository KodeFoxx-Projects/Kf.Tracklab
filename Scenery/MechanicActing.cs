using System;
using Godot;

namespace TrackLab;

internal partial class Mechanic
{
    bool acted;

    // Sample the stop clock directly. Repeated stops change the lead hand,
    // breathing and glance timing without accumulating motion across frames.
    float Phase(int variation)=>member*2.39996f+variation*2.0944f;

    // Pause on the supporting leg between transfers rather than rocking
    // continuously. Each worker changes leg at a different interval.
    float WeightShift(float seconds)
    {
        float phase=Phase(0);
        float shift=MathF.Sin(seconds*(.81f+.074f*(member%5))+phase+.38f*MathF.Sin(seconds*.61f+phase));
        return Mathf.SmoothStep(-.58f,.58f,shift)*2-1;
    }

    public void Act(float seconds,int variation,Vector3 focus,float work=0,bool panel=false,float waiting=0,
        float parked=0,bool handsFree=false)
    {
        acted=true;
        var target=(Transform*rigSpace).AffineInverse()*focus;
        float phase=Phase(variation);
        float breath=MathF.Sin(seconds*(2.15f+.09f*(member%5))+phase);
        float glance=MathF.Sin(seconds*3.1f+phase)*(1-.66f*waiting);
        // A brief look across the apron, staggered by member. Keep watching
        // the car between looks and return to it before the next task.
        float scan=waiting==0?0:waiting*Mathf.SmoothStep(.28f,.83f,
            MathF.Sin(seconds*(1.04f+.083f*(member%4))+phase))*MathF.Cos(phase*.5f);
        float inspect=parked==0?0:parked*Mathf.SmoothStep(.55f,.91f,
            MathF.Sin(seconds*(.71f+.04f*(member%6))-phase));
        float brace=Mathf.SmoothStep(0,1,work);
        float lead=MathF.Sin(phase+.7f);
        int spine=skeleton.GetBoneParent(head);
        var chest=skeleton.GetBoneGlobalPose(spine);
        var point=target-chest.Origin;
        float turn=-MathF.Atan2(point.X,Math.Max(.38f,-point.Z));
        float twist=.16f*turn+.045f*lead+.025f*glance+.14f*scan+.16f*stride;
        float pitch=.019f*breath-.044f*brace-.053f*inspect;
        float roll=.024f*lead+.021f*glance+(waiting>0?.047f*waiting*WeightShift(seconds):0);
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
        helmet.Basis=Basis.FromEuler(new((.71f*aim*(1-.65f*waiting)+.036f*breath-.32f*inspect)*freedom,0,.052f*lead*freedom))
            *helmet.Basis*new Basis(Vector3.Up,.52f*yaw+.12f*search*glance+.48f*scan);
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
        if(handsFree)
        {
            // Swing opposite the advancing leg. In the garage alternate
            // between resting a hand on the hip and checking a glove.
            void Swing(int hand,int side)
            {
                var position=skeleton.GetBoneGlobalPose(hand).Origin;
                float swing=-side*stride*(.24f+.04f*lead);
                position.Z+=swing;
                position.Y+=swing*swing*1.25f;
                if(side==(member%2==0?1:-1))
                {
                    if(member%4<2) position=position.Lerp(chest.Origin+new Vector3(side*.22f,.04f,-.085f),parked);
                    else position=position.Lerp(chest.Origin+new Vector3(side*.095f,.27f,-.38f),inspect);
                }
                SolveLimb(hand,position);
            }
            Swing(leftHand,-1);
            Swing(rightHand,1);
        }
    }

    float radioTime=-1,listen;
    Node3D? microphone;

    internal void Gesture(float seconds,bool speaking)
    {
        Pose("clear","clear",0);
        Act(seconds,0,Position-Basis.Z*4+Vector3.Up*1.4f,waiting:1);
        if(microphone==null)
        {
            // The helmet already has ear cups. Attach the boom to the right
            // one in helmet space so that the microphone follows every nod.
            microphone=new Node3D { Name="Headset" };
            AddChild(microphone);
            // Match the crew and PitPole so the first garage view can reuse their shader.
            var rubber=new StandardMaterial3D { AlbedoColor=new Color("19212a"),
                CullMode=BaseMaterial3D.CullModeEnum.Disabled };
            var cheek=new Vector3(.16f,.068f,-.15f);
            var mouth=new Vector3(.07f,.052f,-.21f);
            void Boom(Vector3 from,Vector3 to)=>microphone.AddChild(new MeshInstance3D {
                Position=(from+to)*.5f,Basis=new Basis(new Quaternion(Vector3.Up,(to-from).Normalized())),
                Mesh=new CylinderMesh { Height=from.DistanceTo(to)+.008f,TopRadius=.009f,BottomRadius=.009f,
                    RadialSegments=8,Rings=1,Material=rubber } });
            Boom(new(.151f,.137f,0),cheek);
            Boom(cheek,mouth);
            microphone.AddChild(new MeshInstance3D { Position=mouth,
                Mesh=new SphereMesh { Radius=.026f,Height=.052f,RadialSegments=12,Rings=6,Material=rubber } });
        }
        if(seconds<radioTime) listen=0;
        float elapsed=radioTime<0?0:Math.Max(0,seconds-radioTime);
        radioTime=seconds;
        listen=Mathf.MoveToward(listen,speaking?1:0,elapsed*(speaking?2.45f:1.55f));
        float press=Mathf.SmoothStep(0,1,listen);
        var helmet=skeleton.GetBoneGlobalPose(head);
        helmet.Basis=Basis.FromEuler(new(-press*(.11f+.045f*MathF.Sin(seconds*8)),0,-.074f*press))*helmet.Basis;
        skeleton.SetBoneGlobalPose(head,helmet);
        microphone.Transform=rigSpace*helmet;
        // Bring the glove up outside the helmet and press the ear cup.
        var palm=skeleton.GetBoneGlobalPose(rightHand).Origin;
        var target=palm.Lerp(helmet*new Vector3(.209f,.135f,0),press);
        target+=new Vector3(.12f,0,-.27f)*(4*press*(1-press));
        SolveLimb(rightHand,target,elbow:new Vector3(.84f,-1,-.63f));
        SolveLimb(leftHand,new Vector3(-.23f,.985f,-.09f));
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
