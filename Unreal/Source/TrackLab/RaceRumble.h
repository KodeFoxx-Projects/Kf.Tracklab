#pragma once

#include "RaceDynamics.h"
#include <algorithm>
#include <cmath>

namespace TrackLab
{
// The large motor carries the impact tail. The small motor follows tyre
// contact so lifting off a kerb or unlocking the brakes stops it immediately.
struct FRaceRumble
{
    double Crash = 0.;
    struct FOutput { float Large, Small; };

    FOutput Step(const FRaceDynamics& Car, double Dt, int Percent)
    {
        const auto Unit = [](double X) { return std::clamp(X, 0., 1.); };
        Crash *= std::exp(-Dt / .075);
        for (const auto& Hit : Car.Impacts)
            Crash = (std::max)(Crash, std::sqrt(Unit((Hit.LostJ - 500.) / 85000.)));
        if (Crash < .02) Crash = 0.;

        const double StaticN = Car.Spec.MassKg * 9.81 / 4.;
        double Kerb = 0., Lock = 0.;
        for (const auto& Wheel : Car.Wheels)
        {
            if (Wheel.bWheelReleased || Wheel.LoadN <= 0.) continue;
            if (Wheel.Surface == ERaceSurface::Kerb)
                Kerb = (std::max)(Kerb, Unit(Wheel.KerbHeightM / .035) * Unit(Wheel.LoadN / StaticN));
            const auto& Slip = Wheel.PeakSlip;
            if (Slip.bLocked && Wheel.BrakeN > 0.)
                Lock = (std::max)(Lock, Unit(Slip.LoadN / StaticN) * Unit((Slip.SpeedMps - 2.) / 10.));
        }
        Kerb *= Unit((Car.SpeedMps - 1.) / 14.);
        const double Scale = Unit(Percent * .01);
        return {float(Scale * (std::max)(Crash, .31 * Kerb)),
                float(Scale * (std::max)({.66 * Crash * Crash, .36 * Kerb, .52 * Lock}))};
    }
};
}
