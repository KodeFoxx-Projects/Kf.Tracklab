#include "RaceDynamics.h"

namespace TrackLab
{
FRaceSpec FRaceSpec::For(ERaceModel Model)
{
    switch (Model)
    {
    case ERaceModel::Ironvale:
        return {5300., 3.16, 1.20, 0., 3.70, 2.016, .50, .585, .94, .94, .082,
                810000., 24000., 46., 0., 650., 2600., 0., 10};
    case ERaceModel::FunCup:
        return {740., 1.925, .87, 0., 2.41, 1.4616, .288, .46, .43, 1.17, .058,
                97000., 4600., 53., 703., 1000., 6800., 0., 5};
    case ERaceModel::Vela:
        return {798., 2.63, 1., 0., 3.45, 1.68, .36, .455, .30, 1.81, .024,
                745000., 13500., 96., 49476., 3500., 15000., 0., 8};
    case ERaceModel::Ridgeback:
        return {5440., 2.85, 1.90, 0., 3.80, 2.71, .84, .50, 1.18, .92, .26,
                1118500., 56500., 40., 0., 1100., 7800., .5, 2};
    case ERaceModel::Clio:
        return {1120., 2.03, .90, .0945, 2.579, 1.512, .309, .625, .445, 1.26, .055,
                149000., 7500., 62., 728., 950., 6800., 1., 5};
    case ERaceModel::M2:
        return {1550., 2.23, .927, -.0385, 2.693, 1.55736, .325, .516, .495, 1.36, .05,
                268000., 11000., 69.5, 4185., 950., 7100., 0., 7};
    case ERaceModel::Apex:
        return {1360., 2.35, 1.125, 0., 2.94, 1.932, .445, .46, .74, 1.08, .19,
                447400., 10300., 58., 0., 1100., 7500., 0., 3};
    default:
        return {};
    }
}

double FRaceWheel::TreadFactor() const
{
    const double Rubber = std::clamp(1. - .0032 * std::abs(TemperatureC - 89.) - .19 * Wear, .58, 1.);
    return Rubber * (1. - .13 * Pickup.Total() - .08 * LockDamage);
}

double FRaceWheel::WaterFactor() const
{
    const double Water = std::clamp(Wetness,0.,1.);
    return 1. - Water * (.62 - .10 * Water);
}

namespace RacePhysics
{
constexpr double Gravity = 9.80665;
constexpr double H = FRaceDynamics::StepSeconds;

struct V2
{
    double X, Y;
    V2 operator+(V2 B) const { return {X + B.X, Y + B.Y}; }
    V2 operator-(V2 B) const { return {X - B.X, Y - B.Y}; }
    V2 operator*(double Scale) const { return {X * Scale, Y * Scale}; }
    V2 Right() const { return {-Y, X}; }
    double Dot(V2 B) const { return X * B.X + Y * B.Y; }
    double Cross(V2 B) const { return X * B.Y - Y * B.X; }
    double Length() const { return std::hypot(X, Y); }
};

static V2 Axis(double Angle) { return {std::cos(Angle), std::sin(Angle)}; }
static double Approach(double From, double To, double Delta)
{
    return From + std::clamp(To - From, -Delta, Delta);
}

struct SurfaceResponse
{
    double Grip, DragMps2;
    EPickupSurface Pickup;
};

static SurfaceResponse SurfaceFor(ERaceSurface Surface)
{
    switch (Surface)
    {
    case ERaceSurface::Kerb:   return {.74, .80, EPickupSurface::Pavement};
    case ERaceSurface::Grass:  return {.38, 2.4, EPickupSurface::Grass};
    case ERaceSurface::Dirt:   return {.57, .78, EPickupSurface::Dirt};
    case ERaceSurface::Gravel: return {.44, 4.7, EPickupSurface::Gravel};
    default:                   return {1., .16, EPickupSurface::Pavement};
    }
}

static void WorkTyre(FRaceWheel& W, EPickupSurface Surface, double Distance, double Water,
                     double StaticN, bool bLocked)
{
    // Slip work divided by static normal load is an equivalent sliding distance.
    // The heat and abrasion coefficients are game tuning, not measured compounds.
    const double ScrubM = W.SlipWorkJ / StaticN;
    const double Cooling = (W.TemperatureC - 26.) * (.009 * H + .00035 * Water * Distance);
    W.TemperatureC = std::clamp(W.TemperatureC + .014 * Distance + .22 * ScrubM - Cooling, 0., 220.);
    const double Weight = std::clamp(W.LoadN / StaticN, 0., 2.);
    W.Wear = (std::min)(1., W.Wear + .000003 * Distance * (.55 + .45 * Weight) + .000035 * ScrubM);
    if (bLocked)
    {
        W.FlatSpotRad = std::remainder(W.SpinRad, 6.283185307179586);
        W.LockDamage = (std::min)(1., W.LockDamage + Distance * .00075 * Weight * (1. - .65 * Water));
    }
    W.Pickup.Step(Surface, static_cast<float>(Distance), static_cast<float>(Water), W.LoadN > 0.);
}

struct Box
{
    V2 Centre, Forward;
    double Length, Width; // half extents

