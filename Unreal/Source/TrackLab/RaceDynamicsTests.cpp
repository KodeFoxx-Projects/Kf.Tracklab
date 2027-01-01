#if WITH_DEV_AUTOMATION_TESTS

#include "Misc/AutomationTest.h"
#include "RaceDynamics.h"
#include "TyreReadout.h"
#include "RaceSafety.h"
#include "RaceLapClock.h"

IMPLEMENT_SIMPLE_AUTOMATION_TEST(FTrackLabOffsetImpact, "TrackLab.Driving.OffsetImpact",
    EAutomationTestFlags_ApplicationContextMask | EAutomationTestFlags::ProductFilter)

bool FTrackLabOffsetImpact::RunTest(const FString&)
{
    using namespace TrackLab;
    const FRaceBarrier Stack{17, 0., -1.92, .4115, 1.5, -.75};
    for (const auto Model : {ERaceModel::GT, ERaceModel::Ironvale, ERaceModel::FunCup})
    {
        double ReferenceX = 0., ReferenceY = 0.;
        for (const int Hz : {120, 30, 60, 240})
        {
            FRaceDynamics Car;
            Car.Reset(Model, -30.);
            Car.SetSpeed(17.);
            for (int I = 0; I < 3 * Hz && Car.Impacts.empty(); ++I)
            {
                Car.Advance(1. / Hz, {.10}, &Stack, 1);
            }
            if (!TestTrue(TEXT("One corner contacted the offset stack"), Car.Impacts.size() == 1)) return false;
            const auto& Hit = Car.Impacts.front();
            TestTrue(TEXT("Front left strike"), Hit.BarrierId == Stack.Id && Hit.Corner == 0);
            TestTrue(TEXT("Plastic work comes from the impact"), Hit.AbsorbedJ > 0. && Hit.AbsorbedJ <= Hit.LostJ);
            TestTrue(TEXT("Panel release leaves the wheel attached"),
                     Hit.bPanelReleased && Hit.bLampReleased && Hit.bGrilleReleased && !Hit.bWheelReleased);
            TestTrue(TEXT("Front left alignment only"), Car.Wheels[0].ToeRad < 0. && Car.Wheels[1].ToeRad == 0.);
            FRaceDynamics Control = Car;
            Control.Repair();
            for (int I = 0; I < 3 * Hz; ++I)
            {
                Car.Advance(1. / Hz, {.55}, &Stack, 1);
                Control.Advance(1. / Hz, {.55}, &Stack, 1);
                if (!Car.Impacts.empty() || !Control.Impacts.empty())
                {
                    AddError(TEXT("Offset departure should clear the barrier after the first strike"));
                    return false;
                }
            }
            TestTrue(TEXT("Bent wheel pulls left of identical repaired launch"),
                     Car.X > 10. && Car.SpeedMps > 5. && Car.Y < Control.Y - 1.);
            if (Hz == 120)
            {
                ReferenceX = Car.X;
                ReferenceY = Car.Y;
            }
            TestEqual(TEXT("Frame partition X"), Car.X, ReferenceX, 1.e-7);
            TestEqual(TEXT("Frame partition Y"), Car.Y, ReferenceY, 1.e-7);
        }
    }
    return !HasAnyErrors();
}

IMPLEMENT_SIMPLE_AUTOMATION_TEST(FTrackLabContactSweep, "TrackLab.Driving.ContactSweep",
    EAutomationTestFlags_ApplicationContextMask | EAutomationTestFlags::ProductFilter)

