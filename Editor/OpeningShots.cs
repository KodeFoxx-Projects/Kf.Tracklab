namespace TrackLab;

public partial class Studio
{
    enum FilmCamera { Blueprint, Livery, LowFront, FlyBy, Chase, Truck, CornerEdit, Overhead, Braking, Approach, TracksidePass, Kerb, Contact, TitleBoom }

    // Positive lane offsets move right, positive leads move ahead of the camera car.
    readonly record struct FilmCar(CarClass Class, int Variant, int Pattern, float Lane,
        float Lead = 0, float ExtraSpeed = 0);

    // Section is the zero-based control point, or null for the start line.
    // Times are seconds, distances are metres and speeds are metres per second.
    sealed record FilmShot(float At, float Wipe, string Circuit, int? Section, float Offset,
        float Speed, FilmCamera Camera, string Heading, string Caption, params FilmCar[] Cars)
    {
        public float BoomLeadIn { get; init; }
        public float Rain { get; init; }
    }

    // The first car in each driving shot anchors the camera. Keep the final title
    // shot and menu reveal in sync with the downbeats in tools/intro.mjs.
    static readonly FilmShot[] OpeningShots =
    {
        new(0, 0, "Ardenne Park", 2, 0, 0, FilmCamera.Blueprint,
            "01     /     CIRCUIT DESIGNER", "SHAPE THE TRACK"),

        // Switch between the same GT's three garage paints on the bass accents.
        new(2.20f, .38f, "Ardenne Park", null, -115, 18, FilmCamera.Livery,
            "02     /     LIVERY STUDIO", "MAKE IT YOURS",
            new FilmCar(CarClass.GT, 1, 0, 0),
            new FilmCar(CarClass.GT, 1, 3, 0),
            new FilmCar(CarClass.GT, 1, 2, 0)),

        new(4.45f, .30f, "Ardenne Park", null, -102, 64, FilmCamera.LowFront,
            "03     /     FORMULA", "ON THE GRID",
            new FilmCar(CarClass.Formula, 1, 2, -1.65f),
            new FilmCar(CarClass.Formula, 2, 1, 1.85f, -9, 4.8f)),

        // Continue both trajectories through a cut to the faster car's front wheel.
        new(5.80f, 0, "Ardenne Park", null, -18.12f, 68.8f, FilmCamera.FlyBy,
            "", "",
            new FilmCar(CarClass.Formula, 2, 1, 1.85f),
            new FilmCar(CarClass.Formula, 1, 2, -1.65f, 2.52f, -4.8f)),

        new(6.50f, .24f, "Ardenne Park", 1, -43, 37, FilmCamera.Chase,
            "04     /     GT", "CHASE THE APEX",
            new FilmCar(CarClass.GT, 2, 5, -1.65f),
            new FilmCar(CarClass.GT, 0, 1, 1.85f, 1, 2.7f)),

        new(7.67f, 0, "Ardenne Park", 1, -3, 31, FilmCamera.Truck,
            "05     /     TRUCK", "FULL TORQUE",
            new FilmCar(CarClass.Truck, 1, 0, -1.65f)),

        // Cut back to the editor, then fly down onto the bend we just shaped.
        new(8.39f, .26f, "Ardenne Park", 4, 0, 0, FilmCamera.CornerEdit, "", ""),

        new(10.39f, .22f, "Ardenne Park", 4, -28, 46, FilmCamera.Overhead, "", "",
            new FilmCar(CarClass.Formula, 2, 1, 1.65f),
            new FilmCar(CarClass.Formula, 1, 2, -1.65f, -5, 2.4f),
            new FilmCar(CarClass.Formula, 0, 3, 1.25f, -16, 2.3f)),

        // Match the midpoint of the aerial phrase with a wheel-level cut.
        new(11.195f, 0, "Ardenne Park", 1, -56, 76, FilmCamera.Braking, "", "",
            new FilmCar(CarClass.Formula, 0, 0, 1.8f)),

        // The two parts of the wet pass share the same camera path. Offsets
        // are relative to the gantry so both cars cross beneath its lights.
        new(12f, 0, "Ardenne Park", null, -196.5f, 75, FilmCamera.Approach, "", "",
            new FilmCar(CarClass.Formula, 2, 1, 1.65f),
            new FilmCar(CarClass.Formula, 1, 2, -1.65f, -6.2f, 1.6f)) { Rain=.82f },

        new(13.54f, 0, "Ardenne Park", null, -81, 75, FilmCamera.TracksidePass, "", "",
            new FilmCar(CarClass.Formula, 2, 1, 1.65f),
            new FilmCar(CarClass.Formula, 1, 2, -1.65f, -3.736f, 1.6f)) { Rain=.82f },

        new(14.72f, 0, "Ardenne Park", 1, 0, 34, FilmCamera.Kerb, "", "",
            new FilmCar(CarClass.GT, 1, 9, 0)) { Rain=.88f },

        new(17.12f, .17f, "Ardenne Park", 1, 0, 0, FilmCamera.Contact, "", "",
            new FilmCar(CarClass.Formula, 0, 0, 0)),

        new(19.99f, .33f, "Ardenne Park", 1, 19.32f, 31, FilmCamera.TitleBoom,
            "TRACKLAB", StudioCredit,
            new FilmCar(CarClass.Truck, 1, 0, -1.65f)) { BoomLeadIn = 1.75f }
    };
    const float Reveal = 22.10f;
}
