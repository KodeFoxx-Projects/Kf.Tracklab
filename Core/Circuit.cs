using System;
using System.Collections.Generic;
using System.Numerics;
using System.Text.Json.Serialization;

namespace TrackLab;

public enum SpeedwayRoute
{
    None, IndyOval, IndyGrandPrix, IndyUsGp, IndySportsCar, IndyRunoffs,
    DaytonaOval, DaytonaSportsCar, DaytonaNascar2021
}
public enum KerbMode { Auto, None, Left, Right, Both }
public enum RunoffMode { Auto, Paved, Gravel }
public enum RoadFinish { Auto, Asphalt, Fresh, Worn, Patched, Concrete }
public enum RoadStrip { Full, Left, Centre, Right }
// A missing setting means Auto. Open is an explicit request to leave a gap.
public enum BarrierMaterial { Open, Concrete, SteelRail, BeltedTyres, Modular, SteelFoam, PitEnd }
public enum KerbPattern { Classic, Tricolour, Grouped }
public enum KerbMark { Slashes, Chevron, Diamond, Bolt, Chequer, Ring }
public enum PropKind { Aircraft, Hangar, Tower, Grandstand, Tree, Pond, Lake }
public enum WaterShape { Classic, Round, Crescent, Bay, Long, Twin, Elbow }
public enum TreeStyle { Auto, Broadleaf, Pine, Poplar, Autumn, Palm }
public readonly record struct TrackProp(PropKind Kind, float X, float Y, float Angle)
{
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    public float? Width { get; init; }
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    public float? Length { get; init; }
    // Null selects the planted cell's tree. Pin the exact crown and colour
    // together, so moving a pinned tree won't select another variant.
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    public byte? TreeVariant { get; init; }
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)]
    public WaterShape Shape { get; init; }

    public const float Minimum=2, Maximum=512;
    internal bool Valid() => Enum.IsDefined(Kind) && X is >= -100_000 and <= 100_000 &&
        Y is >= -100_000 and <= 100_000 && Angle is >= -360 and <= 360 &&
        Width is null or (>= Minimum and <= Maximum) && Length is null or (>= Minimum and <= Maximum) &&
        (TreeVariant==null || Kind==PropKind.Tree && TreeVariant<=13) &&
        Enum.IsDefined(Shape) && (Shape==WaterShape.Classic || PropPlacement.IsWater(Kind));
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
    /// <summary>Optional full horizontal road width at this apex, in metres.</summary>
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    public float? Width { get; init; }
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    public BarrierMaterial? LeftBarrier { get; init; }
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    public BarrierMaterial? RightBarrier { get; init; }
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)]
    public RunoffMode Runoff { get; init; }
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)]
    public RoadFinish Paving { get; init; }
    // The automatic surface of an edited span, underneath any strip paint.
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)]
    public RoadFinish VenuePaving { get; init; }
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)]
    public RoadStrip Strip { get; init; }
    // Outgoing span. A lake bridge has no artificial lower roadway.
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)]
    public bool WaterBridge { get; init; }
    // Explicit event opt-in on a crest. Rebuild the footprint from the edited road.
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)]
    public bool JumpBar { get; init; }
    // Independent of the optional bar so removing it keeps a truck ramp.
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)]
    public bool JumpRamp { get; init; }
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
    [JsonInclude,JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)]
    public SpeedwayRoute Speedway { get; internal set; }

    // Only for loading pre-ID previews and retaining their cache keys.
    // Once loaded, edits must never reassign the venue's inactive roads.
    internal SpeedwayRoute LegacySpeedway()
    {
        if(VenueId==Daytona.Id)
        {
            if(!Points.Exists(p=>Math.Abs(p.X)<200 && Math.Abs(p.Y)<150)) return SpeedwayRoute.DaytonaOval;
            return Points.Exists(p=>p.X is >-450 and <-340 && p.Y is >210 and <310)
                ? SpeedwayRoute.DaytonaNascar2021 : SpeedwayRoute.DaytonaSportsCar;
        }
        if(VenueId!=Indianapolis.Id) return SpeedwayRoute.None;
        if(!Points.Exists(p=>Math.Abs(p.X)<150 && Math.Abs(p.Y)<520)) return SpeedwayRoute.IndyOval;
        if(Points.Exists(p=>p.X is >-120 and <0 && p.Y is >520 and <650))
            return Points.Exists(p=>p.X< -220 && p.Y is >-330 and <-200)
                ? SpeedwayRoute.IndyRunoffs : SpeedwayRoute.IndyGrandPrix;
        return Points.Exists(p=>p.X>160 && p.Y is >200 and <290)
            ? SpeedwayRoute.IndyUsGp : SpeedwayRoute.IndySportsCar;
    }

    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    public List<TrackProp>? Props { get; set; }
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    public List<List<RiverPoint>>? Rivers { get; set; }
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    public LandRecipe? Land { get; set; }
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    public List<LandStroke>? Sculpt { get; set; }
    public List<Knot> Points { get; set; } = new();
    public bool Closed { get; set; }
    public bool Forest { get; set; }
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)]
    public TreeStyle WoodlandStyle { get; set; }
    public float Width { get; set; } = 16f;
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)]
    public bool DirtCourse { get; set; }
    public bool AutoKerbs { get; set; } = true;
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)]
    public RoadFinish Paving { get; set; }
    // Standalone templates retain their Auto finish through copies and renames.
    [JsonInclude,JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)]
    public RoadFinish VenuePaving { get; internal set; }
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)]
    public byte PatchSeed { get; set; }
    // Artwork only. Never include it in lap, grip or lesson identities.
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)]
    public byte DressingSeed { get; set; }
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
    // Plan metres from knot zero, independently of the selected pit straight.
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    public float? StartDistance { get; set; }
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    public float? PitEntryDistance { get; set; }
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    public float? PitExitDistance { get; set; }

    public Circuit Copy()
    {
        var copy = (Circuit)MemberwiseClone();
        copy.Points = new List<Knot>(Points);
        if (Props != null) copy.Props = new List<TrackProp>(Props);
        if (Rivers != null) copy.Rivers = Rivers.ConvertAll(path=>new List<RiverPoint>(path));
        if (Sculpt != null) copy.Sculpt = new List<LandStroke>(Sculpt);
        return copy;
    }
}

