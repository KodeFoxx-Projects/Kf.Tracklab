using System;
using System.Collections.Generic;
using Godot;

namespace TrackLab;

/// <summary>Blender-authored pit worker. Metres, facing -Z, feet at y=0.</summary>
internal partial class Mechanic : Node3D
{
    const string Folder="res://Assets/PitCrew/";
    static readonly string[] Stances=["clear","retreat","carry","brace","lift","kneel","reach"];
    static readonly string[] Cuts=["Uniform","UniformSprint","UniformHeavy","UniformEndurance"];
    CrewLook look=CrewLook.Default(0);
    int currentCut=-1;
    internal int Member=>member;
    internal float Stature=>look.Height*.01f;
    internal void SetLook(CrewLook choice)=>look=choice;
    // Both detail levels have the same skeleton. Keep only transforms beyond
    // the lifetime of the scene, never engine nodes, tracks or materials.
    static Dictionary<string,Transform3D[]>? stances;
    static WeakReference<Outfit>? lastOutfit;
    Outfit outfit=null!;
    Node3D? body;
    Skeleton3D skeleton=null!;
    MeshInstance3D uniform=null!;
    Transform3D rigSpace;
    (Vector3 Left,Vector3 Right,float Weight)? held;
    int leftHand,rightHand,leftBoot,rightBoot,head;
    int member,fitted=-1;
    bool reduced;
    (string From,string To,float Weight) lastPose;

    // Keep managed wrappers alive for the owner's lifetime. Loading a scene
    // again while its previous wrapper is being finalized can race a GC
    // handle swap in the Godot .NET bridge. No process-wide engine resources.
    internal sealed class Library
    {
        readonly Dictionary<(string,bool),PackedScene> scenes=new();

        public Node3D Create(string name,bool low)
        {
            if(!scenes.TryGetValue((name,low),out var scene))
                scenes[(name,low)]=scene=GD.Load<PackedScene>(Folder+name+(low?"Low.glb":".glb"));
            return scene.Instantiate<Node3D>();
        }

        public Node3D Tool(string name,bool low)
        {
            var root=Create("Tools",low);
            try
            {
                if(root.FindChild(name,true,false) is not MeshInstance3D part)
                    throw new ArgumentException("Unknown pit tool",nameof(name));
                return new MeshInstance3D { Name=name,Mesh=part.Mesh };
            }
            finally { root.Free(); }
        }
    }

    internal Library? Assets { get; set; }

    sealed class Outfit(Color primary,Color secondary,Color accent)
    {
        public readonly (Color,Color,Color) Colours=(primary,secondary,accent);
        readonly Dictionary<(string,Color),Material> materials=new();

        static Color Contrast(Color field,Color trim)
        {
            float brightness=field.SrgbToLinear().Luminance;
            if(Math.Abs(brightness-trim.SrgbToLinear().Luminance)>.24f) return trim;
            return trim.Lerp(brightness>.4f ? new Color("111923") : Colors.White,.72f);
        }

        public void Apply(MeshInstance3D part,Color? compound=null,CrewLook? wearer=null)
        {
            var mesh=part.Mesh;
            for(int i=0;i<mesh.GetSurfaceCount();i++)
            {
                if(mesh.SurfaceGetMaterial(i) is not StandardMaterial3D source) continue;
                string slot=source.ResourceName;
                Color? tint=slot switch {
                    "Primary"=>Colours.Item1,
                    "Secondary"=>Contrast(Colours.Item1,Colours.Item2),
                    "Accent"=>Contrast(Colours.Item1,Colours.Item3),
                    "Compound"=>compound,
                    "Skin" when wearer!=null=>new Color(wearer.Skin),
                    "Hair" when wearer!=null=>new Color(wearer.HairColour),
                    _=>null
                };
                if(tint is not Color colour) continue;
                if(!materials.TryGetValue((slot,colour),out var material))
                {
                    var copy=(StandardMaterial3D)source.Duplicate();
                    copy.AlbedoColor=new Color(colour,1);
                    materials[(slot,colour)]=material=copy;
                }
                part.SetSurfaceOverrideMaterial(i,material);
            }
        }
    }

