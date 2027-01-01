#pragma once

#include "CoreTypes.h"
#include "RaceDynamics.h"

namespace TrackLab
{
struct FTyreReadout
{
    enum class EState { Critical, Warning, Cold, Ready };
    double Life;
    const TCHAR* Label;
    EState State;

    static FTyreReadout From(const FRaceWheel& Wheel)
    {
        // v0.7 TyreAt treats lock damage separately from ordinary wear.
        const double LifeLeft = (1.-Wheel.Wear)*(1.-Wheel.LockDamage);
        if (Wheel.bWheelReleased) return {0., TEXT("Lost"), EState::Critical};
        if (Wheel.Parts.Suspension==ESuspensionStage::Broken) return {LifeLeft, TEXT("Broken"), EState::Critical};
        if (Wheel.Parts.Suspension==ESuspensionStage::Bent) return {LifeLeft, TEXT("Bent"), EState::Warning};
        if (Wheel.LockDamage>.48 || LifeLeft<.08) return {LifeLeft, TEXT("Refit"), EState::Warning};
        if (Wheel.LockDamage>.05) return {LifeLeft, TEXT("Flat spot"), EState::Warning};
        if (Wheel.Pickup.Total()>.18f) return {LifeLeft, TEXT("Dirty"), EState::Warning};
        if (LifeLeft<.2) return {LifeLeft, TEXT("Worn"), EState::Warning};
        const double Window = Wheel.TemperatureC+(89.-Wheel.TyreRates().OptimumC);
        if (Window<65.) return {LifeLeft, TEXT("Cold"), EState::Cold};
        if (Window>110.) return {LifeLeft, TEXT("Hot"), EState::Warning};
        return {LifeLeft, TEXT("Ready"), EState::Ready};
    }
};
}