bool FTrackLabContactSweep::RunTest(const FString&)
{
    using namespace TrackLab;
    FRaceDynamics Car;
    Car.Reset();
    // A flat corner travels diagonally over a thin post. Both endpoint poses miss.
    const FRaceBarrier Post{1, 2.56, .96, .01, .01, 0.};
    Car.SetSpeed(29.);
    Car.RightMps = -25.;
    Car.Advance(Car.StepSeconds, {}, &Post, 1);
    TestTrue(TEXT("Crossing inside one substep hits front right"),
             !Car.Impacts.empty() && Car.Impacts.front().Corner == 1);
    Car.Reset();
    const FRaceBarrier Rail{2, 1.95, 1.20, .11, .10, 0.};
    Car.YawRate = 2.2;
    Car.Advance(Car.StepSeconds, {}, &Rail, 1);
    TestTrue(TEXT("Yaw alone can sweep a nose into the rail"),
             !Car.Impacts.empty() && Car.Impacts.front().NormalY < -.99);

    // At this bend a grazing slide previously snagged a hidden rail end.
    FRaceSafety Safety;
    Safety.Build();
    const auto Start = FRaceRoute{false}.Sample(760.,-13.05);
    Car.Reset(ERaceModel::GT,Start.X,Start.Y,Start.YawRad-.105);
    Car.SetSpeed(42.);
    std::vector<FRaceBarrier> Nearby;
    double Peak = 0.;
    for (int I=0; I<36; ++I)
    {
        Nearby.clear();
        Safety.Nearby(Car,[&](const FRaceBarrier& B) { Nearby.push_back(B); });
        Car.Advance(1./60.,{},Nearby.data(),int(Nearby.size()));
        for (const auto& Hit : Car.Impacts) Peak = FMath::Max(Peak,Hit.ClosingMps);
    }
    TestTrue(TEXT("Grazing contact keeps speed across the joint"),Peak>1.6 && Peak<8. && Car.SpeedMps>35.);
    return !HasAnyErrors();
}

IMPLEMENT_SIMPLE_AUTOMATION_TEST(FTrackLabTyreContacts, "TrackLab.Driving.TyreContacts",
    EAutomationTestFlags_ApplicationContextMask | EAutomationTestFlags::ProductFilter)

bool FTrackLabTyreContacts::RunTest(const FString&)
{
    using namespace TrackLab;
    FRaceDynamics Car;
    Car.Reset();
    Car.SetSpeed(20.);
    auto& Left = Car.Wheels[0];
    Left.Surface = ERaceSurface::Grass;
    Car.Advance(.1, {});
    TestTrue(TEXT("Only the loaded grass patch picks up debris"), Left.Pickup.Grass > 0.f && Car.Wheels[1].Pickup.Total() == 0.f);
    TestTrue(TEXT("Grass reduces available force"), Left.GripN < Car.Wheels[1].GripN);
    const double Dirty = Left.Pickup.Total();
    Left.Surface = ERaceSurface::Asphalt;
    Left.Wetness = 1.;
    Car.Advance(.1, {});
    TestTrue(TEXT("Wet asphalt clears grass"), Left.Pickup.Total() < Dirty);
    TestTrue(TEXT("Wet slick has less grip"), Left.GripN < Car.Wheels[1].GripN);
    Car.Reset();
    Car.SetSpeed(25.);
    Car.Advance(.25, {0., 0., 0., true});
    TestTrue(TEXT("Rear lock heats and marks the rear tyre"),
             Car.Wheels[2].LockDamage > 0. && Car.Wheels[2].TemperatureC > Car.Wheels[0].TemperatureC);
    TestTrue(TEXT("Front tyre stays unlocked"), Car.Wheels[0].LockDamage == 0.);
    TestFalse(TEXT("No compound swaps in motion"),Car.ServiceTyres(ERaceTyre::Wet));
    const double Wear = Car.Wheels[2].Wear;
    Car.Wheels[2].bWheelReleased = true;
    Car.Advance(.1, {.8});
    TestTrue(TEXT("Released tyre carries no force or new wear"),
             Car.Wheels[2].GripN == 0. && Car.Wheels[2].Wear == Wear && Car.Wheels[2].LoadN == 0.);
    // A serviced tyre stays inside its temperature window during this lock.
    // It used to show 100% Ready because wear alone rounded down to zero.
    Car.Reset();
    Car.ServiceTyres(ERaceTyre::Baseline);
    Car.SetSpeed(40.);
    for (int I=0; I<12; ++I) Car.Advance(.25, {0.,0.,0.,true});
    const auto& Rear = Car.Wheels[2];
    const auto Status = FTyreReadout::From(Rear);
    TestTrue(TEXT("A real rear flat spot overrides Ready and reduces displayed life"),
             Rear.LockDamage>.05 && Rear.LockDamage<.1 && Rear.Wear<.005 &&
             Status.State==FTyreReadout::EState::Warning && FCString::Strcmp(Status.Label,TEXT("Flat spot"))==0 &&
             FMath::IsNearlyEqual(Status.Life,(1.-Rear.Wear)*(1.-Rear.LockDamage),1.e-9));
    Car.Reset(ERaceModel::Ironvale);
    Car.SetSpeed(22.);
    for (int I = 0; I < 360; ++I) Car.Advance(Car.StepSeconds, {.32, 0., .4});
    TestTrue(TEXT("Truck responds to steering without spinning"),
             Car.YawRad > .1 && Car.YawRad < 1. && Car.Wheels[0].LoadN > Car.Wheels[1].LoadN);
    return !HasAnyErrors();
}