    double Radius(V2 N) const
    {
        return Length * std::abs(Forward.Dot(N)) + Width * std::abs(Forward.Cross(N));
    }

    // Tangential interval on the support feature. A face spans a range, a corner is a point.
    void Feature(V2 Toward, V2 Tangent, double& Low, double& High) const
    {
        double Mid = Centre.Dot(Tangent), Extent = 0.;
        for (V2 Edge : {Forward * Length, Forward.Right() * Width})
        {
            const double D = Edge.Dot(Toward);
            if (std::abs(D) < 1.e-7) Extent += std::abs(Edge.Dot(Tangent));
            else Mid += D > 0. ? Edge.Dot(Tangent) : -Edge.Dot(Tangent);
        }
        Low = Mid - Extent;
        High = Mid + Extent;
    }
};

struct Contact
{
    double Time = 0., Depth = 0.;
    V2 Point{}, Normal{};
    int Id = 0;
};

// Conservative advancement. On each separating axis the support point can close
// at most at the projected centre speed plus the fastest rotating corner's speed.
static bool Sweep(const FRaceSpec& S, V2 Start, V2 Velocity, double Yaw, double Spin,
                  const FRaceBarrier& Wall, Contact& Hit, V2 OtherVelocity = {}, double OtherSpin = 0.,
                  double OtherOffset = 0.)
{
    if (Wall.HalfLength <= 0. || Wall.HalfWidth <= 0.) return false;
    const V2 Centre{Wall.X, Wall.Y};
    const double Reach = std::hypot(S.HalfLength + std::abs(S.CentreOffsetM), S.HalfWidth);
    const V2 Gap = Start - Centre;
    const V2 Relative = Velocity - OtherVelocity;
    const double OtherReach = std::hypot(Wall.HalfWidth, Wall.HalfLength + std::abs(OtherOffset));
    const double Radius = Reach + OtherReach + Relative.Length() * Hit.Time;
    if (Gap.Dot(Gap) > Radius * Radius) return false;

    double Time = 0.;
    for (int Iter = 0; Iter < 32; ++Iter)
    {
        const V2 F = Axis(Yaw + Time * Spin);
        const Box Body{Start + Velocity * Time + F * S.CentreOffsetM, F, S.HalfLength, S.HalfWidth};
        const V2 G = Axis(Wall.YawRad + Time * OtherSpin);
        const Box Obstacle{Centre + OtherVelocity*Time + G*OtherOffset, G, Wall.HalfLength, Wall.HalfWidth};
        const V2 Delta = Body.Centre - Obstacle.Centre;
        double Separation = -1.e30;
        V2 N{};
        for (V2 A : {F, F.Right(), Obstacle.Forward, Obstacle.Forward.Right()})
        {
            const double D = Delta.Dot(A);
            const double Distance = std::abs(D) - Body.Radius(A) - Obstacle.Radius(A);
            if (Distance > Separation)
            {
                Separation = Distance;
                N = A * (D < 0. ? -1. : 1.);
            }
        }
        if (Separation <= 1.e-6)
        {
            // End caps at a continuous rail joint are internal. Use the exposed
            // side plane to avoid treating a grazing slide as a head-on impact.
            if (Wall.bJoined && std::abs(N.Dot(G)) > .70710678118)
            {
                const double Across = Delta.Dot(G.Right());
                N = G.Right() * (Across < 0. ? -1. : 1.);
                Separation = std::abs(Across) - Body.Radius(N) - Wall.HalfWidth;
            }
            const V2 T = N.Right();
            double A0, A1, B0, B1;
            Body.Feature(N * -1., T, A0, A1);
            Obstacle.Feature(N, T, B0, B1);
            const double Along = .5 * ((std::max)(A0, B0) + (std::min)(A1, B1));
            const double Face = Body.Centre.Dot(N) - Body.Radius(N);
            Hit = {Time, (std::max)(-Separation, 0.), N * Face + T * Along, N, Wall.Id};
            return true;
        }
        const double ClosingBound = std::abs(Spin)*Reach + std::abs(OtherSpin)*OtherReach - N.Dot(Relative);
        if (ClosingBound <= 0.) return false;
        Time += Separation / ClosingBound;
        if (Time > Hit.Time) return false;
    }
    return false;
}

static void Damage(FRaceDynamics& Car, FRaceImpact Hit, double Side, double Front, V2 Launch, double Spin)
{
    const FRaceSpec& S = Car.Spec;
    FRaceWheel& W = Car.Wheels[Hit.Corner];
    const double Scale = S.MassKg / 1320.;
    const double Force = Hit.ImpulseNs / .105;
    Hit.PeakLoadN = Force;
    const FCrashZoneSpec Rail{40000. * Scale, 120000. * Scale, .30, 2000. * Scale};
    const FCrashZoneSpec Bracket{14000. * Scale, 40000. * Scale, .12, 400. * Scale};
    // Two parallel attachments get distinct shares of the lost work. The rest
    // remains with the barrier, friction and unmodelled internal deformation.
    const auto A = W.Zone.Apply(Rail, .55 * Hit.LostJ, .76 * Force);
    const auto B = W.PanelMount.Apply(Bracket, .10 * Hit.LostJ, .24 * Force);
    Hit.AbsorbedJ = A.AbsorbedJ + B.AbsorbedJ;
    Hit.CrushM = W.Zone.CrushM;
    const double Local = Force / Scale;
    const double Lateral = std::abs(Side);
    const double End = std::abs(Front);
    const bool bHadLamp = W.Parts.Lamp != ELampStage::Detached;
    const bool bHadGrille = W.Parts.Grille != EGrilleStage::Detached;
    const double SuspensionN = Local * (.04 + .21 * Lateral);
    // Report already splits a centred strike across the two rails. The
    // transverse carrier still loads each lamp as its rail collapses. Keep
    // the direct corner load and the crush path separate to avoid counting
    // the same impulse twice. The transfer saturates at full intrusion.
    const double Intrusion = std::clamp(W.Zone.CrushM / Rail.StrokeM, 0., 1.);
    const double LampN = Local * .066 * End * (std::max)(Lateral, Intrusion);
    Hit.bPanelReleased = W.Parts.Apply({
        LampN, SuspensionN,
        Front > 0. ? Local * End * (.24 - .10 * Lateral) : 0.,
        0., A.bSeparatedNow, B.bSeparatedNow});
    Hit.bLampReleased = bHadLamp && W.Parts.Lamp == ELampStage::Detached;
    Hit.bGrilleReleased = bHadGrille && W.Parts.Grille == EGrilleStage::Detached;
    if (Hit.Corner<2 && W.Parts.Panel==EPanelStage::Hanging)
    {
        const V2 F = Axis(Car.YawRad);
        const V2 DeltaV = V2{Hit.NormalX,Hit.NormalY}*(Hit.ImpulseNs/S.MassKg);
        Hit.HingeJ = Car.FrontPanels[Hit.Corner].Strike(W.Parts,Hit.Corner==1,
            DeltaV.Dot(F),DeltaV.Dot(F.Right()),Hit.LostJ-Hit.AbsorbedJ);
    }
    if (W.Parts.Suspension != ESuspensionStage::Intact)
    {
        const double Severity = std::clamp((SuspensionN - 18000.) / 34000., 0., 1.);
        const double Sign = Hit.Corner % 2 ? 1. : -1.;
        const double OldToe = W.ToeRad;
        W.ToeRad = Sign * (std::max)(std::abs(W.ToeRad), .015 + .15 * Severity);
        W.SteerRad += W.ToeRad - OldToe;
        W.CamberRad = -Sign * (std::max)(std::abs(W.CamberRad), .025 + .18 * Severity);
        W.DriveScale = (std::min)(W.DriveScale, 1. - .65 * Severity);
    }
    if (!W.bWheelReleased && W.Parts.Suspension == ESuspensionStage::Broken && SuspensionN >= 69000.)
    {
        W.bWheelReleased = Hit.bWheelReleased = true;
        W.DriveScale = W.LoadN = W.GripN = W.LongitudinalN = W.LateralN = 0.;
        W.DriveN = W.BrakeN = W.HubDragN = 0.;
        W.PeakSlip = {};
    }

    // Give loose parts the velocity of their attachment with a small outward kick.
    const double Kick = (std::min)(Hit.ClosingMps * .14, 4.);
    const V2 Out = Axis(Car.YawRad).Right() * (Hit.Corner % 2 ? 1. : -1.);
    const V2 Throw = Launch + Out * Kick;
    Hit.VelocityX = Throw.X;
    Hit.VelocityY = Throw.Y;
    Hit.VelocityZ = .82 * Kick;
    Hit.AngularX = Out.Y * Kick;
    Hit.AngularY = -Out.X * Kick;
    Hit.AngularZ = Spin + (Hit.Corner % 2 ? 1. : -1.) * Kick;
    Hit.AttachmentYawRate = .45 * Spin + .55 * Car.YawRate;
    Car.Impacts.push_back(Hit);
}

static double YawInertia(const FRaceSpec& S)
{
    return S.MassKg * (.223 * S.Wheelbase * S.Wheelbase + .12 * S.TrackWidth * S.TrackWidth);
}

// A null second body represents an immovable barrier. Use the same impulse,
// loss accounting and per-corner damage paths for static and moving contacts.
struct BodyState
{
    FRaceDynamics* Car;
    V2 Position{}, Velocity{};
    double InvMass = 0., InvInertia = 0.;

