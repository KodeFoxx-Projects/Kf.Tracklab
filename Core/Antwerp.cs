namespace TrackLab;

/// <summary>Original closed-road courses inspired by Antwerp's Scheldt quays
/// and historic harbour. Metres east and south of Het Steen. Corners are
/// widened and linked for racing, not surveyed public-road centre lines.</summary>
public static class Antwerp
{
    public const string Id = "antwerp";
    public const string Venue = "Antwerp";

    static Circuit Route(string name, KerbMark mark, uint stripe, uint accent, Knot[] loop) => new()
    {
        Name = $"{Venue} {name}", VenueId = Id, VenueName = Venue,
        Closed = true, Width = 13, PitSegment = 0, PitSide = -1,
        Flag = CircuitFlag.Belgium, KerbEmblem = true, KerbMark = mark,
        Pattern = KerbPattern.Tricolour, KerbStripe = stripe, KerbAccent = accent,
        Points =
        [
            // The same south quay pits and sweep around Het Steen in each variant.
            new(-260,920,48), new(4,95,58), new(91,25,54), new(110,-123,64),
            ..loop,
            new(-44,856,53), new(-139,852,49)
        ]
    };

    public static Circuit[] Create()
    {
        Knot[] river = [new(205,-456,92), new(249,-523,61), new(241,-829,56)];
        Knot[] market =
        [
            // Grote Markt and the western flank of the cathedral. Stay wide
            // through the square for the exit into Groenplaats.
            new(349,29,44), new(201,78,43), new(109,196,44),
            new(128,323,39), new(348,387,42)
        ];
        return
        [
            Route("GP", KerbMark.Chequer, 0x171b22, 0xe22332,[
                ..river, new(349,-970,51), new(573,-970,43), new(649,-907,42),
                new(947,-907,62), new(1018,-643,56), new(858,-567,56),
                new(727,-567,44), new(666,-423,42), new(746,-281,44),
                new(475,-191,58), ..market, new(720,341,59), new(826,438,48),
                new(765,713,53), new(415,682,42), new(365,792,45), new(125,749,69)]),
            Route("Historic", KerbMark.Diamond, 0xb51b32, 0xffc33e,[
                new(171,-314,46), new(379,-269,39), new(496,-112,40), ..market,
                new(313,509,44), new(181,539,37), new(132,741,43)]),
            Route("Docks", KerbMark.Bolt, 0x143d59, 0x00b8a8,[
                ..river, new(337,-1225,62), new(543,-1225,47), new(541,-975,51),
                new(685,-920,57), new(982,-925,52), new(1007,-576,49),
                new(826,-523,45), new(637,-555,58), new(538,-488,39),
                new(417,-507,45), new(296,-374,48), new(397,-205,45),
                new(533,-132,50), new(553,285,58), new(634,413,56),
                new(555,629,38), new(218,664,65)])
        ];
    }
}