IMPLEMENT_SIMPLE_AUTOMATION_TEST(FTrackLabPairContact, "TrackLab.Driving.PairContact",
    EAutomationTestFlags_ApplicationContextMask | EAutomationTestFlags::ProductFilter)

bool FTrackLabPairContact::RunTest(const FString&)
{
    using namespace TrackLab;
    FRaceDynamics A, B;
    const auto Momentum = [](const FRaceDynamics& C)
    {
        return C.Spec.MassKg * (std::cos(C.YawRad)*C.ForwardMps - std::sin(C.YawRad)*C.RightMps);
    };
    for (const bool bHeadOn : {true, false})
    {
        A.Reset();
        B.Reset(bHeadOn ? ERaceModel::GT : ERaceModel::FunCup);
        B.X = A.Spec.HalfLength + A.Spec.CentreOffsetM + B.Spec.HalfLength
            + (bHeadOn ? B.Spec.CentreOffsetM : -B.Spec.CentreOffsetM) + .04;
        B.YawRad = bHeadOn ? 3.141592653589793 : 0.;
        A.SetSpeed(bHeadOn ? 17. : 24.);
        B.SetSpeed(bHeadOn ? 17. : 5.);
        // Same external tyre and drag forces, with contact disabled.
        FRaceDynamics FreeA = A, FreeB = B;
        FreeA.Advance(A.StepSeconds, {});
        FreeB.Advance(B.StepSeconds, {});
        FRaceDynamics::AdvancePair(A.StepSeconds, A, {}, B, {});
        TestEqual(TEXT("Contact conserves pair momentum"), Momentum(A)+Momentum(B),
                  Momentum(FreeA)+Momentum(FreeB), 1.e-7);
        const auto Energy = [](const FRaceDynamics& C) { return .5*C.Spec.MassKg*C.SpeedMps*C.SpeedMps; };
        double Lost = 0.;
        for (const auto& Hit : A.Impacts) Lost += Hit.LostJ;
        for (const auto& Hit : B.Impacts) Lost += Hit.LostJ;
        TestEqual(TEXT("One loss budget across both cars"), Lost,
                  Energy(FreeA)+Energy(FreeB)-Energy(A)-Energy(B), 1.e-6);
        TestTrue(TEXT("Facing end on both cars takes load"), Lost > 0. && A.Impacts.size() == 2 &&
                 B.Impacts.size() == 2 && A.Impacts.front().bVehicle && B.Impacts.front().Corner == (bHeadOn ? 0 : 2));
    }

    A.Reset();
    B.Reset(ERaceModel::GT,-4.79,-2.20);
    for (auto& W : B.Wheels) W.SurfaceGrip = 0.;
    B.YawRate = 2.2;
    FRaceDynamics::AdvancePair(A.StepSeconds,A,{},B,{});
    TestTrue(TEXT("Pure rotation of second body strikes stationary first car"),
             A.Impacts.size() == 1 && B.Impacts.size() == 1 && A.Impacts.front().Corner == 2 &&
             B.Impacts.front().Corner == 1 && A.YawRate < -.5 && B.YawRate < 2.2);

    double AX = 0., BY = 0.;
    for (const int Hz : {120, 30, 60, 240})
    {
        A.Reset(ERaceModel::GT,-30.);
        B.Reset(ERaceModel::GT,0.,1.24);
        A.SetSpeed(25.);
        B.SetSpeed(7.);
        for (int I = 0; I < 3*Hz; ++I) FRaceDynamics::AdvancePair(1./Hz,A,{.10},B,{.15});
        TestTrue(TEXT("Overlapping front right and rear left deform separately"),
                 A.Wheels[1].Zone.CrushM > .1 && B.Wheels[2].Zone.CrushM > .1 &&
                 A.Wheels[0].Zone.CrushM == 0. && B.Wheels[3].Zone.CrushM == 0.);
        if (Hz == 120) { AX = A.X; BY = B.Y; }
        TestEqual(TEXT("Following car at different frame rates"), A.X, AX, 1.e-7);
        TestEqual(TEXT("Leading car at different frame rates"), B.Y, BY, 1.e-7);
    }
    return !HasAnyErrors();
}

