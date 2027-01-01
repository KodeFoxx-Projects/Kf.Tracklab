#pragma once

#include <algorithm>
#include <array>
#include <cmath>

namespace TrackLab
{
// Presentation time advances during driving only. Keep real sample times so
// a slow frame never speeds up playback or fabricates intermediate samples.
class FReviewClock
{
public:
    static constexpr int Hz = 30, Capacity = 20*Hz+2;
    struct FPair { int A, B; double Alpha; };

    int Count = 0, Dropped = 0;
    double Cursor = 0.;
    bool bPlaying = false;

    double Duration() const { return Count ? Time(Count-1)-Time(0) : 0.; }

    int Record(double Dt, bool bForce = false)
    {
        if (!(Dt>0.) || !std::isfinite(Dt)) return -1;
        Clock += Dt;
        if (!Count) Next = Clock;
        const double Due = (Clock+1.e-7-Next)*Hz;
        if (Due<0. && !bForce) return -1;
        const int Missed = int(std::clamp(std::floor(Due),0.,100000.));
        if (Due>=0.) Next += (Missed+1.)/Hz;
        if (Count==Capacity) Pop();
        const int Slot = Index(Count++);
        Times[Slot] = Clock;
        Lost[Slot] = Missed;
        Dropped += Missed;
        while (Count>1 && Duration()>20.+1.e-7) Pop();
        return Slot;
    }

    void Seek(double Seconds)
    {
        if (std::isfinite(Seconds)) Cursor = std::clamp(Seconds,0.,Duration());
        bPlaying = false;
    }

    void Toggle()
    {
        if (!bPlaying && Cursor>=Duration()) Cursor = 0.;
        bPlaying = !bPlaying && Count>1;
    }

    void Advance(double Dt)
    {
        if (!bPlaying || !(Dt>0.)) return;
        Cursor = (std::min)(Cursor+Dt,Duration());
        if (Cursor>=Duration()) bPlaying = false;
    }

    FPair Sample() const { return Sample(Cursor); }
    double Span(FPair Pair) const { return Pair.A==Pair.B ? 0. : Times[Pair.B]-Times[Pair.A]; }

    // Read an earlier pose without seeking or pausing playback.
    FPair Sample(double Position) const
    {
        if (!Count) return {-1,-1,0.};
        if (Position>=Duration()) return {Index(Count-1),Index(Count-1),0.};
        const double At = Time(0)+(std::max)(0.,Position);
        int Lo=0, Hi=Count-1;
        while (Hi-Lo>1)
        {
            const int Mid=(Hi+Lo)/2;
            if (Time(Mid)<=At) Lo=Mid;
            else Hi=Mid;
        }
        return {Index(Lo),Index(Hi),std::clamp((At-Time(Lo))/(Time(Hi)-Time(Lo)),0.,1.)};
    }

private:
    int First = 0;
    double Clock = 0., Next = 0.;
    std::array<double,Capacity> Times{};
    std::array<int,Capacity> Lost{};
    int Index(int I) const { return (First+I)%Capacity; }
    double Time(int I) const { return Times[Index(I)]; }
    void Pop()
    {
        First = Index(1);
        --Count;
        // The interval before the oldest retained frame is outside the review.
        Dropped -= Lost[First];
    }
};
}
