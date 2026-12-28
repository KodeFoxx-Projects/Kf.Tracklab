using System;
using System.Collections.Generic;
using System.Numerics;
using System.Text.Json.Serialization;

namespace TrackLab;

public enum KerbMode { Auto, None, Left, Right, Both }
public enum RunoffMode { Auto, Paved, Gravel }
// A missing setting means Auto. Open is an explicit request to leave a gap.
public enum BarrierMaterial { Open, Concrete, SteelRail, BeltedTyres, Modular, SteelFoam, PitEnd }
public enum KerbPattern { Classic, Tricolour, Grouped }
public enum KerbMark { Slashes, Chevron, Diamond, Bolt, Chequer, Ring }
public enum PropKind { Aircraft, Hangar, Tower, Grandstand, Tree, Pond, Lake }
public readonly record struct TrackProp(PropKind Kind, float X, float Y, float Angle)
{
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    public float? Width { get; init; }
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    public float? Length { get; init; }

    public const float Minimum=2, Maximum=512;
    internal bool Valid() => Enum.IsDefined(Kind) && X is >= -100_000 and <= 100_000 &&
        Y is >= -100_000 and <= 100_000 && Angle is >= -360 and <= 360 &&
        Width is null or (>= Minimum and <= Maximum) && Length is null or (>= Minimum and <= Maximum);
}

public readonly record struct RiverPoint(float X,float Y,float Width)
{
    [JsonIgnore] public Vector2 Position => new(X,Y);
}

/// <summary>Intersection of two straights, with the requested fillet radius in metres.</summary>
public record struct Knot(float X, float Y, float Radius, KerbMode Kerb = KerbMode.Auto, float Elevation = 0,
    [property:JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)] float Banking = 0)
{
    [JsonIgnore]
    public readonly Vector2 Position => new(X, Y);
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    public BarrierMaterial? LeftBarrier { get; init; }
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    public BarrierMaterial? RightBarrier { get; init; }
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)]
    public RunoffMode Runoff { get; init; }
}

public class Circuit
{
    // Copies, including undo history, retain this flag. Files never set it.
    internal string? PreviewTitle { get; set; }
    internal bool PrivatePreview => PreviewTitle != null;
    internal string DisplayTitle => PreviewTitle ?? Name;
    public string Name { get; set; } = "Untitled";
    // Alternate routes share a venue, never a mutable list of knots or a lap record.
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    public string? VenueId { get; set; }
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    public string? VenueName { get; set; }
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    public List<TrackProp>? Props { get; set; }
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    public List<List<RiverPoint>>? Rivers { get; set; }
    public List<Knot> Points { get; set; } = new();
    public bool Closed { get; set; }
    public bool Forest { get; set; }
    public float Width { get; set; } = 16f;
    public bool AutoKerbs { get; set; } = true;
    // Paint is cosmetic. Leave the geometry and timing record key unchanged.
    public const uint DefaultStripe = 0xf03029, DefaultBand = 0xfcf7eb, DefaultAccent = 0xffd833;
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    public uint? KerbStripe { get; set; }
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    public uint? KerbBand { get; set; }
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    public uint? KerbAccent { get; set; }
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)]
    public KerbPattern Pattern { get; set; }
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)]
    public bool KerbEmblem { get; set; }
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)]
    public KerbMark KerbMark { get; set; }
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)]
    public CircuitFlag Flag { get; set; }
    public bool PitEnabled { get; set; } = true;
    public int PitSide { get; set; } = 1;
    public int PitSegment { get; set; } = -1;

    public Circuit Copy()
    {
        var copy = (Circuit)MemberwiseClone();
        copy.Points = new List<Knot>(Points);
        if (Props != null) copy.Props = new List<TrackProp>(Props);
        if (Rivers != null) copy.Rivers = Rivers.ConvertAll(path=>new List<RiverPoint>(path));
        return copy;
    }
}

/// <summary>
/// Positions and accumulated distances in metres. +Y points down the plan (+Z in Godot).
/// Segment is the source knot of the span and kerb flags describe the following interval.
/// </summary>
public readonly record struct Sample(
    Vector2 Position, Vector2 Tangent, float Distance, int Segment, bool LeftKerb, bool RightKerb)
{
    /// <summary>Vertical displacement in metres above the circuit datum, positive up.</summary>
    public float Height { get; init; }
    /// <summary>Height change per metre of horizontal centreline travel.</summary>
    public float Grade { get; init; }
    /// <summary>Road roll in degrees. Positive raises the left edge for a right turn.</summary>
    public float Banking { get; init; }
    // Derived from the profile on each build. No bridge state in saved circuits.
    public bool OnBridge { get; init; }
    public bool UnderBridge { get; init; }
    // The compact overhead footprint, excluding approaches and the upper road.
    internal bool Covered { get; init; }
    internal int Deck => OnBridge?1:UnderBridge?-1:0;
}

public enum ConflictKind { Overlap, FoldedCorner, PitLane, ShortPit }

/// <summary>First detected obstruction, with the two affected handles and map positions.</summary>
public readonly record struct TrackConflict(ConflictKind Kind, int First, Vector2 A, int Second, Vector2 B);

public class Layout
{
    internal Knot[] Knots { get; init; } = [];
    internal TrackProp[] Objects { get; init; } = [];
    internal RiverPoint[][] Rivers { get; init; } = [];
    internal string? VenueId { get; init; }
    public Sample[] Road { get; internal init; } = Array.Empty<Sample>();
    public Sample[] Pit { get; internal init; } = Array.Empty<Sample>();
    internal (Vector2 Start, Vector2 Tangent, float Distance) PitReference { get; init; }
    public float Length => Road.Length == 0 ? 0f : Road[^1].Distance;
    public int Corners { get; internal init; }
    internal int[] TurnNumbers { get; init; } = [];
    // Knots remain stable identifiers for geometry, ghosts and line memory.
    // Racing numbers start at the timing line and omit straight control points.
    public int TurnNumber(int knot) => (uint)knot<(uint)TurnNumbers.Length ? TurnNumbers[knot] : 0;
    public int PitSegment { get; internal init; } = -1;
    public int PitSide { get; internal init; } = 1;
    public float StartDistance { get; internal init; }
    public TrackConflict? Conflict { get; internal init; }
    public bool Intersects => Conflict is { Kind: not ConflictKind.ShortPit };
    public bool HasBridge { get; internal init; }
    /// <summary>Actual radius at each knot, after fitting to available space.</summary>
    public float[] Radii { get; internal init; } = Array.Empty<float>();
}
