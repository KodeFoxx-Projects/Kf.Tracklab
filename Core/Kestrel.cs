namespace TrackLab;

/// <summary>Two forest circuits sharing the pits, valley underpass and ridge bridge.</summary>
public static class Kestrel
{
    public const string Id = "kestrel-ridge", Venue = "Kestrel Ridge";

    // Both descents face the same 33 m shelf. Keep the strokes editable
    // within the same 10 m strength limit as the terrain brush.
    static readonly LandStroke Shelf = new(LandTool.Raise,542,238,200,10,0);

    static Knot K(float x, float y, float radius, float height, float bank) =>
        new(x, y, radius, Elevation: height, Banking: bank);

    static Circuit Course(string name, uint stripe, uint accent, Knot[] east, Knot[] west) => new()
    {
        Name = $"{Venue} {name}", VenueId = Id, VenueName = Venue,
        Closed = true, Forest = true, Width = 14, PitSegment = 0, PitSide = -1,
        Sculpt = [Shelf,Shelf,Shelf,Shelf with {Strength=3}],
        Props = [new(PropKind.Lake,542,238,0) { Width=366, Length=196 }],
        Flag = CircuitFlag.Wings, KerbEmblem = true, KerbMark = KerbMark.Chevron,
        Pattern = KerbPattern.Tricolour, KerbStripe = stripe, KerbBand = 0xfff9e8, KerbAccent = accent,
        Points =
        [
            // North under the bridge on the run from Turn 1.
            K(-800,425,65,6,-3), K(-70,425,56,6,-2), K(15,-180,125,11,4),
            ..east,
            // Return west along the ridge, above the valley straight.
            K(443,42,90,34,6), K(-338,42,155,34,0),
            ..west
        ]
    };

    public static Circuit GrandPrix() => Course("GP", 0x006a78, 0xff821f,
        [
            // Climb to the summit hairpin, then drop back through the esses.
            K(300,-420,93,36,5), K(442,-340,100,42,-4), K(900,-515,47,65,10),
            K(838,-245,114,52,4), K(560,-205,97,38,-3)
        ],
        [
            K(-565,-194,100,43,-5), K(-805,-113,75,30,4), K(-1010,-315,95,16,-3),
            K(-1275,-225,130,13,-2), K(-1320,55,120,7,-2), K(-1135,162,100,5,-2),
            K(-925,95,94,12,2)
        ]);

    public static Circuit Club() => Course("Club", 0xf46d17, 0x00b8bc,
        [K(180,-317,105,25,5), K(466,-230,90,46,8)],
        [K(-562,230,110,17,4), K(-925,95,59,12,-8)]);
}
