using Godot;
using System;
using System.Collections.Generic;
using System.Linq;

namespace TrackLab;

internal partial class Mechanic
{
    internal float LoadedGripError()
    {
        if(held is not {} p || p.Weight<.999f) return -1;
        float left=skeleton.GetBoneGlobalPose(leftHand).Origin.DistanceTo(p.Left);
        float right=skeleton.GetBoneGlobalPose(rightHand).Origin.DistanceTo(p.Right);
        return rigSpace.Basis.X.Length()*Math.Max(left,right);
    }
}

public partial class RaceCar
{
    internal Vector2 ServiceTyreSize(int i)=>new(_radius,_wheelStates[i].Width);
}

public partial class Studio
{
    // Body vertices use at most two weights. Arms and gloves intentionally
    // wrap around the wheel, so check the two hand targets independently.
    readonly record struct BodyPoint(int Bone,Vector3 Bind,int Other,Vector3 Second,float Blend);

    static BodyPoint[] CrewBody(Mechanic person,Skeleton3D rig,Dictionary<ulong,BodyPoint[]> cache)
    {
        var shape=person.FindChildren("Uniform*","MeshInstance3D",true,false).Cast<MeshInstance3D>().Single();
        ulong id=shape.Mesh.GetInstanceId();
        if(cache.TryGetValue(id,out var cloud)) return cloud;
        var points=new HashSet<BodyPoint>();
        var skin=shape.Skin??throw new InvalidOperationException("Missing crew skin");
        int Bone(int slot)=>skin.GetBindBone(slot)>=0?skin.GetBindBone(slot):rig.FindBone(skin.GetBindName(slot));
        string[] labels={"Pelvis","Chest","Head","ThighL","ThighR","ShinL","ShinR","BootL","BootR"};
        var groups=labels.Select(name=>rig.FindBone(name)).ToHashSet();
        for(int s=0;s<shape.Mesh.GetSurfaceCount();s++)
        {
            using var arrays=shape.Mesh.SurfaceGetArrays(s);
            var vertices=arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
            var bones=arrays[(int)Mesh.ArrayType.Bones].AsInt32Array();
            var weights=arrays[(int)Mesh.ArrayType.Weights].AsFloat32Array();
            int stride=weights.Length/vertices.Length;
            for(int i=0;i<vertices.Length;i++)
            {
                int j=i*stride,k=j+1;
                if(weights[k]>weights[j]) (j,k)=(k,j);
                int parent=Bone(bones[j]);
                if(!groups.Contains(parent)) continue;
                float sum=weights[j]+weights[k];
                if(!float.IsFinite(sum)||sum<.999f) throw new InvalidOperationException("Unexpected crew weights");
                var a=skin.GetBindPose(bones[j])*vertices[i];
                var b=weights[k]>0?skin.GetBindPose(bones[k])*vertices[i]:a;
                points.Add(new(parent,a,weights[k]>0?Bone(bones[k]):parent,b,weights[k]/sum));
            }
        }
        if(groups.Contains(-1)||groups.Any(b=>!points.Any(p=>p.Bone==b)))
            throw new InvalidOperationException("Incomplete crew skeleton");
        return cache[id]=points.ToArray();
    }

