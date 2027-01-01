#include "RaceRoute.h"

#include <iterator>
#include <bit>

namespace TrackLab
{
namespace Brands
{
struct Node
{
    double X, Y, Z, Yaw, Bank, Grade, Distance, Width;
    int Kerbs;
};

#include "BrandsHatch.inl"

constexpr int IndyLast = static_cast<int>(std::size(IndyRoad)) - 1;
constexpr int GPReturn = SplitIndex + 1 + static_cast<int>(std::size(GPDetour));
constexpr int ExtraCount = GPReturn - IndyMergeIndex;
constexpr double Tau = 6.283185307179586;

static Node At(bool bGP, int I)
{
    if (!bGP || I <= SplitIndex) return IndyRoad[I];
    if (I < GPReturn) return GPDetour[I - SplitIndex - 1];
    Node P = IndyRoad[I - ExtraCount];
    P.Distance += ExtraLength;
    return P;
}

static double Wrap(double D, double Length)
{
    const double R = std::fmod(D, Length);
    return R < 0. ? R + Length : R;
}

static FRacePoint Interpolate(const Node& A, const Node& B, double D, double Offset)
{
    const double Span = B.Distance - A.Distance;
    const double T = (D - A.Distance) / Span;
    const double Turn = std::remainder(B.Yaw - A.Yaw, Tau);
    const double Yaw = A.Yaw + T * Turn;
    const double Bank = A.Bank + T * (B.Bank - A.Bank);
    // Core's longitudinal Hermite profile retains both height and slope at the knots.
    const double Rise = B.Z - A.Z;
    const double Cubic = Span * (A.Grade + B.Grade) - 2. * Rise;
    const double Quadratic = 3. * Rise - Span * (2. * A.Grade + B.Grade);
    const double Height = A.Z + T * (Span * A.Grade + T * (Quadratic + T * Cubic));
    const double Grade = A.Grade + T * (2. * Quadratic + 3. * T * Cubic) / Span;
    return {
        A.X + T * (B.X - A.X) - std::sin(Yaw) * Offset,
        A.Y + T * (B.Y - A.Y) + std::cos(Yaw) * Offset,
        Height - Offset * std::tan(Bank), Yaw, Grade, Bank, Turn / Span,
        .5 * (A.Width + T * (B.Width - A.Width)), D, Offset, (A.Kerbs & 1) != 0, (A.Kerbs & 2) != 0
    };
}
}

double FRaceRoute::LengthM() const
{
    return Brands::IndyRoad[Brands::IndyLast].Distance + (bGP ? Brands::ExtraLength : 0.);
}

std::array<double,2> FRaceRoute::SectorGatesM() const
{
    return bGP ? Brands::GPGates : Brands::IndyGates;
}

// Only the driven layout contributes. Hash fields individually, never struct padding.
std::uint64_t FRaceRoute::TimingFingerprint() const
{
    std::uint64_t Key = 14695981039346656037ull;
    auto Mix = [&Key](double Value)
    {
        Key = (Key ^ std::bit_cast<std::uint64_t>(Value))*1099511628211ull;
    };
    for (double Gate : SectorGatesM()) Mix(Gate);
    for (int I=0; I<=Brands::IndyLast+(bGP ? Brands::ExtraCount : 0); ++I)
    {
        const auto P = Brands::At(bGP,I);
        Mix(P.X); Mix(P.Y); Mix(P.Z); Mix(P.Yaw); Mix(P.Bank); Mix(P.Grade);
        Mix(P.Distance); Mix(P.Width); Mix(P.Kerbs);
    }
    return Key;
}

double FRaceRoute::SplitM() const
{
    return Brands::IndyRoad[Brands::SplitIndex].Distance;
}

double FRaceRoute::MergeM() const
{
    return Brands::IndyRoad[Brands::IndyMergeIndex].Distance + (bGP ? Brands::ExtraLength : 0.);
}

double FRaceRoute::PitExtensionM(double DistanceM) const
{
    // Right of Brabham Straight. Both layouts share this provisional apron.
    const double S = std::remainder(DistanceM, LengthM());
    return (std::min)(std::clamp((S + 137.) / 4., 0., 10.), std::clamp((110. - S) / 4., 0., 10.));
}

FRacePoint FRaceRoute::Sample(double DistanceM, double OffsetM) const
{
    using namespace Brands;
    const double D = Wrap(DistanceM, LengthM());
    int Lo = 0, Hi = IndyLast + (bGP ? ExtraCount : 0);
    while (Hi > Lo + 1)
    {
        const int Mid = (Hi + Lo) / 2;
        if (At(bGP, Mid).Distance <= D) Lo = Mid;
        else Hi = Mid;
    }
    FRacePoint P = Interpolate(At(bGP, Lo), At(bGP, Hi), D, OffsetM);
    if (bGP && D > SplitM() && D < MergeM() && (D < SplitM()+130. || D > MergeM()-210.))
    {
        // The two independent survey fits disagree vertically in the fork.
        // Carry the shared Indy plane across the overlapping GP pavement,
        // rotating its slope into the GP frame. Fade back on the separate leg.
        const FRacePoint I = FRaceRoute{false}.Project(P.X + std::sin(P.YawRad)*OffsetM,
                                                      P.Y - std::cos(P.YawRad)*OffsetM);
        constexpr double BlendLength = 26.;
        const double T = std::clamp((-I.OffsetM-13.)/BlendLength, 0., 1.);
        const double Mix = T*T*(3.-2.*T);
        const double C = std::cos(P.YawRad-I.YawRad), S = std::sin(P.YawRad-I.YawRad);
        const double Tilt = std::tan(I.BankRad), GpTilt = std::tan(P.BankRad);
        const double Delta = P.Z + OffsetM*GpTilt - I.Z;
        const double NewTilt = (1.-Mix)*(I.Grade*S + Tilt*C) + Mix*GpTilt;
        P.Z = I.Z + Mix*Delta - OffsetM*NewTilt;
        P.BankRad = std::atan(NewTilt);
        P.Grade = (1.-Mix)*(I.Grade*C - Tilt*S) + Mix*P.Grade - (6./BlendLength)*T*(1.-T)*S*Delta;
    }
    return P;
}

FRacePoint FRaceRoute::Project(double X, double Y) const
{
    using namespace Brands;
    const int Last = IndyLast + (bGP ? ExtraCount : 0);
    double Best = 1.e30, Station = 0.;
    Node A = At(bGP, 0);
    for (int I = 1; I <= Last; ++I)
    {
        const Node B = At(bGP, I);
        const double DX = B.X - A.X, DY = B.Y - A.Y;
        const double X0 = X - A.X, Y0 = Y - A.Y;
        const double Len2 = DX * DX + DY * DY;
        if (Len2 > 0.)
        {
            const double T = std::clamp((X0 * DX + Y0 * DY) / Len2, 0., 1.);
            const double EX = X0 - T * DX, EY = Y0 - T * DY;
            const double Error = EX * EX + EY * EY;
            if (Error < Best)
            {
                Best = Error;
                Station = A.Distance + T * (B.Distance - A.Distance);
            }
        }
        A = B;
    }
    // Resolve the small difference between a segment chord and the smooth road tangent.
    FRacePoint P = Sample(Station);
    for (int I = 0; I < 2; ++I)
    {
        const double C = std::cos(P.YawRad), S = std::sin(P.YawRad);
        const double Offset = (Y - P.Y) * C - (X - P.X) * S;
        const double Along = (X - P.X) * C + (Y - P.Y) * S;
        if (std::abs(Offset) > P.HalfWidth + 3. || std::abs(Along) < 1.e-6) break;
        P = Sample(P.DistanceM + Along / (1. - Offset * P.Curvature));
    }
    P.OffsetM = (Y - P.Y) * std::cos(P.YawRad) - (X - P.X) * std::sin(P.YawRad);
    P.Z -= P.OffsetM * std::tan(P.BankRad);
    P.X = X;
    P.Y = Y;
    return P;
}

double FRaceRoute::KerbHeightM(double BeyondEdgeM)
{
    // The visible 2.25 m kerb is a half sine sampled into four flat facets.
    const double X = (std::min)(BeyondEdgeM,2.25-BeyondEdgeM);
    if (X<=0.) return 0.;
    constexpr double Shoulder = .035*.7071067811865475;
    return X<.5625 ? Shoulder*X/.5625 : Shoulder+(.035-Shoulder)*(X/.5625-1.);
}

void FRaceWater::Advance(double LengthM, double Wetness, bool bRain, double Dt)
{
    Level = std::clamp(Wetness,0.,1.);
    if (Level==0. || LengthM<=0.)
    {
        Cleared.clear();
        Refill = 0.;
        return;
    }
    if (Cleared.empty())
    {
        Columns = std::clamp(int(std::ceil(LengthM/5.)),2,8192);
        PerMetre = Columns/LengthM;
        Cleared.resize(Rows*Columns);
    }
    if (bRain) Refill += .0011*Dt;
}

double FRaceWater::Sample(const FRacePoint& P, double TravelM)
{
    if (Cleared.empty() || P.HalfWidth<=0. || std::abs(P.OffsetM)>P.HalfWidth) return Level;
    const double X = Brands::Wrap(P.DistanceM*PerMetre,Columns);
    const double Y = (.5+.5*P.OffsetM/P.HalfWidth)*(Rows-1);
    const int I = (std::min)(int(X),Columns-1), J = (std::min)(int(Y),Rows-2);
    const double U = X-I, V = Y-J;
    // Sample before sweeping. Racing/WetTrack.cs used one patch per side;
    // divide its .18 sweep between the two axles. Refill lazily on contact.
    const double Amount = .09*(std::max)(TravelM,0.)*PerMetre;
    auto Read = [&](int K, double Weight)
    {
        const double Taken = (std::max)(0.,Cleared[K]-Refill);
        const double Depth = (std::max)(0.,Level-Taken);
        if (Amount>0. && Depth>0.) Cleared[K] = Refill+Taken+Amount*Weight*Depth*Depth;
        return Depth*Weight;
    };
    const int A = J*Columns+I, B = J*Columns+(I+1)%Columns;
    return Read(A,(1.-U)*(1.-V))+Read(B,U*(1.-V))+Read(A+Columns,(1.-U)*V)+Read(B+Columns,U*V);
}

FRacePoint FRaceRoute::ApplySurface(FRaceDynamics& Car, FRaceWater* Film, double TravelM) const
{
    const double C = std::cos(Car.YawRad), S = std::sin(Car.YawRad);
    for (int I = 0; I < 4; ++I)
    {
        auto& W = Car.Wheels[I];
        const double X = W.bWheelReleased ? W.Ground.LocalX : Car.Spec.Wheelbase * (I < 2 ? .5 : -.5);
        const double Y = W.bWheelReleased ? W.Ground.LocalY : Car.Spec.TrackWidth * (I % 2 ? .5 : -.5);
        const FRacePoint P = Project(Car.X + C * X - S * Y, Car.Y + S * X + C * Y);
        const double Relative = Car.YawRad - P.YawRad;
        const double Roll = std::tan(P.BankRad);
        W.Grade = P.Grade * std::cos(Relative) - Roll * std::sin(Relative);
        W.CrossGrade = -P.Grade * std::sin(Relative) - Roll * std::cos(Relative);
        const double Beyond = std::abs(P.OffsetM) - P.HalfWidth - (P.OffsetM > 0. ? PitExtensionM(P.DistanceM) : 0.);
        const bool bKerb = Beyond > 0. && Beyond <= 2.25 && (P.OffsetM < 0. ? P.bLeftKerb : P.bRightKerb);
        W.Surface = bKerb ? ERaceSurface::Kerb : Beyond > 0. ? ERaceSurface::Grass : ERaceSurface::Asphalt;
        W.KerbHeightM = bKerb ? KerbHeightM(Beyond) : 0.;
        if (Film)
        {
            const bool bLoaded = !W.bWheelReleased && W.LoadN>0. && W.GapM<=0. && Car.LiftM<=0.;
            W.Wetness = Film->Sample(P,bLoaded ? TravelM*std::abs(std::cos(Relative)) : 0.);
        }
    }
    return Project(Car.X, Car.Y);
}

FRaceInput FRaceRoute::Guide(const FRaceDynamics& Car, double TargetMps, double OffsetM) const
{
    // Trial driver uses the same pedals and rack as the player. No pose corrections.
    const FRacePoint Road = Project(Car.X, Car.Y);
    const double Speed = (std::max)(0., Car.ForwardMps);
    const double Look = 4. + .36 * Speed;
    const FRacePoint Aim = Sample(Road.DistanceM + Look,OffsetM);
    const double DX = Aim.X - Car.X, DY = Aim.Y - Car.Y;
    const double Right = DY * std::cos(Car.YawRad) - DX * std::sin(Car.YawRad);
    const double Curve = 2. * Right / (std::max)(1., DX * DX + DY * DY);
    const double Steer = std::atan(Car.Spec.Wheelbase * Curve) / Car.SteeringLimitRad();
    double Desired = std::clamp(TargetMps, 0., Car.Spec.TopMps);
    // Budget wet braking and corner entry for the weakest contact patch.
    // Dry laps retain the established target speeds and control inputs.
    double Traction = 1.;
    for (const auto& W : Car.Wheels)
    {
        // A released tyre retains its readings for the debris mesh. It no
        // longer sets the braking and corner-entry budget of the running car.
        if (W.bWheelReleased) continue;
        const double Water = std::clamp(W.Wetness,0.,1.);
        Traction = (std::min)(Traction,W.WaterFactor()*(1.+Water*(W.TreadFactor()-1.)));
    }
    const double Grip = Car.Spec.Grip * 9.80665 * Traction;
    const double Stop = .38 * Grip;
    for (double Ahead = 0.; Ahead < 12. + Desired * Desired / (2. * Stop); Ahead += 4.)
    {
        const double K = std::abs(Sample(Road.DistanceM + Ahead).Curvature);
        if (K < .0001) continue;
        const double Limit = std::sqrt(.53 * Grip / K + 2. * Stop * (std::max)(0., Ahead - Look));
        Desired = (std::min)(Desired, Limit);
    }
    double Request = 1.45 * (Desired - Speed) + .16 + 9.80665 * Road.Grade;
    // Feed forward only the water resistance on the current loaded patches.
    double LoadedN = 0., WaterDrag = 0.;
    for (const auto& W : Car.Wheels)
    {
        LoadedN += W.LoadN + W.Ground.LoadN;
        WaterDrag += W.LoadN * W.WaterDragMps2(Speed);
    }
    if (LoadedN>0.) Request += WaterDrag / LoadedN;
    if (Traction < 1.)
    {
        // Reserve lateral force on the driven axle when accelerating out of a bend.
        const double Front = Car.Spec.FrontDriveShare;
        const double Driven = Front>0. && Front<1. ? 1. :
            (Front>0. ? Car.Spec.FrontShare : 1.-Car.Spec.FrontShare);
        Request = (std::min)(Request,.72*Grip*Driven);
    }
    return {std::clamp(Request * Car.Spec.MassKg / Car.Spec.DriveN, 0., 1.),
            std::clamp(-Request / Grip, 0., 1.), std::clamp(Steer, -1., 1.)};
}
}
