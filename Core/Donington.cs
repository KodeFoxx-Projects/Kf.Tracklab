namespace TrackLab;

/// <summary>Editable Donington Park approximation in metres east and south of the timing line.
/// Centreline reference © OpenStreetMap contributors, ODbL. See docs/British-Circuits.md.</summary>
public static class Donington
{
    public const string Id="donington", Venue="Donington Park";
    public const string National="Donington National", GrandPrix="Donington GP";
    static Knot K(float x,float y,float radius,float height) => new(x,y,radius,Elevation:height);

    // Collinear elevation handles preserve the LiDAR profile between corners.
    // The local height datum is 63 m above Ordnance Datum Newlyn.
    static Knot H(float x,float y,float height) => K(x,y,0,height);

    public static Circuit[] Create()
    {
        Circuit Layout(string name,params Knot[] bends)=>new()
        {
            Name=name,VenueId=Id,VenueName=Venue,Flag=CircuitFlag.UK,Closed=true,
            StartDistance=114,Width=12,PitSegment=0,PitSide=-1,Pattern=KerbPattern.Classic,
            KerbStripe=0xd72932,Points=[..bends]
        };
        Knot[] shared=[
            // Wheatcroft Straight, Redgate, Hollywood and Craner Curves.
            K(112.3f,18.1f,256,30.1f),H(-52.8392f,-13.5224f,28),H(-207.0838f,-43.0586f,25.3f),
            K(-461.1f,-91.7f,51.6f,26.7f),H(-395.92f,-173.78f,27.2f),K(-291.8f,-304.9f,203.9f,24.7f),
            K(-144.4f,-317.3f,166.4f,17.2f),H(-58.43f,-294.09f,11.6f),K(-10.7f,-281.2f,108,7.7f),
            H(63.54f,-311.31f,3.7f),
            // Old Hairpin, Starkey’s Bridge, McLeans and Coppice.
            K(207,-369.5f,71.5f,0),H(262.98f,-311.27f,2.6f),K(368.8f,-201.2f,121.1f,7.5f),
            K(460.7f,-178.8f,247.3f,10.4f),K(610.1f,-168.4f,145.3f,18.1f),K(776.6f,-257.1f,63.9f,28),
            H(811.65f,-194.88f,28.9f),H(864.22f,-101.55f,28.8f),K(948.4f,47.9f,43.2f,35.9f),
            // Starkey’s Straight.
            K(897.4f,150.7f,125.9f,35.8f),H(735.67f,136.05f,33.7f),H(593.36f,123.16f,33.2f),
            H(302.25f,96.79f,28.9f)];
        // Roberts leads directly back to the straight. Fogarty’s turns the other way
        // for the Melbourne loop and left-handed Goddards hairpin.
        var national=Layout(National,[..shared,
            K(250.5f,92.1f,18.7f,29.4f),K(242.2f,45,32.1f,29.4f),H(166.08f,29.24f,30.6f)]);
        var gp=Layout(GrandPrix,[..shared,
            K(253.6f,92.8f,25,29.4f),K(235.8f,138.4f,32,29.8f),H(74.89f,139.02f,31.9f),
            K(0.9f,139.3f,391.1f,32.1f),H(-129.27f,154.52f,29.4f),K(-220.6f,165.2f,19.4f,26.5f),
            K(-217.7f,120.4f,17.5f,26.8f),H(-55.18f,96.62f,31.9f),K(44,82.1f,307.3f,33),
            K(170.1f,82.9f,24.5f,32),K(153.6f,24.9f,34.4f,30.6f)]);
        return [national,gp];
    }
}
