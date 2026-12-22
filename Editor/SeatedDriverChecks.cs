using Godot;
using System;

namespace TrackLab;

public partial class Studio
{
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
                for(int i=0;i<4;i++)
                {
                    int size=i%3;
                    var look=new DriverLook { Female=female,Build=size,Height=size,Chest=size,Suit=size,Hair=i };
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
