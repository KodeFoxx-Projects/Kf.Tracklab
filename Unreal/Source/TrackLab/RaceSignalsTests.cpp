#if WITH_DEV_AUTOMATION_TESTS

#include "Misc/AutomationTest.h"
#include "RaceSignals.h"

IMPLEMENT_SIMPLE_AUTOMATION_TEST(FTrackLabSignals, "TrackLab.Driving.Flags",
    EAutomationTestFlags_ApplicationContextMask | EAutomationTestFlags::ProductFilter)

bool FTrackLabSignals::RunTest(const FString&)
{
    using namespace TrackLab;
    using F = ERaceFlag;
    for (bool bGP : {false,true})
    {
        const FRaceRoute Route{bGP};
        const auto Gates = Route.SectorGatesM();
        FRaceSignals Own, Other;
        FRaceDynamics Car;
        FRacePoint P = Route.Sample(-12.);
        auto Step = [&](int Frames, double Speed)
        {
            Car.YawRad = P.YawRad;
            Car.ForwardMps = Speed;
            Car.SpeedMps = std::abs(Speed);
            for (int I=0; I<Frames; ++I) Own.Step(Route,P,Car,.05);
            return Own.Notice(nullptr,false).Flag;
        };
        TestTrue(TEXT("No parked grid incident"),Step(60,0.)==F::None);
        Step(1,10.);
        TestTrue(TEXT("White then double yellow"),Step(16,0.)==F::White && Step(35,0.)==F::DoubleYellow);
        TestTrue(TEXT("Stationary car reports sector 3"),Own.Notice(nullptr,false).Sector==3);
        TestTrue(TEXT("Clear then quiet"),Step(1,10.)==F::Green && Step(35,10.)==F::None);

        P = Route.Sample(Gates[0],-12.);
        TestTrue(TEXT("Off track on first beam"),Step(1,10.)==F::Yellow && Own.Notice(nullptr,false).Sector==2);
        P = Route.Sample(Gates[1],-12.);
        Step(1,10.);
        TestTrue(TEXT("Rival sees original sector"),Other.Notice(&Own,false).bRival && Other.Notice(&Own,false).Sector==2);
        P = Route.Sample(Gates[1]);
        TestTrue(TEXT("Green, then warning"),Step(1,10.)==F::Green && Step(34,10.)==F::Warning);
        TestTrue(TEXT("Wrong way threshold"),Step(8,-10.)!=F::Yellow && Step(1,-10.)==F::Yellow && Own.bWrongWay);
        TestTrue(TEXT("Black requires more than six seconds"),Step(111,-10.)==F::Yellow && Step(1,-10.)==F::Black);
        TestTrue(TEXT("Switch back to forward guide retains order"),Step(2,10.)==F::Black &&
            Own.bPitRequested && Own.BlockTiming() && !Other.BlockTiming() && !Other.bPitRequested);
        Own = {};
        P = Route.Sample(5.,11.);
        TestTrue(TEXT("Pit return is clear"),Step(1,10.)==F::None && Step(60,0.)==F::None && !Own.BlockTiming());

        P = Route.Sample(1.);
        Car.Impacts.emplace_back().bWheelReleased = true;
        Car.Wheels[0].bWheelReleased = true;
        TestTrue(TEXT("Unsafe hit is local double yellow first"),Step(1,20.)==F::DoubleYellow && Own.BlockTiming());
        Car.Impacts.clear();
        TestTrue(TEXT("Driver sees red, rival sees local hazard"),Step(61,0.)==F::Red &&
            Other.Notice(&Own,false).Flag==F::DoubleYellow && Other.Notice(&Own,false).Sector==1);
        TestTrue(TEXT("Finish overrides traffic"),Other.Notice(&Own,true).Flag==F::Chequered);
    }
    return true;
}

#endif
