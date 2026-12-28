using System;
using System.Numerics;

namespace TrackLab;

/// <summary>Hand-built Monza park layouts from the circuit guide. The two
/// passes along the 1955 straight are separate lanes within the same lap.</summary>
public static class Monza
{
    public const string Id = "monza", Venue = "Monza";
    // Individually calibrated after fitting the corner radii to the plan.
    const float Modern = 2.223754f, Historic = 2.224098f;
    static Vector2 Point(float x, float y, float scale) => new((y-650)*scale,(520-x)*scale);

    static Circuit Course(bool combined)
    {
        float scale = combined ? Historic : Modern;
        Knot K(float x, float y, float radius, float height, float bank = 0)
        {
            var p = Point(x,y,scale);
            return new(p.X,p.Y,radius,Elevation:height,Banking:bank);
        }
        // Both pass through the low ground at Serraglio before Ascari.
        Knot[] valley = [K(183,1028,combined?90:41,12.8f,2), K(306,952,640,8), K(449,842,180,0)];
        return new()
        {
            Name = combined ? "Monza 1955" : "Monza GP", VenueId = Id, VenueName = Venue,
            Closed = true, Forest = true, Width = 12, PitSegment = combined ? 8 : 0, PitSide = 1,
            Flag = CircuitFlag.Italy, Pattern = KerbPattern.Tricolour,
            KerbStripe = 0xcb2435, KerbBand = 0xffffff, KerbAccent = 0x00875c,
            Points = combined ?
            [
                // Outside lane to Curva Grande and the original Lesmos.
                K(779,120,350,10,18), K(688,1101,315,7,2), K(196,1189,90,12,2),
                ..valley,
                K(589,730,180,4,-2), K(644,209,90,5,2), K(740,209,142,5,2),
                // Inside lane to the north banking, over the back straight.
                // Both banks use the simulator limit of 18 degrees.
                K(677,905,326,15,18), K(394,881,326,15,18),
                K(468,95,350,10,18)
            ] :
            [
                // Rettifilo, Biassono and the left-right at Roggia.
                K(750,334,700,5,1), K(699,840,18,6,1), K(677,840,21,6,-1),
                K(725,1094,300,8,2), K(367,1119,35,11,-1), K(365,1136,33,11,1),
                K(190,1194,75,12,2), ..valley,
                // Ascari, then the tightening entry and widening exit of Parabolica.
                K(565,750,50,3,-1), K(550,700,95,5,2), K(591,674,85,5,-1),
                K(630,334,410,5,1), K(640,291,190,5,1), K(716,78,94,5,2), K(749,291,300,5,1)
            ]
        };
    }

    internal static Circuit Oval() => new()
    {
        Name = "Monza Oval", VenueId = Id, VenueName = Venue,
        Closed = true, Forest = true, Width = 12, PitSegment = 0, PitSide = 1,
        Flag = CircuitFlag.Italy, AutoKerbs = false,
        Points = [Bank(752,115.814f,10), Bank(677,905,15), Bank(394,881,15), Bank(469,91.814f,10)]
    };

    static Knot Bank(float x, float y, float height)
    {
        var p = Point(x,y,Historic);
        return new(p.X,p.Y,325,Elevation:height,Banking:18);
    }

    // Measure across the old banking. An edited Serraglio can change
    // height, but the oval follows the bank instead of passing under it.
    internal static readonly Vector2 Underpass = new(437.3f,171.3f);
    static readonly Vector2 BankNormal = new(.6696f,.7427f);
    public static bool BelowHistoricSpan(Sample road) =>
        !road.UnderBridge && !road.OnBridge && Vector2.DistanceSquared(road.Position,Underpass)<=16*16 &&
        MathF.Abs(Vector2.Dot(road.Tangent,BankNormal))>.85f &&
        MathF.Abs(Vector2.Dot(road.Position-Underpass,BankNormal))<=8;

    public static Circuit[] Create() => [Course(false),Course(true),Oval()];
}
