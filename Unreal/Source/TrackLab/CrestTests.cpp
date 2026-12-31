#if WITH_DEV_AUTOMATION_TESTS
#include "Misc/AutomationTest.h"
#include "RaceDynamics.h"

IMPLEMENT_SIMPLE_AUTOMATION_TEST(FTrackLabCrest, "TrackLab.Driving.Crest",
    EAutomationTestFlags_ApplicationContextMask | EAutomationTestFlags::ProductFilter)

bool FTrackLabCrest::RunTest(const FString&)
{
    using namespace TrackLab;
    // A 20% launch ramp ending on a level plateau.
    const FRaceContacts Ramp{nullptr, [](const void*, FRaceDynamics& Car)
    {
        for (int I=0; I<4; ++I)
            Car.Wheels[I].Grade = Car.X+(I<2 ? .5 : -.5)*Car.Spec.Wheelbase<0. ? .20 : 0.;
    }, [](const void*, double X, double){ return X<0. ? .20*X : 0.; }};
    FRaceDynamics A;
    A.Reset(ERaceModel::Ridgeback,-10.);
    A.SetSpeed(28.);
    double Peak = 0., Error = 0.;
    int Touchdowns = 0;
    bool bFree = true;
    for (int I=0; I<360; ++I)
    {
        const bool bFlying = A.LiftM>0.;
        const double V = A.VerticalMps;
        A.Advance(A.StepSeconds,bFlying ? FRaceInput{1.,0.,.5} : FRaceInput{},nullptr,0,Ramp);
        if (A.LandingMps>0.) ++Touchdowns;
        if (A.LiftM<=0.) continue;
        Peak = (std::max)(Peak,A.LiftM);
        if (bFlying)
            Error = (std::max)(Error,std::abs(A.VerticalMps-V+9.80665*A.StepSeconds));
        for (const auto& W : A.Wheels)
            bFree &= W.GapM>0. && W.LoadN==0. && W.GripN==0. && W.SlipWorkJ==0. && W.TravelM>=-.30;
    }
    TestTrue(TEXT("Free flight under gravity without tyre work"), bFree && Peak>1. && Error<1.e-9);
    TestTrue(TEXT("One touchdown with restored contact"), Touchdowns==1 && A.LiftM==0. && A.Wheels[0].LoadN>0.);
    TestTrue(TEXT("Landing creates no wall impacts"), A.Impacts.empty() && A.Wheels[0].Zone.CrushM==0.);

    // A long-travel wheel catches the receding road while the chassis is
    // still lifting. This previously caused several one-tick relaunches.
    const FRaceContacts Rolling{nullptr, [](const void*, FRaceDynamics& Car)
    {
        constexpr double K = 6.283185307179586/40.;
        for (int I=0; I<4; ++I)
            Car.Wheels[I].Grade = -.85*K*std::sin(K*(Car.X+(I<2 ? .5 : -.5)*Car.Spec.Wheelbase));
    }, [](const void*, double X, double){ return .85*std::cos(6.283185307179586*X/40.); }};
    A.Reset(ERaceModel::Ridgeback,-10.);
    A.SetSpeed(28.);
    int Launches = 0;
    for (int I=0; I<180; ++I)
    {
        const bool bWasGrounded = A.LiftM==0.;
        A.Advance(A.StepSeconds,{},nullptr,0,Rolling);
        if (bWasGrounded && A.LiftM>0.) ++Launches;
    }
    TestTrue(TEXT("One continuous flight over the rolling crest"), Launches==1 && A.LiftM==0.);
    return !HasAnyErrors();
}
#endif
