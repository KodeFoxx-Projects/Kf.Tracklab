namespace TrackLab;

public partial class Studio
{
    enum FilmCamera
    {
        CornerEdit, Livery, Helmet, Banking, Underpass, Brands, Donington, Monster, Jump,
        Braking, Kyalami, PitService, Approach, TracksidePass, Kerb, Contact, TitleBoom
    }

    // Positive lane offsets move right, positive leads move ahead of the camera car.
    readonly record struct FilmCar(CarClass Class, int Variant, int Pattern, float Lane,
        float Lead = 0, float ExtraSpeed = 0);

    // Time zero is the first beat AFTER the 2.4 s studio signature. Section is
    // the zero-based control point, or null for the start line.
    sealed record FilmShot(float At, float Wipe, string Circuit, int? Section, float Offset,
        float Speed, FilmCamera Camera, string Heading, string Caption, params FilmCar[] Cars)
    {
        public float Rain { get; init; }
    }

    const float BankStart=5.18f, BridgeCut=7.31f, CupStart=8.21f, DoningtonStart=9.87f;
    const float MonsterStart=11.38f, JumpStart=12.90f;
    const float KyalamiStart=15.38f, FilmPitStart=16.92f;
    const float StormStart=18.92f, StormPan=21.94f, StormPass=22.26f;
    const float RainIn=20.05f, RainPeak=23.12f, Incident=25.52f, CockpitDuration=.62f;
    const float Reveal=30.50f;

    // Each high shot and its trackside cut share one uninterrupted pass.
    // Keep the film clock aligned to the score mastered by tools/intro.mjs.
    static readonly FilmShot[] OpeningShots =
    {
        new(0,0,"Briarfall Park",4,0,0,FilmCamera.CornerEdit,"",""),

        new(1.94f,.33f,"Briarfall Park",4,-15,24,FilmCamera.Livery,
            "02     /     M2 CS RACING","MAKE IT YOURS",
            new FilmCar(CarClass.M2CS,0,0,0),
            new FilmCar(CarClass.M2CS,0,5,0),
            new FilmCar(CarClass.M2CS,0,8,0)),

        new(3.68f,0,"Briarfall Park",null,-65,38,FilmCamera.Helmet,"","",
            new FilmCar(CarClass.Formula,1,2,-1.65f)),

        new(4.40f,0,"Briarfall Park",1,-56,76,FilmCamera.Braking,"","",
            new FilmCar(CarClass.Formula,0,0,1.8f)),

        // Match the hot right-front wheel on the climb onto the north bank,
        // then cut to the same car on the road beneath it at Serraglio.
        new(BankStart,0,"Monza 1955",9,-236,72,FilmCamera.Banking,
            "03     /     ITALY","MONZA 1955",
            new FilmCar(CarClass.Formula,0,0,1.8f)),

        new(BridgeCut,0,"Monza 1955",5,-54,72,FilmCamera.Underpass,"","",
            new FilmCar(CarClass.Formula,0,0,1.8f)),

        // A pass starts downhill at Paddock Hill and finishes through Craner.
        new(CupStart,.24f,BrandsHatch.Indy,4,-3,34,FilmCamera.Brands,
            "04     /     FUN CUP","BRANDS HATCH",
            new FilmCar(CarClass.FunCup,0,0,-1.32f),
            new FilmCar(CarClass.FunCup,0,5,1.32f,-2.8f,1.9f)),
        new(DoningtonStart,0,Donington.National,8,-35,38,FilmCamera.Donington,
            "05     /     FUN CUP","DONINGTON",
            new FilmCar(CarClass.FunCup,0,0,-1.32f),
            new FilmCar(CarClass.FunCup,0,5,1.32f,.35f,1.75f)),

        new(MonsterStart,.12f,FilmTruckVenue,null,0,5.6f,FilmCamera.Monster,"","",
            new FilmCar(CarClass.MonsterTruck,0,0,0)),
        new(JumpStart,0,FilmTruckVenue,null,0,38,FilmCamera.Jump,"","",
            new FilmCar(CarClass.StadiumTruck,0,0,0)),

        new(KyalamiStart,.22f,Kyalami.Venue,null,-96,54,FilmCamera.Kyalami,
            "06     /     SOUTH AFRICA","KYALAMI",
            new FilmCar(CarClass.Formula,0,1,1.35f),
            new FilmCar(CarClass.Formula,0,1,-1.25f,8,-6)),

        new(FilmPitStart,.13f,"Briarfall Park",null,0,0,FilmCamera.PitService,"","",
            new FilmCar(CarClass.Formula,0,1,1.65f)),

        // The same pass lasts 4.20 s through sunset, cloud and rain. Work
        // backwards from the gantry so both trajectories are continuous.
        new(StormStart,.19f,"Briarfall Park",null,-81-75*(StormPan-StormStart),75,FilmCamera.Approach,"","",
            new FilmCar(CarClass.Formula,2,1,1.65f),
            new FilmCar(CarClass.Formula,1,2,-1.65f,-3.736f-1.6f*(StormPan-StormStart),1.6f)),

        new(StormPan,0,"Briarfall Park",null,-81,75,FilmCamera.TracksidePass,"","",
            new FilmCar(CarClass.Formula,2,1,1.65f),
            new FilmCar(CarClass.Formula,1,2,-1.65f,-3.736f,1.6f)),

        new(RainPeak,0,"Briarfall Park",1,0,34,FilmCamera.Kerb,"","",
            new FilmCar(CarClass.GT,1,9,0)) { Rain=.88f },

        new(Incident,0,"Briarfall Park",1,0,0,FilmCamera.Contact,"","",
            new FilmCar(CarClass.Formula,0,0,0)) { Rain=.88f },

        new(28.39f,.31f,"Briarfall Park",1,0,0,FilmCamera.TitleBoom,
            "TRACKLAB",BuildInfo.Id.Split('-')[0]+"    /    "+StudioCredit,
            new FilmCar(CarClass.Formula,0,0,0)) { Rain=.88f },
    };
}