    // Extract the static poses once, including any channels that Godot folded
    // into the rest pose on import. Sampling tracks also works before AddChild.
    static Dictionary<string,Transform3D[]> ReadStances(Skeleton3D rig,AnimationPlayer player)
    {
        var result=new Dictionary<string,Transform3D[]>();
        foreach(string name in Stances)
        {
            var pose=new Transform3D[rig.GetBoneCount()];
            for(int i=0;i<pose.Length;i++) pose[i]=rig.GetBoneRest(i);
            var clip=player.GetAnimation(name);
            for(int i=0;i<clip.GetTrackCount();i++)
            {
                using var path=clip.TrackGetPath(i);
                if(path.GetSubNameCount()!=1) continue;
                int bone=rig.FindBone(path.GetSubName(0));
                if(bone<0) continue;
                switch(clip.TrackGetType(i))
                {
                    case Animation.TrackType.Position3D:
                        pose[bone].Origin=clip.PositionTrackInterpolate(i,0);
                        break;
                    case Animation.TrackType.Rotation3D:
                        pose[bone].Basis=new Basis(clip.RotationTrackInterpolate(i,0));
                        break;
                }
            }
            result.Add(name,pose);
        }
        return result;
    }

    public void SetMember(int id)
    {
        member=Math.Clamp(id,0,CrewLook.Count-1);
        look=CrewLook.Default(member);
    }

    public void Setup(bool low,Color primary,Color secondary,Color accent)
    {
        if(body==null || low!=reduced || fitted!=member || currentCut!=look.Cut)
        {
            if(body!=null) { RemoveChild(body); body.Free(); }
            reduced=low;
            body=(Assets??=new()).Create(member>=CrewLook.PitCount?"Garage":"Crew",low);
            skeleton=(Skeleton3D)body.FindChildren("*","Skeleton3D",true,false)[0];
            fitted=member;
            currentCut=look.Cut;
            string suit=Cuts[currentCut];
            uniform=(MeshInstance3D)body.FindChild(suit,true,false);
            uniform.CastShadow=GeometryInstance3D.ShadowCastingSetting.Off;
            foreach(var mesh in body.FindChildren("*","MeshInstance3D",true,false))
                if(mesh!=uniform) mesh.Free();
            var player=(AnimationPlayer)body.FindChildren("*","AnimationPlayer",true,false)[0];
            stances??=ReadStances(skeleton,player);
            player.Active=false;
            AddChild(body);
            leftHand=skeleton.FindBone("HandL");
            rightHand=skeleton.FindBone("HandR");
            head=skeleton.FindBone("Head");
            leftBoot=skeleton.FindBone("BootL");
            rightBoot=skeleton.FindBone("BootR");
            lastPose=default;
        }
        body.Scale=Vector3.One*(look.Height/176.255f);
        rigSpace=Transform3D.Identity;
        for(Node3D node=skeleton;node!=this;node=node.GetParent<Node3D>())
            rigSpace=node.Transform*rigSpace;
        if(lastPose==default) Pose("clear","clear",0);
        uniform.SetBlendShapeValue(uniform.FindBlendShapeByName("Flat"),look.Chest==0?1:0);
        uniform.SetBlendShapeValue(uniform.FindBlendShapeByName("Full"),look.Chest==2?1:0);
        // Keep a member's eye spacing and brow shape through changes of
        // clothing and detail. Three is coprime to this 14-person roster.
        float portrait=member switch {
            CrewLook.Engineer=>.22f, CrewLook.Analyst=>.88f,
            _=>(member*3%CrewLook.PitCount)/(CrewLook.PitCount-1f)
        };
        uniform.SetBlendShapeValue(uniform.FindBlendShapeByName("Portrait"),portrait);
        var key=(primary,secondary,accent);
        if(lastOutfit==null || !lastOutfit.TryGetTarget(out var shared) || shared.Colours!=key)
        {
            shared=new Outfit(primary,secondary,accent);
            lastOutfit=new(shared);
        }
        outfit=shared;
        outfit.Apply(uniform,wearer:look);
    }

    public void Pose(string from,string to,float mix)
    {
        float weight=Math.Clamp(mix,0,1);
        if(lastPose==(from,to,weight) && !acted) return;
        acted=false;
        stride=0;
        var a=stances![from];
        var b=stances[to];
        for(int i=0;i<a.Length;i++)
            skeleton.SetBonePose(i,weight==0?a[i]:weight==1?b[i]:a[i].InterpolateWith(b[i],weight));
        if(weight>0 && weight<1 && from!=to)
        {
            Plant(leftBoot);
            Plant(rightBoot);
        }
        lastPose=(from,to,weight);
        held=null;
    }