// Shared by the road mesh, surface editor, water model and suspension.
// The bank joints and repair dimensions are design values in metres.
internal static class RoadPaving
{
    public const float SlabLength=6;
    internal static float JointDistance(float station)=>MathF.Abs(MathF.IEEERemainder(station,SlabLength));
    // Vary the sequence across venues without tying it to a mutable title.
    // Keep this small enough for exact integers in the Compatibility shader.
    // A straight split adds a handle but must not re-roll the whole lap.
    static int Venue(Circuit c)=>c.VenueId switch
    {
        Heathrow.Id=>1, Antwerp.Id=>2, Snetterton.Id=>3, Kyalami.Id=>4,
        Monza.Id=>5, Kestrel.Id=>6, Lommel.Id=>7, Suzuka.Id=>8, Fiorano.Id=>9, _=>10
    };
    public static int Pattern(Circuit c)=>c.PatchSeed+256*Venue(c);
    public static int Dressing(Circuit c)=>((c.Land?.Seed??0)&255)+Venue(c)*17+c.DressingSeed;

    // The old linear sequence placed eleven repairs exactly 37 m apart.
    // Keep this small integer mix identical to the Compatibility road shader.
    internal static int RepairShift(int key)=>(key%197)*(key%113)%251%12;

    // Cards are keyed before the road mesh exists. Include the two automatic
    // venue profiles with repair zones unless every section is painted over.
    internal static bool UsesRepairs(Circuit c)
    {
        bool patched=c.Paving==RoadFinish.Patched || c.Paving==RoadFinish.Auto &&
            (c.VenuePaving==RoadFinish.Patched || c.VenueId is Heathrow.Id or Antwerp.Id);
        foreach(var knot in c.Points)
            if(knot.Paving==RoadFinish.Patched || patched &&
                (knot.Paving==RoadFinish.Auto || knot.Strip!=RoadStrip.Full)) return true;
        return false;
    }

    static RoadFinish SnettertonFinish(Circuit c,int section) =>
        (uint)section<c.Points.Count && c.Points[section].VenuePaving!=RoadFinish.Auto
            ? c.Points[section].VenuePaving
            : section%5==1 ? RoadFinish.Worn : RoadFinish.Asphalt;

    public static Knot Split(Circuit c,int section,Knot added)
    {
        // Snetterton's authored wear pattern uses the original section numbers.
        // Bind it to the knots before a split renumbers the rest of the circuit.
        if(c.VenueId==Snetterton.Id)
            for(int i=section;i<c.Points.Count;i++)
                c.Points[i]=c.Points[i] with {VenuePaving=SnettertonFinish(c,i)};
        var source=c.Points[section];
        return added with { Paving=source.Paving, Strip=source.Strip, VenuePaving=source.VenuePaving };
    }

