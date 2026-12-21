namespace TrackLab;

/// <summary>Fictional airfield circuit on the site of a retired Heathrow.</summary>
public static class Heathrow
{
    public const string Id = "heathrow";
    public const string Venue = "Heathrow";
    public const float North = -430, South = 430;

    // Same pit straight, braking point and final approach in all three layouts.
    // Y increases southwards. Keep the two runway decks level and leave the
    // central terminal island clear for the tower, concourses and apron.
    static Circuit Route(string name, uint stripe, uint accent, params Knot[] route) => new()
    {
        Name = $"{Venue} {name}", VenueId = Id, VenueName = Venue,
        Closed = true, Width = 17, PitSegment = 0, PitSide = -1,
        Pattern = KerbPattern.Grouped, KerbEmblem = true, Flag = CircuitFlag.UK,
        KerbMark = name switch { "GP" => KerbMark.Chevron, "Club" => KerbMark.Diamond, _ => KerbMark.Ring },
        KerbStripe = stripe, KerbBand = Circuit.DefaultBand, KerbAccent = accent,
        Points =
        [
            new(-1130, South, 92), new(-125, South, 65, KerbMode.Both),
            new(-16, 321, 65), ..route
        ]
    };

    // Each selection gets new editable points, including the shared sections.
    public static Circuit[] Create() =>
    [
        Route("GP", Circuit.DefaultStripe, 0x1464da,
            // S-bend on the southern apron, then a late turn around the hangars.
            new(430, 321, 140), new(565, 190, 66), new(830, 190, 70), new(970, 330, 75),
            new(1170, 330, 58), new(1170, -18, 46), new(777, -18, 42),
            new(910, -230, 90), new(1100, -230, 45), new(1100, North, 75),
            // Split the north runway with the dogleg past the terminal.
            new(374, North, 130), new(212, -260, 60), new(-130, -260, 160),
            new(-391, North, 165), new(-1040, North, 73),
            // West apron. Give up entry speed to straighten the pit straight exit.
            new(-1040, -143, 62), new(-750, -143, 45), new(-750, 55, 72), new(-1130, 55, 75)),
        Route("Club", 0x1464da, Circuit.DefaultAccent,
            // A tight double left takes the short route back along the south taxiway.
            new(180, 321, 40), new(180, 229, 38), new(-509, 229, 80),
            new(-650, 70, 56), new(-750, 70, 70), new(-911, 194, 71), new(-1130, 194, 56)),
        Route("Runway", 0x161b22, Circuit.DefaultAccent,
            // Rejoin the southern runway. Keep the northern speed run uninterrupted.
            new(220, 321, 180), new(460, South, 250), new(1210, South, 218),
            new(1210, North, 240), new(-1130, North, 220))
    ];
}
