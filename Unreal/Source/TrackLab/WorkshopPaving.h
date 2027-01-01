#pragma once

#include <algorithm>
#include <cmath>

namespace TrackLab
{
enum class ERoadFinish : unsigned char { Auto, Asphalt, Fresh, Worn, Patched, Concrete };
enum class ERoadStrip : unsigned char { Full, Left, Centre, Right };

namespace Paving
{
// Keep the pattern and design values in sync with v0.7 Core/Circuit.cs,
// Racing/WetTrack.cs and the optional WorkshopRoad material.
using F = ERoadFinish;
inline F Base(int Venue, F Default, F Span, int Section, double SouthM, double BankDegrees)
{
    switch (Venue)
    {
    case 1: return std::abs(SouthM)>385. ? F::Worn : std::abs(SouthM)>280. ? F::Concrete : F::Patched;
    case 2: return SouthM< -400. ? F::Worn : F::Patched;
    case 3: return Span!=F::Auto ? Span : Section%5==1 ? F::Worn : F::Asphalt;
    case 4: return F::Asphalt;
    case 5: return std::abs(BankDegrees)>3. ? F::Concrete : F::Asphalt;
    case 6: return F::Worn; // No authored bridge spans in the Workshop yet.
    case 7: return std::abs(BankDegrees)>5. ? F::Fresh : F::Asphalt;
    case 8: case 9: return F::Fresh;
    default: return Default!=F::Auto ? Default : F::Asphalt;
    }
}

inline F At(F Whole,F Override,ERoadStrip Strip,double DistanceM,double U,int Pattern)
{
    const int Band = U< -1./3. ? 1 : U>1./3. ? 3 : 2;
    const bool Painted = Override!=F::Auto && (Strip==ERoadStrip::Full || Band==int(Strip));
    const F Finish = Painted ? Override : Whole;
    if (Finish!=F::Patched) return Finish;
    const int Cell = int(std::floor(DistanceM/36.));
    const int Key = Cell%251*37+Pattern*17;
    const double Across = Painted && Strip!=ERoadStrip::Full ? 3.*U-2.*(Band-2) : U;
    const double Along = (DistanceM-Cell*36.-(12+(Key%197)*(Key%113)%251%12))/(3+Key%5);
    const double Side = (Across-(Key%11-5)*.11)/(.18+.04*(Key%6))-Along*(Key%7-3)*.10;
    const double X = std::abs(Along), Y = std::abs(Side);
    double Edge;
    switch (Key/11%7)
    {
    case 0: Edge=std::max(X*.63,Y*2.7); break;
    case 1: Edge=std::max(X,std::abs(Side+(Along<.14 ? .51 : -.36))*.87); break;
    case 2: Edge=Along*Along*2.4+Side*Side*1.6; break;
    case 3: Edge=std::min(std::max(X*1.24,Y),std::max(std::abs(Along-.68)*2.,std::abs(Side-.55)*1.75)); break;
    case 4: Edge=std::max(X*.74,std::abs(Across-(Key%3-1)*.52)*1.67); break;
    case 5: Edge=std::max(X*.9,std::abs(Y-.86)*2.65); break;
    default: Edge=std::max(std::abs(Along+.13*Side),Y+X*X*(.25+.09*(Key%6))); break;
    }
    return Edge<1. ? F::Patched : F::Worn;
}

inline double Retention(F Finish)
{
    switch (Finish)
    {
    case F::Fresh: return .96;
    case F::Concrete: return 1.02;
    case F::Patched: return 1.03;
    case F::Worn: return 1.05;
    default: return 1.;
    }
}

inline double Joint(F Finish,double Station,double Speed)
{
    if (Finish!=F::Concrete || Speed<=2.) return 0.;
    const double T = std::max(0.,1.-std::abs(std::remainder(Station,6.))/.55);
    return T*T*(3.-2.*T)*std::min(1.,(Speed-2.)/18.);
}
}
}