    public static RoadFinish Base(Circuit c,Sample s)
    {
        if(c.Paving!=RoadFinish.Auto) return c.Paving;
        return c.VenueId switch
        {
            Monza.Id => Math.Abs(s.Banking)>3 ? RoadFinish.Concrete : RoadFinish.Asphalt,
            Heathrow.Id => Math.Abs(s.Position.Y)>385 ? RoadFinish.Worn :
                Math.Abs(s.Position.Y)>280 ? RoadFinish.Concrete : RoadFinish.Patched,
            Antwerp.Id => s.Position.Y< -400 ? RoadFinish.Worn : RoadFinish.Patched,
            Lommel.Id => Math.Abs(s.Banking)>5 ? RoadFinish.Fresh : RoadFinish.Asphalt,
            Kestrel.Id => s.OnBridge ? RoadFinish.Fresh : RoadFinish.Worn,
            Suzuka.Id or Fiorano.Id => RoadFinish.Fresh,
            Kyalami.Id => RoadFinish.Asphalt,
            Snetterton.Id => SnettertonFinish(c,s.Segment),
            _ => c.VenuePaving==RoadFinish.Auto ? RoadFinish.Asphalt : c.VenuePaving
        };
    }

    public static RoadFinish At(Circuit c,Sample s,float distance,float signedOffset)
    {
        var knot=(uint)s.Segment<c.Points.Count ? c.Points[s.Segment] : default;
        float u=2*signedOffset/(s.Width>0?s.Width:c.Width);
        var strip=u< -1f/3 ? RoadStrip.Left : u>1f/3 ? RoadStrip.Right : RoadStrip.Centre;
        bool painted=knot.Paving!=RoadFinish.Auto && (knot.Strip==RoadStrip.Full || strip==knot.Strip);
        var finish=painted?knot.Paving:Base(c,s);
        if(finish!=RoadFinish.Patched) return finish;
        // Same small integer sequence as the road shader. Never use a frame RNG.
        int cell=(int)MathF.Floor(distance/36);
        int key=cell%251*37+Pattern(c)*17;
        int kind=key/11%7;
        float along=(distance-cell*36-(12+RepairShift(key)))/(3+key%5);
        float across=painted && knot.Strip!=RoadStrip.Full ? 3*u-2*((int)strip-2) : u;
        float side=(across-(key%11-5)*.11f)/(.18f+.04f*(key%6))-along*(key%7-3)*.10f;
        // Signed outlines shared with CircuitWorld. Negative means resurfaced.
        // Keep jagged centimetre-scale sealant and chips visual only.
        float x=Math.Abs(along), y=Math.Abs(side);
        float edge=kind switch
        {
            0 => Math.Max(x*.63f,y*2.7f), // narrow utility trench
            1 => Math.Max(x,Math.Abs(side+(along<.14f?.51f:-.36f))*.87f), // stepped cut
            2 => along*along*2.4f+side*side*1.6f, // isolated fill
            3 => Math.Min(Math.Max(x*1.24f,y), Math.Max(Math.Abs(along-.68f)*2,Math.Abs(side-.55f)*1.75f)),
            4 => Math.Max(x*.74f,Math.Abs(across-(key%3-1)*.52f)*1.67f), // broad overlay
            5 => Math.Max(x*.9f,Math.Abs(y-.86f)*2.65f), // two wheel ruts
            _ => Math.Max(Math.Abs(along+.13f*side),y+x*x*(.25f+.09f*(key%6)))
        };
        return edge<1 ? RoadFinish.Patched : RoadFinish.Worn;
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
    /// <summary>Full projected width in plan metres, before shoulder insets.</summary>
    public float Width { get; init; }
    public float SurfaceWidth => Width/MathF.Cos(Banking*(MathF.PI/180));
    public float HeightAtOffset(float right) => Height-right*MathF.Tan(Banking*(MathF.PI/180));
    // Paved shoulder inside the nominal envelope, per side.
    internal float EdgeInset { get; init; }
    // Derived from the profile on each build. No bridge state in saved circuits.
    public bool OnBridge { get; init; }
    public bool UnderBridge { get; init; }
    // The compact overhead footprint, excluding approaches and the upper road.
    internal bool Covered { get; init; }
    internal int Deck => OnBridge?1:UnderBridge?-1:0;
}

public enum ConflictKind { Overlap, FoldedCorner, PitLane, ShortPit, WaterSpan, PitBank }

/// <summary>First detected obstruction, with the two affected handles and map positions.</summary>
public readonly record struct TrackConflict(ConflictKind Kind, int First, Vector2 A, int Second, Vector2 B);

public readonly record struct JumpBar(Vector2 Center,Vector2 Forward,float HalfWidth,float Height,float Grade)
{
    public const float HalfDepth=.10f;
    public float BaseHeight { get; init; }
}

public class Layout
{
    public JumpBar[] JumpBars { get; internal set; } = [];
    internal bool StuntsOmitted { get; set; }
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
    public float? PitEntryDistance { get; internal init; }
    public float? PitExitDistance { get; internal init; }
    public TrackConflict? Conflict { get; internal init; }
    public bool Intersects => Conflict is { Kind: not ConflictKind.ShortPit };
    public bool HasBridge { get; internal init; }
    /// <summary>Actual radius at each knot, after fitting to available space.</summary>
    public float[] Radii { get; internal init; } = Array.Empty<float>();
}
