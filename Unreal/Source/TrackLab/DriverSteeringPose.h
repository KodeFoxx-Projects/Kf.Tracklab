#pragma once

#include "CoreMinimal.h"
#include "RaceDynamics.h"

namespace TrackLab
{
// All points are chassis-local centimetres. The authored shoulder and elbow
// pivots preserve arm length. The wrist follows its glove on the steering rim.
struct FDriverSteeringPose
{
    struct FMount
    {
        FVector Axis;
        FVector RightGrip;
        double ElbowRoll;
    };
    static FMount Truck(double RadiusCm, double TiltDeg)
    {
        // Mirror race_driver.py wheel(.177,-.045,-.040) on a round truck rim.
        double S,C;
        FMath::SinCos(&S,&C,FMath::DegreesToRadians(TiltDeg));
        return {FVector(C,0.,-S), FVector(-4.5*S-4.*C,RadiusCm+2.8-10.125/RadiusCm,-4.5*C+4.*S),27.};
    }
    static FMount Fit(const FRaceDynamics& Car)
    {
        if (Car.Chassis==ERaceModel::Vela &&
            (Car.BodyVariant==ERaceBody::Default || Car.BodyVariant==ERaceBody::Montier))
        {
            // race_open.py spindle rake, with the cuff behind the grip.
            double S,C;
            FMath::SinCos(&S,&C,FMath::DegreesToRadians(14.));
            const double Width = Car.BodyVariant==ERaceBody::Montier ? 16.4 : 15.3;
            return {FVector(C,0.,-S), FVector(-4.5*S-5.4*C,Width,-4.5*C+5.4*S),4.5};
        }
        if (Car.Chassis==ERaceModel::Ridgeback) return Truck(19.3,28.);
        if (Car.Chassis==ERaceModel::Ironvale)
        {
            if (Car.BodyVariant==ERaceBody::Kessel) return Truck(19.3,28.);
            if (Car.BodyVariant==ERaceBody::Boreal) return Truck(19.1,32.);
            return Truck(19.2,27.);
        }
        if (Car.Chassis==ERaceModel::FunCup)
            return {FVector(.925,0.,-.381),FVector(-5.4145,16.8681,-2.6385),33.9};
        return {FVector(.976,0.,-.219),FVector(-4.8895,17.7,-3.516),27.};
    }

    const FMount Mount;
    const double Rack;
    const FQuat Twist;

    FDriverSteeringPose(const FRaceDynamics& Car, bool bNeutral)
        : Mount(Fit(Car)),
          Rack(bNeutral ? 0. : FMath::Clamp(Car.SteeringRad/.51,-1.,1.)),
          Twist(Mount.Axis.GetSafeNormal(),-1.13*Rack)
    {}

    void Arm(double Side, const FVector& Hub, const FVector& Shoulder, const FVector& RestElbow,
             FTransform& Upper, FTransform& Fore) const
    {
        FVector Grip = Mount.RightGrip;
        Grip.Y *= Side;
        const FVector Neutral = Hub+Grip-Shoulder;
        const FVector Reach = Hub+Twist.RotateVector(Grip)-Shoulder;
        const FVector Arm = RestElbow-Shoulder;
        const FVector Forearm = Neutral-Arm;
        // Project the original bend into the rotated arm plane. Roll the
        // elbow out on tight turns to clear the harness and steering spokes.
        FVector Pole = Arm-Neutral*(FVector::DotProduct(Arm,Neutral)/Neutral.SizeSquared());
        Pole.Y += Side*Mount.ElbowRoll*Rack*Rack*FMath::Abs(Rack);
        const double D2 = Reach.SizeSquared();
        const double T = .5*(1.+(Arm.SizeSquared()-Forearm.SizeSquared())/D2);
        const FVector Bend = (Pole-Reach*(FVector::DotProduct(Pole,Reach)/D2)).GetSafeNormal();
        const FVector Joint = T*Reach+Bend*FMath::Sqrt(FMath::Max(0.,Arm.SizeSquared()-T*T*D2));
        Upper = FTransform(FQuat::FindBetweenNormals(Arm.GetSafeNormal(),Joint.GetSafeNormal()),Shoulder);
        Fore = FTransform(FQuat::FindBetweenNormals(Forearm.GetSafeNormal(),(Reach-Joint).GetSafeNormal()),
                          Shoulder+Joint);
    }
};
}
