#pragma once

#include "RaceDynamics.h"

namespace TrackLab
{
enum class ERecoveryCue { Silent, Park, Flatbed, Secured, Cancel };
enum class ERecoveryStage { Driving, Confirm, Braking, Approach, Lift, Return, Unload, Garage };

// Owned by the player. Freeze the clock with the rest of the session when paused.
// Reinitialise on ResetRun, never when resuming the menu or changing camera.
struct FRaceRecovery
{
    ERecoveryStage Stage = ERecoveryStage::Driving;
    double Seconds = 0.; // local to Stage
    bool bSkip = false, bAdvised = false;
    enum class ECall { None, Resume, Stop, Dispatch };
    ECall Call = ECall::None;

    bool Committed() const { return Stage >= ERecoveryStage::Braking; }
    bool Parked() const { return Stage >= ERecoveryStage::Approach; }

    bool Ask(bool bAllowed)
    {
        if (!bAllowed || Stage != ERecoveryStage::Driving) return false;
        Stage = ERecoveryStage::Confirm;
        return true;
    }

    bool Decide(bool bAccept, bool bAllowed, double SpeedMps = 0.)
    {
        if (Stage != ERecoveryStage::Confirm) return false;
        Stage = bAccept && bAllowed ? ERecoveryStage::Braking : ERecoveryStage::Driving;
        Seconds = 0.;
        if (Committed() && !bAdvised && SpeedMps>.15) Call = ECall::Resume;
        return Committed();
    }

    // DriverTowRadio: let the mix resume after either confirmation UI.
    // Dispatch the truck immediately but never cut off the stop instruction.
    ERecoveryCue Radio(ERecoveryCue Event, double VoiceLeft)
    {
        if (!Committed() || Event==ERecoveryCue::Cancel) return Event;
        if (bSkip) return ERecoveryCue::Silent;
        if (Event==ERecoveryCue::Flatbed) Call = ECall::Dispatch;
        switch (Call)
        {
        case ECall::Resume: Call = ECall::Stop; return ERecoveryCue::Silent;
        case ECall::Stop: Call = ECall::None; return ERecoveryCue::Park;
        case ECall::Dispatch:
            if (VoiceLeft>0.) return ERecoveryCue::Silent;
            Call = ECall::None;
            return ERecoveryCue::Flatbed;
        default: return Event;
        }
    }

    void Skip()
    {
        if (Committed() && Stage != ERecoveryStage::Garage) bSkip = true;
    }

    // Use this for the player's solver input while braking, including AdvancePair.
    static FRaceInput Brake() { return {0.,1.,0.,false,false}; }

    double Duration() const
    {
        // Original requested-tow sequence starts at 6.4 s, without an accident replay.
        switch (Stage)
        {
        case ERecoveryStage::Approach: return 2.7;
        case ERecoveryStage::Lift: return 4.2;
        case ERecoveryStage::Return: return 4.6;
        case ERecoveryStage::Unload: return 2.5;
        default: return 0.;
        }
    }

    double Progress() const { return Duration()>0. ? std::clamp(Seconds/Duration(),0.,1.) : 0.; }

    // Call once after resolving impacts. Park is advice, never permission to retire the car.
    // Once parked, hold simulation at the pickup pose and advance only this visual clock.
    ERecoveryCue Step(FRaceDynamics& Car, double Dt, bool bCanAdvise)
    {
        if (!(Dt>0.) || !std::isfinite(Dt)) return ERecoveryCue::Silent;
        Dt = (std::min)(Dt,.1);
        if (Stage == ERecoveryStage::Driving)
        {
            if (bAdvised || !bCanAdvise) return ERecoveryCue::Silent;
            Seconds = Car.HasUnsafeWheel() ? Seconds + Dt : 0.;
            if (Seconds >= .48)
            {
                bAdvised = true;
                return ERecoveryCue::Park;
            }
        }
        else if (Stage == ERecoveryStage::Braking)
        {
            // Require a settled chassis. Don't attach the moving car, including reverse or a spin.
            const bool Still = Car.SpeedMps <= .15 && std::abs(Car.YawRate) <= .10 &&
                               Car.LiftM <= .001 && std::abs(Car.VerticalMps) <= .15;
            Seconds = Still ? Seconds + Dt : 0.;
            if (Seconds + 1.e-9 >= .25)
            {
                Car.SetSpeed(0.);
                Seconds = 0.;
                Stage = bSkip ? ERecoveryStage::Garage : ERecoveryStage::Approach;
                return bSkip ? ERecoveryCue::Cancel : ERecoveryCue::Flatbed;
            }
        }
        else if (Parked() && Stage != ERecoveryStage::Garage)
        {
            if (bSkip)
            {
                Seconds = 0.;
                Stage = ERecoveryStage::Garage;
                return ERecoveryCue::Cancel;
            }
            Seconds += Dt;
            if (Seconds + 1.e-9 >= Duration())
            {
                Seconds = (std::max)(0.,Seconds-Duration());
                switch (Stage)
                {
                case ERecoveryStage::Approach: Stage = ERecoveryStage::Lift; break;
                case ERecoveryStage::Lift: Stage = ERecoveryStage::Return; return ERecoveryCue::Secured;
                case ERecoveryStage::Return: Stage = ERecoveryStage::Unload; break;
                case ERecoveryStage::Unload: Stage = ERecoveryStage::Garage; Seconds = 0.; break;
                default: break;
                }
            }
        }
        return ERecoveryCue::Silent;
    }
};
}
