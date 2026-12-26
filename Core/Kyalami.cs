using System.Numerics;

namespace TrackLab;

/// <summary>Modern anticlockwise Grand Prix circuit. Heights are relative
/// to the dip after the Kink. Radii, gradients and camber are approximate.</summary>
public static class Kyalami
{
    public const string Id="kyalami", Venue="Kyalami";
    public static string? TurnName(int turn)=>turn switch
    {
        1=>"The Kink", 2=>"Crowthorne", 3=>"Jukskei Sweep", 4=>"Jukskei exit",
        5=>"Barbeque", 6=>"Sunset", 7=>"Clubhouse", 8 or 9=>"The Esses",
        10=>"Leeukop", 11=>"Leeukop exit", 12=>"Mineshaft", 13=>"The Crocodiles",
        14=>"Crocodiles exit", 15=>"Cheetah", 16=>"Ingwe", _=>null
    };
    const float Scale=1.305f;

    // North-up plan coordinates shared with the circuit buildings.
    public static Vector2 Point(float x,float y)=>new((x-600)*Scale,(y-385)*Scale);

    static Knot K(float x,float y,float radius,float height,float bank=0)
    {
        var p=Point(x,y);
        return new(p.X,p.Y,radius*Scale,Elevation:height,Banking:bank);
    }

    public static Circuit Create()=>new()
    {
        Name=Venue,VenueName=Venue,VenueId=Id,Flag=CircuitFlag.SouthAfrica,
        Closed=true,Width=12,PitSegment=0,PitSide=-1,
        KerbStripe=0xd72932,KerbBand=0xffffff,
        Points=[
            // T16 Ingwe. Climb to the level pit apron and fall away at T1, the Kink.
            K(625,712,23,4,-2),K(710,612.625f,20,8),K(829,473.5f,20,8),
            K(897,394,154,4,1),K(1070.075f,276.7f,20,0),
            // T2 Crowthorne, T3–4 Jukskei Sweep and T5 Barbeque.
            K(1198,190,23,7,-2),K(1049,168,41,5,1.5f),
            K(1007,93,67,4,-1),K(935,53,21,4,-1.5f),
            // T6 Sunset, T7 Clubhouse and T8–9 the Esses.
            K(650,456,103.3f,22,3),K(465,215,37,26,-2),
            K(317,425,57,19,-1.5f),K(388,536,77,20,1.5f),
            // The climbing approach bends gently before T10–11 Leeukop.
            K(226,605,124,30),K(204,612,130,32),K(184,616,108,34),
            K(138,621,128,37),K(115,626,155,39),
            K(11,661,23,43,-1.5f),K(93,717,59,42,-2),
            // T12 Mineshaft, then uphill to the off-camber right at the Crocodiles.
            K(389,574,120,15.2f,-2),K(402,434,280,15.5f),K(410,397,234,16),
            K(423,355,180,17),K(447,298,25,18,-1),
            // T14 out of the Crocodiles and T15 Cheetah.
            K(517,416,196,13,-1),K(597,478,24,7,1.5f)
        ]
    };
}
