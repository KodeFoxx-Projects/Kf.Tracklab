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
    if (bNeutral || Car.SpeedMps <= 0.) return Frame;
    FVector Neck;
    if (Car.Chassis == ERaceModel::GT && Car.BodyVariant == ERaceBody::Default)
        Neck = FVector(-22.5,-34.3,81.);
    else if (Car.Chassis == ERaceModel::FunCup)
        Neck = FVector(-5.9,-26.8,99.6);
    else if (Car.Chassis == ERaceModel::Vela && Car.BodyVariant == ERaceBody::Default)
        Neck = FVector(-15.9,0.,65.2);
    else if (Car.Chassis == ERaceModel::Vela && Car.BodyVariant == ERaceBody::Montier)
        Neck = FVector(-15.9,0.,69.2);
    else if (Car.Chassis == ERaceModel::Ridgeback)
        Neck = FVector(-1.4,0.,269.8);
    else if (Car.Chassis == ERaceModel::Ironvale)
    {
        switch (Car.BodyVariant)
        {
        case ERaceBody::Default: Neck = FVector(16.5,-47.7,203.2); break;
        case ERaceBody::Kessel: Neck = FVector(154.5,-47.9,177.7); break;
        case ERaceBody::Boreal: Neck = FVector(121.5,-47.9,177.2); break;
        default: return Frame;
        }
    }
    else return Frame;

    const double Moving = FMath::SmoothStep(0.,4.,Car.SpeedMps);
    const double Side = Moving * FMath::Clamp(Car.LateralG()/2.5,-1.,1.);
    const double Surge = Moving * FMath::Clamp(Car.LongitudinalG()/2.,-1.,1.);
    const double Turn = Moving * FMath::Clamp(Car.SteeringRad/Car.SteeringLimitRad(),-1.,1.);
    const FQuat Tilt = FRotator(2.*Surge,5.5*Turn+1.5*Side,-2.*Side).Quaternion();
    // Extend the neck by up to 7.4 mm so the lower shell clears the harness.
    const double Lift = std::hypot(.51*Surge,.40*Side) + .09*FMath::Abs(Turn);
    return FTransform(Tilt,Neck-Tilt.RotateVector(Neck)+FVector(0,0,Lift)) * Frame;
}
}
