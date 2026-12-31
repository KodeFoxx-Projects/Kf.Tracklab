#if WITH_DEV_AUTOMATION_TESTS
#include "Misc/AutomationTest.h"
#include "RaceDynamics.h"

IMPLEMENT_SIMPLE_AUTOMATION_TEST(FTrackLabGroundContact, "TrackLab.Driving.LostWheelContact",
    EAutomationTestFlags_ApplicationContextMask | EAutomationTestFlags::ProductFilter)

bool FTrackLabGroundContact::RunTest(const FString&)
{
    using namespace TrackLab;
    constexpr double H = FRaceDynamics::StepSeconds;
    for (double Speed : {-15.,15.})
    {
        FRaceDynamics A, B;
        A.Reset();
        A.SetSpeed(Speed);
        B = A;
        auto& Wheel = A.Wheels[0];
        auto& G = Wheel.Ground;
        Wheel.bWheelReleased = B.Wheels[1].bWheelReleased = true;
        A.Advance(H,{});
        TestTrue(TEXT("No floor force or sparks in free fall"),G.LoadN==0. && G.WorkJ==0. && G.SparkJ==0.);
        A.Advance(23.*H,{});
        B.Advance(24.*H,{});
        TestTrue(TEXT("Loss pulls towards the dragging corner, mirrored in reverse"),
            A.YawRate*Speed<0. && B.YawRate*Speed>0.);
        TestEqual(TEXT("Underbody meets the road plane"),
            G.ClearanceM+A.HeaveM+A.PitchRad*G.LocalX-A.RollRad*G.LocalY,0.,.001);
        TestTrue(TEXT("Loaded floor dissipates without a phantom tyre or impact"),
            G.LoadN>0. && G.DragN>0. && G.WorkJ>0. && G.SparkJ==G.WorkJ &&
            Wheel.LoadN==0. && Wheel.GripN==0. && Wheel.Wear==0. && A.Impacts.empty());
        A.Advance(.5*H,{});
        TestTrue(TEXT("No repeat between physics steps"),G.SparkJ==0. && G.WorkJ==0.);
        Wheel.Surface = ERaceSurface::Grass;
        A.Advance(H,{});
        TestTrue(TEXT("Soft ground drags without sparks"),G.WorkJ>0. && G.SparkJ==0.);
        A.Repair();
        TestTrue(TEXT("Repair clears scrape state"),G.LoadN==0. && G.DragN==0. && G.WorkJ==0.);
    }
    return !HasAnyErrors();
}
#endif
