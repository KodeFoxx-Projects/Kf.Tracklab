#pragma once

#include <algorithm>
#include <array>
#include <cmath>

namespace TrackLab::Glass
{
// One radial blade. Distances use viewport heights from a pivot .06 below
// bottom centre. The water mask is fixed to the glass, not a moving bead.
struct FWiper
{
    static constexpr float Inner=.17f, Outer=1.10f;
    static constexpr float ParkAngle=.05235987756f, FarAngle=3.01941960595f;
    static constexpr double Period=1.36; // 44 complete wipes per minute
    static constexpr float RefillSeconds=1.15f;

    float Angle=ParkAngle;
    FWiper() { Age.fill(RefillSeconds); }
    bool IsParked() const { return bParked; }

    void Step(float Seconds,bool bRain)
    {
        if (!(Seconds>0.f) || !std::isfinite(Seconds)) return;
        if (!bRain && Phase==0.) { bParked=true; return; }
        // A crank slows to zero at each reversal. When power is removed,
        // finish the current cycle without advancing the rain refill clock.
        const double Dt=bRain ? Seconds : (std::min)(double(Seconds),Period-Phase);
        Phase=std::fmod(Phase+Dt,Period);
        if (Phase<1.e-7 || Period-Phase<1.e-7) Phase=0.;
        bParked=!bRain && Phase==0.;
        Angle=ParkAngle+(FarAngle-ParkAngle)*float(.5-.5*std::cos(2.*Pi*Phase/Period));

        // Sample rays at equal intervals of crank time. For each one, the
        // latest outward or return crossing includes fractions of a frame.
        // This also covers a hitch spanning a reversal or an entire cycle.
        for (int I=0; I<=Intervals; ++I)
        {
            const double Out=.5*Period*I/Intervals;
            const double Back=Period-Out;
            const double Since=Phase>=Back ? Phase-Back : Phase>=Out ? Phase-Out : Phase+Out;
            if (Since<=Dt+1.e-7) Age[I]=bRain ? float(Since) : 0.f;
            else if (bRain) Age[I]=(std::min)(RefillSeconds,Age[I]+Seconds);
        }
    }

    float Amount(float X,float Y) const
    {
        const float R2=X*X+Y*Y;
        if (!(R2>=Inner*Inner && R2<=Outer*Outer) || Y<0.f) return 1.f;
        const float Ray=std::atan2(Y,X);
        if (Ray<ParkAngle || Ray>FarAngle) return 1.f;
        return Refill((Ray-ParkAngle)/(FarAngle-ParkAngle));
    }

    // Normalised motor travel, shared by the projected and articulated blades.
    float Refill(double U) const
    {
        if (U<0. || U>1.) return 1.f;
        if (!bParked && std::abs(Angle-(ParkAngle+U*(FarAngle-ParkAngle)))<.005) return 0.f;
        const int I=int(.5+Intervals*std::acos(std::clamp(1.-2.*U,-1.,1.))/Pi);
        const float T=(std::min)(1.f,Age[I]/RefillSeconds);
        return T*T*(3.f-2.f*T);
    }

private:
    static constexpr double Pi=3.14159265358979323846;
    static constexpr int Intervals=512;
    std::array<float,Intervals+1> Age;
    double Phase=0.;
    bool bParked=true;
};
}
