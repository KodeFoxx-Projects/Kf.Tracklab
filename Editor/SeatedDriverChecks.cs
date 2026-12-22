using Godot;
using System;

namespace TrackLab;

public partial class Studio
{
    // Test all three triangle edges in both directions. An arm can pierce
    // a closed cockpit loft while its elbow and wrist remain outside.
    static bool Crosses(Vector3 start,Vector3 end,Vector3 a,Vector3 b,Vector3 c)
    {
        var d=end-start;
        var e=b-a;
        var f=c-a;
        var n=d.Cross(f);
        float det=e.Dot(n);
        if(MathF.Abs(det)<1e-10f) return false;
        var s=start-a;
        float u=s.Dot(n)/det;
        if(u<0 || u>1) return false;
        var h=s.Cross(e);
        float v=d.Dot(h)/det;
        if(v<0 || u+v>1) return false;
        float t=f.Dot(h)/det;
        return t>.0001f && t<.9999f;
    }

    static bool CockpitClear(RaceCar car,Node3D pilot)
    {
        var shell=car.GetNode<MeshInstance3D>("Chassis").Mesh.GetFaces();
        // Both irises must be visible from the neutral, front-quarter close-up.
        var lens=pilot.GetNode<MeshInstance3D>("Helmet");
        var eyePose=pilot.Transform*lens.Transform;
        var observer=eyePose.Origin+new Vector3(.24f,.27f,-.92f);
        if(Math.Abs(lens.Position.X)<.001f)
        {
            for(int side=-1;side<=1;side+=2)
            {
                var eye=eyePose*new Vector3(side*.031f,.006f,-.12f);
                for(int i=0;i<shell.Length;i+=3)
                    if(Crosses(eye,observer,shell[i],shell[i+1],shell[i+2])) return false;
            }
        }
        for(int limb=0;limb<5;limb++)
        {
            var part=pilot.GetNode<MeshInstance3D>(limb==4?"Wheel":"Sleeve"+limb);
            var vertices=part.Mesh.GetFaces();
            var transform=pilot.Transform*part.Transform;
            for(int i=0;i<vertices.Length;i++) vertices[i]=transform*vertices[i];
            var bounds=transform*part.GetAabb();
            for(int i=0;i<shell.Length;i+=3)
            {
                var a=shell[i];var b=shell[i+1];var c=shell[i+2];
                var low=a.Min(b).Min(c);var high=a.Max(b).Max(c);
                if(!bounds.Intersects(new Aabb(low,high-low).Grow(.001f))) continue;
                for(int j=0;j<vertices.Length;j+=3)
                {
                    var x=vertices[j];var y=vertices[j+1];var z=vertices[j+2];
                    if(Crosses(x,y,a,b,c) || Crosses(y,z,a,b,c) || Crosses(z,x,a,b,c) ||
                       Crosses(a,b,x,y,z) || Crosses(b,c,x,y,z) || Crosses(c,a,x,y,z))
                        return false;
                }
            }
        }
        return true;
    }

    // Steering, helmet and seat coordinates are relative to the pilot root.
    // Include all four hairstyles and both extreme fits in each cockpit.
    void VerifySeatedDrivers()
    {
        static void Check(bool success,string label)
        {
            if(!success) throw new InvalidOperationException("Seated driver · "+label);
        }
        var car=new RaceCar { Visible=false };
        AddChild(car);
        int fits=0,poses=0;
        try
        {
            foreach(var kind in Enum.GetValues<CarClass>())
            for(int index=0;index<Garage.ModelCount((int)kind);index++)
            {
                car.Setup(kind,index);
                foreach(bool female in new[]{false,true})
                for(int i=0;i<5;i++)
                {
                    int size=i%3;
                    var look=new DriverLook { Female=female,Build=size,Height=size,Chest=size,Suit=size,Hair=i,Face=(i+1)%3 };
                    car.SetDriver(look);
                    var pilot=car.GetNode<Node3D>("Driver");
                    car.SetDriver(look with {});
                    Check(car.CurrentDriver==look && car.GetNode<Node3D>("Driver")==pilot,"stable appearance");
                    var head=pilot.GetNode<MeshInstance3D>("Helmet");
                    var face=head.GetNode<MeshInstance3D>("Face");
                    var suit=pilot.GetNode<MeshInstance3D>("Suit");
                    var wheel=pilot.GetNode<MeshInstance3D>("Wheel");
                    var faceBounds=face.GetAabb();
                    var shell=head.GetAabb();
                    Check(shell.Encloses(faceBounds) && faceBounds.Size.X>.10f &&
                        head.GetNode<MeshInstance3D>("Visor").Visible,"visor and tucked hair");
                    Check(suit.GetAabb().Size.X>.3f && suit.GetAabb().Size.Y>.48f &&
                        pilot.GetNode<MeshInstance3D>("Bucket").Visible,"jacket, harness and seat");
                    float rim=kind==CarClass.Truck?.189f:kind==CarClass.Formula?.129f:.146f;
                    for(int step=-2;step<=2;step++)
                    {
                        car.PoseDriver(step*.5f,step*1.5f,-step,1);
                        Check(car.DriverHead.IsFinite() && wheel.Position.DistanceTo(head.Position)>rim+.164f,
                            "wheel clearance");
                        for(int side=0;side<2;side++)
                        {
                            var upper=pilot.GetNode<Node3D>("Sleeve"+2*side);
                            var lower=pilot.GetNode<Node3D>("Sleeve"+(2*side+1));
                            var grip=wheel.Transform*new Vector3((2*side-1)*rim,-.009f,.023f);
                            Check((upper.Transform*Vector3.Back).DistanceTo(lower.Position)<.001f &&
                                (lower.Transform*Vector3.Back).DistanceTo(grip)<.001f,"elbow and glove contact");
                        }
                        if(kind==CarClass.Formula)
                            Check(CockpitClear(car,pilot),$"Formula {index} coaming, halo or wheel · {size}/{step}");
                        poses++;
                    }
                    fits++;
                }
            }
        }
        finally { car.Free(); }
        GD.Print($"Seated drivers passed · {fits} fits · {poses} steering poses");
    }
}
