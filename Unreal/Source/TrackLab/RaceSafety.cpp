#include "RaceSafety.h"

#include <algorithm>
#include <cmath>

namespace TrackLab
{
void FRaceSafety::Build()
{
    Walls.clear();
    constexpr FRaceRoute Indy{false}, GP{true};
    constexpr double Offset = 14.5;
    auto Join = [&](const FRacePoint& A, const FRacePoint& B)
    {
        const double DX = B.X-A.X, DY = B.Y-A.Y, L = std::hypot(DX,DY);
        if (L>.01) Walls.push_back({1000+int(Walls.size()),(A.X+B.X)*.5,(A.Y+B.Y)*.5,
                                    .5*L+.026,.16,std::atan2(DY,DX),true});
    };
    // Two outer boundaries enclose the union of both layouts. The right
    // boundary goes behind the pit garages, leaving entry and exit clear.
    for (const auto Route : {Indy,GP})
    {
        const double Length = Route.LengthM();
        const int Count = int(std::ceil(Length/4.));
        FRacePoint Previous;
        for (int I=0; I<=Count; ++I)
        {
            const double D = Length*I/Count;
            const double T = std::clamp((178.-std::abs(std::remainder(D,Length)))/72.,0.,1.);
            const double Right = Offset+15.5*T*T*(3.-2.*T);
            const auto P = Route.Sample(D,Route.bGP ? -Offset : Right);
            if (I) Join(Previous,P);
            Previous = P;
        }
    }
    // Complete the island only where both diverging roads have sufficient
    // runoff. Join the two tips instead of spanning either drivable branch.
    FRacePoint First[2], Last[2];
    bool Found[2]{};
    for (const auto Route : {Indy,GP})
    {
        const int Side = Route.bGP ? 1 : 0;
        const double Span = Route.MergeM()-Route.SplitM();
        const int Count = int(std::ceil(Span/4.));
        for (int I=0; I<=Count; ++I)
        {
            const double D = Route.SplitM()+Span*I/Count;
            const auto P = Route.Sample(D,Route.bGP ? Offset : -Offset);
            const auto Other = (Route.bGP ? Indy : GP).Project(P.X,P.Y);
            if ((Route.bGP ? -Other.OffsetM : Other.OffsetM) < Offset) continue;
            if (Found[Side]) Join(Last[Side],P);
            else First[Side] = P;
            Last[Side] = P;
            Found[Side] = true;
        }
    }
    if (Found[0] && Found[1])
    {
        Join(First[0],First[1]);
        Join(Last[0],Last[1]);
    }

    // Centre positions and shell dimensions match PlaceScenery and race_pits.py.
    for (int Bay=0; Bay<19; ++Bay)
    {
        const double D = -91.+Bay*8.;
        for (int I=0; I<2; ++I)
        {
            const auto P = Indy.Sample(D+(I ? 2. : -2.),6.62);
            Walls.push_back({PitWall+2*Bay+I,P.X,P.Y,2.,.30,P.YawRad,Bay*2+I>0 && Bay*2+I<37});
        }
        const auto P = Indy.Sample(D,15.95);
        const double C = std::cos(P.YawRad), S = std::sin(P.YawRad);
        auto Box = [&](int Part, double X, double Y, double Length, double Width)
        {
            Walls.push_back({Garage+Bay*3+Part,P.X+C*X-S*Y,P.Y+S*X+C*Y,.5*Length,.5*Width,P.YawRad});
        };
        if (Bay%4==0 || Bay%4==1)
        {
            Box(0,-3.75,6.,.49,11.99);
            Box(1,3.75,6.,.49,11.99);
            Box(2,0.,11.8,7.5,.30);
        }
        else Box(0,0.,6.,8.,11.8);
    }
}
}
