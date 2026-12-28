namespace TrackLab;

/// <summary>Fiorano's two clockwise test routes. Hand-fitted bends and a
/// shared height profile in metres, with the crossing near the origin.</summary>
public static class Fiorano
{
    public const string Id="fiorano", Venue="Fiorano";

    public static Circuit[] Create()
    {
        Circuit Course(string version,params Knot[] entry)=>new()
        {
            Name=$"{Venue} {version}",VenueName=Venue,VenueId=Id,Flag=CircuitFlag.Italy,
            Closed=true,Width=9.5f,PitSegment=0,PitSide=1,
            Pattern=KerbPattern.Tricolour,KerbStripe=0xd72932,KerbBand=0xffffff,KerbAccent=0x168052,
            Points=[
                // The pit lane rejoins before the main straight dives under the bridge.
                new(-159,163,162,Elevation:1),new(-41,43,330),new(206,-209,270),
                ..entry,
                // Opposing sweepers past the steering pad, then the two-stage right.
                new(381,-116,82,Elevation:1,Banking:2),new(178,-154,116,Elevation:2,Banking:-1),
                new(181,128,95,Elevation:2,Banking:1),new(135,209,32,Elevation:2,Banking:2),
                // Climb over the straight and turn right just beyond the blind summit.
                new(40,50,100,Elevation:9.7f),new(-40,-83,45,Elevation:12,Banking:1),
                new(92,-139,239,Elevation:6,Banking:-1),
                // Squared-off hairpin, downhill sweeps, then the opening final left.
                new(232,-281,16,Elevation:1),new(203,-307,16,Elevation:1),
                new(127,-216,277,Elevation:2),new(-75,-141,133,Elevation:2,Banking:-1),
                new(-118,45,205,Elevation:2,Banking:1),
                new(-264,249,29,Elevation:1),new(-190,273,48,Elevation:1)
            ]
        };
        // The faster outer bend and the original inside hairpin share the exit.
        return [
            Course("Veloce",new(320,-379.8f,51,Elevation:1,Banking:2),new(381,-300,85,Elevation:1)),
            Course("Lenta",new(240,-271,90),new(281,-370.8f,23,Elevation:1,Banking:1),
                new(319,-273,37,Elevation:1,Banking:-1),new(381,-264,86,Elevation:1))
        ];
    }
}