    public void HoldGun(Node3D gun) => Grip(gun,new(-.08f,-.045f,.1f),new(0,-.10f,.205f));
    public void HoldJack(Node3D jack,float weight=1) => Grip(jack,new(-.185f,.625f,1),new(.185f,.625f,1),weight);
    internal Vector3 HelmetCentre=>Transform*rigSpace*skeleton.GetBoneGlobalPose(head)*(Vector3.Up*.135f);
    internal void HoldPanel(Vector3 left,Vector3 right,float weight)
    {
        var local=(Transform*rigSpace).AffineInverse();
        Hold(local*left,local*right,weight);
    }

    public void HoldWheel(MeshInstance3D wheel,float width,float radius,float weight)
    {
        // Use the axle and road normal, so rolling never carries a glove
        // around with a spoke. Hold the upper shoulder of the tyre, clear
        // of the hub and on the handler's own side during a handoff.
        var axle=wheel.Basis.X.Normalized();
        var tangent=axle.Cross(Vector3.Up).Normalized();
        float sidewall=width*.5f+.014f;
        var back=(Position-wheel.Position).Slide(Vector3.Up).Normalized();
        var right=Vector3.Up.Cross(back);
        Vector3 Glove(float sign)
        {
            if(radius>.7f)
            {
                // A monster tread is wider than a worker's arm span at
                // working height. Follow the near shoulder as the axle turns.
                var target=(Position-wheel.Position)+right*(sign*.19f);
                float depth=Math.Clamp(target.Dot(tangent),-.92f*radius,.92f*radius);
                float rise=MathF.Sqrt(Math.Max(.32f*.32f,.78f*.78f*radius*radius-depth*depth));
                return wheel.Position+axle*Math.Clamp(target.Dot(axle),-sidewall,sidewall)
                    +tangent*depth+Vector3.Up*rise;
            }
            // Straddle the tread when rolling. At the hub both hands rest
            // on the exposed sidewall. During the turn slide the far hand
            // over the crown, never snapping through the tyre.
            float across=back.Dot(axle);
            float direction=across+sign*right.Dot(axle);
            float side=Mathf.Sin(Math.Clamp(direction/.65f,-1,1)*Mathf.Pi*.5f);
            float along=.53f*back.Dot(tangent)+.64f*sign*right.Dot(tangent);
            float shoulder=Mathf.Lerp(.83f*.83f+.53f*.53f,.73f*.73f+.64f*.64f,across*across);
            float tread=1+.022f/radius;
            float lift=Mathf.Lerp(tread*tread,shoulder,Mathf.SmoothStep(.65f,1,Math.Abs(direction)));
            return wheel.Position+axle*(side*sidewall)+tangent*(along*radius)
                +Vector3.Up*(Mathf.Sqrt(lift-along*along)*radius);
        }
        var local=(Transform*rigSpace).AffineInverse();
        // The tall tyre is held from the near side, so the wrist only
        // needs to clear its shoulder rather than the whole tread.
        Hold(local*Glove(-1),local*Glove(1),Math.Clamp(weight,0,1),radius>.7f?.31f:radius);
    }

    // Both tools and crew live under the same service root. Solve in rig space
    // to retain millimetre precision even at the far end of a circuit.
    void Grip(Node3D tool,Vector3 left,Vector3 right,float weight=1)
    {
        var target=(Transform*rigSpace).AffineInverse()*tool.Transform;
        Hold(target*left,target*right,weight);
    }

    void Hold(Vector3 left,Vector3 right,float weight,float tyre=0)
    {
        if(held is {} previous)
        {
            if(previous.Weight==weight && previous.Left.IsEqualApprox(left) && previous.Right.IsEqualApprox(right))
                return;
            // A moving tool can use the same stance. Start from the authored
            // arm angles each time, so elapsed time alone determines the pose.
            var pose=lastPose;
            lastPose=default;
            Pose(pose.From,pose.To,pose.Weight);
        }
        if(weight==0) return;
        SolveLimb(leftHand,left,weight,tyre);
        SolveLimb(rightHand,right,weight,tyre);
        held=(left,right,weight);
    }

