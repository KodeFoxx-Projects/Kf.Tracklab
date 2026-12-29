using System;
using V = System.Numerics.Vector2;

namespace TrackLab;

/// <summary>Shared stop pose and pull-off path for the driver, garage and recovery truck.</summary>
public readonly record struct PitBay(V Position, V Forward, float Distance, float Offset, float Reach, int Side)
{
    public static PitBay For(Layout layout)
    {
        var pit = layout.Pit;
        if (pit.Length < 2) return default;
        float middle = pit[^1].Distance * .5f;
        V lane = SurfaceMap.AtDistance(pit, middle);
        V forward = layout.PitEntryDistance.HasValue ? TrackEquipment.At(pit,middle).Tangent :
            V.Normalize(pit[^1].Position - pit[0].Position);
        V outward = SurfaceMap.Right(forward) * layout.PitSide;
        // Never bend the entry/exit ramps to make space for the garage.
        // Tight custom straights get a shallower bay and a tighter apron.
        float straight = 0;
        for (int i = pit.Length / 2; i < pit.Length && V.Dot(forward, pit[i].Tangent) > .99999f; ++i)
            straight = pit[i].Distance - middle;
        float reach = Math.Clamp(straight - 3, 0, 44);
        float offset = Math.Min(7.1f, reach * reach * .009f);
        foreach (var sample in layout.Road)
        {
            V relative = sample.Position - lane;
            float lateral = V.Dot(relative, outward);
            if (lateral > 0 && Math.Abs(V.Dot(relative, forward)) < reach + 9)
                offset = Math.Min(offset, Math.Max(0, lateral - 14));
        }
        return new(lane + outward * offset, forward, middle, offset, reach, layout.PitSide);
    }

    /// <summary>Distance is measured along the original pit centreline.</summary>
    public V Point(Sample[] pit, float distance)
    {
        V lane = SurfaceMap.AtDistance(pit, distance);
        if (Offset <= 0) return lane;
        float u = Math.Clamp((Math.Abs(distance - Distance) - 2) / Reach, 0, 1);
        return lane + SurfaceMap.Right(Forward) * (Side * Offset * (1 - u * u * (3 - 2 * u)));
    }
}
