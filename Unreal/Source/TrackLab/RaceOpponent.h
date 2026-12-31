#pragma once

#include "RaceRoute.h"

namespace TrackLab
{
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
