#if WITH_DEV_AUTOMATION_TESTS
#include "Misc/AutomationTest.h"
#include "RaceDynamics.h"

IMPLEMENT_SIMPLE_AUTOMATION_TEST(FTrackLabPowertrain, "TrackLab.Driving.DetachedRim",
    EAutomationTestFlags_ApplicationContextMask | EAutomationTestFlags::ProductFilter)

bool FTrackLabPowertrain::RunTest(const FString&)
{
    using namespace TrackLab;
    for (auto Model : {ERaceModel::GT, ERaceModel::Clio, ERaceModel::Ridgeback})
    {
        FRaceDynamics Car;
        Car.Reset(Model);
        const int Axle = Car.Spec.FrontDriveShare>0. ? 0 : 2;
        auto& Hub = Car.Wheels[Axle];
        Hub.bWheelReleased = true;
        Hub.RimMps = -40.;
        Hub.Pickup = {.4f,.6f};
        Hub.LoadN = 5000.;
        Hub.ToeRad = -.2;
        Car.Advance(.1,{});
        TestTrue(TEXT("A spinning detached rim cannot drive the speedometer, RPM or shifts"),
            Car.SpeedMps==0. && Car.EngineRpm==Car.Spec.IdleRpm && Car.Gear==1 && Hub.LoadN==0.);
        TestEqual(TEXT("Keep the launch spin for the loose wheel"),Hub.RimMps,-40.);
        // A rolling chassis on the remaining non-driven wheels is decoupled.
        if (Model!=ERaceModel::Ridgeback)
        {
            Car.Wheels[Axle+1].bWheelReleased = true;
            Car.SetSpeed(25.);
            Car.Advance(.1,{});
            TestTrue(TEXT("No shaft connection means no engine overrun"),
                Car.SpeedMps>20. && Car.EngineRpm==Car.Spec.IdleRpm && Car.Gear==1);
        }
        Car.Repair();
        Car.SetSpeed(25.);
        Car.Advance(.1,{});
        TestTrue(TEXT("Repair reconnects the driveline"),Car.EngineRpm>Car.Spec.IdleRpm);
    }
    return !HasAnyErrors();
}
#endif