IMPLEMENT_SIMPLE_AUTOMATION_TEST(FTrackLabTyreService, "TrackLab.Driving.TyreService",
    EAutomationTestFlags_ApplicationContextMask | EAutomationTestFlags::ProductFilter)

bool FTrackLabTyreService::RunTest(const FString&)
{
    using namespace TrackLab;
    using T=ERaceTyre;
    FRaceDynamics Car;
    Car.Reset(ERaceModel::Vela);
    TestTrue(TEXT("Formula recommendations use standing water"),Car.RecommendedTyre(.18)==T::Intermediate &&
        Car.RecommendedTyre(.75)==T::Wet && Car.ServiceTyres(T::Intermediate));
    Car.Reset();
    TestTrue(TEXT("No Formula tyres on GT"),!Car.ServiceTyres(T::Intermediate) && Car.RecommendedTyre(.4)==T::Wet);
    Car.Wheels[2].Wear=.7;
    Car.Wheels[1].ToeRad=.02;
    TestTrue(TEXT("Service renews all four tyres without repairing steering"),Car.ServiceTyres(T::Wet) &&
        Car.Wheels[2].Wear==0. && Car.Wheels[1].ToeRad==.02 && Car.Wheels[3].Compound==T::Wet);
    TestTrue(TEXT("Draining track keeps wets until four percent without automatically changing tyres"),
        Car.RecommendedTyre(.041)==T::Wet && Car.RecommendedTyre(.04)==T::Baseline &&
        Car.Wheels[0].Compound==T::Wet);
    Car.Reset(ERaceModel::Ironvale);
    TestTrue(TEXT("Reset restores standard truck tyres and only offers Wet"),
        Car.Wheels[0].Compound==T::Baseline && Car.NextTyre(T::Baseline)==T::Wet &&
        Car.NextTyre(T::Wet)==T::Baseline && !Car.ServiceTyres(T::Soft));
    const auto Stop = [](T Set,double Water)
    {
        FRaceDynamics GT;
        GT.Reset();
        GT.ServiceTyres(Set);
        for (auto& W : GT.Wheels) W.Wetness=Water;
        GT.SetSpeed(100./3.6);
        for (int I=0; I<1200 && GT.SpeedMps>.3; ++I) GT.Advance(GT.StepSeconds,{0.,1.});
        return GT.SpeedMps<=.3 ? GT.DistanceM : -1.;
    };
    const double WetStop=Stop(T::Wet,1.), DryStop=Stop(T::Baseline,0.);
    TestTrue(TEXT("Wet tyres shorten flooded stops and lengthen dry stops"),
        WetStop>0. && DryStop>0. && WetStop<Stop(T::Baseline,1.) && DryStop<Stop(T::Wet,0.));
    return !HasAnyErrors();
}

IMPLEMENT_SIMPLE_AUTOMATION_TEST(FTrackLabWetLine, "TrackLab.Driving.WetLine",
    EAutomationTestFlags_ApplicationContextMask | EAutomationTestFlags::ProductFilter)

bool FTrackLabWetLine::RunTest(const FString&)
{
    using namespace TrackLab;
    FRaceRoute Route;
    FRaceWater Water;
    auto Coast = [](double Speed, double Depth, ERaceSurface Surface = ERaceSurface::Asphalt)
    {
        FRaceDynamics Car;
        Car.Reset(ERaceModel::Vela);
        Car.SetSpeed(Speed);
        for (auto& W : Car.Wheels) { W.Wetness=Depth; W.Surface=Surface; }
        Car.Advance(Car.StepSeconds,{});
        return (Speed-Car.ForwardMps)/Car.StepSeconds;
    };
    TestEqual(TEXT("Water drag caps independently of aero load"),Coast(45.,1.)-Coast(45.,0.),.035,1.e-8);
    TestEqual(TEXT("Half depth, reverse: quarter resistance and opposite sign"),
              Coast(-25.,.5)-Coast(-25.,0.),-.00875,1.e-8);
    TestEqual(TEXT("No film resistance on grass"),Coast(25.,1.,ERaceSurface::Grass),
              Coast(25.,0.,ERaceSurface::Grass),1.e-8);
    Water.Advance(Route.LengthM(),1.,true,0.);
    const auto Grid = Route.Sample(-12.);
    FRaceDynamics Lead;
    Lead.Reset(ERaceModel::GT,Grid.X,Grid.Y,Grid.YawRad);
    Lead.SetSpeed(20.);
    auto Follower = Lead;
    double Last = 0.;
    for (int I=0; I<28; ++I)
    {
        Route.ApplySurface(Lead,&Water,Lead.DistanceM-Last);
        Last = Lead.DistanceM;
        Lead.Advance(1./60.,{});
    }
    Route.ApplySurface(Follower,&Water);
    const double Line = Follower.Wheels[0].Wetness;
    TestTrue(TEXT("A moving lead car clears a narrow line"),
             Line<.98 && Line>.7 && Water.Sample(Route.Sample(-12.,3.))>.999);
    Route.ApplySurface(Follower,&Water);
    TestEqual(TEXT("No distance, no displaced water"),Follower.Wheels[0].Wetness,Line,1.e-10);
    Water.Advance(Route.LengthM(),1.,true,300.);
    Route.ApplySurface(Follower,&Water);
    TestTrue(TEXT("Rain refills the cleared lane"),Follower.Wheels[0].Wetness>.999);
    return !HasAnyErrors();
}

