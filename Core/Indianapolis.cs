namespace TrackLab;

/// <summary>North-up, in plan metres. The Yard of Bricks is station zero
/// on every route. The infield is an approximation, not survey data.</summary>
public static class Indianapolis
{
    public const string Id="indianapolis",Venue="Indianapolis Motor Speedway";
    // INDYCAR dimensions. 1/4 mile of arc per corner, 1/8 mile per
    // short chute and 5/8 mile per straight. 9°12' is 9.2 decimal degrees.
    const float InfieldWidth=14.0208f, StraightWidth=15.24f; // 46 ft and 50 ft
    const float Radius=402.336f/(.5f*System.MathF.PI);
    const float X=Radius+100.584f,Y=Radius+502.92f,Stripe=200;
    public static Circuit[] All()=>[Oval(),Infield(SpeedwayRoute.IndyGrandPrix),Infield(SpeedwayRoute.IndyUsGp),
        Infield(SpeedwayRoute.IndySportsCar),Infield(SpeedwayRoute.IndyRunoffs)];

    static Circuit Course(SpeedwayRoute route,string name,float width,int side,params Knot[] knots)=>new()
    {
        Speedway=route,Name="Indianapolis "+name,VenueName=Venue,VenueId=Id,Flag=CircuitFlag.Chequer,
        Closed=true,Width=width,StartDistance=0,PitSegment=0,PitSide=side,
        Points=[..knots],VenuePaving=RoadFinish.Asphalt
    };

    static Circuit Oval()
    {
        static Knot End(float x,float y)=>new(x,y,Radius,KerbMode.None,Banking:-9.2f){ Width=18.288f };
        return Course(SpeedwayRoute.IndyOval,"Oval",StraightWidth,-1,new(-X,Stripe,0,KerbMode.None),
            End(-X,Y),End(X,Y),End(X,-Y),End(-X,-Y));
    }

    static Circuit Infield(SpeedwayRoute route)
    {
        bool bankedFinish=route is SpeedwayRoute.IndyUsGp or SpeedwayRoute.IndySportsCar;
        var c=Course(route,route switch {
            SpeedwayRoute.IndyGrandPrix=>"Grand Prix",
            SpeedwayRoute.IndyUsGp=>"US GP 2002–07",
            SpeedwayRoute.IndySportsCar=>"Sports Car 2008–13",
            _=>"Runoffs 2017 / 2021"
        },InfieldWidth,1,OnStraight(Stripe),OnStraight(-380),
            new(-X,-462,18),new(-253,-462,40),new(-256,-636,122),new(-62,-725,68));
        if(route==SpeedwayRoute.IndyGrandPrix)
        {
            // The fast cut through turns 5 and 6.
            c.Points.AddRange([new(-62,-500,28),new(-27,-476,28)]);
        }
        else
        {
            // The infield loop and its second right (6a), then Hulman.
            c.Points.AddRange([new(-62,-493,63),new(-303,-265,26),new(-27,-345,44)]);
        }
        if(route==SpeedwayRoute.IndyUsGp)
        {
            // Tight double hairpin before the southeastern sweeper.
            c.Points.AddRange([new(-27,340,56),new(177,254,22),new(78,388,24)]);
        }
        else
        {
            c.Points.AddRange([new(-27,307,route==SpeedwayRoute.IndyGrandPrix?17:66),
                new(127,307,45),new(156,386,44)]);
        }
        c.Points.AddRange([new(319,386,55),new(272,Y,172)]);
        if(bankedFinish)
            c.Points.Add(new(-X,Y,Radius,KerbMode.None,Banking:9.2f){Width=18.288f});
        else
            c.Points.AddRange([new(-68,Y,21),new(-68,580,22),new(-X,696,120)]);
        // Preserve the shared oval straight through the timing seam. Let the
        // width blend into the infield only near the two end turns.
        c.Points.Add(OnStraight(420));
        return c;

        static Knot OnStraight(float y)=>new(-X,y,0,KerbMode.None){Width=StraightWidth};
    }
}
