#include "RaceDynamics.h"

namespace TrackLab
{
FRaceSpec FRaceSpec::For(ERaceModel Model)
{
    switch (Model)
    {
    case ERaceModel::Ironvale:
        return {5300., 3.16, 1.20, 0., 3.70, 2.016, .50, .585, .94, .94, .082,
                810000., 24000., 46., 0., 650., 2600., 0., 10, 2.1, .60, .135, 0.};
    case ERaceModel::FunCup:
        return {740., 1.925, .87, 0., 2.41, 1.4616, .288, .46, .43, 1.17, .058,
                97000., 4600., 53., 703., 1000., 6800., 0., 5, 2.65, .67, .085, .34};
    case ERaceModel::Vela:
        return {798., 2.63, 1., 0., 3.45, 1.68, .36, .455, .30, 1.81, .024,
                745000., 13500., 96., 49476., 3500., 15000., 0., 8, 5., .78, .035, 0.};
    case ERaceModel::Ridgeback:
        return {5440., 2.85, 1.90, 0., 3.80, 2.71, .84, .50, 1.18, .92, .26,
                1118500., 56500., 40., 0., 1100., 7800., .5, 2, 1.65, .73, .45, .85};
    case ERaceModel::Clio:
        return {1120., 2.03, .90, .0945, 2.579, 1.512, .309, .625, .445, 1.26, .055,
                149000., 7500., 62., 728., 950., 6800., 1., 5, 2.5, .66, .090, .46};
    case ERaceModel::M2:
        return {1550., 2.23, .927, -.0385, 2.693, 1.55736, .325, .516, .495, 1.36, .05,
                268000., 11000., 69.5, 4185., 950., 7100., 0., 7, 2.8, .68, .080, .16};
    case ERaceModel::Apex:
        return {1360., 2.35, 1.125, 0., 2.94, 1.932, .445, .46, .74, 1.08, .19,
                447400., 10300., 58., 0., 1100., 7500., 0., 3, 1.9, .69, .315, .72};
    default:
        return {};
    }
}

static bool StandardTruck(ERaceModel Model)
{
    return Model==ERaceModel::Ironvale || Model==ERaceModel::Ridgeback || Model==ERaceModel::Apex;
}

ERaceTyre FRaceDynamics::NextTyre(ERaceTyre Current) const
{
    using T=ERaceTyre;
    switch (Current)
    {
    case T::Baseline: return StandardTruck(Chassis) ? T::Wet : T::Soft;
    case T::Soft: return Chassis==ERaceModel::Vela ? T::FormulaHard : T::Wet;
    case T::FormulaHard: return Chassis==ERaceModel::Vela ? T::Intermediate : T::Wet;
    case T::Intermediate: return T::Wet;
    default: return T::Baseline;
    }
}

ERaceTyre FRaceDynamics::RecommendedTyre(double TrackWater) const
{
    using T=ERaceTyre;
    if (TrackWater>=.75) return T::Wet;
    if (Chassis==ERaceModel::Vela && TrackWater>=.18) return T::Intermediate;
    if (TrackWater>=.4) return T::Wet;
    // Keep a treaded tyre on a draining surface until the dry threshold.
    const auto Current = Wheels[0].Compound;
    if (TrackWater>.04 && (Current==T::Wet || Current==T::Intermediate)) return Current;
    return T::Baseline;
}

bool FRaceDynamics::ServiceTyres(ERaceTyre Set)
{
    if (HasUnsafeWheel() || SpeedMps>.3) return false;
    auto Choice=ERaceTyre::Baseline;
    while (Choice!=Set)
    {
        Choice=NextTyre(Choice);
        if (Choice==ERaceTyre::Baseline) return false;
    }
    for (auto& W : Wheels)
    {
        W.Compound = Set;
        W.Pickup = {};
        W.Wear = W.LockDamage = W.FlatSpotRad = W.SlipWorkJ = 0.;
        W.TemperatureC = 80.;
    }
    return true;
}

// v0.7 Racing/TyreOptions.cs. Grip, heat and abrasion are functions
// of the actual contact patch, independent of the forecast or the HUD.
FRaceRubber FRaceWheel::TyreRates() const
{
    const double Water=std::clamp(Wetness,0.,1.);
    const double Slick=1. - Water * (.62 - .10 * Water);
    const auto Above=[](double V){return (std::max)(0.,V);};
    switch (Compound)
    {
    case ERaceTyre::Soft: return {1.045*Slick,1.075,1.56,86.};
    case ERaceTyre::FormulaHard: return {.963*Slick,.94,.72,92.};
    case ERaceTyre::Intermediate:
        return {.95-.31*Above(Water-.2)-.55*Above(.2-Water)-.15*Above(Water-.55),
                1.02+.21*Above(.45-Water),1.1+1.7*Above(.45-Water),78.};
    case ERaceTyre::Wet:
        return {.78+.13*(1.-Water)-.42*Above(.45-Water),
                1.+.18*Above(.7-Water),.93+2.4*Above(.7-Water),71.};
    default: return {Slick,1.,1.,89.};
    }
}

double FRaceWheel::TreadFactor() const
{
    const double Rubber = std::clamp(1. - .0032 * std::abs(TemperatureC - TyreRates().OptimumC) - .19 * Wear, .58, 1.);
    return Rubber * (1. - .13 * Pickup.Total() - .08 * LockDamage);
}

double FRaceWheel::WaterFactor() const
{
    return TyreRates().Grip;
}

// v0.7 Vehicle.WetContactDrag. Only loaded rubber displaces standing
// water. The wheel solver supplies the load share and the opposing sign.
double FRaceWheel::WaterDragMps2(double AlongMps) const
{
    if (Wetness<=0. || Surface!=ERaceSurface::Asphalt || bWheelReleased || LoadN<=0. || GapM>0.) return 0.;
    const double Water = (std::min)(Wetness,1.);
    const double V = (std::min)(1.,std::abs(AlongMps)*.045);
    return .035*V*(2.-V)*Water*Water;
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

static SurfaceResponse SurfaceFor(ERaceSurface Surface, double Compliance = 0.)
{
    switch (Surface)
    {
    case ERaceSurface::Kerb:   return {.74 + .26*Compliance, .80 - .64*Compliance, EPickupSurface::Pavement};
    case ERaceSurface::Grass:  return {.38, 2.4, EPickupSurface::Grass};
    case ERaceSurface::Dirt:   return {.57, .78, EPickupSurface::Dirt};
    case ERaceSurface::Gravel: return {.44, 4.7, EPickupSurface::Gravel};
    default:                   return {1., .16, EPickupSurface::Pavement};
    }
}

// Wheel travel at a hard landing is limited by the nearest skirt or
// undertray, including pre-compression from downforce and corner load.
// These are geometric limits on the original bodies, in metres.
static double LandingStop(const FRaceDynamics& Car)
{
    switch (Car.Chassis)
    {
    case ERaceModel::GT: return Car.BodyVariant==ERaceBody::Mirage ? .037 :
                                Car.BodyVariant==ERaceBody::Volante ? .045 : .055;
    case ERaceModel::Ironvale: return Car.BodyVariant==ERaceBody::Boreal ? .078 : .095;
    case ERaceModel::FunCup: return .055;
    case ERaceModel::Clio: return .076;
    case ERaceModel::M2: return .050;
    default: return Car.Spec.BumpTravelM;
    }
}

// The tyre follows the crown immediately. Only the sprung mass responds
// through the damper. At rest on a raised strip the dynamic load vanishes.
static void RideKerb(FRaceWheel& W, const FRaceSpec& S, double StaticN, double Droop)
{
    const double Height = W.KerbHeightM;
    // A tyre cannot follow a sudden ledge beyond full rebound. Continue
    // under gravity until it contacts the surface, then let the damper settle.
    W.GapM = 0.;
    const double Reach = Height+W.TravelM+Droop;
    if (W.RideM>Reach)
    {
        const double Next = W.RideM+H*(W.RideMps-.5*Gravity*H);
        if (Next>Reach)
        {
            W.RideM = Next;
            W.RideMps -= H*Gravity;
            W.GapM = Next-Reach;
            W.TravelM = -Droop;
            W.LoadN = 0.;
            return;
        }
    }
    if (Height==0. && W.RideM==0. && W.RideMps==0.) return;
    const double Omega = 6.283185307179586 * S.RideHz;
    const double Stroke = std::clamp(Height-W.RideM, -S.BumpTravelM, S.BumpTravelM);
    const double Accel = Omega * (Omega * Stroke - 2. * S.Damping * W.RideMps);
    W.RideMps += H * Accel;
    W.RideM += H * W.RideMps;
    // The compressed bump stop absorbs velocity beyond the available stroke.
    const double Available = W.LandingStopM>0. ?
        (std::max)(0.,W.LandingStopM-W.TravelM) : S.BumpTravelM;
    if (W.RideM<Height-Available && W.RideMps<0.)
    {
        W.RideM = Height-Available;
        W.RideMps = 0.;
    }
    if (std::abs(Height-W.RideM)<.00005 && std::abs(W.RideMps)<.001)
    {
        W.LandingStopM = 0.;
        W.RideM = Height;
        W.RideMps = 0.;
    }
    W.TravelM += Height - W.RideM;
    W.LoadN = (std::max)(0., W.LoadN + StaticN * std::clamp(Accel / Gravity, -.25, 1.));
}

static void WorkTyre(FRaceWheel& W, EPickupSurface Surface, double Distance, double Water,
                     double StaticN, bool bLocked)
{
    // Slip work divided by static normal load is an equivalent sliding distance.
    // The heat and abrasion coefficients are game tuning, not measured compounds.
    const auto Set = W.TyreRates();
    const double ScrubM = W.SlipWorkJ / StaticN;
    const double Cooling = (W.TemperatureC - 26.) * (.009 * H + .00035 * Water * Distance);
    W.TemperatureC = std::clamp(W.TemperatureC + Set.Heating * .014 * Distance + Set.Heating * .22 * ScrubM - Cooling, 0., 220.);
    const double Weight = std::clamp(W.LoadN / StaticN, 0., 2.);
    W.Wear = (std::min)(1., W.Wear + Set.Wear * .000003 * Distance * (.55 + .45 * Weight) + Set.Wear * .000035 * ScrubM);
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
    double HalfSpan = 0.;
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
            Hit.HalfSpan = .5*(std::max)(0.,(std::min)(A1,B1)-(std::max)(A0,B0));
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
    // Game tuning. Reserve three quarters of normal work for the obstacle
    // and other structure. The rail and outboard bracket cannot reuse any
    // sliding loss, or spend more than their own remaining strokes.
    const auto A = W.Zone.Apply(Rail, .15 * Hit.NormalJ, .76 * Force);
    const auto B = W.PanelMount.Apply(Bracket, .10 * Hit.NormalJ, .24 * Force);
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
    // The carrier tears its inboard attachment at 200 mm shortening.
    // The underlying rail can keep folding after the skin is gone.
    const bool bCarrierTorn = W.Zone.CrushM >= .20;
    Hit.bPanelReleased = W.Parts.Apply({
        LampN, SuspensionN,
        Front > 0. ? Local * End * (.24 - .10 * Lateral) : 0.,
        0., bCarrierTorn, B.bSeparatedNow});
    Hit.bLampReleased = bHadLamp && W.Parts.Lamp == ELampStage::Detached;
    Hit.bGrilleReleased = bHadGrille && W.Parts.Grille == EGrilleStage::Detached;
    if (Hit.Corner<2 && W.Parts.Panel==EPanelStage::Hanging)
    {
        const V2 F = Axis(Car.YawRad);
        const V2 DeltaV = V2{Hit.NormalX,Hit.NormalY}*(Hit.ImpulseNs/S.MassKg);
        Hit.HingeJ = Car.FrontPanels[Hit.Corner].Strike(W.Parts,Hit.Corner==1,
            DeltaV.Dot(F),DeltaV.Dot(F.Right()),Hit.NormalJ-Hit.AbsorbedJ);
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
    Hit.VelocityZ = .82 * Kick + Car.VerticalMps;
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

// Measured supports on damaged shells, sills, axles and retained hubs.
// Each end has one primary point and up to four edges on a tilted chassis.
// Coordinates in metres, mirrored at the centreline. Zero clearance ends a row.
struct FSupport { double X, Y, Z; };
struct FUnderbody { FSupport Front[5], Rear[5]; };

static const FUnderbody& Underbody(ERaceModel Model, ERaceBody Body)
{
    static constexpr FUnderbody GT{
        {{1.675,.714,.0723}}, {{-1.917,.897,.0357}}};
    static constexpr FUnderbody Volante{
        {{1.6755,.463,.05}}, {{-1.9005,.7822,.0399}}};
    static constexpr FUnderbody Mirage{
        {{.942,.9619,.0615},{1.9149,.5194,.0657}}, {{-1.8799,.7164,.058},{-1.9395,.5168,.058},{-.942,.9619,.0615}}};
    static constexpr FUnderbody Ironvale{
        {{2.6712,1.1138,.112},{2.782,.738,.112},{2.507,.878,.112},{2.595,1.125,.112},{2.618,.738,.112}},
        {{-3.0605,1.1533,.2195}}};
    static constexpr FUnderbody Kessel{
        {{2.6876,.629,.119},{2.581,.629,.119}}, {{-3.012,1.1292,.201},{-1.154,1.1621,.17}}};
    static constexpr FUnderbody Boreal{
        {{2.62,.8014,.119},{2.74,.677,.119}}, {{-2.6022,.7351,.0601}}};
    static constexpr FUnderbody FunCup{
        {{1.563,.488,.0695},{.8398,.8225,.081},{1.5628,-.4878,.0695}},
        {{-1.426,.579,.0677},{-1.4514,.2111,.0652},{-1.4585,-.5773,.0645}}};
    static constexpr FUnderbody Vela{
        {{2.519,.470,.0467},{.441,.8177,.052}},
        {{-1.866,.454,.0469},{-2.361,0.,.046}}};
    static constexpr FUnderbody Montier{
        {{1.725,.702,.075},{.517,0.,.074}}, {{-1.725,.702,.075}}};
    static constexpr FUnderbody Aster{
        {{2.4738,.396,.049}}, {{-.957,.8289,.0744},{-.182,.8264,.0686},{-.182,.7441,.0668},{-2.1035,.1795,.0885},{-.7184,.5879,.0688}}};
    static constexpr FUnderbody Ridgeback{
        {{1.90,0.,.595},{1.963,0.,.603},{1.90,.83,.685},{1.93,.83,.688},{1.90,1.061,.79}},
        {{-1.90,0.,.595},{-1.963,0.,.603},{-1.90,.83,.685},{-1.93,.83,.688},{-1.90,1.061,.79}}};
    static constexpr FUnderbody Clio{
        {{1.809,.664,.0845},{1.8284,.5779,.0841}},
        {{-1.661,.768,.1154},{-1.932,.156,.1064},{-.806,.9,.1095}}};
    static constexpr FUnderbody M2{
        {{1.898,.599,.0613}}, {{-1.8503,.8447,.058},{-1.9277,.7538,.058}}};
    static constexpr FUnderbody Apex{
        {{1.506,.730,.295},{1.519,.707,.295},{1.483,.743,.295}},
        {{-1.506,.730,.295},{-1.519,.707,.295},{-1.483,.743,.295}}};
    switch (Model)
    {
    case ERaceModel::GT: return Body==ERaceBody::Volante ? Volante : Body==ERaceBody::Mirage ? Mirage : GT;
    case ERaceModel::Ironvale: return Body==ERaceBody::Kessel ? Kessel : Body==ERaceBody::Boreal ? Boreal : Ironvale;
    case ERaceModel::Vela: return Body==ERaceBody::Montier ? Montier : Body==ERaceBody::Aster ? Aster : Vela;
    case ERaceModel::FunCup: return FunCup;
    case ERaceModel::Ridgeback: return Ridgeback;
    case ERaceModel::Clio: return Clio;
    case ERaceModel::M2: return M2;
    case ERaceModel::Apex: return Apex;
    default: return GT;
    }
}

static FRaceFloorContact FloorPoint(ERaceModel Model, int I, ERaceBody Body)
{
    const auto& Floor = Underbody(Model,Body);
    const auto& P = I<2 ? Floor.Front[0] : Floor.Rear[0];
    return {P.X, I%2 ? P.Y : -P.Y, P.Z};
}

// Same linear heave/pitch/roll plane as the chassis pose at the end of the
// step. This is the vertical influence of virtual suspension stroke J at G.
static double Influence(const FRaceSpec& S, const FRaceFloorContact& G, int J)
{
    return .25 + (J<2 ? .5 : -.5)*G.LocalX/S.Wheelbase + (J%2 ? .5 : -.5)*G.LocalY/S.TrackWidth;
}

static void DragFloor(FRaceDynamics& Car, int Count, V2& Force, double& Torque, double Inertia)
{
    const FRaceSpec& S = Car.Spec;
    auto Gap = [&](const FRaceWheel& W)
    {
        double Height = W.Ground.ClearanceM - W.KerbHeightM;
        for (int J=0; J<4; ++J)
            Height -= Influence(S,W.Ground,J) * (Car.Wheels[J].TravelM - Car.Wheels[J].KerbHeightM);
        return Height;
    };
    // Each lost wheel still carries only one support. A 0.1 mm margin
    // keeps equal-height edges from switching back and forth at rest.
    const auto& Floor = Underbody(Car.Chassis,Car.BodyVariant);
    for (int I=0; I<4; ++I)
    {
        auto& W=Car.Wheels[I];
        if (!W.bWheelReleased) continue;
        auto& G=W.Ground;
        for (const auto& P : I<2 ? Floor.Front : Floor.Rear)
        {
            if (P.Z==0.) break;
            // A crossmember can ground at its intact end on diagonal loss.
            if (P.Y<0. && Car.Wheels[I^1].bWheelReleased) continue;
            const double Y = I%2 ? P.Y : -P.Y;
            const double Delta = (P.X-G.LocalX)*Car.PitchRad-(Y-G.LocalY)*Car.RollRad;
            if (P.Z-G.ClearanceM+Delta>=-.0001) continue;
            G.LocalX=P.X; G.LocalY=Y; G.ClearanceM=P.Z;
        }
    }
    // Drop unsupported corners under gravity and project penetrations back
    // to the road. Multiple lost corners share one rigid chassis plane.
    double Drop[4]{};
    for (int I=0; I<4; ++I)
    {
        auto& W = Car.Wheels[I];
        if (!W.bWheelReleased) continue;
        auto& G = W.Ground;
        if (G.FallMps==0. && Gap(W)<=.0005) continue;
        G.FallMps += H * Gravity;
        Drop[I] = H * G.FallMps / Influence(S,G,I);
    }
    // Every support tests the same initial plane, including mirror pairs.
    for (int I=0; I<4; ++I) Car.Wheels[I].TravelM += Drop[I];
    if (Count==4)
    {
        // Opposite diagonal travel is invisible in a rigid plane. Remove
        // this null mode before projecting the four unsupported corners.
        auto& W = Car.Wheels;
        const double Twist = .25*(W[0].TravelM-W[1].TravelM-W[2].TravelM+W[3].TravelM);
        W[0].TravelM -= Twist;
        W[1].TravelM += Twist;
        W[2].TravelM += Twist;
        W[3].TravelM -= Twist;
    }
    for (int Pass=0; Pass<(Count==1 ? 1 : 12); ++Pass)
    {
        double Correction[4]{};
        bool Penetrating=false;
        for (int I=0; I<4; ++I)
        {
            auto& W = Car.Wheels[I];
            if (!W.bWheelReleased) continue;
            const double GapM = Gap(W);
            if (GapM>=-1.e-7) continue;
            Penetrating=true;
            // Project along the full contact normal in the space of free
            // strokes. Correcting only I makes adjacent feet fight.
            double Norm2=0.;
            for (int J=0; J<4; ++J)
            {
                if (!Car.Wheels[J].bWheelReleased) continue;
                const double C = Influence(S,W.Ground,J);
                Norm2+=C*C;
            }
            for (int J=0; J<4; ++J)
                if (Car.Wheels[J].bWheelReleased)
                    Correction[J] += GapM*Influence(S,W.Ground,J)/Norm2;
        }
        if (!Penetrating) break;
        // Simultaneous corrections preserve symmetry, even on axle loss.
        for (int J=0; J<4; ++J)
            Car.Wheels[J].TravelM += Correction[J]*(Count==1 ? 1. : .5);
    }
    const V2 Velocity = V2{Car.ForwardMps,Car.RightMps} + Force*(H/S.MassKg);
    const double Spin = Car.YawRate + H*Torque/Inertia;
    V2 Impulse{};
    double Angular=0., RequestedJ=0.;
    for (auto& W : Car.Wheels)
    {
        if (!W.bWheelReleased) continue;
        auto& G = W.Ground;
        G.DragN = G.SpeedMps = 0.;
        if (Gap(W) > .0005)
        {
            G.LoadN = 0.;
            continue;
        }
        G.FallMps = 0.;
        // Use the same CG offset as the tyre arms. Sample all contacts
        // before any ground impulse to avoid steering by iteration order.
        const bool bPaved = W.Surface==ERaceSurface::Asphalt || W.Surface==ERaceSurface::Kerb;
        // The lowest point touches pavement. In loose material the exposed
        // suspension also ploughs, shifting pressure towards the lost wheel.
        const double Loose = bPaved ? 0. : SurfaceFor(W.Surface).DragMps2/Gravity;
        const double Edge = std::copysign(.5*S.TrackWidth,G.LocalY);
        const V2 Arm{G.LocalX + (.5-S.FrontShare)*S.Wheelbase, G.LocalY+.5*Loose*(Edge-G.LocalY)};
        const V2 V = Velocity + Arm.Right()*Spin;
        G.SpeedMps = V.Length();
        if (G.SpeedMps < 1.e-7) continue;
        const V2 Unit = V*(1./G.SpeedMps);
        const double Lever = Arm.Cross(Unit);
        const double InvMass = 1./S.MassKg + Lever*Lever/Inertia;
        const double Water = std::clamp(W.Wetness,0.,1.);
        // A dragging edge ploughs deeper through loose gravel than packed
        // dirt. Use the existing surface resistance as a proxy for depth.
        const double Mu = bPaved ? .32-.14*Water : .30+.8*Loose;
        G.DragN = (std::min)(Mu*G.LoadN, G.SpeedMps/(Count*H*InvMass));
        Impulse = Impulse - Unit*(H*G.DragN);
        Angular -= Lever*H*G.DragN;
        RequestedJ += H*G.DragN*G.SpeedMps;
    }
    if (RequestedJ<=0.) return;
    Force = Force + Impulse*(1./H);
    Torque += Angular/H;
    // Distribute the exact kinetic energy lost to the combined impulse.
    const double Scale = 1.-.5*(Impulse.Dot(Impulse)/S.MassKg + Angular*Angular/Inertia)/RequestedJ;
    for (auto& W : Car.Wheels)
    {
        auto& G = W.Ground;
        if (!W.bWheelReleased || G.DragN<=0.) continue;
        const double LostJ = H*G.DragN*G.SpeedMps*Scale;
        G.WorkJ += LostJ;
        if ((W.Surface==ERaceSurface::Asphalt || W.Surface==ERaceSurface::Kerb) && G.SpeedMps>3.)
            G.SparkJ += LostJ*(1.-std::clamp(W.Wetness,0.,1.));
    }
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
                   double Closing, double Impulse, double Jt, double Lost, double Normal, bool bVehicle)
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
        Event.FrictionNs = std::abs(Jt) * Share;
        Event.LostJ = Lost * Share;
        Event.NormalJ = Normal * Share;
        Damage(Car, Event, Side, Front, Launch, OldSpin);
    }
}

static void RecordRub(BodyState& Body, const Contact& Hit, V2 Arm, V2 Out, V2 Direction,
                      double Work, double Speed, double Closing, double Exit, bool Vehicle)
{
    auto& Car = *Body.Car;
    const V2 F = Axis(Car.YawRad), R = F.Right();
    const auto& S = Car.Spec;
    FRaceRub Rub{
        std::clamp(Arm.Dot(F),S.CentreOffsetM-S.HalfLength,S.CentreOffsetM+S.HalfLength),
        std::clamp(Arm.Dot(R),-S.HalfWidth,S.HalfWidth),
        Out.Dot(F),Out.Dot(R),Direction.Dot(F),Direction.Dot(R),
        Work,Speed,Closing,Exit,Hit.HalfSpan,Hit.Id,Vehicle};
    // Merge repeated pushes at the same patch. Overflow keeps the most
    // energetic distinct strokes without allocating a render history here.
    int Weakest = 0;
    for (int I=0; I<Car.RubCount; ++I)
    {
        auto& Old = Car.Rubs[I];
        const double X = Rub.LocalX-Old.LocalX, Y = Rub.LocalY-Old.LocalY;
        if (Old.BarrierId==Rub.BarrierId && Old.bVehicle==Vehicle && X*X+Y*Y<.0144 &&
            Old.OutX*Rub.OutX+Old.OutY*Rub.OutY>.98 && Old.DirX*Rub.DirX+Old.DirY*Rub.DirY>.98)
        {
            Rub.WorkJ+=Old.WorkJ;
            Old=Rub;
            return;
        }
        if (Old.WorkJ<Car.Rubs[Weakest].WorkJ) Weakest=I;
    }
    if (Car.RubCount<int(Car.Rubs.size())) Car.Rubs[Car.RubCount++]=Rub;
    else if (Rub.WorkJ>Car.Rubs[Weakest].WorkJ) Car.Rubs[Weakest]=Rub;
}

static void Resolve(BodyState& A, BodyState& B, Contact Hit)
{
    const V2 RA = Hit.Point - A.Position, RB = Hit.Point - B.Position;
    const V2 N = Hit.Normal, T = N.Right();
    const V2 VA = A.At(RA), VB = B.At(RB);
    const double Closing = -(VA-VB).Dot(N);
    if (Closing <= 0.) return;
    if (!B.Car) A.Car->bBarrierContact = true;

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
    // Tangential impulse times mean relative slip is the work already lost
    // to friction. Share it once between cars, before the crush threshold.
    const V2 Relative = A.At(RA)-B.At(RB);
    const double After = Relative.Dot(T);
    const double RubJ = -.5*Jt*(Slip+After);
    if (RubJ>1.e-6 && std::abs(Slip)>.1)
    {
        const V2 Across = T * std::copysign(1.,Slip+After);
        const double Exit = (std::max)(0.,Relative.Dot(N));
        RecordRub(A,Hit,RA,N*(-1.),Across*(-1.),RubJ*(A.InvMass/M),std::abs(Slip),Closing,Exit,B.Car!=nullptr);
        if (B.Car) RecordRub(B,Hit,RB,N,Across,RubJ*(B.InvMass/M),std::abs(Slip),Closing,Exit,true);
    }
    // Friction can do audible work below the damage threshold. Report the
    // strongest sliding contact per side without generating another impact.
    if (std::abs(Slip) > (std::max)(1., 1.6 * Closing))
    {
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
    // Normal impulse times mean closing speed. Bound it by the actual
    // kinetic loss even if friction exchanges work between the axes.
    const double Normal = std::clamp(-Impulse*Mean.Dot(N),0.,Lost);
    Report(A, Hit, VA, SpinA, Closing, Impulse, Jt, Lost * (A.InvMass / M), Normal * (A.InvMass / M), B.Car != nullptr);
    if (B.Car)
    {
        Hit.Normal = N * -1.;
        Report(B, Hit, VB, SpinB, Closing, Impulse, Jt, Lost * (B.InvMass / M), Normal * (B.InvMass / M), true);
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

void FRaceDynamics::Reset(ERaceModel Model, double StartX, double StartY, double HeadingRad, ERaceBody Body)
{
    *this = {};
    Chassis = Model;
    Spec = FRaceSpec::For(Model);
    BodyVariant = Body;
    X = StartX;
    Y = StartY;
    YawRad = HeadingRad;
    EngineRpm = Spec.IdleRpm;
    for (int I = 0; I < 4; ++I)
    {
        Wheels[I].LoadN = Spec.MassKg * RacePhysics::Gravity * .5 * (I < 2 ? Spec.FrontShare : 1. - Spec.FrontShare);
        Wheels[I].Ground = RacePhysics::FloorPoint(Model,I,Body);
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
    RubCount = 0;
    for (auto& Panel : FrontPanels) Panel.Reset();
    for (int I=0; I<4; ++I)
    {
        auto& W=Wheels[I];
        W.Zone = {};
        W.PanelMount = {};
        W.Parts = {};
        W.SteerRad -= W.ToeRad;
        W.ToeRad = W.CamberRad = 0.;
        W.HubDragN = 0.;
        W.PeakSlip = {};
        if (W.bWheelReleased)
        {
            W.RimMps = ForwardMps;
            W.TravelM = 0.;
            W.Ground = RacePhysics::FloorPoint(Chassis,I,BodyVariant);
        }
        W.bWheelReleased = false;
        W.DriveScale = 1.;
    }
}

void FRaceDynamics::BeginFrame()
{
    bBarrierContact = false;
    RubCount = 0;
    Impacts.clear();
    LandingMps = 0.;
    ScrapeW = {};
    for (auto& W : Wheels)
    {
        W.PeakSlip = {};
        W.Ground.WorkJ = W.Ground.SparkJ = 0.;
    }
}

void FRaceDynamics::Advance(double FrameSeconds, const FRaceInput& Input, const FRaceBarrier* Barriers, int Count,
                            FRaceContacts Contacts)
{
    BeginFrame();
    if (!std::isfinite(FrameSeconds) || FrameSeconds <= 0.) return;
    PendingSeconds += (std::min)(.25, FrameSeconds);
    while (PendingSeconds + 1.e-12 >= StepSeconds)
    {
        Contacts(*this);
        IntegrateForces(Input,Contacts);
        RacePhysics::Move(*this, {Barriers, Count});
        PendingSeconds -= StepSeconds;
    }
}

void FRaceDynamics::AdvancePair(double FrameSeconds, FRaceDynamics& A, const FRaceInput& InputA,
                                FRaceDynamics& B, const FRaceInput& InputB, FRaceWalls WallsA, FRaceWalls WallsB,
                                FRaceContacts Contacts)
{
    A.BeginFrame();
    B.BeginFrame();
    if (&A == &B || !std::isfinite(FrameSeconds) || FrameSeconds <= 0.) return;
    A.PendingSeconds += (std::min)(.25, FrameSeconds);
    while (A.PendingSeconds + 1.e-12 >= StepSeconds)
    {
        Contacts(A);
        Contacts(B);
        A.IntegrateForces(InputA,Contacts);
        B.IntegrateForces(InputB,Contacts);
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

void FRaceDynamics::Fly(FRaceContacts Contacts, double Accel, double Droop)
{
    using namespace RacePhysics;
    const bool bLaunched = LiftM>0.;
    if (!bLaunched && !Contacts.RoadZ) return;
    if (!bLaunched)
    {
        // Cheap candidate check from axle gradients. Confirm over 8 m on
        // either side, as in Racing/Suspension.cs, to reject mesh seams.
        const double Bend = .5*(Wheels[2].Grade+Wheels[3].Grade-Wheels[0].Grade-Wheels[1].Grade)/Spec.Wheelbase;
        if (SpeedMps<4. || ForwardMps*ForwardMps*Bend<.5*Accel)
        {
            bAwaitSupport = false;
            return;
        }
        // A fresh tangent launch requires a supported approach. A touch on
        // the same falling crest must not reissue the uphill launch speed.
        if (bAwaitSupport) return;
        for (const auto& W : Wheels) if (W.bWheelReleased) return;
    }
    const V2 F = Axis(YawRad);
    const V2 Velocity = F*ForwardMps + F.Right()*RightMps;
    const double LastZ = FlightZ-LiftM;
    auto Floor = [&](double Dt)
    {
        return Contacts.RoadZ ? Contacts.RoadZ(Contacts.Source,X+Velocity.X*Dt,Y+Velocity.Y*Dt) : LastZ;
    };
    if (!bLaunched)
    {
        const double Span = 8./SpeedMps;
        FlightZ = Floor(0.);
        if (2.*FlightZ-Floor(-Span)-Floor(Span)<=Accel*Span*Span) return;
        // The last two metres measure actual takeoff slope, including a lip.
        VerticalMps = (FlightZ-Floor(-.25*Span))/(.25*Span);
    }
    const double Next = Floor(StepSeconds);
    FlightZ += StepSeconds*(VerticalMps-.5*Accel*StepSeconds);
    VerticalMps -= StepSeconds*Accel;
    const double PriorLift = LiftM;
    LiftM = (std::max)(0.,FlightZ-Next);
    // A hanging wheel reaches the surface before the sprung mass returns
    // to its rest height. Carry that extension into the landing damper.
    ExtensionM = (std::min)(Droop,ExtensionM+Gravity*(FlightSeconds+.5*StepSeconds)*StepSeconds);
    if (LiftM>ExtensionM || (bLaunched && LiftM>PriorLift))
    {
        // A wheel extending onto a receding road may skim it without
        // arresting the chassis or resetting its vertical momentum.
        ExtensionM = (std::min)(ExtensionM,LiftM);
        FlightSeconds += StepSeconds;
        return;
    }
    if (bLaunched)
    {
        const double Speed = (std::max)(0.,(Next-Floor(0.))/StepSeconds-VerticalMps);
        LandingMps = (std::max)(LandingMps,Speed);
        bAwaitSupport = true;
        for (auto& W : Wheels)
        {
            W.LandingStopM = LandingStop(*this);
            W.RideM = W.KerbHeightM + LiftM;
            W.RideMps = -Speed;
        }
    }
    FlightSeconds = VerticalMps = ExtensionM = LiftM = 0.;
}

void FRaceDynamics::IntegrateForces(const FRaceInput& Input, FRaceContacts Contacts)
{
    using namespace RacePhysics;
    for (int I=0; I<2; ++I)
        if (Wheels[I].Parts.Panel==EPanelStage::Hanging) FrontPanels[I].Step(H);
    const auto& S = Spec;
    const double Mass = S.MassKg;
    const double Inertia = YawInertia(S);
    const double Speed = std::abs(ForwardMps);
    double Grade = 0., CrossGrade = 0.;
    for (const auto& W : Wheels)
    {
        Grade += .25 * W.Grade;
        CrossGrade += .25 * W.CrossGrade;
    }
    const double Weight = Mass * Gravity / std::sqrt(1. + Grade * Grade + CrossGrade * CrossGrade);
    const double Aero = S.AeroAtTopN * (Speed / S.TopMps) * (Speed / S.TopMps);
    const double Total = Weight + Aero;
    const double Droop = Chassis==ERaceModel::Ridgeback ? .30 :
        Chassis==ERaceModel::Apex ? .2185 : S.BumpTravelM;
    Fly(Contacts,Gravity+Aero/Mass,Droop);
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
    int Missing = 0;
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
        const double CornerLoad = (bFront ? FrontLoad : Total - FrontLoad) * (.5 - Side * Transfer);
        W.LoadN = W.bWheelReleased ? 0. : CornerLoad;
        const double StaticN = Weight * .5 * (bFront ? S.FrontShare : 1. - S.FrontShare);
        if (!W.bWheelReleased)
        {
            W.TravelM = std::clamp((W.LoadN / StaticN - 1.) * S.SagM, -S.SagM, 1.6 * S.SagM);
            if (LiftM>0.)
            {
                W.TravelM = -ExtensionM;
                W.GapM = LiftM+W.TravelM;
                W.LoadN = 0.;
            }
            else RideKerb(W,S,StaticN,Droop);
        }
        else
        {
            ++Missing;
            W.LandingStopM = W.GapM = W.RideM = W.RideMps = 0.;
            W.Ground.LoadN = LiftM>0. ? 0. : CornerLoad;
            W.GripN = W.SlipRatio = W.SlipAngleRad = W.SlipWorkJ = W.LongitudinalN = W.LateralN = 0.;
            W.DriveN = W.BrakeN = W.HubDragN = 0.;
            continue;
        }

        if (LiftM>0. || W.GapM>0.)
        {
            W.GripN = W.SlipRatio = W.SlipAngleRad = W.SlipWorkJ = W.LongitudinalN = W.LateralN = 0.;
            W.DriveN = W.BrakeN = W.HubDragN = 0.;
            W.SpinRad += H*W.RimMps/S.WheelRadius;
            continue;
        }
        // Regularise near zero. Limit combined traction and cornering at each patch.
        const double Reference = (std::max)(2., std::abs(Along));
        W.SlipAngleRad = std::atan2(Across, Reference);
        const double Alignment = std::clamp(1. - 1.5 * std::abs(W.CamberRad), .25, 1.);
        auto Surface = SurfaceFor(W.Surface,S.KerbCompliance);
        // Racing/Vehicle.Patch gives the wide-tread trucks more purchase
        // on loose gravel. A separated wheel's dragging hub gets no benefit.
        if (W.Surface==ERaceSurface::Gravel && (Chassis==ERaceModel::Ridgeback || Chassis==ERaceModel::Apex))
        {
            const double Tread = Chassis==ERaceModel::Ridgeback ? .56 : .38;
            Surface.Grip += Tread*(.93-Surface.Grip);
            Surface.DragMps2 += Tread*(.55-Surface.DragMps2);
        }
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
        // Divide by total normal load so downforce cannot amplify water drag.
        const double WaterN = Mass * (W.LoadN / Total) * W.WaterDragMps2(Along);
        const double Rolling = (W.LoadN * (Surface.DragMps2 / Gravity + .50 * std::abs(W.ToeRad)) + WaterN)
                             * std::tanh(Along * 3.);
        const V2 Local = WheelAxis * (W.LongitudinalN - Rolling) + WheelAxis.Right() * W.LateralN;
        Force = Force + Local;
        Torque += Arm.Cross(Local);
    }
    if (Missing && LiftM==0.) DragFloor(*this,Missing,Force,Torque,Inertia);
    LongAccel += (Force.X / Mass - LongAccel) * .12;
    LatAccel += (Force.Y / Mass - LatAccel) * .12;
    // Grade contributes gravity, not a second load transfer from engine torque.
    if (LiftM==0.) Force = Force - V2{Grade, CrossGrade} * Weight;
    auto Compression = [](const FRaceWheel& W){ return W.TravelM-W.KerbHeightM-W.GapM; };
    const double FL = Compression(Wheels[0]), FR = Compression(Wheels[1]);
    const double RL = Compression(Wheels[2]), RR = Compression(Wheels[3]);
    HeaveM = -.25 * (FL + FR + RL + RR);
    PitchRad = .5 * (RL + RR - FL - FR) / S.Wheelbase;
    RollRad = .5 * (FR + RR - FL - RL) / S.TrackWidth;
    if (LiftM>0.)
    {
        HeaveM = LiftM;
        const double Blend = std::clamp(LiftM/(.15*S.Wheelbase),0.,1.);
        PitchRad = Blend*(std::atan2(VerticalMps*ForwardMps,(std::max)(64.,SpeedMps*SpeedMps))-std::atan(Grade));
        RollRad = 0.;
    }
    else if (Missing)
    {
        // Convert the plane slopes to exact UE Euler angles. This preserves
        // the same floor intercept even at the long-travel truck's tilt.
        RollRad = std::atan(RollRad);
        PitchRad = std::atan(PitchRad*std::cos(RollRad));
        HeaveM *= std::cos(PitchRad)*std::cos(RollRad);
    }

    ForwardMps += H * Force.X / Mass;
    RightMps += H * Force.Y / Mass;
    YawRate += H * Torque / Inertia;

    // Keep a separated rim's last speed for its debris launch. Only connected
    // wheels can turn a shaft, including when a retained tyre is unloaded.
    double ShaftSpeed = 0., Connected = 0.;
    for (int I : {0,2})
    {
        const auto& Left = Wheels[I];
        const auto& Right = Wheels[I+1];
        const int Count = int(!Left.bWheelReleased) + int(!Right.bWheelReleased);
        if (!Count) continue;
        const double Share = I==0 ? S.FrontDriveShare : 1.-S.FrontDriveShare;
        const double Sum = (Left.bWheelReleased ? 0. : Left.RimMps) + (Right.bWheelReleased ? 0. : Right.RimMps);
        ShaftSpeed += Share*std::abs(Sum)/Count;
        Connected += Share;
    }
    const double RoadSpeed = Connected>0. ? (std::max)(Speed, ShaftSpeed/Connected) : 0.;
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
