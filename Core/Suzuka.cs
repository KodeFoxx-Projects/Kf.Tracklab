using System.Numerics;

namespace TrackLab;

/// <summary>Four-wheel full course. Hand-built approximation of the Suzuka
/// course guide in plan coordinates. Heights relative to the first turn.</summary>
public static class Suzuka
{
    public const string Id="suzuka", Venue="Suzuka";
    const float Scale=2.88222f;
    public static Vector2 Point(float x,float y)=>new((x-420)*Scale,(y-380)*Scale);

    static Knot K(float x,float y,float radius,float height,float bank=0)
    {
        var p=Point(x,y);
        return new(p.X,p.Y,radius,Elevation:height,Banking:bank);
    }

    public static string? TurnName(int turn)=>turn switch
    {
        1=>"First Curve", 2=>"Second Curve", 3 or 4 or 5 or 6=>"S Curves",
        7=>"Dunlop Curve", 8=>"Degner 1", 9=>"Degner 2", 10=>"Hairpin approach",
        11=>"Hairpin", 12=>"200R", 13=>"Spoon", 14=>"Spoon exit",
        15=>"130R", 16 or 17=>"Casio Triangle", 18=>"Final Curve", _=>null
    };

    public static Circuit Create()=>new()
    {
        Name=Venue, VenueName=Venue, VenueId=Id, Flag=CircuitFlag.Japan,
        Closed=true, Width=13, PitSegment=0, PitSide=1,
        KerbStripe=0xd72932, KerbBand=0xffffff,
        Points=[
            // T18, downhill pit straight and progressively tighter right.
            K(534,263,112,12,1),K(794,428,150,0,2),K(794,500,78,2,2),
            // Reverse direction through the Esses and climb Dunlop.
            K(707,424,95,5,-2),K(654,444,78,10,1),
            K(627,399,91,14,-1),K(556,427,88,17,1),K(555,277,148,27,-2),
            // T8 and T9 lead under the West Straight.
            K(425,441,68,16,1),K(374,459,40,13,1),
            K(323,362,157,14,1),K(316,235,20,21,-2),
            // T12, Spoon and its tightening exit.
            K(280,410,191,32,-1),K(80,298,128,40,-2),
            // The higher crossing runs west to east towards 130R and the chicane.
            K(26,396,80,40,-2),K(390,426,128,23,-2),K(479,290,27,17,1),K(488,320,26,15,-1)
        ]
    };
}
