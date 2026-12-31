#include "RaceOpponent.h"

#include <algorithm>
#include <cmath>

namespace TrackLab
{
FRaceInput FRaceOpponent::Controls(const FRaceRoute& Route, const FRaceDynamics& Self, const FRacePoint& Road,
                                    const FRaceDynamics& Player, const FRacePoint& Traffic, double Dt,
                                    bool bAllowPassing)
{
    // Signed distance to traffic, including across the timing line.
    GapM = std::remainder(Traffic.DistanceM-Road.DistanceM,Route.LengthM());
    const double Speed = (std::max)(Self.ForwardMps,0.);
    const double Angle = Player.YawRad-Traffic.YawRad;
    const double Along = Player.ForwardMps*std::cos(Angle)-Player.RightMps*std::sin(Angle);
    const double Closing = (std::max)(Speed-Along,0.);
    const double Length = Self.Spec.HalfLength+Player.Spec.HalfLength+.25;
    const double Width = Self.Spec.HalfWidth+Player.Spec.HalfWidth*std::abs(std::cos(Angle))+
                         Player.Spec.HalfLength*std::abs(std::sin(Angle));
    const double Space = (std::max)(0.,(std::min)(Road.HalfWidth,Traffic.HalfWidth)-Self.Spec.HalfWidth-.7);
    const double MaxBrake = 9.80665*Self.Spec.Grip*Self.Wheels[0].WaterFactor();
    const double BrakingM = Closing*Closing/(1.3*MaxBrake);
    const double Approach = Length+8.+(std::max)(1.7*Speed,.45*Speed+BrakingM);
    const double Side = Road.OffsetM-Traffic.OffsetM;
    const bool bNear = GapM > -Length-6. && GapM < Approach;
    if (!bAllowPassing || GapM < -Length-6. || (GapM > Approach+14. && Along>Speed)) PassSide = 0;
    if (bAllowPassing && !PassSide && bNear && (GapM > 0. || std::abs(Side) > .6))
    {
        // Hold one side through the overlap. Do not cut across an alongside car.
        const int Candidate = std::abs(Side)>.65 ? (Side>0. ? 1 : -1) : (Traffic.OffsetM>0. ? -1 : 1);
        if (Space-Candidate*Traffic.OffsetM >= Width+.38) PassSide = Candidate;
    }
    double Target = 0.;
    if (PassSide)
        Target = PassSide*std::clamp(Width+.88+PassSide*Traffic.OffsetM,0.,Space);
    // Reserve lateral grip for arresting the lane change. Slew the line more
    // slowly on wet tyres, especially on high-centre-of-gravity chassis.
    const double Rate = std::clamp(.25*MaxBrake,1.,2.25);
    const double Step = std::clamp(Dt,0.,.1)*std::clamp(.14*Speed,.9,Rate);
    OffsetM += std::clamp(Target-OffsetM,-Step,Step);

    double Pace = 22.;
    const double Clear = GapM-Length;
    bFollowing = GapM > 0. && GapM < Approach && std::abs(Side) < Width+.35;
    if (bFollowing)
    {
        // Limit closing speed until the two envelopes actually clear, even
        // when there is room on paper but the steering has not caught up.
        const double Free = Clear-1.6-.28*Speed;
        const double Allowed = std::sqrt(1.05*MaxBrake*(std::max)(0.,Free));
        Pace = std::clamp(Along+(PassSide ? Allowed : (std::min)(.75*Free,Allowed)),0.,Pace);
    }
    for (const auto& W : Self.Wheels)
        if (W.bWheelReleased) return {0.,1.,0.};
    auto Input = Route.Guide(Self,Pace,OffsetM);
    if (bFollowing && ((Clear <= BrakingM+.18*Speed+1. && Closing>.6) || (Pace==0. && !PassSide)))
    {
        Input.Throttle = 0.;
        Input.Brake = 1.;
    }
    return Input;
}
}
