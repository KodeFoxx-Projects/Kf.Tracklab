using Godot;
using System;
using System.Collections.Generic;

namespace TrackLab;

internal partial class Mechanic
{
    // Store footfalls in bay space. The car rises on the jacks, but the
    // mechanic and the floor share the same local frame, even on a bank.
    readonly record struct Mark(Vector3 Point, float Facing, float Bend, float Travel);
    readonly List<Mark> route=new(160);
    readonly List<(float Start,float End)> moves=new();
    float pace,spread,clearance,stride;
    int firstFoot;
    bool kneelTake;
    internal float LeftLift { get; private set; }
    internal float RightLift { get; private set; }

    internal void PlanStep(Vector3 point,float facing,float bend,int variant,bool start)
    {
        if(start)
        {
            route.Clear();
            moves.Clear();
            kneelTake=member<4 && variant==1;
            float style=member*2.39996f+variant*2.0944f;
            firstFoot=Mathf.Cos(style)<0?0:1;
            pace=.32f+.043f*Mathf.Sin(style);
            spread=.172f+.024f*Mathf.Sin(style+1.6f);
            clearance=.083f+.014f*Mathf.Cos(style-.6f);
        }
        float travel=0;
        if(route.Count!=0)
        {
            var last=route[^1];
            // Include turns in place and the change to a wider stance.
            travel=last.Travel+point.DistanceTo(last.Point)+.24f*Math.Abs(facing-last.Facing)
                +.16f*Math.Abs(bend-last.Bend);
        }
        route.Add(new(point,facing,bend,travel));
        if(route.Count<2) return;
        float prior=route[^2].Travel;
        if(travel<=prior) return;
        if(route.Count==2 || route[^3].Travel==prior) moves.Add((prior,travel));
        else moves[^1]=(moves[^1].Start,travel);
    }

    Mark AtDistance(float distance)
    {
        if(distance<=0) return route[0];
        if(distance>=route[^1].Travel) return route[^1];
        int lo=0,hi=route.Count-1;
        while(hi-lo>1)
        {
            int mid=(hi+lo)/2;
            if(route[mid].Travel<distance) lo=mid;
            else hi=mid;
        }
        var a=route[lo];
        var b=route[hi];
        float f=(distance-a.Travel)/(b.Travel-a.Travel);
        return new(a.Point.Lerp(b.Point,f),Mathf.Lerp(a.Facing,b.Facing,f),Mathf.Lerp(a.Bend,b.Bend,f),distance);
    }

