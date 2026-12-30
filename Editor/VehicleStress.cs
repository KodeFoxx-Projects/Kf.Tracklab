using Godot;
using System;
using System.Linq;

namespace TrackLab;

public partial class Studio
{
    // #188. Keep all model swaps and the lamp test in a single callback.
    // Yielding between swaps lets Godot drain QueueFree and changes the workload.
    void VerifyVehicleStress()
    {
        if(!isolated) throw new InvalidOperationException("Run the vehicle stress probe with --smoke");
        var car=new RaceCar();
        AddChild(car);
        int setups=0,changes=0;
        int count=SponsorMarks.Names.Length;
        try
        {
            foreach(var model in Enum.GetValues<CarClass>())
            // Exercise every body. Keep testing normalization on single-model classes.
            for(int variant=0;variant<Math.Max(3,Garage.ModelCount((int)model));variant++)
            foreach(bool female in new[]{true,false})
            {
                car.Setup(model,variant,female);
                setups++;
                var ids=car.GetChildren().Select(n=>n.GetInstanceId()).ToArray();
                for(int n=-1;n<=count+1;n++)
                {
                    car.SetMarkings(n,n,-2,count,n,-100,count+1);
                    if(!ids.SequenceEqual(car.GetChildren().Select(node=>node.GetInstanceId())))
                        throw new InvalidOperationException($"Markings rebuilt {model}/{variant} at slot {n}");
                    changes++;
                }

                var contact=CarShadow(car);
                car.DamageWheel(0,true,35);
                using var path=new NodePath("LooseShadow0");
                var shadow=car.GetNodeOrNull<MeshInstance3D>(path);
                if(contact?.MaterialOverride==null || shadow==null || !shadow.Visible ||
                    shadow.MaterialOverride!=contact.MaterialOverride)
                    throw new InvalidOperationException($"Missing wheel contact for {model}/{variant}");
                car.Repair();
                if(shadow.Visible || CarShadow(car)!=contact)
                    throw new InvalidOperationException($"Shadow not restored for {model}/{variant}");
            }
            VerifyLamps();
            GD.Print($"Vehicle stress PASS · setups={setups} markings={changes} wheel repairs={setups}");
        }
        finally { car.Free(); }
    }
}
