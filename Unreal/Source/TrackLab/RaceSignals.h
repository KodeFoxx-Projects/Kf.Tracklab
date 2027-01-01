#pragma once

#include "RaceRoute.h"

namespace TrackLab
{
enum class ERaceFlag { None, Green, White, Yellow, DoubleYellow, Warning, Mechanical, Black, Red, Chequered };

struct FRaceNotice
{
    ERaceFlag Flag = ERaceFlag::None;
    int Sector = 0;
    bool bRival = false;
};

// One state per car. Only an on-track hazard is shared with the other driver.
// A change of driver, a pause or a camera cut must never clear a pit order.
struct FRaceSignals
{
    bool bPitRequested = false, bWrongWay = false;
    bool BlockTiming() const { return Stop != ERaceFlag::None; }

    FRaceNotice Notice(const FRaceSignals* Rival, bool bFinished) const
    {
        using F = ERaceFlag;
        if (bFinished) return {F::Chequered};
        if (Rival && !BlockTiming() && !bWrongWay && Hazard!=F::DoubleYellow)
        {
            const F Other = Rival->Hazard;
            if (Other==F::DoubleYellow || (Hazard==F::None && Other!=F::None))
                return {Other,Rival->Sector,true};
        }
        return {Flag,Hazard==Flag ? Sector : 0};
    }

    void Step(const FRaceRoute& Route, const FRacePoint& P, const FRaceDynamics& Car, double Dt)
    {
        using F = ERaceFlag;
        if (!(Dt>0.)) return;
        const bool bInPit = P.OffsetM>=6.62 && Route.PitExtensionM(P.DistanceM)>0.;
        if (Car.SpeedMps>=4. || !Car.Impacts.empty()) bLaunched = true;
        const bool bRunning = bLaunched && !bInPit;
        Slow = bRunning && Car.SpeedMps<4. ? Slow+Dt : 0.;
        const double Heading = std::cos(Car.YawRad-P.YawRad)*(Car.ForwardMps<0. ? -1. : 1.);
        Wrong = bRunning && Car.SpeedMps>4. && Heading<-.5 ? Wrong+Dt : 0.;
        bWrongWay = Wrong>.4+1.e-9;
        if (Wrong>6.+1.e-9 && Stop==F::None) Stop = F::Black;

        // A real failed suspension or missing wheel requires recovery. A bent
        // upright or torn panel warrants inspection, not an automatic tow.
        if (Car.HasUnsafeWheel()) Stop = F::Red;
        Impact -= Dt;
        Clear -= Dt;
        Warning -= Dt;
        for (const auto& Hit : Car.Impacts)
        {
            const auto& Parts = Car.Wheels[Hit.Corner].Parts;
            const bool bDamage = Parts.Suspension!=ESuspensionStage::Intact ||
                Parts.Panel!=EPanelStage::Attached || Hit.bWheelReleased || Hit.bPanelReleased;
            bMechanical |= bDamage;
            if (bDamage || Impact<=0. || !bMajor)
            {
                bMajor = bDamage;
                Impact = bMajor ? 3. : 2.;
            }
        }
        bPitRequested = BlockTiming() || bMechanical;

        const bool bKerb = P.OffsetM<0. ? P.bLeftKerb : P.bRightKerb;
        const bool bOutside = bRunning && std::abs(P.OffsetM)>P.HalfWidth+(bKerb ? 2.25 : 0.);
        if (bOff && !bOutside && !bInPit) Warning = 3.8;
        bOff = bOutside;

        const F Previous = Hazard;
        const bool bDouble = (Impact>0. && bMajor) || Slow>2.5+1.e-9 || Stop==F::Red;
        Hazard = !bRunning ? F::None : bDouble ? F::DoubleYellow :
            Impact>0. || bOff || bWrongWay ? F::Yellow : Slow>.75+1.e-9 ? F::White : F::None;
        if (Hazard==F::None)
        {
            if (Previous==F::Yellow || Previous==F::DoubleYellow) Clear = 1.6;
            Sector = 0;
        }
        else if (!Sector || (Previous==F::White && Hazard!=F::White))
        {
            const auto Gates = Route.SectorGatesM();
            Sector = P.DistanceM<Gates[0] ? 1 : P.DistanceM<Gates[1] ? 2 : 3;
        }
        // Keep a serious impact local and yellow for three seconds before
        // giving its driver a red. Others still need the obstruction warning.
        Flag = Impact>0. && bMajor && !bInPit ? F::DoubleYellow :
            BlockTiming() ? Stop : Hazard!=F::None ? Hazard :
            bInPit ? F::None : bMechanical ? F::Mechanical :
            Clear>0. ? F::Green : Warning>0. ? F::Warning : F::None;
    }

private:
    ERaceFlag Flag = ERaceFlag::None, Hazard = ERaceFlag::None, Stop = ERaceFlag::None;
    int Sector = 0;
    double Wrong = 0., Slow = 0., Clear = 0., Warning = 0., Impact = 0.;
    bool bLaunched = false, bOff = false, bMechanical = false, bMajor = false;
};
}
