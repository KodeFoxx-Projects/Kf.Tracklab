#if WITH_DEV_AUTOMATION_TESTS
#include "Misc/AutomationTest.h"
#include "RaceDynamics.h"

IMPLEMENT_SIMPLE_AUTOMATION_TEST(FTrackLabFloorPose, "TrackLab.Driving.LostAxleSupport",
    EAutomationTestFlags_ApplicationContextMask | EAutomationTestFlags::ProductFilter)

bool FTrackLabFloorPose::RunTest(const FString&)
{
    using namespace TrackLab;
    for (auto Model : {ERaceModel::Ridgeback,ERaceModel::M2})
    {
        FRaceDynamics A;
        A.Reset(Model);
        A.SetSpeed(26.);
        for (auto& W : A.Wheels) W.bWheelReleased=true;
        for (int I=0; I<60; ++I) A.Advance(.2,{});
        TestTrue(TEXT("A symmetric floor slide stops without inducing yaw"),A.SpeedMps<.001 && FMath::Abs(A.YawRad)<.001);
        const double CP=std::cos(A.PitchRad);
        for (const auto& W : A.Wheels)
        {
            const auto& G=W.Ground;
            const double Height=A.HeaveM+G.LocalX*std::sin(A.PitchRad)-G.LocalY*std::sin(A.RollRad)*CP
                              + G.ClearanceM*std::cos(A.RollRad)*CP;
            TestTrue(TEXT("Every support seats on the rendered chassis without opposing runaway strokes"),
                G.LoadN>0. && FMath::Abs(Height)<.001 && FMath::Abs(W.TravelM)<1.);
        }
    }
    return !HasAnyErrors();
}
#endif
