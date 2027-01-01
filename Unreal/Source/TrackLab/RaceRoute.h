#pragma once

#include "RaceDynamics.h"
#include <cstdint>

namespace TrackLab
{
// Metres east and south of the venue origin. Elevation is above 114 m ODN.
// Distance is measured from the timing line, with positive offsets to the right.
struct FRacePoint
{
    double X = 0., Y = 0., Z = 0., YawRad = 0., Grade = 0., BankRad = 0., Curvature = 0.;
    double HalfWidth = 0., DistanceM = 0., OffsetM = 0.;
    bool bLeftKerb = false, bRightKerb = false;
};

// One film per live session. Both cars displace water on the same road.
class FRaceWater
{
public:
    void Advance(double LengthM, double Wetness, bool bRain, double Dt);
    double Sample(const FRacePoint& Patch, double TravelM = 0.);

private:
    static constexpr int Rows = 25; // half-metre cells across a 12 m road
    int Columns = 0;
    double PerMetre = 0., Level = 0., Refill = 0.;
    std::vector<double> Cleared;
};

struct FRaceRoute
{
    bool bGP = false;
    double LengthM() const;
    std::uint64_t TimingFingerprint() const;
    std::array<double,2> SectorGatesM() const;
    double SplitM() const;
    double MergeM() const;
    double PitExtensionM(double DistanceM) const;
    static double KerbHeightM(double BeyondEdgeM);
    FRacePoint Sample(double DistanceM, double OffsetM = 0.) const;
    FRacePoint Project(double X, double Y) const;
    FRacePoint ApplySurface(FRaceDynamics& Car, FRaceWater* Film = nullptr, double TravelM = 0.) const;
    FRaceInput Guide(const FRaceDynamics& Car, double TargetMps = 22., double OffsetM = 0.) const;
};
}
