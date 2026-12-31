#if WITH_DEV_AUTOMATION_TESTS
#include "Misc/AutomationTest.h"
#include "RaceDynamics.h"

IMPLEMENT_SIMPLE_AUTOMATION_TEST(FTrackLabWheelSlip, "TrackLab.Driving.WheelSlip",
    EAutomationTestFlags_ApplicationContextMask | EAutomationTestFlags::ProductFilter)

bool FTrackLabWheelSlip::RunTest(const FString&)
{
    using namespace TrackLab;
    constexpr double H = FRaceDynamics::StepSeconds;
    FRaceDynamics A, B;
    A.Reset();
    A.YawRate = 2.;
    A.Advance(H,{});
    const auto& Patch = A.Wheels[0].PeakSlip;
    TestTrue(TEXT("Yaw scrubs the front patch while the chassis barely translates"),
        A.SpeedMps<.6 && Patch.SpeedMps>3. && Patch.WorkJ>0. && !Patch.bLocked);
    A.Advance(.5*H,{});
    TestEqual(TEXT("No new physics step produces no slip event"),Patch.WorkJ,0.);

    // A briefly stalled rim spins back up. Rendering once per eight substeps
    // must keep the strongest event without changing the integrated tyre wear.
    A.Reset();
    A.SetSpeed(20.);
    A.Wheels[0].RimMps = 0.;
    B = A;
    FRaceDynamics Solo = A, Reference = A;
    B.Y = 20.;
    double Peak = 0.;
    for (int I=0; I<8; ++I)
    {
        Reference.Advance(H,{});
        Peak = FMath::Max(Peak,Reference.Wheels[0].SlipWorkJ);
    }
    Solo.Advance(8.*H,{});
    FRaceDynamics::AdvancePair(8.*H,A,{},B,{});
    TestTrue(TEXT("Fixture has a transient peak"),Peak > Reference.Wheels[0].SlipWorkJ);
    for (const auto* C : {&Solo,&A,&B})
    {
        TestEqual(TEXT("Solo and paired steps keep peak work"),C->Wheels[0].PeakSlip.WorkJ,Peak,1.e-8);
        TestEqual(TEXT("Wear integrates once per step"),C->Wheels[0].Wear,Reference.Wheels[0].Wear,1.e-12);
    }

    for (double Speed : {-15.,15.})
    {
        A.Reset();
        A.SetSpeed(Speed);
        auto& Hub = A.Wheels[0];
        Hub.CamberRad = .205;
        Hub.Parts.Suspension = ESuspensionStage::Bent;
        B = A;
        Hub.Parts.Suspension = ESuspensionStage::Broken;
        A.Advance(H,{});
        B.Advance(H,{});
        TestTrue(TEXT("A broken loaded hub resists either direction without pedal input"),
            Hub.HubDragN>0. && Hub.BrakeN==0. && Hub.LongitudinalN*Speed<0. && A.SpeedMps<B.SpeedMps);
        TestTrue(TEXT("Bent and opposite hubs remain free"),
            B.Wheels[0].HubDragN==0. && A.Wheels[1].HubDragN==0.);
        Hub.bWheelReleased = true;
        A.Advance(H,{});
        TestTrue(TEXT("Detached wheel applies no hub drag or skid"),Hub.HubDragN==0. && Hub.PeakSlip.WorkJ==0.);
        A.Repair();
        A.Advance(H,{});
        TestTrue(TEXT("Repair clears mechanical drag"),Hub.HubDragN==0. && Hub.CamberRad==0.);
    }
    return !HasAnyErrors();
}
#endif
