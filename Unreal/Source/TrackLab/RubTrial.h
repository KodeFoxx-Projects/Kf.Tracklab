#pragma once

#include "RaceDynamics.h"

namespace TrackLab::RubTrial
{
constexpr double StartX = -16., Speed = 8.;

inline FRaceBarrier Stack(const FRaceSpec& Spec, int Side)
{
    // The existing 3 m tyre stack lies parallel to the travel direction.
    return {1,0.,Side*(Spec.HalfWidth+.4115+.09),.4115,1.5,1.5707963267948966};
}

inline FRaceInput Controls(const FRaceDynamics& Car, int Side, double Age)
{
    // Keep rolling until the front clears the stack, then steer the flank
    // against its downstream edge. Recover on the same pedals as a player.
    const bool Approaching = Age<0. && Car.X<2.;
    return FRaceInput::Driver(Car.ForwardMps,Approaching ? .05 : 0.,false,
        Age>.30 ? .36 : 0.,Approaching && Car.X>-.50 ? Side*.60 : 0.,false);
}
}
