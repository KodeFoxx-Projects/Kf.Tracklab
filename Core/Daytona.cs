namespace TrackLab;

/// <summary>Original plan in metres, with the tri-oval facing down the page.
/// The 2020 DIS media guide sets the 1,000 ft ends and 40 ft pavement.
/// The infield, aprons, pit stationing and chicane radii are approximations.</summary>
public static class Daytona
{
    public const string Id="daytona", Venue="Daytona International Speedway";
    internal const uint Yellow=0xffce22, Blue=0x1363ba;
    public static Circuit[] All()=>[Route(false,false),Route(true,false),Route(true,true)];

    static Circuit Route(bool road,bool nascar)
    {
        const float radius=304.8f;
        static Knot Bank(float x,float y,float r,float bank=-31)=>new(x,y,r,KerbMode.None,Banking:bank);
        static Knot Turn(float x,float y,float r,float width=12.192f)=>new(x,y,r){ Width=width };
        var c=new Circuit
        {
            Name=!road?"Daytona Speedway":nascar?"Daytona NASCAR Road 2021":"Daytona Sports Car",
            Speedway=!road?SpeedwayRoute.DaytonaOval:nascar?SpeedwayRoute.DaytonaNascar2021:SpeedwayRoute.DaytonaSportsCar,
            VenueId=Id,VenueName=Venue,Closed=true,Width=12.192f,PitSide=-1,PitSegment=0,
            StartDistance=0,Flag=CircuitFlag.Chequer,VenuePaving=RoadFinish.Asphalt,
            KerbStripe=road && !nascar?Blue:Yellow,KerbBand=road && !nascar?Yellow:Circuit.DefaultBand,
            // A single editable watercourse represents the long basin of Lake Lloyd.
            Rivers=[[new(-430,-224,84),new(-338,-228,119),new(-120,-226,120),
                new(170,-228,120),new(350,-230,111),new(410,-249,70)]],
            Points=[Bank(0,440.8f,550,-18)]
        };
        if(road)
        {
            // Leave the tri-oval for the flat first turn and the dogleg into
            // the broad International Horseshoe. The shorter bike link is absent.
            c.Points.AddRange([
                Turn(321,311,57,14),Turn(410,197,54,15),Turn(337,156,90,13.5f),
                Turn(248,140,75),Turn(201,105,66),Turn(-57,105,44,15),
                Turn(-61,42,44,15),Turn(15,18,202,13.5f),
                // Kink, West Horseshoe, then the left back up to Speedway 1.
                Turn(405,18,103),Turn(596,-154,53,14.5f),Turn(682,-154,49,14.5f),
                Turn(654,-77,73),Turn(415,154,33,14),Turn(520,228,92,15),
                Bank(814.8f,139,radius)
            ]);
        }
        else c.Points.Add(Bank(814.8f,111.59f,radius));
        c.Points.Add(Bank(814.8f,-398.8f,radius));
        if(road)
        {
            // Brake away from the back straight into the Le Mans chicane.
            c.Points.AddRange([Turn(-130,-398.8f,52),Turn(-176,-351,38,10.8f),
                Turn(-251,-351,42,10.8f),Turn(-302,-391,59),Turn(-381,-398.8f,210)]);
        }
        else c.Points.Add(Bank(0,-398.8f,0,-2));
        c.Points.Add(Bank(-814.8f,-398.8f,radius));
        c.Points.Add(Bank(-814.8f,111.59f,radius));
        if(nascar)
        {
            // Only the 2021 stock-car route turns off the front chute.
            c.Points.AddRange([Turn(-495,240.8f,52),Turn(-412,245,21,11),
                Turn(-388,284,25,11)]);
        }
        // A common pit lane spans sample zero. Measure its anchors on the
        // fitted route rather than the published lap length.
        c.PitEntryDistance=Geometry.Build(c).Length-245;
        c.PitExitDistance=253;
        return c;
    }
}
