namespace TrackLab;

/// <summary>Editable Brands Hatch approximation in metres east and south of the timing line.
/// Centreline reference © OpenStreetMap contributors, ODbL. See docs/British-Circuits.md.</summary>
public static class BrandsHatch
{
    public const string Id="brands-hatch", Venue="Brands Hatch";
    public const string Indy="Brands Hatch Indy", GrandPrix="Brands Hatch GP";
    static Knot K(float x,float y,float radius,float height) => new(x,y,radius,Elevation:height);

    // Collinear elevation handles preserve the LiDAR profile between corners.
    // The local height datum is 114 m above Ordnance Datum Newlyn.
    static Knot H(float x,float y,float height) => K(x,y,0,height);

    public static Circuit[] Create()
    {
        Circuit Layout(string name,params Knot[] bends)=>new()
        {
            Name=name,VenueId=Id,VenueName=Venue,Flag=CircuitFlag.UK,Closed=true,
            Forest=true,StartDistance=151.5f,Width=12,PitSegment=0,PitSide=1,Pattern=KerbPattern.Classic,
            KerbStripe=0xd72932,Points=[..bends]
        };
        Knot[] shared=[
            // Brabham Straight, Paddock Hill and the Hailwoods climb to Druids.
            K(-136.2f,67.5f,283.4f,17.4f),H(-23.5656f,13.185f,14.1f),K(128.2f,-60,320.8f,17.6f),
            H(193.04f,-64.56f,16.2f),K(277.6f,-70.5f,86.3f,10.7f),H(288.54f,14.26f,0.8f),
            H(290.96f,33.09f,0.2f),K(300.1f,103.9f,651.7f,5.3f),H(294.2f,192.79f,15.3f),
            K(289.2f,268.2f,34.2f,20.7f),K(225.1f,259,32.7f,19.3f),H(223.9f,216.53f,15.6f),
            // Graham Hill, Cooper Straight and the approach to Surtees.
            K(220.9f,110,170.3f,5.5f),H(201.07f,62.9f,3.7f),K(186.3f,27.8f,30.8f,4.1f),K(41.7f,65,206.7f,7),
            K(-100.8f,138.7f,174.4f,11.5f),K(-137.1f,180.6f,69.6f,13.2f)];
        Knot[] finish=[
            K(-274.5f,323.5f,79.2f,23.8f),K(-273.2f,213.5f,156.1f,17.7f),H(-249.07f,172.96f,17.9f),
            K(-220.4f,124.8f,161.7f,19.8f)];
        var indy=Layout(Indy,[..shared,
            K(-131.8f,285.2f,105,18),H(-171.24f,322.07f,20.1f),K(-202.6f,351.4f,37,23.1f),..finish]);
        var gp=Layout(GrandPrix,[..shared,
            // Pilgrims Drop, Hawthorn, Westfield and Dingle Dell.
            K(-134,249,55.4f,16.6f),H(-79.41f,261.32f,20.9f),H(-22.79f,274.09f,23.7f),
            K(92.5f,300.1f,232,24.7f),H(186.26f,345.57f,25.2f),H(322.69f,411.74f,19.6f),
            H(405.54f,451.92f,14.4f),H(487.4f,491.62f,19.4f),K(588.6f,540.7f,105.3f,26.5f),
            H(551.11f,641.46f,29.6f),H(499.48f,780.21f,33.1f),K(471.8f,854.6f,33.3f,35.2f),
            K(348.6f,871.7f,106.3f,31.4f),H(255.03f,838.54f,23.3f),
            // Sheene, Stirlings and the return to Clearways.
            K(199.6f,818.9f,199.7f,25.5f),K(121.6f,728.4f,29.7f,33.5f),K(126.2f,657.6f,149.6f,33.5f),
            K(168.5f,481,40.1f,30.1f),H(-10.03f,417.53f,29.1f),H(-172.61f,359.73f,23.2f),..finish]);
        return [indy,gp];
    }
}
