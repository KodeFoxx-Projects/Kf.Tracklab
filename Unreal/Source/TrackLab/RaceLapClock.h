#pragma once

#include "RaceRoute.h"

namespace TrackLab
{
enum class ELapOwner { None, AI, You, Assisted };
enum class ETimingResult { None, Fastest, Personal, Equal, Slower };

// The current car's session tower. The guide and driver share a car.
// A physical rival has its own clock. Persistent driver PBs live elsewhere.
struct FRaceLapClock
{
    enum class EGate { None, Invalid, Start, Complete };
    struct FColumn
    {
        double BestLap = 0.;
        std::array<double,3> BestSectors{};
    } You, AI;
    ELapOwner LiveOwner = ELapOwner::None, LastOwner = ELapOwner::None, BestOwner = ELapOwner::None;
    std::array<ETimingResult,4> Results{}; // Lap, S1, S2, S3
    std::array<double,3> LastSectors{}, BestSectors{}, LatestSectors{};
    bool bFinishRequested = false, bFinished = false, bLastCrossingTimed = false;
    double GateTime = 0.;

    bool bInterrupted = false;
    int ActiveSector() const { return Sector; }
    void Invalidate()
    {
        // Never leave a provisional time alongside a later valid lap.
        for (int I=0; I<Sector; ++I) Results[I+1] = ETimingResult::None;
        if (Sector>0) LatestSectors = LastSectors;
        if (Sector>=0) bInterrupted = true;
        Sector = -1;
        LiveOwner = ELapOwner::None;
    }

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

    // A provisional sector belongs to the new lap. Leave the other rows
    // on the prior lap and use its original beam rounding until replaced.
    std::array<double,3> DisplayLatest() const
    {
        auto Values = DisplaySplits();
        if (Sector>0) Values[0] = Milliseconds(LatestSectors[0])*.001;
        if (Sector>1)
            Values[1] = (Milliseconds(LatestSectors[0]+LatestSectors[1])-Milliseconds(LatestSectors[0]))*.001;
        return Values;
    }

    EGate Step(const FRaceRoute& Route, const FRacePoint& Road, const FRaceDynamics& Car,
               double PreviousM, double Delta, double Elapsed, double Dt, ELapOwner Owner = ELapOwner::None)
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
        if (Sector>=0 && Dt>0. && Owner!=LiveOwner)
        {
            // Even a single frame of handover spoils the entire solo column.
            LiveOwner = LiveOwner==ELapOwner::None ? Owner : ELapOwner::Assisted;
            if (LiveOwner==ELapOwner::Assisted)
                for (int I=0; I<Sector; ++I) Results[I+1] = ETimingResult::None;
        }
        if (Delta<=0.) return EGate::None;
        const bool bLine = Road.DistanceM < PreviousM;
        if (!bLine && (Sector<0 || Sector==2)) return EGate::None;
        const double Gate = bLine ? Length : Route.SectorGatesM()[Sector];
        if (!bLine && (PreviousM>=Gate || Road.DistanceM<Gate)) return EGate::None;
        // The frame after the line already includes part of the next lap.
        const double Time = Elapsed - Dt*std::clamp((PreviousM+Delta-Gate)/Delta,0.,1.);
        auto* Solo = LiveOwner==ELapOwner::You ? &You : LiveOwner==ELapOwner::AI ? &AI : nullptr;
        if (Sector>=0)
        {
            LatestSectors[Sector] = Time-GateTime;
            Results[Sector+1] = Solo ? Compare(LatestSectors[Sector],Solo->BestSectors[Sector],BestSectors[Sector]) :
                ETimingResult::None;
        }
        GateTime = Time;
        if (!bLine)
        {
            ++Sector;
            return EGate::None;
        }
        bLastCrossingTimed = Sector==2;
        const auto CompletedOwner = LiveOwner;
        if (!bLastCrossingTimed) Invalidate();
        Sector = 0;
        bInterrupted = false;
        LiveOwner = Owner;
        if (!bLastCrossingTimed) return EGate::Start;
        LastSectors = LatestSectors;
        LastOwner = CompletedOwner;
        const double Lap = LastSectors[0]+LastSectors[1]+LastSectors[2];
        Results[0] = Solo ? Compare(Lap,Solo->BestLap,Leader) : ETimingResult::None;
        if (Leader<=0. || Lap<Leader)
        {
            Leader = Lap;
            BestOwner = LastOwner;
        }
        if (Solo) Improve(Solo->BestLap,Lap);
        for (int I=0; I<3; ++I)
        {
            Improve(BestSectors[I],LastSectors[I]);
            if (Solo) Improve(Solo->BestSectors[I],LastSectors[I]);
        }
        bFinished = bFinishRequested;
        return EGate::Complete;
    }

private:
    int Sector = -1;
    double Leader = 0.;

    static void Improve(double& Best, double Value)
    {
        if (Best<=0. || Value<Best) Best = Value;
    }

    // Compare with the previous leaders at the precision shown by this HUD.
    static ETimingResult Compare(double Value, double Own, double Fastest)
    {
        using R = ETimingResult;
        const auto Ms = Milliseconds(Value);
        if (Value<=0.) return R::None;
        if (Fastest<=0. || Ms<Milliseconds(Fastest)) return R::Fastest;
        if (Ms==Milliseconds(Fastest) || (Own>0. && Ms==Milliseconds(Own))) return R::Equal;
        if (Own<=0.) return R::None;
        return Ms<Milliseconds(Own) ? R::Personal : R::Slower;
    }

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
