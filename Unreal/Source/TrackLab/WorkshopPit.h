#pragma once

#include <algorithm>
#include <cmath>

namespace TrackLab
{
// Both distances are measured from the first fitted point, never from the
// timing stripe. An absent pair requests the generated straight.
struct FPitAnchors
{
    double Entry = 0., Exit = 0.;
    bool operator==(const FPitAnchors&) const = default;
    double Span(double Lap) const { return Exit-Entry+(Exit<Entry ? Lap : 0.); }
    bool Fits(double Lap) const
    {
        return Entry>=0. && Entry<Lap && Exit>=0. && Exit<Lap && Span(Lap)>=72. && Span(Lap)<=Lap-144.;
    }
};

struct FWorkshopPit
{
    FPitAnchors Ends;
    int Side = 1;
    double Lap = 0., Length = 0., Ramp = 0., Separation = 0.;

    // Automatic lines use 90% of a straight. A manual pair uses the
    // complete forward interval, including a possible wrap through zero.
    void Fit(FPitAnchors Pair, int InSide, double LapM, double StraightM=0.)
    {
        Ends = Pair;
        Side = InSide;
        Lap = LapM;
        Length = Pair.Span(Lap);
        const double Scale = StraightM>0. ? StraightM : Length;
        Ramp = std::clamp(.30*Scale,24.5,95.);
        Separation = (std::min)(28.,.17*Scale);
    }
    double FromEntry(double Station) const { return Station-Ends.Entry+(Station<Ends.Entry ? Lap : 0.); }
    double Offset(double Station, double Half) const
    {
        if (Length<=0.) return 0.;
        const double S = FromEntry(Station);
        if (S<0. || S>Length) return 0.;
        const double U = (std::min)(1.,(std::min)(S,Length-S)/Ramp);
        return (std::max)(Half+9.,Separation)*U*U*(3.-2.*U);
    }
    bool Contains(double Station, double Half, double Across) const
    {
        const double Centre = Offset(Station,Half);
        return Centre>0. && Across*Side>Half && std::abs(Across*Side-Centre)<=4.;
    }
    // Fade the road's crossfall over a four metre apron before the bay.
    static double Lever(double Across, double Half)
    {
        const double D = std::clamp(Across-Half,0.,4.);
        return (std::min)(Across,Half)+D*(1.-D/8.);
    }
};
}
