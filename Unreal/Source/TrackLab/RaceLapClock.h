#pragma once

#include "RaceRoute.h"

namespace TrackLab
{
// Mirrors HotLap.UpdateClock. Publish splits only when the full lap is clean.
struct FRaceLapClock
{
    enum class EGate { None, Invalid, Start, Complete };
    std::array<double,3> LastSectors{}, BestSectors{};
    bool bFinishRequested = false, bFinished = false, bLastCrossingTimed = false;
    double GateTime = 0.;

    void Invalidate() { Sector = -1; }

    // Round at the timing beams, so the three displayed splits add up to
    // the actual lap to the millisecond. Best sectors may span different laps.
    static long long Milliseconds(double Seconds) { return std::llround(1000.*Seconds); }
    std::array<double,3> DisplaySplits() const
    {
        const auto First = Milliseconds(LastSectors[0]);
        const auto Second = Milliseconds(LastSectors[0]+LastSectors[1]);
        const auto Finish = Milliseconds(LastSectors[0]+LastSectors[1]+LastSectors[2]);
        return {First*.001,(Second-First)*.001,(Finish-Second)*.001};
    }

    EGate Step(const FRaceRoute& Route, const FRacePoint& Road, const FRaceDynamics& Car,
               double PreviousM, double Delta, double Elapsed, double Dt)
    {
        if (bFinished) return EGate::None;
        const double Length = Route.LengthM();
        // Preserve the fixed-step timing rules even if a barrier strike leaves
        // all four tyres on the racing surface. Never time a recovery lap.
        const double Limit = std::clamp(3.*Car.SpeedMps*Dt,5.,15.);
        if (Car.bBarrierContact || Car.HasUnsafeWheel() || std::abs(Delta)>Limit ||
            (Delta<0. && PreviousM<Road.DistanceM) || !WithinLimits(Route,Road,Car))
        {
            Invalidate();
            if (Delta>0. && Road.DistanceM<PreviousM) bLastCrossingTimed=false;
            return EGate::Invalid;
        }
        if (Delta<=0.) return EGate::None;
        const bool bLine = Road.DistanceM < PreviousM;
        if (!bLine && (Sector<0 || Sector==2)) return EGate::None;
        const double Gate = bLine ? Length : Route.SectorGatesM()[Sector];
        if (!bLine && (PreviousM>=Gate || Road.DistanceM<Gate)) return EGate::None;
        // The frame after the line already includes part of the next lap.
        const double Time = Elapsed - Dt*std::clamp((PreviousM+Delta-Gate)/Delta,0.,1.);
        if (Sector>=0) Pending[Sector] = Time-GateTime;
        GateTime = Time;
        if (!bLine)
        {
            ++Sector;
            return EGate::None;
        }
        bLastCrossingTimed = Sector==2;
        Sector = 0;
        if (!bLastCrossingTimed) return EGate::Start;
        LastSectors = Pending;
        for (int I=0; I<3; ++I)
            if (BestSectors[I]<=0. || Pending[I]<BestSectors[I]) BestSectors[I] = Pending[I];
        bFinished = bFinishRequested;
        return EGate::Complete;
    }

private:
    int Sector = -1;
    std::array<double,3> Pending{};

    static bool WithinLimits(const FRaceRoute& Route, const FRacePoint& P, const FRaceDynamics& Car)
    {
        // The Brands pit apron is driveable but its timing-line crossing never counts.
        if (P.OffsetM>=6.62 && Route.PitExtensionM(P.DistanceM)>0.) return false;
        const auto& Spec = Car.Spec;
        const double Reach = Spec.HalfWidth+.5*Spec.Wheelbase;
        const double Offset = std::abs(P.OffsetM);
        if (Offset > P.HalfWidth+Reach) return false;
        // Match TyreContact.WithinLimits at the painted boundary, including yaw.
        if (Offset <= P.HalfWidth-.05-Reach) return true;
        const double C = std::cos(Car.YawRad), S = std::sin(Car.YawRad);
        for (int I=0; I<4; ++I)
        {
            const double X = (I<2 ? .5 : -.5)*Spec.Wheelbase;
            const double Y = (I%2 ? 1. : -1.)*Spec.HalfWidth;
            const auto Contact = Route.Project(Car.X+C*X-S*Y,Car.Y+S*X+C*Y);
            if (std::abs(Contact.OffsetM)<=Contact.HalfWidth-.049) return true;
        }
        return false;
    }
};
}
