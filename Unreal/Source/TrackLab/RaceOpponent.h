#pragma once

#include "RaceRoute.h"
#include <optional>

namespace TrackLab
{
// Race order uses signed progress along the course. The opponent's local
// avoidance gap wraps at half a lap, so it cannot tell which car is leading.
struct FRaceProgress
{
    std::optional<double> Metres;

    void Anchor(const FRaceRoute& Route, const FRacePoint& Road, int Laps)
    {
        Metres = Laps * Route.LengthM() + Road.DistanceM;
    }
    void Advance(double DeltaM) { if (Metres) *Metres += DeltaM; }

    std::optional<double> LeadM(const FRaceProgress& Other) const
    {
        if (!Metres || !Other.Metres) return {};
        const double Gap = *Metres - *Other.Metres;
        return std::abs(Gap)<.05 ? 0. : Gap; // level to the displayed decimetre
    }
};

// One local rival. Reset with Brain = {} on each grid start.
struct FRaceOpponent
{
    double OffsetM = 0., GapM = 0.;
    int PassSide = 0;
    bool bFollowing = false;
    FRaceInput Controls(const FRaceRoute& Route, const FRaceDynamics& Self, const FRacePoint& Road,
                        const FRaceDynamics& Player, const FRacePoint& Traffic, double Dt,
                        bool bAllowPassing = true);
};
}
