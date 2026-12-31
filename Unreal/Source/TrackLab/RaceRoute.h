#pragma once

#include "RaceDynamics.h"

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

struct FRaceRoute
{
    bool bGP = false;
    double LengthM() const;
    double SplitM() const;
    double MergeM() const;
    double PitExtensionM(double DistanceM) const;
    static double KerbHeightM(double BeyondEdgeM);
    FRacePoint Sample(double DistanceM, double OffsetM = 0.) const;
    FRacePoint Project(double X, double Y) const;
    FRacePoint ApplySurface(FRaceDynamics& Car) const;
    FRaceInput Guide(const FRaceDynamics& Car, double TargetMps = 22., double OffsetM = 0.) const;
};
}
