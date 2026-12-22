using Godot;
using System;

namespace TrackLab;

public partial class Studio
{
    // Sample all three visits at physics rate, including the longest
    // repair. Use the narrow 960 × 600 viewport for the framing check.
    static void VerifyServicePan()
    {
        int frames=0;
        float fastest=0;
        foreach(var type in Enum.GetValues<CarClass>())
        foreach(int side in new[]{-1,1})
        foreach(int take in new[]{0,1,2})
        foreach(int repair in new[]{0,8})
        {
            float duration=PitService.RoutineSeconds(type)+repair;
            var start=ServiceLens(type,side,take,duration,duration);
            var next=ServiceLens(type,side,(take+1)%3,duration,duration);
            if(start.Eye.DistanceTo(next.Eye)<2) throw new InvalidOperationException("Repeated pit pan");
            var prior=start;
            int ticks=(int)MathF.Round(120*duration);
            for(int i=0;i<=ticks;i++)
            {
                var lens=ServiceLens(type,side,take,duration,(ticks-i)/120f);
                fastest=Math.Max(fastest,prior.Eye.DistanceTo(lens.Eye)*120);
                if(!lens.Eye.IsFinite() || -side*lens.Eye.X<5 || fastest>9 ||
                    prior.Aim.DistanceTo(lens.Aim)>.06f || Math.Abs(prior.Fov-lens.Fov)>.12f)
                    throw new InvalidOperationException($"Discontinuous pit pan · {type} take {take} tick {i}");
                var view=Basis.LookingAt(lens.Aim-lens.Eye).Transposed();
                float half=MathF.Tan(Mathf.DegToRad(lens.Fov)*.5f);
                for(int end=-1;end<=1;end+=2)
                {
                    // Both axles and the working area at the near crew's feet.
                    float z=end*(type==CarClass.Truck?1.95f:1.75f);
                    float reach=type is CarClass.Formula or CarClass.Truck?3.2f:4;
                    Check(new(-side*reach,0,z));
                    Check(new(-side*reach,1.6f,z));
                    Check(new(-side,.4f,z));
                    Check(new(side,.4f,z));
                }
                void Check(Vector3 point)
                {
                    var p=view*(point-lens.Eye);
                    if(Math.Abs(p.X)>-p.Z*half*1.6f || Math.Abs(p.Y)>-p.Z*half)
                        throw new InvalidOperationException($"Pit framing · {type} {take} {i} {point}");
                }
                prior=lens;
                frames++;
            }
            if(start!=ServiceLens(type,side,take,duration,duration))
                throw new InvalidOperationException("Pit pose changed after rewind");
        }
        GD.Print($"Pit TV pan passed · {frames} samples · 60 paths · peak travel {fastest:F2} m/s");
    }
}
