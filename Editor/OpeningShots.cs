namespace TrackLab;

public partial class Studio
{
    enum FilmCamera { Blueprint, Livery, LowFront, FlyBy, Chase, Truck, TitleBoom }

    // Positive lane offsets move right, positive leads move ahead of the camera car.
    readonly record struct FilmCar(CarClass Class, int Variant, int Pattern, float Lane,
        float Lead = 0, float ExtraSpeed = 0);

    // Section is the zero-based control point, or null for the start line.
    // Times are seconds, distances are metres and speeds are metres per second.
    sealed record FilmShot(float At, float Wipe, string Circuit, int? Section, float Offset,
        float Speed, FilmCamera Camera, string Heading, string Caption, params FilmCar[] Cars)
    {
        public float BoomLeadIn { get; init; }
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

        new(8.39f, .33f, "Ardenne Park", 1, 19.32f, 31, FilmCamera.TitleBoom,
            "TRACKLAB", "Created by Codex and Yves Schelpe · KodeFoxx",
            new FilmCar(CarClass.Truck, 1, 0, -1.65f)) { BoomLeadIn = 1.75f }
    };
    const float Reveal = 10.50f;
}