    // One alternate support interval per step. The foot on the floor stays
    // fixed through the weight transfer. Seeking the clock in either direction
    // yields the same footprints without integrating velocity frame by frame.
    internal void Walk(float sample,float steady=0,float waiting=0,float seconds=0,bool returning=false)
    {
        int index=Math.Clamp((int)sample,0,route.Count-2);
        float s=Mathf.Lerp(route[index].Travel,route[index+1].Travel,Math.Clamp(sample-index,0,1));
        // Land both soles before a stationary hold, including a long repair.
        float start=0,total=0;
        foreach(var move in moves)
        {
            start=move.Start;
            total=move.End-start;
            if(s<=move.End) break;
        }
        // The small lateral shuffles at a wheel are much shorter than a
        // walking step. Scale the walk to the person's leg length and load.
        float length=returning?Stature*(.34f+.65f*(pace-.32f))*(member>=12?.91f:1):pace;
        int n=Math.Max(2,Mathf.CeilToInt(total/length)+1);
        float fraction=total>.00001f?Math.Clamp((s-start)/total,0,1):0;
        float phase=fraction*n;
        if(returning)
        {
            // Both starting shoes are together. Take a half step to
            // transfer weight onto the first supporting leg, and mirror it
            // at the far end so neither leg has to extend a full stride.
            float distance=fraction*(n-1);
            phase=distance<.5f?2*distance:distance>n-1.5f?n-2*(n-1-distance):distance+.5f;
        }
        int step=Math.Min(n-1,(int)phase);
        float u=Math.Clamp(phase-step,0,1);
        float x=returning?Mathf.SmoothStep(0,1,u):Mathf.SmoothStep(.04f,.96f,u);
        float height=Mathf.Sin(Mathf.Pi*x);
        int swing=(step+firstFoot)%2;
        var world=Transform*rigSpace;
        var local=world.AffineInverse();
        var left=Foot(0,out float leftLift);
        var right=Foot(1,out float rightLift);
        LeftLift=leftLift;
        RightLift=rightLift;
        int pelvis=skeleton.GetBoneParent(skeleton.GetBoneParent(skeleton.GetBoneParent(leftBoot)));
        var hips=skeleton.GetBoneGlobalPose(pelvis);
        // A wide panel held overhead uses the full arm span. Steady the
        // shoulders under load while the feet keep their planned stride.
        float sway=height*(1-steady);
        stride=returning?Math.Clamp((right.Origin.Z-left.Origin.Z)/.58f,-1,1):0;
        hips.Origin.X+=(swing==0?1:-1)*(returning?.026f:.035f)*sway;
        // Rise over the supporting boot and turn the advancing hip forward.
        // The shoulders counter this rotation when the upper body is posed.
        hips.Origin.Y+=(returning?.013f:-.022f)*sway;
        if(returning) hips.Basis=new Basis(Vector3.Up,-.078f*stride)*hips.Basis;
        // Settle onto one leg before the return walk. Move the hips before
        // solving both legs so neither planted boot slides on the apron.
        if(waiting>0)
        {
            float lean=waiting*WeightShift(seconds);
            hips.Origin.X+=.038f*lean;
            hips.Origin.Y-=.012f*Math.Abs(lean);
        }
        skeleton.SetBoneGlobalPose(pelvis,hips);
        // Keep the planted ankle reachable when taking a long sideways step.
        float sink=Math.Max(Sink(leftBoot,left.Origin),Sink(rightBoot,right.Origin));
        if(sink>0)
        {
            hips.Origin.Y-=sink;
            skeleton.SetBoneGlobalPose(pelvis,hips);
        }
        Place(leftBoot,left,-1);
        Place(rightBoot,right,1);

        Transform3D Foot(int foot,out float lift)
        {
            int side=foot==0?-1:1;
            Mark Contact(int i)=>AtDistance(start+total*Math.Clamp(i,0,n-1)/(n-1));
            var a=Contact(step-(foot==swing?1:0));
            var b=foot==swing?Contact(step+1):a;
            // Gun operators lunge on alternating knees. Other workers keep
            // a broad two-footed stance to carry the tyre or steady the jack.
            int rear=firstFoot==0?1:-1;
            float Lunge(Mark m)=>member<4?Mathf.SmoothStep(.58f,1,m.Bend):0;
            Vector3 Sole(Mark m)
            {
                float lunge=Lunge(m);
                // Keep the ankle reachable on a supported kneel. The other
                // two visits retain the shorter alternating lunge.
                float stride=kneelTake&&side==rear?.39f*rigSpace.Basis.X.Length():.344f;
                float stagger=side*rear*Mathf.Lerp(.073f*(1+m.Bend),stride,lunge);
                // Keep carriers’ boots behind the rolling tread at full reach.
                if(member>=4 && member<12) stagger+=.13f*m.Bend;
                float width=spread+.053f*m.Bend-(side==rear?.055f:0)*lunge;
                if(returning)
                {
                    float walk=Mathf.SmoothStep(0,.82f,Math.Min(m.Travel-start,start+total-m.Travel));
                    width*=1-.40f*walk;
                    stagger*=1-walk;
                }
                return m.Point+new Basis(Vector3.Up,m.Facing)*new Vector3(side*width,0,stagger);
            }
            var p=Sole(a);
            var q=Sole(b);
            lift=foot==swing?height*clearance*(returning?.74f:1)*Math.Min(1,p.DistanceTo(q)/.25f):0;
            var ankle=local*p.Lerp(q,x);
            float lean=side==rear?Mathf.Lerp(Lunge(a),Lunge(b),x)*1.46f:0;
            if(returning && foot==swing) lean=.43f*height*(1-x);
            float bottom=Math.Max(.105f*MathF.Cos(lean)+.196f*MathF.Sin(lean),
                .085f*MathF.Cos(lean)+.202f*MathF.Sin(lean));
            ankle.Y=bottom+lift/rigSpace.Basis.X.Length();
            float yaw=Mathf.Lerp(a.Facing,b.Facing,x)-Rotation.Y;
            // Relative yaw stays continuous across the -pi/pi wrap.
            var rotation=new Basis(Vector3.Up,yaw-side*(.07f+.12f*Mathf.Lerp(a.Bend,b.Bend,x)));
            int boot=foot==0?leftBoot:rightBoot;
            return new(rotation*new Basis(Vector3.Right,-lean)*skeleton.GetBoneGlobalRest(boot).Basis,ankle);
        }
        float Sink(int boot,Vector3 target)
        {
            int knee=skeleton.GetBoneParent(boot);
            var hip=skeleton.GetBoneGlobalPose(skeleton.GetBoneParent(knee)).Origin;
            var d=hip-target;
            float reach=skeleton.GetBoneRest(knee).Origin.Length()+skeleton.GetBoneRest(boot).Origin.Length()-.003f;
            return d.Y-MathF.Sqrt(Math.Max(0,reach*reach-d.X*d.X-d.Z*d.Z));
        }
        void Place(int boot,Transform3D ankle,int side)
        {
            int rear=firstFoot==0?1:-1;
            float support=0;
            if(kneelTake && side==rear)
            {
                var lean=-(ankle.Basis*skeleton.GetBoneGlobalRest(boot).Basis.Inverse()).Y.Z;
                support=Mathf.SmoothStep(.56f,.99f,lean);
            }
            SolveLimb(boot,ankle.Origin,kneeSide:side,kneel:support);
            skeleton.SetBoneGlobalPose(boot,ankle);
        }
    }
}
