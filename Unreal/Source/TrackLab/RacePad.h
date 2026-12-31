#pragma once

#include <algorithm>
#include <cmath>

namespace TrackLab
{
// Percentages in the local profile, normalized travel at the input boundary.
struct FPadAxis
{
    int Dead = 4, Full = 100, Curve = 100;

    void Clamp()
    {
        Dead = std::clamp(Dead,0,45);
        Full = std::clamp(Full,55,100);
        Curve = std::clamp(Curve,50,200);
    }

    double Shape(double Travel) const
    {
        if (!std::isfinite(Travel)) return 0.;
        const double Unit = std::clamp((std::abs(Travel)-Dead*.01)/((Full-Dead)*.01),0.,1.);
        return std::copysign(Curve==100 ? Unit : std::pow(Unit,Curve*.01),Travel);
    }
};

struct FRacePad
{
    FPadAxis Axes[3] = {{12,100,100},{},{}};
    int Axis = 0;
    enum class EDrift { Idle, Measuring, Review, Movement, Disconnected, Cancelled, Applied };
    EDrift Drift = EDrift::Idle;
    double Elapsed = 0., Peak = 0., LastSample = 0.;

    int Suggestion() const { return 1 + int(std::ceil(Peak*100.-.000001)); }

    void Sample(double Raw, double Dt, bool bAttached, bool bFocused)
    {
        if (Drift!=EDrift::Measuring && Drift!=EDrift::Review) return;
        if (!bAttached) { Drift=EDrift::Disconnected; return; }
        if (!bFocused || Dt>.5 || !std::isfinite(Raw)) { Drift=EDrift::Cancelled; return; }
        Elapsed += std::clamp(Dt,0.,.1);
        if (Drift==EDrift::Review)
        {
            if (Elapsed>=15.) Drift=EDrift::Cancelled;
            return;
        }
        Peak = (std::max)(Peak,std::abs(Raw));
        if (Peak>.15000001) Drift=EDrift::Movement;
        else if (Elapsed>=2.-1.e-6) { Drift=EDrift::Review; Elapsed=0.; }
    }
};
}
