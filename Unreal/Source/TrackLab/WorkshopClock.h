#pragma once

#include <algorithm>
#include <array>
#include <cmath>

namespace TrackLab
{
// Disposable test-drive session. All distances are relative to the painted
// stripe, which may be on a pinned straight anywhere in the editable loop.
struct FWorkshopClock
{
    int Laps = 0, Sector = 0;
    bool bFlying = false, bInvalid = false;
    double Live = 0., Last = 0., Best = 0.;
    std::array<double,3> LastSplits{};

    bool Enabled() const { return Length>0.; }

    void Begin(bool GridPlaced, double LengthM, double StripeM)
    {
        *this = {};
        if (GridPlaced && LengthM>100. && StripeM>=0. && StripeM<LengthM)
        {
            Length = LengthM;
            Stripe = StripeM;
        }
    }

    void Step(double Station, double Speed, double Dt, bool OnRoad)
    {
        if (!Enabled() || Dt<=0.) return;
        const double From = Previous;
        Previous = Station-Stripe;
        if (Previous<0.) Previous += Length;
        const double Advance = std::remainder(Previous-From,Length);
        Live += Dt;
        // Reject nearest-segment jumps on crossing roads, reversing and cuts.
        if (!OnRoad || Advance<-.01 || Advance>std::clamp(3.*Speed*Dt,5.,15.))
        {
            bInvalid = true;
            bFlying = bApproach = false;
            return;
        }
        if (Advance<=0.) return;
        // A short reverse across the line and back must not arm a flying lap.
        if (Previous>=2.*Length/3. && Previous<Length-5.) bApproach = true;
        const bool Crossing = Previous<From;
        if (!Crossing && (!bFlying || Sector==2)) return;
        const double Gate = Crossing ? Length : (Sector+1)*Length/3.;
        if (!Crossing && (From>=Gate || Previous<Gate)) return;
        const double Residual = Dt*std::clamp((From+Advance-Gate)/Advance,0.,1.);
        const double Time = Live-Residual;
        if (!Crossing)
        {
            Splits[Sector++] = Time-LastGate;
            LastGate = Time;
            return;
        }
        if (bFlying && Sector==2 && bApproach)
        {
            Splits[2] = Time-LastGate;
            LastSplits = Splits;
            Last = Time;
            if (!Laps || Last<Best) Best = Last;
            ++Laps;
        }
        bFlying = bApproach;
        bInvalid = bApproach = false;
        Sector = 0;
        Live = Residual;
        LastGate = 0.;
    }

private:
    double Length = 0., Stripe = 0., Previous = 0., LastGate = 0.;
    std::array<double,3> Splits{};
    bool bApproach = false;
};
}
