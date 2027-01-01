#if WITH_DEV_AUTOMATION_TESTS

#include "Misc/AutomationTest.h"
#include "RaceLapClock.h"
#include "RaceSafety.h"

IMPLEMENT_SIMPLE_AUTOMATION_TEST(FTrackLabLapClock, "TrackLab.Driving.LapClock",
    EAutomationTestFlags_ApplicationContextMask | EAutomationTestFlags::ProductFilter)

bool FTrackLabLapClock::RunTest(const FString&)
{
    using namespace TrackLab;
    using EGate = FRaceLapClock::EGate;
    FRaceLapClock Rounded;
    Rounded.LastSectors = {33.9867, 28.2427, 31.91256};
    const auto Splits = Rounded.DisplaySplits();
    TestTrue(TEXT("Displayed splits agree with 1:34.142 despite fractional milliseconds"),
        Rounded.Milliseconds(Splits[0])+Rounded.Milliseconds(Splits[1])+Rounded.Milliseconds(Splits[2])==94142 &&
        Rounded.Milliseconds(94.14196)==94142);
    Rounded.LatestSectors = Rounded.LastSectors;
    TestTrue(TEXT("Tower and results use identical split rounding"),Rounded.DisplayLatest()==Splits &&
        Rounded.Milliseconds(Splits[1])==28242);
    FRaceSafety Safety;
    Safety.Build();
    for (const bool bGP : {false,true})
    {
        const FRaceRoute Route{bGP};
        const auto Gates = Route.SectorGatesM();
        FRaceDynamics Car;
        Car.Reset(ERaceModel::GT,0.);
        FRaceLapClock Clock;
        // A 1 m step crosses each gate three quarters of the way through the frame.
        ELapOwner Owner = ELapOwner::AI;
        auto Cross = [&](double At, double Time, double Offset = 0.)
        {
            const auto Road = Route.Sample(At+.25,Offset);
            Car.X = Road.X;
            Car.Y = Road.Y;
            Car.YawRad = Road.YawRad;
            return Clock.Step(Route,Road,Car,Route.Sample(At-.75).DistanceM,1.,Time+.025,.1,Owner);
        };
        TestTrue(TEXT("Grid crossing starts only"),Cross(0.,2.)==EGate::Start && !Clock.bLastCrossingTimed);
        using R = ETimingResult;
        Cross(Gates[0],22.);
        TestTrue(TEXT("Live S2 after first split, no early PB"),Clock.ActiveSector()==1 &&
            Clock.LatestSectors[0]==20. && Clock.Results[1]==R::Fastest && Clock.AI.BestSectors[0]==0.);
        Cross(Gates[1],43.);
        TestTrue(TEXT("Clean sectors commit at the line"),Cross(0.,65.)==EGate::Complete &&
            std::abs(Clock.GateTime-65.)<1.e-6 && std::abs(Clock.LastSectors[2]-22.)<1.e-6);
        TestTrue(TEXT("Guide owns first clean lap"),Clock.LastOwner==ELapOwner::AI &&
            Clock.BestOwner==ELapOwner::AI && Clock.AI.BestLap==63. && Clock.You.BestLap==0. &&
            Clock.Results[0]==R::Fastest);
        const auto Best = Clock.BestSectors;
        Clock.bFinishRequested = true;
        Cross(Gates[0],84.);
        Cross(Gates[1],103.);
        // Glance off the real pit wall just before the stripe. The car
        // stays on the asphalt and the rub is too light to create damage.
        auto Trial = Clock;
        const auto Start = Route.Sample(-.20,5.153);
        FRaceDynamics TestCar;
        TestCar.Reset(ERaceModel::GT,Start.X,Start.Y,Start.YawRad+.03);
        TestCar.SetSpeed(20.);
        Route.ApplySurface(TestCar);
        TestCar.Advance(1./30.,{},Safety.Walls.data(),int(Safety.Walls.size()));
        const auto End = Route.Project(TestCar.X,TestCar.Y);
        const double Step = std::remainder(End.DistanceM-Start.DistanceM,Route.LengthM());
        TestTrue(TEXT("On-track wall rub cannot finish"),TestCar.bBarrierContact && TestCar.Impacts.empty() &&
            End.DistanceM<1. && End.OffsetM<End.HalfWidth &&
            Trial.Step(Route,End,TestCar,Start.DistanceM,Step,122.,1./30.)==EGate::Invalid &&
            !Trial.bFinished && Trial.BestSectors==Best);
        TestCar.Advance(1./30.,{});
        TestTrue(TEXT("Contact clears on the next free step"),!TestCar.bBarrierContact);
        Trial = Clock;
        TestCar.Wheels[0].Parts.Suspension = ESuspensionStage::Broken;
        TestTrue(TEXT("Unsafe suspension cannot finish"),
            Trial.Step(Route,End,TestCar,Start.DistanceM,Step,122.,1./30.)==EGate::Invalid);
        Trial = Clock;
        TestCar.Repair();
        TestCar.SetSpeed(2.);
        TestTrue(TEXT("Slow 9 m position jump cannot finish"),
            Trial.Step(Route,End,TestCar,Route.Sample(End.DistanceM-9.).DistanceM,9.,122.,1./60.)==EGate::Invalid);
        TestTrue(TEXT("Pit transit cannot finish"),Cross(0.,122.,11.)==EGate::Invalid &&
            !Clock.bFinished && !Clock.bLastCrossingTimed && Clock.BestSectors==Best);
        TestTrue(TEXT("First line out of pits starts only"),Cross(0.,190.)==EGate::Start);
        Cross(Gates[0],210.);
        Cross(Gates[1],230.);
        Clock.Invalidate(); // service or recovery before the finish
        TestTrue(TEXT("Interrupted lap retains previous results"),Cross(0.,258.)==EGate::Start &&
            !Clock.bFinished && Clock.LastSectors==Best);
        Cross(Gates[0],277.);
        Cross(Gates[1],298.);
        TestTrue(TEXT("Next valid lap finishes"),Cross(0.,321.)==EGate::Complete && Clock.bFinished &&
            Clock.bLastCrossingTimed && std::abs(Clock.BestSectors[0]-19.)<1.e-6);
        Clock = {};
        TestTrue(TEXT("New trial clears finish and results"),!Clock.bFinished && !Clock.bFinishRequested &&
            Clock.BestSectors[0]==0. && Clock.AI.BestLap==0. && Clock.ActiveSector()==-1);

        Cross(0.,2.);
        Cross(Gates[0],21.);
        Owner = ELapOwner::You;
        Cross(Gates[1],41.);
        Cross(0.,62.);
        TestTrue(TEXT("Assisted lap gives neither solo column credit"),Clock.LastOwner==ELapOwner::Assisted &&
            Clock.You.BestLap==0. && Clock.AI.BestLap==0. && Clock.You.BestSectors[1]==0. &&
            Clock.Results[0]==R::None && Clock.Results[1]==R::None && Clock.LiveOwner==ELapOwner::You);
        Cross(Gates[0],82.);
        Cross(Gates[1],103.);
        Cross(0.,125.);
        TestTrue(TEXT("First full manual lap owns three splits"),Clock.You.BestLap==63. &&
            Clock.You.BestSectors==Clock.LastSectors && Clock.BestOwner==ELapOwner::Assisted);
        Cross(Gates[0],144.5);
        Cross(Gates[1],165.5002);
        Cross(0.,188.5);
        TestTrue(TEXT("Prior columns decide PB, display tie and slower"),Clock.Results[1]==R::Personal &&
            Clock.Results[2]==R::Equal && Clock.Results[3]==R::Slower && Clock.Results[0]==R::Slower);
        Cross(Gates[0],206.);
        TestTrue(TEXT("New S1 does not re-round the previous S2 or S3"),Clock.DisplayLatest()[0]==17.5 &&
            Clock.DisplayLatest()[2]==Clock.DisplaySplits()[2]);
        Clock.Invalidate();
        TestTrue(TEXT("Interruption discards provisional sector only"),Clock.bInterrupted &&
            Clock.LatestSectors==Clock.LastSectors &&
            Clock.You.BestSectors[0]==19.5 && Clock.Results[1]==R::None && Clock.LastOwner==ELapOwner::You);
        TestTrue(TEXT("Restart timing at a clean line"),Cross(0.,250.)==EGate::Start && !Clock.bInterrupted);
    }
    return true;
}

#endif