IMPLEMENT_SIMPLE_AUTOMATION_TEST(FTrackLabGuidedLaps, "TrackLab.Driving.GuidedLaps",
    EAutomationTestFlags_ApplicationContextMask | EAutomationTestFlags::ProductFilter)

bool FTrackLabGuidedLaps::RunTest(const FString&)
{
    using namespace TrackLab;
    const TCHAR* Names[] = {TEXT("GT"), TEXT("Ironvale"), TEXT("FunCup"), TEXT("Vela"),
                            TEXT("Ridgeback"), TEXT("Clio"), TEXT("M2"), TEXT("Apex")};
    constexpr int Count = int(UE_ARRAY_COUNT(Names));
    static_assert(Count == int(ERaceModel::Apex) + 1);
    // Sample driver inputs at 15 Hz. Advance still runs eight 120 Hz physics steps.
    constexpr int Hz = 15;
    FRaceSafety Safety;
    Safety.Build();
    std::vector<FRaceBarrier> Nearby;
    for (const bool bGP : {false, true})
    for (const bool bWet : {false, true})
    for (int I = 0; I < Count; ++I)
    {
        const FRaceRoute Route{bGP};
        const double Length = Route.LengthM();
        const auto Grid = Route.Sample(-12.);
        FRaceDynamics Car;
        Car.Reset(ERaceModel(I), Grid.X, Grid.Y, Grid.YawRad);
        for (auto& Wheel : Car.Wheels) Wheel.Wetness = bWet ? 1. : 0.;
        auto Road = Route.ApplySurface(Car);
        FRaceLapClock Timing;
        Timing.bFinishRequested = true;
        double LapSeconds = 0.;
        const int Limit = bGP ? 320 : 170;
        for (int Frame = 1; Frame <= Hz * (Limit + 10); ++Frame)
        {
            const double Previous = Road.DistanceM;
            Nearby.clear();
            Safety.Nearby(Car, [&](const FRaceBarrier& Wall) { Nearby.push_back(Wall); });
            Car.Advance(1. / Hz, Route.Guide(Car), Nearby.data(), int(Nearby.size()));
            Road = Route.ApplySurface(Car);
            if (!Car.Impacts.empty() || !std::isfinite(Road.DistanceM) || !std::isfinite(Road.OffsetM)
                || std::abs(Road.OffsetM) + Car.Spec.HalfWidth > Road.HalfWidth) break;

            const double Delta = std::remainder(Road.DistanceM-Previous,Length);
            Timing.Step(Route,Road,Car,Previous,Delta,double(Frame)/Hz,1./Hz);
            if (Timing.bFinished)
            {
                for (const double Split : Timing.LastSectors) LapSeconds += Split;
                break;
            }
        }
        TestTrue(FString::Printf(TEXT("%s %s %s clean lap, %.2fs, station %.2fm, offset %.2fm, hits %d"),
                 Names[I], bGP ? TEXT("GP") : TEXT("Indy"), bWet ? TEXT("wet") : TEXT("dry"),
                 LapSeconds, Road.DistanceM, Road.OffsetM, int(Car.Impacts.size())),
                 LapSeconds >= Length / 30. && LapSeconds <= Limit);
    }
    return !HasAnyErrors();
}

#endif
