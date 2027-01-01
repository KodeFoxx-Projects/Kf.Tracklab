#if WITH_DEV_AUTOMATION_TESTS

#include "Misc/AutomationTest.h"
#include "ReviewClock.h"

IMPLEMENT_SIMPLE_AUTOMATION_TEST(FTrackLabReviewClock, "TrackLab.Driving.ReviewClock",
    EAutomationTestFlags_ApplicationContextMask | EAutomationTestFlags::ProductFilter)

bool FTrackLabReviewClock::RunTest(const FString&)
{
    using namespace TrackLab;
    FReviewClock Tape;
    std::array<double,FReviewClock::Capacity> Times{};
    for (int I=0; I<=60*45; ++I)
    {
        const int Slot = Tape.Record(1./60.);
        if (Slot>=0) Times[Slot] = I/60.;
    }
    TestTrue(TEXT("Window follows driving time"),Tape.Count==601 && Tape.Dropped==0 &&
        std::abs(Tape.Duration()-20.)<1.e-6);
    Tape.Seek(1.25);
    const auto Pair = Tape.Sample();
    TestTrue(TEXT("Seek across a wrapped buffer"),std::abs(std::lerp(Times[Pair.A],Times[Pair.B],Pair.Alpha)-26.25)<1.e-6);
    Tape.Advance(.1);
    TestTrue(TEXT("Seeking pauses"),!Tape.bPlaying && Tape.Cursor==1.25);
    Tape.Toggle();
    Tape.Advance(30.);
    TestTrue(TEXT("Ends paused on the real last sample"),!Tape.bPlaying && Times[Tape.Sample().A]==45.);
    Tape.Toggle();
    TestTrue(TEXT("Replay starts again"),Tape.bPlaying && Tape.Cursor==0.);
    Tape = {};
    for (int I=0; I<=150; ++I) Tape.Record(1./15.);
    TestTrue(TEXT("Missing samples reported without shortening simulation time"),
        Tape.Count==151 && Tape.Dropped==150 && std::abs(Tape.Duration()-10.)<1.e-6);
    Tape.Record(1./120.,true);
    TestTrue(TEXT("The finish frame is kept even between samples"),Tape.Count==152);
    Tape = {};
    for (int I=0; I<=450; ++I) Tape.Record(1./15.);
    TestTrue(TEXT("Expired gaps leave the window"),Tape.Count==301 && Tape.Dropped==300);
    return true;
}

#endif