    explicit BodyState(FRaceDynamics* Source) : Car(Source)
    {
        if (!Car) return;
        Position = {Car->X, Car->Y};
        const V2 F = Axis(Car->YawRad);
        Velocity = F * Car->ForwardMps + F.Right() * Car->RightMps;
        InvMass = 1. / Car->Spec.MassKg;
        InvInertia = 1. / YawInertia(Car->Spec);
    }

    void Advance(double Seconds)
    {
        if (!Car) return;
        Position = Position + Velocity * Seconds;
        Car->DistanceM += Velocity.Length() * Seconds;
        Car->YawRad += Car->YawRate * Seconds;
    }

    void Commit() const
    {
        if (!Car) return;
        const V2 F = Axis(Car->YawRad);
        Car->X = Position.X;
        Car->Y = Position.Y;
        Car->ForwardMps = Velocity.Dot(F);
        Car->RightMps = Velocity.Dot(F.Right());
        Car->SpeedMps = Velocity.Length();
    }

    V2 At(V2 Arm) const { return Car ? Velocity + Arm.Right()*Car->YawRate : V2{}; }
    void Push(V2 Arm, V2 Impulse)
    {
        if (!Car) return;
        Velocity = Velocity + Impulse * InvMass;
        Car->YawRate += Arm.Cross(Impulse) * InvInertia;
    }
};

static void Report(const BodyState& Body, const Contact& Hit, V2 Before, double OldSpin,
                   double Closing, double Impulse, double Lost, bool bVehicle)
{
    FRaceDynamics& Car = *Body.Car;
    const V2 Arm = Hit.Point - Body.Position;
    const V2 F = Axis(Car.YawRad);
    const double Side = std::clamp(Arm.Dot(F.Right()) / Car.Spec.HalfWidth, -1., 1.);
    const double Front = std::clamp((Arm.Dot(F) - Car.Spec.CentreOffsetM) / Car.Spec.HalfLength, -1., 1.);
    const V2 Launch = Before * .45 + Body.At(Arm) * .55;
    const double RightShare = std::clamp(.5 + Side, 0., 1.);
    for (int SideIndex = 0; SideIndex < 2; ++SideIndex)
    {
        const double Share = SideIndex ? RightShare : 1. - RightShare;
        if (Share <= 0.) continue;
        FRaceImpact Event;
        Event.BarrierId = Hit.Id;
        Event.bVehicle = bVehicle;
        Event.Corner = (Front < 0. ? 2 : 0) + SideIndex;
        Event.X = Hit.Point.X;
        Event.Y = Hit.Point.Y;
        Event.NormalX = Hit.Normal.X;
        Event.NormalY = Hit.Normal.Y;
        Event.ClosingMps = Closing;
        Event.ImpulseNs = Impulse * Share;
        Event.LostJ = Lost * Share;
        Damage(Car, Event, Side, Front, Launch, OldSpin);
    }
}

static void Resolve(BodyState& A, BodyState& B, Contact Hit)
{
    const V2 RA = Hit.Point - A.Position, RB = Hit.Point - B.Position;
    const V2 N = Hit.Normal, T = N.Right();
    const V2 VA = A.At(RA), VB = B.At(RB);
    const double Closing = -(VA-VB).Dot(N);
    if (Closing <= 0.) return;

    // Solve the 2x2 inverse effective mass of the pair at the contact.
    const double AN = RA.Cross(N), AT = RA.Cross(T), BN = RB.Cross(N), BT = RB.Cross(T);
    const double M = A.InvMass + B.InvMass;
    const double Kn = M + AN*AN*A.InvInertia + BN*BN*B.InvInertia;
    const double Kt = M + AT*AT*A.InvInertia + BT*BT*B.InvInertia;
    const double Knt = AN*AT*A.InvInertia + BN*BT*B.InvInertia;
    const double Target = Closing * (Closing > 1. ? 1.14 : 1.);
    const double Slip = (VA-VB).Dot(T);
    const double Jn = Target / Kn;
    // Restrict tangential impulse against both the incident normal impulse and
    // the corrected value when friction unloads the contact.
    const double Stick = (-Slip - Knt * Jn) / (Kt - Knt * Knt / Kn);
    const double Limit = .32 * Jn / (1. + .32 * (std::max)(0., Stick < 0. ? -Knt / Kn : Knt / Kn));
    const double Jt = std::clamp(Stick, -Limit, Limit);
    const double Impulse = (Target - Knt * Jt) / Kn;
    const V2 Push = N * Impulse + T * Jt;
    const double SpinA = A.Car->YawRate, SpinB = B.Car ? B.Car->YawRate : 0.;
    A.Push(RA, Push);
    B.Push(RB, Push * -1.);
    // Friction can do audible work below the damage threshold. Report the
    // strongest sliding contact per side without generating another impact.
    if (std::abs(Slip) > (std::max)(1., 1.6 * Closing))
    {
        const double After = (A.At(RA)-B.At(RB)).Dot(T);
        const double Power = -.5 * Jt * (Slip + After) / H;
        auto Record = [&](BodyState& Body, V2 Arm)
        {
            double& Peak = Body.Car->ScrapeW[Arm.Dot(Axis(Body.Car->YawRad).Right()) > 0. ? 1 : 0];
            Peak = (std::max)(Peak, Power);
        };
        Record(A, RA);
        if (B.Car) Record(B, RB);
    }
    if (Closing < 1.6) return;

    // One energy budget from relative velocity at the contact, including spin.
    // Approximate crush compliance as inverse mass and divide that budget once.
    const V2 Mean = (VA-VB + A.At(RA)-B.At(RB)) * .5;
    const double Lost = (std::max)(0., -Push.Dot(Mean));
    Report(A, Hit, VA, SpinA, Closing, Impulse, Lost * (A.InvMass / M), B.Car != nullptr);
    if (B.Car)
    {
        Hit.Normal = N * -1.;
        Report(B, Hit, VB, SpinB, Closing, Impulse, Lost * (B.InvMass / M), true);
    }
}

static void Move(FRaceDynamics& Car, FRaceWalls WallsA, FRaceDynamics* Other = nullptr, FRaceWalls WallsB = {})
{
    BodyState A(&Car), B(Other), Fixed(nullptr);
    double Remaining = H;
    for (int Pass = 0; Pass < 6 && Remaining > 0.; ++Pass)
    {
        Contact Hit;
        Hit.Time = Remaining;
        // Every sweep narrows the same time interval. Both bodies advance by
        // that interval exactly once, including a shove into a rail.
        BodyState* Striker = nullptr;
        BodyState* Target = &B;
        if (Other)
        {
            const FRaceSpec& S = Other->Spec;
            const FRaceBarrier BoxB{-1, B.Position.X, B.Position.Y, S.HalfLength, S.HalfWidth, Other->YawRad};
            if (Sweep(Car.Spec, A.Position, A.Velocity, Car.YawRad, Car.YawRate, BoxB, Hit,
                      B.Velocity, Other->YawRate, S.CentreOffsetM)) Striker = &A;
        }
        auto CheckWalls = [&](BodyState& Body, FRaceWalls Walls)
        {
            if (!Walls.Data) return;
            const auto& Vehicle = *Body.Car;
            for (int Index = 0; Index < Walls.Count; ++Index)
            {
                if (!Sweep(Vehicle.Spec,Body.Position,Body.Velocity,Vehicle.YawRad,Vehicle.YawRate,Walls.Data[Index],Hit))
                    continue;
                Striker = &Body;
                Target = &Fixed;
            }
        };
        CheckWalls(A,WallsA);
        if (Other) CheckWalls(B,WallsB);
        A.Advance(Hit.Time);
        B.Advance(Hit.Time);
        if (!Striker) break;
        Resolve(*Striker, *Target, Hit);
        const V2 Correction = Hit.Normal * ((Hit.Depth + .0001) / (Striker->InvMass + Target->InvMass));
        Striker->Position = Striker->Position + Correction * Striker->InvMass;
        Target->Position = Target->Position - Correction * Target->InvMass;
        Remaining -= Hit.Time;
    }
    A.Commit();
    B.Commit();
}
}

void FRaceDynamics::Reset(ERaceModel Model, double StartX, double StartY, double HeadingRad)
{
    *this = {};
    Spec = FRaceSpec::For(Model);
    X = StartX;
    Y = StartY;
    YawRad = HeadingRad;
    EngineRpm = Spec.IdleRpm;
    for (int I = 0; I < 4; ++I)
    {
        Wheels[I].LoadN = Spec.MassKg * RacePhysics::Gravity * .5 * (I < 2 ? Spec.FrontShare : 1. - Spec.FrontShare);
    }
}

void FRaceDynamics::SetSpeed(double Mps)
{
    ForwardMps = Mps;
    SpeedMps = std::abs(Mps);
    RightMps = YawRate = 0.;
    for (auto& W : Wheels) W.RimMps = Mps;
}

void FRaceDynamics::Repair()
{
    for (auto& Panel : FrontPanels) Panel.Reset();
    for (auto& W : Wheels)
    {
        W.Zone = {};
        W.PanelMount = {};
        W.Parts = {};
        W.SteerRad -= W.ToeRad;
        W.ToeRad = W.CamberRad = 0.;
        W.HubDragN = 0.;
        W.PeakSlip = {};
        if (W.bWheelReleased) W.RimMps = ForwardMps;
        W.bWheelReleased = false;
        W.DriveScale = 1.;
    }
}

void FRaceDynamics::BeginFrame()
{
    Impacts.clear();
    ScrapeW = {};
    for (auto& W : Wheels) W.PeakSlip = {};
}

void FRaceDynamics::Advance(double FrameSeconds, const FRaceInput& Input, const FRaceBarrier* Barriers, int Count)
{
    BeginFrame();
    if (!std::isfinite(FrameSeconds) || FrameSeconds <= 0.) return;
    PendingSeconds += (std::min)(.25, FrameSeconds);
    while (PendingSeconds + 1.e-12 >= StepSeconds)
    {
        IntegrateForces(Input);
        RacePhysics::Move(*this, {Barriers, Count});
        PendingSeconds -= StepSeconds;
    }
}

void FRaceDynamics::AdvancePair(double FrameSeconds, FRaceDynamics& A, const FRaceInput& InputA,
                                FRaceDynamics& B, const FRaceInput& InputB, FRaceWalls WallsA, FRaceWalls WallsB)
{
    A.BeginFrame();
    B.BeginFrame();
    if (&A == &B || !std::isfinite(FrameSeconds) || FrameSeconds <= 0.) return;
    A.PendingSeconds += (std::min)(.25, FrameSeconds);
    while (A.PendingSeconds + 1.e-12 >= StepSeconds)
    {
        A.IntegrateForces(InputA);
        B.IntegrateForces(InputB);
        RacePhysics::Move(A, WallsA, &B, WallsB);
        A.PendingSeconds -= StepSeconds;
    }
    B.PendingSeconds = A.PendingSeconds;
}

double FRaceDynamics::SteeringLimitRad() const
{
    const double Speed2 = ForwardMps * ForwardMps;
    const double Aero = Spec.AeroAtTopN * Speed2 / (Spec.TopMps * Spec.TopMps);
    const double Budget = Spec.Wheelbase * Spec.Grip * (RacePhysics::Gravity + Aero / Spec.MassKg);
    return .51 / (1. + .45 * Speed2 / Budget);
}

void FRaceDynamics::IntegrateForces(const FRaceInput& Input)
{
    using namespace RacePhysics;
    for (int I=0; I<2; ++I)
        if (Wheels[I].Parts.Panel==EPanelStage::Hanging) FrontPanels[I].Step(H);
    const auto& S = Spec;
    const double Mass = S.MassKg;
    const double Inertia = YawInertia(S);
    const double Speed = std::abs(ForwardMps);
    double Grade = 0., CrossGrade = 0., MeanKerb = 0.;
    for (const auto& W : Wheels)
    {
        Grade += .25 * W.Grade;
        CrossGrade += .25 * W.CrossGrade;
        MeanKerb += .25 * W.KerbHeightM;
    }
    const double Weight = Mass * Gravity / std::sqrt(1. + Grade * Grade + CrossGrade * CrossGrade);
    const double Aero = S.AeroAtTopN * (Speed / S.TopMps) * (Speed / S.TopMps);
    const double Total = Weight + Aero;
    const double FrontLoad = std::clamp(Total * S.FrontShare - Mass * LongAccel * S.CGHeightM / S.Wheelbase,
                                       .08 * Total, .92 * Total);
    const double Transfer = std::clamp(Mass * LatAccel * S.CGHeightM / (S.TrackWidth * Total), -.46, .46);
    // Fade lock with speed and available lateral acceleration. A light pad input
    // should stay controllable at speed even in the high-centre-of-mass truck.
    const double Rack = SteeringLimitRad() * std::clamp(Input.Steer, -1., 1.);
    SteeringRad = Approach(SteeringRad, Rack, H * (std::min)(2.1, 15. * std::abs(Rack - SteeringRad)));
    const double Curve = std::tan(SteeringRad) / S.Wheelbase;
    const double Direction = Input.bReverse ? -1. : 1.;
    const double Throttle = std::clamp(Input.Throttle, 0., 1.);
    const double Brake = std::clamp(Input.Brake, 0., 1.);
    const double Limiter = Input.bReverse ? std::clamp((12. + ForwardMps) / 2., 0., 1.) : 1.;
    const double Drive = Throttle * Direction * Limiter * (std::min)(S.DriveN, S.PowerW / (std::max)(Speed, 1.));
    const double DragN = (S.PowerW / S.TopMps - .16 * Mass) / (S.TopMps * S.TopMps);
    V2 Force{-DragN * ForwardMps * Speed, 0.};
    double Torque = 0.;
    for (int I = 0; I < 4; ++I)
    {
        FRaceWheel& W = Wheels[I];
        const bool bFront = I < 2;
        const double Side = I % 2 ? 1. : -1.;
        const V2 Arm{(bFront ? 1. - S.FrontShare : -S.FrontShare) * S.Wheelbase, Side * .5 * S.TrackWidth};
        W.SteerRad = W.ToeRad + (bFront ? std::atan2(Curve * S.Wheelbase, 1. - Arm.Y * Curve) : 0.);
        const V2 WheelAxis = Axis(W.SteerRad);
        const V2 ContactSpeed{ForwardMps - Arm.Y * YawRate, RightMps + Arm.X * YawRate};
        const double Along = ContactSpeed.Dot(WheelAxis);
        const double Across = ContactSpeed.Dot(WheelAxis.Right());
        W.LoadN = W.bWheelReleased ? 0. : (bFront ? FrontLoad : Total - FrontLoad) * (.5 - Side * Transfer);
        const double StaticN = Weight * .5 * (bFront ? S.FrontShare : 1. - S.FrontShare);
        if (!W.bWheelReleased)
        {
            const double BumpN = .55 * Weight * .25 * (W.KerbHeightM - MeanKerb) / S.SagM;
            W.LoadN = (std::max)(0., W.LoadN + BumpN);
        }
        W.TravelM = std::clamp((W.LoadN / StaticN - 1.) * S.SagM, -S.SagM, 1.6 * S.SagM);
        if (W.bWheelReleased)
        {
            W.GripN = W.SlipRatio = W.SlipAngleRad = W.SlipWorkJ = W.LongitudinalN = W.LateralN = 0.;
            W.DriveN = W.BrakeN = W.HubDragN = 0.;
            continue;
        }

        // Regularise near zero. Limit combined traction and cornering at each patch.
        const double Reference = (std::max)(2., std::abs(Along));
        W.SlipAngleRad = std::atan2(Across, Reference);
        const double Alignment = std::clamp(1. - 1.5 * std::abs(W.CamberRad), .25, 1.);
        const auto Surface = SurfaceFor(W.Surface);
        const double Water = std::clamp(W.Wetness, 0., 1.);
        const double Slick = W.WaterFactor();
        const double GripN = W.LoadN * S.Grip * std::clamp(W.SurfaceGrip, 0., 2.) *
                             Surface.Grip * Slick * W.TreadFactor() * Alignment;
        W.GripN = GripN;
        const double SideRequest = -W.SlipAngleRad * W.LoadN * (bFront ? 12. : 13.);
        const double DriveShare = bFront ? S.FrontDriveShare : 1. - S.FrontDriveShare;
        const double WheelDrive = std::clamp(.5 * Drive * DriveShare * W.DriveScale, -.93 * GripN, .93 * GripN);
        const bool bLock = Input.bHandbrake && !bFront;
        W.DriveN = WheelDrive;
        W.BrakeN = bLock ? 3. * GripN : Brake * .95 * GripN;
        // A retained, collapsed corner can bind the rotor. Approximate axial
        // load from camber, friction coefficient .4 and rub radius .5R. Divide
        // torque by R for the rim solver. Only actual tread slip heats rubber.
        W.HubDragN = W.Parts.Suspension == ESuspensionStage::Broken ?
            .4 * .5 * W.LoadN * std::abs(std::sin(W.CamberRad)) : 0.;
        const double Braking = W.BrakeN + W.HubDragN;
        // Solve the wheel's longitudinal slip spring implicitly, then use delivered
        // tyre force to integrate rim speed. This remains stable on slow launches.
        const double WheelMass = .016 * Mass; // equivalent rotational inertia / radius²
        const double Stiffness = 12. * W.LoadN / Reference;
        const double K = H * Stiffness / WheelMass;
        const double Predicted = Approach((W.RimMps + H * WheelDrive / WheelMass + K * Along) / (1. + K),
                                          0., H * Braking / (WheelMass * (1. + K)));
        const double Request = Stiffness * (Predicted - Along);
        const double Demand = std::hypot(Request, SideRequest);
        const double Scale = Demand > GripN ? GripN / Demand : 1.;
        W.LongitudinalN = Request * Scale;
        W.LateralN = SideRequest * Scale;
        W.RimMps = Approach(W.RimMps + H * (WheelDrive - W.LongitudinalN) / WheelMass, 0., H * Braking / WheelMass);
        W.SpinRad += H * W.RimMps / S.WheelRadius;
        W.SlipRatio = (W.RimMps - Along) / Reference;
        W.SlipWorkJ = H * (std::abs(W.LongitudinalN * (W.RimMps - Along)) + std::abs(W.LateralN * Across));
        const double PatchSpeed = ContactSpeed.Length();
        const bool bLocked = (Brake > 0. || bLock || W.HubDragN > 0.) &&
                             std::abs(Along) > 2. && std::abs(W.RimMps) < .08 * std::abs(Along);
        if (W.SlipWorkJ > W.PeakSlip.WorkJ && W.LoadN >= 20. && PatchSpeed >= .6)
            W.PeakSlip = {W.SlipWorkJ,W.LoadN,PatchSpeed,W.SlipRatio,W.SlipAngleRad,bLocked};
        if (!bFixedConsumables)
        {
            WorkTyre(W, Surface.Pickup, PatchSpeed * H, Water, StaticN, bLocked);
        }
        const double Rolling = W.LoadN * (Surface.DragMps2 / Gravity + .50 * std::abs(W.ToeRad)) * std::tanh(Along * 3.);
        const V2 Local = WheelAxis * (W.LongitudinalN - Rolling) + WheelAxis.Right() * W.LateralN;
        Force = Force + Local;
        Torque += Arm.Cross(Local);
    }
    LongAccel += (Force.X / Mass - LongAccel) * .12;
    LatAccel += (Force.Y / Mass - LatAccel) * .12;
    // Grade contributes gravity, not a second load transfer from engine torque.
    Force = Force - V2{Grade, CrossGrade} * Weight;
    const double FL = Wheels[0].TravelM - Wheels[0].KerbHeightM, FR = Wheels[1].TravelM - Wheels[1].KerbHeightM;
    const double RL = Wheels[2].TravelM - Wheels[2].KerbHeightM, RR = Wheels[3].TravelM - Wheels[3].KerbHeightM;
    HeaveM = -.25 * (FL + FR + RL + RR);
    PitchRad = .5 * (RL + RR - FL - FR) / S.Wheelbase;
    RollRad = .5 * (FR + RR - FL - RL) / S.TrackWidth;

    ForwardMps += H * Force.X / Mass;
    RightMps += H * Force.Y / Mass;
    YawRate += H * Torque / Inertia;

    const double FrontSpin = .5 * std::abs(Wheels[0].RimMps + Wheels[1].RimMps);
    const double RearSpin = .5 * std::abs(Wheels[2].RimMps + Wheels[3].RimMps);
    const double RoadSpeed = (std::max)(Speed, S.FrontDriveShare*FrontSpin + (1.-S.FrontDriveShare)*RearSpin);
    const double TopFraction = RoadSpeed / S.TopMps;
    const double GearStep = std::pow(4., 1. / (S.GearCount - 1));
    if (Input.bReverse) Gear = -1;
    else
    {
        if (Gear < 1) Gear = 1;
        if (Gear < S.GearCount && TopFraction * std::pow(GearStep, S.GearCount - Gear) > .975) ++Gear;
        else if (Gear > 1 && TopFraction * std::pow(GearStep, S.GearCount - Gear + 1) < .84) --Gear;
    }
    const double Revs = Input.bReverse ? RoadSpeed / 12. : TopFraction * std::pow(GearStep, S.GearCount - Gear);
    EngineRpm = std::clamp(S.RedlineRpm * Revs, S.IdleRpm + .12 * Throttle * S.RedlineRpm, S.RedlineRpm);
}
}