    // Keep the sole above the road as the ankle rolls from heel to toe.
    // A straight blend of the knee rotations can bury the boot by 80 mm.
    void Plant(int boot)
    {
        var ankle=skeleton.GetBoneGlobalPose(boot);
        var sole=ankle.Basis*skeleton.GetBoneGlobalRest(boot).Basis.Inverse();
        float bottom=-.105f*sole.Y.Y + Math.Min(.068f*sole.Z.Y,-.196f*sole.Z.Y);
        bottom=Math.Min(bottom,-.085f*sole.Y.Y-.202f*sole.Z.Y);
        if(ankle.Origin.Y>=-bottom) return;
        ankle.Origin.Y=-bottom;
        SolveLimb(boot,ankle.Origin);
        skeleton.SetBoneGlobalPose(boot,ankle);
    }

    void SolveLimb(int end,Vector3 target,float weight=1,float tyre=0,int kneeSide=0,float kneel=0,Vector3 elbow=default)
    {
        int lower=skeleton.GetBoneParent(end),upper=skeleton.GetBoneParent(lower);
        var start=skeleton.GetBoneGlobalPose(upper);
        var middle=skeleton.GetBoneGlobalPose(lower);
        var a=middle.Origin-start.Origin;
        var tip=skeleton.GetBoneGlobalPose(end).Origin;
        var b=tip-middle.Origin;
        // Withdraw over the tyre shoulder instead of cutting through it.
        if(weight<1) target=tip.Lerp(target,weight)+Vector3.Up*(tyre*4*weight*(1-weight));
        var span=target-start.Origin;
        var axis=span.Normalized();
        // Keep the authored elbow or knee on its original side of the axis.
        float distance=Mathf.Clamp(span.Length(),Math.Abs(a.Length()-b.Length())+.0001f,a.Length()+b.Length());
        float along=(a.LengthSquared()-b.LengthSquared()+distance*distance)/(2*distance);
        float bend=Mathf.Sqrt(Math.Max(0,a.LengthSquared()-along*along));
        var pole=kneeSide==0?a.Normalized():new Vector3(kneeSide*.48f,0,-1).Normalized();
        if(elbow!=default) pole=elbow;
        if(tyre>0)
        {
            // Wrap around the tread with the elbow below the shoulder.
            // The local pole follows the forearm as the axle turns.
            var outward=new Vector3(end==leftHand?-1:1,-.60f,0).Normalized();
            pole=pole.Lerp(new Quaternion(Vector3.Forward,axis)*outward,weight);
        }
        var direction=pole.Slide(axis).Normalized();
        // The rear shoe passes under the hip while stepping in. Wait until
        // it trails the hip before turning the knee down onto the pad.
        if(kneel>0) kneel*=Mathf.SmoothStep(.12f,.31f,span.Z)*Mathf.SmoothStep(.90f,1,lastPose.Weight);
        if(kneel>0 && bend>.0001f && Math.Abs(axis.Y)<.9999f)
        {
            var down=Vector3.Down.Slide(axis);
            var side=axis.Cross(down).Normalized();
            // Intersect the knee's fixed-length arc with the support plane.
            // The authored bent leg and its mirrored partner have different
            // pad depths. The reduced mesh omits the hard outer protector.
            float floor=reduced?(kneeSide<0?.0859f:.0788f):(kneeSide<0?.0955f:.0918f);
            float amount=Mathf.Clamp((start.Origin.Y+axis.Y*along-floor)/(down.Length()*bend),0,1);
            var targetPole=down.Normalized()*amount+
                side*MathF.CopySign(MathF.Sqrt(Math.Max(0,1-amount*amount)),kneeSide);
            direction=direction.Slerp(targetPole,kneel).Normalized();
        }
        var joint=axis*along+direction*bend;
        start.Basis=new Basis(new Quaternion(a.Normalized(),joint.Normalized()))*start.Basis;
        middle.Basis=new Basis(new Quaternion(b.Normalized(),(axis*distance-joint).Normalized()))*middle.Basis;
        middle.Origin=start.Origin+joint;
        skeleton.SetBoneGlobalPose(upper,start);
        skeleton.SetBoneGlobalPose(lower,middle);
    }

    public void DressTool(Node3D tool) => outfit.Apply((MeshInstance3D)tool);
    public void DressTool(Node3D tool,Color compound) => outfit.Apply((MeshInstance3D)tool,compound);
}
