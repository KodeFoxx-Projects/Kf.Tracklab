#if WITH_DEV_AUTOMATION_TESTS

#include "Misc/AutomationTest.h"
#include "RaceRecovery.h"

IMPLEMENT_SIMPLE_AUTOMATION_TEST(FTrackLabRecovery, "TrackLab.Driving.FlatbedRecovery",
    EAutomationTestFlags_ApplicationContextMask | EAutomationTestFlags::ProductFilter)

bool FTrackLabRecovery::RunTest(const FString&)
{
    using namespace TrackLab;
    using Stage = ERecoveryStage;
    using Cue = ERecoveryCue;
    FRaceRecovery Tow;
    FRaceDynamics Car;
    Car.Reset(ERaceModel::GT);
    Car.SetSpeed(14.);
    TestTrue(TEXT("Cancel and lost permission leave the moving car in control"),
        !Tow.Ask(false) && Tow.Ask(true) && !Tow.Decide(false,true) &&
        Tow.Ask(true) && !Tow.Decide(true,false) && Tow.Stage==Stage::Driving && Car.SpeedMps==14.);

    // Skip during braking must never teleport a moving car.
    if (!TestTrue(TEXT("Accept once"),Tow.Ask(true) && Tow.Decide(true,true) && !Tow.Ask(true))) return false;
    Tow.Skip();
    int Settled = 0;
    Cue Signal = Cue::Silent;
    for (int I=0; I<480 && !Tow.Parked(); ++I)
    {
        Car.Advance(1./60.,Tow.Brake());
        Settled = Car.SpeedMps<=.15 ? Settled+1 : 0;
        Signal = Tow.Step(Car,1./60.,false);
    }
    TestTrue(TEXT("Physical braking and a quarter second at rest precede a skipped return"),
        Settled==15 && Car.DistanceM>3. && Car.SpeedMps==0. && Signal==Cue::Cancel && Tow.Stage==Stage::Garage);

    for (const int Hz : {60,120})
    {
        Tow = {};
        Car.Reset();
        Tow.Ask(true);
        Tow.Decide(true,true);
        Car.YawRate = .5;
        for (int I=0; I<Hz/2; ++I) Tow.Step(Car,1./Hz,false);
        TestTrue(TEXT("A spinning car cannot be collected"),Tow.Stage==Stage::Braking && Tow.Seconds==0.);
        Car.YawRate = 0.;
        for (int I=0; I<Hz/4; ++I) Signal=Tow.Step(Car,1./Hz,false);
        TestTrue(TEXT("Dispatch follows a continuous stop"),Signal==Cue::Flatbed && Tow.Stage==Stage::Approach);
        int Secured = 0, Frames = 0;
        while (Tow.Stage!=Stage::Garage && Frames<15*Hz)
        {
            ++Frames;
            if (Tow.Step(Car,1./Hz,false)==Cue::Secured) Secured=Frames;
        }
        TestTrue(TEXT("Load completes at 6.9 s and the pit handoff at 14 s"),
            Secured==69*Hz/10 && Frames==14*Hz && Tow.Stage==Stage::Garage);
    }
    return !HasAnyErrors();
}
#endif
