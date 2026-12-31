#if WITH_DEV_AUTOMATION_TESTS
#include "Misc/AutomationTest.h"
#include "RaceDynamics.h"

IMPLEMENT_SIMPLE_AUTOMATION_TEST(FTrackLabHangingPanel, "TrackLab.Crash.HangingPanel",
    EAutomationTestFlags_ApplicationContextMask | EAutomationTestFlags::ProductFilter)

bool FTrackLabHangingPanel::RunTest(const FString&)
{
    using namespace TrackLab;
    constexpr double Dt = FRaceDynamics::StepSeconds;
    for (int I : {0,1})
    {
        FRaceDynamics Car;
        Car.Reset();
        const FRaceBarrier Post{1,2.51,I ? .90 : -.90,.01,.08,0.};
        auto Strike = [&](double Speed)
        {
            // Repeat the same approach, preserving the previous structural state.
            Car.X = Car.Y = Car.YawRad = 0.;
            Car.SetSpeed(Speed);
            Car.Advance(Dt,{},&Post,1);
        };
        Strike(7.);
        const auto& Parts = Car.Wheels[I].Parts;
        const auto& Hinge = Car.FrontPanels[I];
        if (!TestTrue(TEXT("One mount fails and the panel stays attached"),
            Parts.Panel==EPanelStage::Hanging && Parts.bMountBReleased && !Parts.bMountAReleased &&
            !Car.Impacts.empty() && !Car.Impacts.front().bPanelReleased)) return false;
        const auto& Hit = Car.Impacts.front();
        TestTrue(TEXT("The struck side opens using only residual loss"),
            Hit.HingeJ>0. && Hit.AbsorbedJ+Hit.HingeJ<=Hit.LostJ+1.e-8 &&
            Hinge.Rate*(I ? -1. : 1.)>0. && Car.FrontPanels[1-I].bSleeping);
        auto Rest = Hinge;
        bool bDissipates = true;
        for (int Step=0; Step<600; ++Step)
        {
            const double Before = Rest.StoredJ();
            Rest.Step(Dt);
            bDissipates &= Rest.StoredJ()<=Before+1.e-10;
        }
        TestTrue(TEXT("Free swing loses energy until asleep"),bDissipates && Rest.bSleeping && Rest.StoredJ()==0.);
        Rest.Strike(Parts,I==1,-4.,0.,0.);
        TestTrue(TEXT("No residual work cannot wake a panel"),Rest.bSleeping && Rest.Rate==0.);
        const double Used = Rest.Strike(Parts,I==1,-4.,0.,.04);
        TestTrue(TEXT("A subsequent shove is work limited"),Used>0. && Used<=.04+1.e-10 && !Rest.bSleeping);
        Car.Advance(10.*Dt,{});
        TestTrue(TEXT("The fixed-step solver moves the attached quarter"),
            Parts.Panel==EPanelStage::Hanging && std::abs(Hinge.Angle)>.05);
        Strike(14.);
        int Releases = 0;
        for (const auto& Event : Car.Impacts) Releases += Event.bPanelReleased ? 1 : 0;
        TestTrue(TEXT("The second mount alone releases the still-rotating panel"),
            Parts.Panel==EPanelStage::Detached && Releases==1 && std::abs(Hinge.Angle)>.05);
        const double Spin = Hinge.ReleaseRate(3.,.20);
        TestTrue(TEXT("Release cannot spend the spring preload"),
            .20*(Spin*Spin-9.) <= Hinge.Inertia()*Hinge.Rate*Hinge.Rate+1.e-9);
        Strike(14.);
        for (const auto& Event : Car.Impacts) TestFalse(TEXT("No duplicate release"),Event.bPanelReleased);
        Car.Repair();
        TestTrue(TEXT("Repair clears the hinge"),Hinge.bSleeping && Hinge.StoredJ()==0. && Hinge.Limit==0.);
        Strike(7.);
        Car.Reset();
        TestTrue(TEXT("A fresh grid resets the damaged panel"),
            Hinge.bSleeping && Hinge.Angle==0. && Hinge.Rate==0. && Parts.Panel==EPanelStage::Attached);
    }
    return !HasAnyErrors();
}
#endif