    // Opt in with --smoke --pit-crew-probe --crew-clearance. Use the
    // unmodified suit chest, since these probes skin the imported bind mesh.
    // Default to 8 Hz, or request --crew-60hz for a slower sweep.
    void VerifyCrewClearance()
    {
        var args=OS.GetCmdlineUserArgs();
        var requested=args.FirstOrDefault(s=>s.StartsWith("--crew-height=",StringComparison.Ordinal));
        var roster=Enumerable.Range(0,CrewLook.Count).Select(i=>CrewLook.Default(i) with{Chest=1}).ToArray();
        if(requested!=null)
        {
            if(!int.TryParse(requested["--crew-height=".Length..],out int cm)||cm is <163 or >189)
                throw new InvalidOperationException("Crew height must be 163 to 189 cm");
            for(int i=0;i<roster.Length;i++) roster[i]=roster[i] with{Height=cm};
        }
        if(!garage.SaveCrew(roster)) throw new InvalidOperationException("Crew roster");
        var car=new RaceCar{PitAssets=pitAssets,CrewGarage=garage};
        AddChild(car);
        var cache=new Dictionary<ulong,BodyPoint[]>();
        int cases=0,frames=0,poses=0,hits=0,grips=0,misses=0;
        float gripMax=0;
        int hz=args.Contains("--crew-60hz")?60:8;
        try
        {
            foreach(var type in Enum.GetValues<CarClass>())
            for(int modelId=0;modelId<(args.Contains("--crew-all-models")?Garage.ModelCount((int)type):1);modelId++)
            foreach(int side in new[]{-1,1})
            foreach(bool low in new[]{false,true})
            foreach(bool repair in new[]{false,true})
            for(int visit=0;visit<3;visit++)
            {
                car.Setup(type,modelId);
                car.ServiceVariation=visit;
                var dry=TyreOptions.Default(type);
                float duration=PitService.RoutineSeconds(type)+(repair?8:0);
                var work=repair?new PitService(PitWork.Repair,duration,4,.2f,1,TyreCompound.Wet,dry)
                    :new PitService(PitWork.Routine,duration,0,.4f,.56f,dry,TyreCompound.Wet);
                car.SetCompound(work.OldSet);
                var parked=new Transform3D(Basis.FromEuler(new(.02f,side*.8f,side*.04f)),new(21,3,7));
                void Pose(float elapsed)
                {
                    car.Transform=parked;
                    car.ServicePose(work,duration-elapsed,side,low);
                }
                car.Transform=parked;
                car.StageService(parked,side,low,work.NewSet);
                if(repair)
                {
                    car.Crush(0,20,0);
                    car.BreakParts(0,14,false,true);
                    car.DamageWheel(0,true,50);
                    car.DamageWheel(3,false,30);
                    car.ClearDebris();
                }
                Pose(0);
                var crew=car.GetNode<Node3D>("PitCrew");
                var team=crew.GetChildren().OfType<Mechanic>().Select(person=>
                {
                    var rig=(Skeleton3D)person.FindChildren("*","Skeleton3D",true,false).Single();
                    return (person,rig,points:CrewBody(person,rig,cache),bones:new Transform3D[rig.GetBoneCount()]);
                }).ToArray();
                var wheels=ServiceWheels(car);
                var tyres=new List<(MeshInstance3D Mesh,Vector2 Size)>();
                for(int i=0;i<4;i++)
                {
                    var size=car.ServiceTyreSize(i);
                    tyres.Add((crew.GetNode<MeshInstance3D>("Incoming"+i),size));
                    if(repair && i is 0 or 3) continue; // detached or torn, no intact tread
                    tyres.Add((wheels[i],size));
                    tyres.Add((crew.GetNode<MeshInstance3D>("Outgoing"+i),size));
                }
                string label=$"{type} {modelId} pit={side} low={low} repair={repair} visit={visit+1}";
                for(int frame=0;frame<duration*hz;frame++)
                {
                    Pose(frame/(float)hz);
                    frames++;
                    var visible=tyres.Where(t=>t.Mesh.IsVisibleInTree()&&t.Mesh.Layers!=0)
                        .Select(t=>(t.Mesh,t.Size,centre:t.Mesh.GlobalPosition,axis:t.Mesh.GlobalBasis.X.Normalized())).ToArray();
                    foreach(var (person,rig,points,bones) in team)
                    {
                        if(!person.IsVisibleInTree()) continue;
                        poses++;
                        float error=person.LoadedGripError();
                        if(error>=0) grips++;
                        gripMax=Math.Max(gripMax,error);
                        if(error>.002f && ++misses<=4)
                            GD.Print($"Grip miss {label} {person.Name} frame={frame} error={1000*error:F2} mm");
                        var transform=rig.GlobalTransform;
                        var nearby=visible.Where(w=>w.centre.DistanceSquaredTo(transform.Origin)<2.05f*2.05f).ToArray();
                        if(nearby.Length==0) continue;
                        for(int b=0;b<bones.Length;b++) bones[b]=transform*rig.GetBoneGlobalPose(b);
                        bool hit=false;
                        foreach(var p in points)
                        {
                            var v=bones[p.Bone]*p.Bind;
                            if(p.Blend>0) v=v.Lerp(bones[p.Other]*p.Second,p.Blend);
                            foreach(var w in nearby)
                            {
                                // Stay inside the tread. Exclude both rounded shoulders,
                                // the wheel centre and the edges of the 32-sided cylinder.
                                var delta=v-w.centre;
                                float x=delta.Dot(w.axis);
                                if(Math.Abs(x)>=w.Size.Y*.5f-.027f) continue;
                                float r2=delta.LengthSquared()-x*x;
                                float inner=.70f*w.Size.X+.001f,outer=.993f*w.Size.X-.001f;
                                if(r2<=inner*inner||r2>=outer*outer) continue;
                                if(++hits<=4) GD.Print($"Tyre contact {label} {person.Name}/{rig.GetBoneName(p.Bone)} {w.Mesh.Name} frame={frame}");
                                hit=true;
                                break;
                            }
                            if(hit) break;
                        }
                    }
                }
                Pose(duration);
                if(crew.IsVisibleInTree()||!wheels.All(w=>w.Layers!=0&&w.IsVisibleInTree()))
                    throw new InvalidOperationException("Service release "+label);
                cases++;
                if(cases%24==0) GD.Print($"Crew clearance {type} {modelId} · {cases} services · {hits} contacts · {misses} grip misses");
            }
        }
        finally { car.Free(); }
        if(grips==0||poses==0||misses!=0||hits!=0)
            throw new InvalidOperationException($"Crew clearance · {hits} contacts and {misses} missed grips");
        GD.Print($"Crew clearance passed · {cases} services · {frames} frames at {hz} Hz · {poses} poses · {grips} loaded grip pairs · peak error {1000*gripMax:F3} mm");
    }
}
