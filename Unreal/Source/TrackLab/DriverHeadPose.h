#pragma once

#include "CoreMinimal.h"
#include "RaceDynamics.h"
#include <cmath>

namespace TrackLab
{
// DriverHead vertices are in chassis space (cm). Loads and steering already
// have fixed-step smoothing. Repeated presentation passes must not advance them.
inline FTransform DriverHeadPose(const FRaceDynamics& Car, const FTransform& Frame, bool bNeutral)
{
    const bool bCup = Car.Chassis == ERaceModel::FunCup;
    if (bNeutral || Car.SpeedMps <= 0. || (!bCup && (Car.Chassis != ERaceModel::GT ||
        Car.BodyVariant != ERaceBody::Default))) return Frame;

    const double Moving = FMath::SmoothStep(0.,4.,Car.SpeedMps);
    const double Side = Moving * FMath::Clamp(Car.LateralG()/2.5,-1.,1.);
    const double Surge = Moving * FMath::Clamp(Car.LongitudinalG()/2.,-1.,1.);
    const double Turn = Moving * FMath::Clamp(Car.SteeringRad/Car.SteeringLimitRad(),-1.,1.);
    const FVector Neck = bCup ? FVector(-5.9,-26.8,99.6) : FVector(-22.5,-34.3,81.);
    const FQuat Tilt = FRotator(2.*Surge,5.5*Turn+1.5*Side,-2.*Side).Quaternion();
    // Extend the neck by up to 7.4 mm so the lower shell clears the harness.
    const double Lift = std::hypot(.51*Surge,.40*Side) + .09*FMath::Abs(Turn);
    return FTransform(Tilt,Neck-Tilt.RotateVector(Neck)+FVector(0,0,Lift)) * Frame;
}
}
