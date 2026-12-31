#pragma once

#include "RaceRoute.h"
#include <cmath>

namespace TrackLab
{
// Generated safety layout for this preview. The shared pit modules have their
// own visible meshes. All other rails use the same boxes for visuals and hits.
struct FRaceSafety
{
    static constexpr int PitWall = 50000, Garage = 60000;
    std::vector<FRaceBarrier> Walls;
    void Build();

    template<class Emit>
    void Nearby(const FRaceDynamics& Car, Emit Add) const
    {
        // Advance accepts up to 250 ms. Include a full frame of travel, the
        // furthest rotated corner, and a margin for acceleration and yaw.
        const auto& S = Car.Spec;
        const double Range = .25 * std::hypot(Car.ForwardMps,Car.RightMps) +
            std::hypot(S.HalfLength + std::abs(S.CentreOffsetM), S.HalfWidth) + 2.;
        for (const auto& W : Walls)
        {
            const double X = W.X-Car.X, Y = W.Y-Car.Y;
            const double Reach = Range+W.HalfLength+W.HalfWidth;
            if (X*X+Y*Y <= Reach*Reach) Add(W);
        }
    }
};
}
