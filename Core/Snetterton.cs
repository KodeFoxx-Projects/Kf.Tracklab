using System;
using System.Numerics;

namespace TrackLab;

/// <summary>Norfolk airfield circuit. Common local coordinates for every
/// layout. Corner radii and elevations are game approximations.</summary>
public static class Snetterton
{
    public const string Id="snetterton", Venue="Snetterton";
    // The visitor map exaggerates the east end. Calibrate that section
    // separately so the infield and both outer routes retain one datum.
    public static Vector2 Point(float x,float y)=>new(
        (x-500)*1.64f-MathF.Max(0,x-500)*.17f,(y-550)*1.64f);

    static Knot K(float x,float y,float radius,float height=0)
    {
        var p=Point(x,y);
        return new(p.X,p.Y,radius,Elevation:height);
    }

    static Circuit Course(int number,float width,params Knot[] knots)=>new()
    {
        Name=$"{Venue} {number}",VenueName=Venue,VenueId=Id,Flag=CircuitFlag.UK,
        Closed=true,Width=width,PitSegment=0,PitSide=number==100?-1:1,
        Pattern=KerbPattern.Classic,KerbStripe=0xd72932,Points=[..knots]
    };

    public static Circuit[] Create()
    {
        // Senna, Riches and the two ends of the Wilson hairpin.
        Knot[] entry=[K(548,641,410),K(130,682,114),K(107,418,34,1),K(148,416,34,1)];
        // Palmer, Agostini, Hamilton, Oggies. The short course traverses
        // these in reverse for four right turns and one left.
        Knot[] inside=[K(168,651,116),K(486,527,33),K(488,496,31),
            K(315,478,76,1),K(221,607,32,1),K(182,565,48,1)];
        // Brundle and Nelson after the bridge, the Bomb Hole dip, long
        // loaded Coram right and the tighter Murrays left onto Senna.
        Knot[] finish=[K(736,470,91,1),K(777,419,41,1),K(913,493,91,-2.2f),
            K(885,687,145,1),K(737,692,116,1),K(711,604,31)];
        var outer=Course(200,13,[..entry,K(151,446,37,1),..finish]);
        var full=Course(300,13,[..entry,..inside,K(172,447,83,1),..finish]);
        var shortLoop=Course(100,11.5f,[inside[1],inside[0],K(154,472,17,1),
            K(174,471,17,1),inside[5],inside[4],inside[3],inside[2]]);
        return [full,outer,shortLoop];
    }

    public static bool IsInfield(Circuit c)=>c.VenueId==Id && c.Points.Count>0 &&
        c.Points.TrueForAll(k=>k.X<Point(600,0).X);

    static readonly Lazy<Layout[]> Stock=new(()=>Array.ConvertAll(Create(),Geometry.Build));
    // The full course supplies common sections. Only add the two links
    // from the shorter routes to avoid overlapping tarmac.
    internal static ReadOnlySpan<Sample> Pavement(int route)=>Stock.Value[route].Road;
    internal static bool LinkMouth(Vector2 p)=>p.X<Point(225,0).X && p.X>Point(136,0).X &&
        p.Y>Point(405,409).Y && p.Y<Point(0,540).Y;
    internal static bool SharedOrLink(int route,Sample s)=>route switch
    {
        0=>true,
        1=>s.Segment is 3 or 4 && s.Position.X<Point(235,0).X,
        2=>s.Segment is 1 or 2 or 3 && s.Position.Y<Point(0,535).Y,
        _=>false
    };
    public static bool NearRoad(Vector2 point,float radius)
    {
        float margin=radius+7.5f;
        foreach(var route in Stock.Value)
            foreach(var s in route.Road)
                if(Vector2.DistanceSquared(point,s.Position)<=margin*margin) return true;
        return false;
    }
}
