#pragma once

#include "RaceDynamics.h"

namespace TrackLab::RangeSurface
{
// Match the test straight, striped blocks and infield in driving_range.py.
// The 44 blocks run from -36 to +34.4 m, not to the ends of the straight.
inline ERaceSurface At(double X, double Y)
{
    const double Across = std::abs(Y);
    if (Across>=9. && Across<=9.78 && X>=-36. && X<=34.4) return ERaceSurface::Kerb;
    return Across<=9. && std::abs(X)<=180. ? ERaceSurface::Asphalt : ERaceSurface::Grass;
}

inline double HeightM(ERaceSurface Surface)
{
    return Surface==ERaceSurface::Kerb ? .043 : Surface==ERaceSurface::Grass ? -.020 : 0.;
}

// Keep paint out of the spring model. Only rendering needs the top face.
inline double SeatM(double X, double Y)
{
    const auto Surface = At(X,Y);
    if (Surface!=ERaceSurface::Asphalt) return HeightM(Surface);
    const double Across = std::abs(Y);
    if (std::abs(Across-8.25)<=.065) return .00105;
    if (std::abs(Across-8.65)<=.26) return .00115;
    if (std::abs(Across-7.60)<=.475 && std::abs(X)<=170.05 && std::abs(std::remainder(X,10.))<=.05)
        return .0021;
    if (std::abs(Y-4.75)<=.06 && X>=-161.75 && X<=156.75 && std::abs(std::remainder(X+160.,9.))<=1.75)
        return .00145;
    return 0.;
}

inline FRaceContacts Contacts()
{
    return {nullptr, [](const void*, FRaceDynamics& Car)
    {
        const double C = std::cos(Car.YawRad), S = std::sin(Car.YawRad);
        for (int I=0; I<4; ++I)
        {
            auto& W = Car.Wheels[I];
            const double Setback = .25*std::abs(W.ToeRad);
            const double X = W.bWheelReleased ? W.Ground.LocalX :
                (I<2 ? 1. : -1.)*(.5*Car.Spec.Wheelbase-Setback);
            const double Y = W.bWheelReleased ? W.Ground.LocalY :
                (I%2 ? .5 : -.5)*(Car.Spec.TrackWidth+Setback);
            W.Surface = At(Car.X+C*X-S*Y,Car.Y+S*X+C*Y);
            W.KerbHeightM = HeightM(W.Surface);
        }
    }};
}
}
