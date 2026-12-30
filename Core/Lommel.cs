using V=System.Numerics.Vector2;

namespace TrackLab;

/// <summary>Two circuit layouts and the dynamics pad at Ford Lommel Proving Ground.
/// The test roads gain separate pit lanes for TrackLab sessions.</summary>
public static class Lommel
{
    public const string Id="lommel", Venue="Ford Lommel";
    public const string Handling="Lommel Handling", HighSpeed="Lommel High Speed";
    public const string Pad="Lommel Test Ground";
    public const float PadRadius=165;
    public static readonly V PadCenter=new(-486,194);

    // A runtime-only marker keeps named copies and loaded tracks timed.
    // A hidden loop supplies flat samples for existing vehicle systems.
    // Its centreline never constrains the driver or defines a lap.
    sealed class PadCircuit : Circuit { }
    public static bool IsTestGround(Circuit c)=>c is PadCircuit;
    public static Circuit TestGround()
    {
        Knot Corner(float x,float y)=>new(PadCenter.X+x,PadCenter.Y+y,89,KerbMode.None);
        return new PadCircuit
        {
            Name=Pad,VenueId=Id,VenueName=Venue,Flag=CircuitFlag.Belgium,
            Closed=true,Forest=true,Width=12,PitEnabled=false,AutoKerbs=false,Paving=RoadFinish.Asphalt,
            Points=[Corner(-90,-90),Corner(90,-90),Corner(90,90),Corner(-90,90)]
        };
    }

    static Knot K(float x,float y,float radius,float height=0) =>
        new((x-300)*3.37f,(y-345)*3.37f,radius,Elevation:height);

    public static Circuit[] Create() =>
    [
        new()
        {
            Name=Handling,VenueId=Id,VenueName=Venue,Flag=CircuitFlag.Belgium,
            Closed=true,Forest=true,Width=6,PitSegment=0,PitSide=1,
            KerbStripe=0x16478b,KerbBand=0xffffff,KerbAccent=0x40b3dd,
            Points=[
                // Track 7. The west straight leads to the wooded north section.
                K(74,407,48),K(100,270,66),
                K(215,257,49,1),K(215,315,41,3),K(274,315,57,4),
                // Undulating outer leg and the return around the east loop.
                K(263,369,62,9),K(381,353,102,4),K(356,448,61,1),
                K(424,400,65,3),K(452,463,56,1),K(318,406,34,2),K(388,368,36,3),
                // The two close hairpins run between the outward and return legs.
                K(281,391,16,5),K(277,382,16,5),K(336,373,15,6),K(333,364,15,6),
                K(269,376,36,7),K(249,336,43,3),K(217,366,33,1),
                K(181,352,43,1),K(214,302,79),K(177,268,69)
            ]
        },
        new()
        {
            // Track 5. Keep the two banks continuous at the simulator's limit.
            Name=HighSpeed,VenueId=Id,VenueName=Venue,Flag=CircuitFlag.Belgium,
            Closed=true,Forest=true,Width=15,PitSegment=0,PitSide=1,AutoKerbs=false,
            KerbStripe=0x16478b,KerbBand=0xffffff,KerbAccent=0x40b3dd,
            Points=[
                new(-833.32f,-400,398,Banking:18),new(833.32f,-400,398,Banking:18),
                new(833.32f,400,398,Banking:18),new(-833.32f,400,398,Banking:18)
            ]
        }
    ];
}
