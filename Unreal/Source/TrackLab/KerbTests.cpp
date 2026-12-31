#if WITH_DEV_AUTOMATION_TESTS
#include "Misc/AutomationTest.h"
#include "RaceDynamics.h"

IMPLEMENT_SIMPLE_AUTOMATION_TEST(FTrackLabKerbRide, "TrackLab.Driving.KerbRide",
    EAutomationTestFlags_ApplicationContextMask | EAutomationTestFlags::ProductFilter)

bool FTrackLabKerbRide::RunTest(const FString&)
{
    using namespace TrackLab;
    FRaceDynamics A, B;
    A.Reset(ERaceModel::GT);
    B.Reset(ERaceModel::Ridgeback);
    // Both cars step onto the same 35 mm crown with the left tyres.
    const FRaceContacts Crown{nullptr, [](const void*, FRaceDynamics& Car)
    {
        for (int I : {0,2})
        {
            Car.Wheels[I].Surface = ERaceSurface::Kerb;
            Car.Wheels[I].KerbHeightM = .035;
        }
    }};
    B.Y = 10.;
    const double Rest = A.Wheels[0].LoadN;
    FRaceDynamics::AdvancePair(A.StepSeconds,A,{},B,{},{},{},Crown);
    TestTrue(TEXT("Tyres follow the crown before the sprung bodies"),
             A.Wheels[0].LoadN>Rest && B.HeaveM>0. && B.HeaveM<A.HeaveM && A.HeaveM<.002);
    for (int I=0; I<8; ++I) FRaceDynamics::AdvancePair(.2,A,{},B,{},{},{},Crown);
    TestEqual(TEXT("Steady support carries half the crown lift"), A.HeaveM, .0175, .0001);
    TestEqual(TEXT("No persistent dynamic load"), A.Wheels[0].LoadN, Rest, .01);
    TestTrue(TEXT("Long-travel truck retains more grip on kerbs"),
             B.Wheels[0].GripN/(B.Spec.Grip*B.Wheels[0].LoadN)>.95);
    for (auto& W : A.Wheels) { W.KerbHeightM = 0.; W.Surface = ERaceSurface::Asphalt; }
    A.Advance(A.StepSeconds,{});
    TestTrue(TEXT("Body settles after the tyres leave the kerb"), A.HeaveM>.01 && A.Wheels[0].LoadN<Rest);
    A.Reset();
    A.Advance(A.StepSeconds,{});
    TestTrue(TEXT("Reset clears rebound"), FMath::Abs(A.HeaveM)<1.e-9 && A.Wheels[0].RideMps==0.);
    return !HasAnyErrors();
}
#endif
