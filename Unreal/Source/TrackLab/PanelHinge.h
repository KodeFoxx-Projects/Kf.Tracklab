#pragma once

#include "CrashZone.h"

namespace TrackLab
{
// One vertical pin in the local XY plane. The front rail (A) or the aft
// bracket (B) survives. The signed angle is positive about local +Z.
struct FPanelHinge
{
    static constexpr double MassKg = 5.6;
    static constexpr double FrequencyRad = 9.;
    static constexpr double DampingRatio = .17;
    double HalfX = .30, HalfY = .34;
    double CentreX = 0., CentreY = 0.; // mesh centre relative to its authored origin
    double PivotX = 0., PivotY = 0.; // metres from the panel centre
    double Angle = 0., Rate = 0., Limit = 0.;
    bool bSleeping = true;

    void Reset()
    {
        PivotX = PivotY = Angle = Rate = Limit = 0.;
        bSleeping = true;
    }

    double Inertia() const
    {
        return MassKg*((HalfX*HalfX+HalfY*HalfY)/3.+PivotX*PivotX+PivotY*PivotY);
    }
    double StoredJ() const
    {
        return .5*Inertia()*(Rate*Rate+FrequencyRad*FrequencyRad*Angle*Angle);
    }

    // Impulse on the car produces relative motion about the remaining pin.
    // Use only the residual loss after plastic work. No impulse is sent back
    // to the car and only FCrashParts can detach a panel.
    double Strike(const FCrashParts& Parts, bool bRight, double DeltaX, double DeltaY, double AvailableJ)
    {
        if (Parts.Panel!=EPanelStage::Hanging || Parts.bMountAReleased==Parts.bMountBReleased ||
            !(AvailableJ>0.) || !(HalfX>0. && HalfY>0.)) return 0.;
        const double Side = bRight ? 1. : -1.;
        const double Pin = Parts.bMountAReleased ? -1. : 1.;
        PivotX = Pin*.84*HalfX;
        PivotY = -Side*.84*HalfY;
        Limit = -Side*Pin*(std::min)(.36,.22/(2.*std::hypot(HalfX,HalfY)));
        const double I = Inertia(), Before = Rate*Rate;
        const double MaxRate = (std::min)(FrequencyRad*std::abs(Limit),std::sqrt(Before+2.*AvailableJ/I));
        const double Kick = MassKg*(PivotX*DeltaY-PivotY*DeltaX)/I;
        Rate = std::clamp(Rate+Kick,-MaxRate,MaxRate);
        if (Angle==0. && Rate*Limit<0.) Rate = 0.;
        bSleeping = Rate==0. && Angle==0.;
        return (std::max)(0.,.5*I*(Rate*Rate-Before));
    }

    void Step(double Dt)
    {
        if (bSleeping || Dt<=0.) return;
        // Backward Euler for I*q'' + c*q' + k*q = 0, with inelastic stops.
        const double F = FrequencyRad*Dt;
        Rate = (Rate-F*FrequencyRad*Angle)/(1.+2.*DampingRatio*F+F*F);
        Angle += Dt*Rate;
        if (Angle*Limit<0. || std::abs(Angle)>std::abs(Limit))
        {
            Angle = Angle*Limit<0. ? 0. : Limit;
            Rate *= -.32;
        }
        if (StoredJ()<.0001)
        {
            Angle = Rate = 0.;
            bSleeping = true;
        }
    }

    // Transfer only kinetic energy, never spring preload. The loose body's
    // inertia differs from that of the pinned panel.
    double ReleaseRate(double BaseRate, double LooseInertia) const
    {
        if (Rate==0. || !(LooseInertia>0.)) return BaseRate;
        const double Max = std::sqrt(BaseRate*BaseRate+Inertia()/LooseInertia*Rate*Rate);
        return std::clamp(BaseRate+Rate,-Max,Max);
    }
};
}
