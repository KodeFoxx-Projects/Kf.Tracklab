namespace TrackLab;

/// <summary>Two forest circuits sharing the pits, valley underpass and ridge bridge.</summary>
public static class Kestrel
{
    public const string Id = "kestrel-ridge", Venue = "Kestrel Ridge";

    static Knot K(float x, float y, float radius, float height, float bank) =>
        new(x, y, radius, Elevation: height, Banking: bank);

    static Circuit Course(string name, uint stripe, uint accent, Knot[] east, Knot[] west) => new()
    {
        Name = $"{Venue} {name}", VenueId = Id, VenueName = Venue,
        Closed = true, Forest = true, Width = 14, PitSegment = 0, PitSide = -1,
        Flag = CircuitFlag.Wings, KerbEmblem = true, KerbMark = KerbMark.Chevron,
        Pattern = KerbPattern.Tricolour, KerbStripe = stripe, KerbBand = 0xfff9e8, KerbAccent = accent,
        Points =
        [
            // North under the bridge on the run from Turn 1.
            K(-800,425,65,6,-3), K(-70,425,56,6,-2), K(15,-180,125,9,2),
            ..east,
            // Return west along the ridge, above the valley straight.
            K(443,42,90,22,2), K(-338,42,155,22,0),
            ..west
        ]
    };

    public static Circuit GrandPrix() => Course("GP", 0x006a78, 0xff821f,
        [
            // Climb to the summit hairpin, then drop back through the esses.
            K(300,-420,93,24,2), K(442,-340,100,30,-2), K(900,-515,47,43,4),
            K(838,-245,114,39,2), K(560,-205,97,30,-2)
        ],
        [
            K(-565,-194,100,30,-2), K(-805,-113,75,25,2), K(-1010,-315,95,16,-2),
            K(-1275,-225,130,13,-2), K(-1320,55,120,7,-2), K(-1135,162,100,5,-2),
            K(-925,95,94,12,2)
        ]);

    public static Circuit Club() => Course("Club", 0xf46d17, 0x00b8bc,
        [K(180,-317,105,14,2), K(466,-230,90,18,3)],
        [K(-562,230,110,15,2), K(-925,95,59,12,-6)]);
}
