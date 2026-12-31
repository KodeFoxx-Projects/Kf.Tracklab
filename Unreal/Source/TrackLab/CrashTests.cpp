#if WITH_DEV_AUTOMATION_TESTS

#include "Misc/AutomationTest.h"
#include "CrashZone.h"
#include "TrackLabDamage.h"

IMPLEMENT_SIMPLE_AUTOMATION_TEST(FTrackLabProgressiveImpact, "TrackLab.Crash.ProgressiveImpact",
    EAutomationTestFlags_ApplicationContextMask | EAutomationTestFlags::ProductFilter)

bool FTrackLabProgressiveImpact::RunTest(const FString&)
{
    using namespace TrackLab;
    constexpr FCrashZoneSpec Spec{40000., 120000., 0.30, 2000.};
    constexpr double Tolerance = 1.e-8;
    FCrashZone Outer, Inner;
    FCrashParts NearSide, OffSide;

    // Two paths on the same panel receive different work from an offset strike.
    const auto OuterHit = Outer.Apply(Spec, 19400., 76000.);
    const auto InnerHit = Inner.Apply(Spec, 10000., 58000.);
    TestTrue(TEXT("Outer mount fails at the release threshold"), OuterHit.bSeparatedNow);
    TestFalse(TEXT("Inner mount survives"), InnerHit.bSeparatedNow);
    TestEqual(TEXT("Force-limited shortening in metres"), Inner.CrushM, .15, Tolerance);
    TestEqual(TEXT("Plastic work in joules"), InnerHit.AbsorbedJ, 7350., Tolerance);
    TestEqual(TEXT("Work left for the next member"), InnerHit.RemainingJ, 2650., Tolerance);
    TestEqual(TEXT("Released path carries no load"), Outer.ResistanceN(Spec), 0., Tolerance);

    const FCrashPartLoads Strike{2100., 24000., 5800., 0., OuterHit.bSeparatedNow, InnerHit.bSeparatedNow};
    TestFalse(TEXT("One mount still holds the panel"), NearSide.Apply(Strike));
    TestTrue(TEXT("Panel hangs on its surviving mount"), NearSide.Panel == EPanelStage::Hanging);
    TestTrue(TEXT("Lamp goes out before housing loss"), NearSide.Lamp == ELampStage::Failed);
    TestTrue(TEXT("Grille buckles before release"), NearSide.Grille == EGrilleStage::Buckled);
    TestTrue(TEXT("Loaded suspension bends"), NearSide.Suspension == ESuspensionStage::Bent);
    TestFalse(TEXT("Duplicate first mount cannot release panel"), NearSide.Apply(Strike));

    const auto FullStroke = Inner.Apply(Spec, 10050., 76000.);
    TestFalse(TEXT("Exhausting stroke alone cannot release mount"), FullStroke.bSeparatedNow);
    TestEqual(TEXT("Full stroke in metres"), Inner.CrushM, .30, Tolerance);
    TestFalse(TEXT("Grille loss alone leaves panel attached"), NearSide.Apply({0., 0., 19000.}));
    TestTrue(TEXT("Grille separates"), NearSide.Grille == EGrilleStage::Detached);
    TestTrue(TEXT("Housing survives the grille strike"), NearSide.Lamp == ELampStage::Failed);
    NearSide.Apply({6900., 32000.});
    TestTrue(TEXT("Lamp housing separates"), NearSide.Lamp == ELampStage::Detached);
    TestTrue(TEXT("Suspension remains bent"), NearSide.Suspension == ESuspensionStage::Bent);
    TestTrue(TEXT("No pane load leaves glass intact"), NearSide.Glazing == EGlazingStage::Intact);

    const auto FinalHit = Inner.Apply(Spec, 2200., 76000.);
    TestEqual(TEXT("Mount tear work"), FinalHit.AbsorbedJ, 2000., Tolerance);
    TestEqual(TEXT("Unspent work survives release"), FinalHit.RemainingJ, 200., Tolerance);
    const FCrashPartLoads Release{0., 0., 0., 0., false, FinalHit.bSeparatedNow};
    TestTrue(TEXT("Last mount emits a release"), NearSide.Apply(Release));
    TestTrue(TEXT("Panel is detached"), NearSide.Panel == EPanelStage::Detached);
    TestFalse(TEXT("Replayed mount failure cannot duplicate debris"), NearSide.Apply(Release));
    TestTrue(TEXT("Panel loss alone leaves glass intact"), NearSide.Glazing == EGlazingStage::Intact);
    TestTrue(TEXT("Offside remains unaffected"), OffSide.Panel == EPanelStage::Attached &&
        OffSide.Lamp == ELampStage::Lit && OffSide.Grille == EGrilleStage::Intact &&
        OffSide.Suspension == ESuspensionStage::Intact && OffSide.Glazing == EGlazingStage::Intact);

    const FCrashPartLoads PaneStrike{0., 0., 0., 9000.};
    NearSide.Apply(PaneStrike);
    TestTrue(TEXT("Laminated pane retains cracks"), NearSide.Glazing == EGlazingStage::Cracked);
    FCrashPartSpec SideWindow;
    SideWindow.bLaminated = false;
    OffSide.Apply(PaneStrike, SideWindow);
    TestTrue(TEXT("Breakable pane fragments"), OffSide.Glazing == EGlazingStage::Fragmented);
    TestTrue(TEXT("Pane strike alone leaves lamp lit"), OffSide.Lamp == ELampStage::Lit);

    // The exact release boundary previously missed by one rounding step at 120 subdivisions.
    FCrashZone Substepped;
    int32 Releases = 0;
    for (int32 Step = 0; Step < 120; ++Step)
    {
        Releases += Substepped.Apply(Spec, 19400. / 120.).bSeparatedNow ? 1 : 0;
    }
    TestEqual(TEXT("Partitioned work releases once"), Releases, 1);
    TestEqual(TEXT("Partitioned work conserves joules"), Substepped.DissipatedJ, 19400., Tolerance);
    return !HasAnyErrors();
}

IMPLEMENT_SIMPLE_AUTOMATION_TEST(FTrackLabImpactWork, "TrackLab.Crash.OffsetWork",
    EAutomationTestFlags_ApplicationContextMask | EAutomationTestFlags::ProductFilter)

bool FTrackLabImpactWork::RunTest(const FString&)
{
    using namespace TrackLab;
    const FRaceBarrier Stack{1,0.,-1.92,.4115,1.5,-.75};
    FRaceDynamics Car;
    double PreviousM = 0.;
    for (double Speed : {9.,17.,43.})
    {
        Car.Reset(ERaceModel::GT,-30.);
        Car.SetSpeed(Speed);
        for (int I=0; I<480 && Car.Impacts.empty(); ++I) Car.Advance(Car.StepSeconds,{.10},&Stack,1);
        if (!TestTrue(TEXT("One offset strike"), Car.Impacts.size()==1)) return false;
        const auto& Hit = Car.Impacts.front();
        TestTrue(TEXT("Rail shortening progresses across the three launch speeds"), Hit.CrushM>PreviousM+.01);
        PreviousM = Hit.CrushM;
        TestTrue(TEXT("Plastic and hinge work exclude sliding loss"),
                 Hit.NormalJ<Hit.LostJ && Hit.AbsorbedJ+Hit.HingeJ<=Hit.NormalJ);
        TestTrue(TEXT("Skin can tear before the underlying rail bottoms"),
                 Hit.bPanelReleased==(Speed>=17.) && Hit.bWheelReleased==(Speed>=43.));
    }
    return !HasAnyErrors();
}

IMPLEMENT_SIMPLE_AUTOMATION_TEST(FTrackLabDamagePose, "TrackLab.Crash.DamagePose",
    EAutomationTestFlags_ApplicationContextMask | EAutomationTestFlags::ProductFilter)

bool FTrackLabDamagePose::RunTest(const FString&)
{
    using namespace TrackLab;
    FRaceDynamics Car;
    Car.Reset(ERaceModel::GT,-30.);
    Car.SetSpeed(17.);
    const FRaceBarrier Stack{17,0.,0.,.4115,1.5,0.};
    for (int I=0; I<240 && Car.Impacts.empty(); ++I) Car.Advance(Car.StepSeconds,{.10},&Stack,1);
    const FDamagePose HeadOn(Car);
    TestTrue(TEXT("Centred impact retains both failed corners"),
             HeadOn.Body[0]==EBodySkin::Torn && HeadOn.Body[1]==EBodySkin::Torn &&
             !HeadOn.Affected[2] && !HeadOn.Affected[3]);
    TestTrue(TEXT("Full-width crush releases both lamps with the collapsed carrier"),
             Car.Wheels[0].Parts.Lamp==ELampStage::Detached &&
             Car.Wheels[1].Parts.Lamp==ELampStage::Detached &&
             Car.Impacts.size()==2 && Car.Impacts[0].bLampReleased && Car.Impacts[1].bLampReleased);
    Car.Wheels[3].Parts.Apply({2000.});
    const FDamagePose Tail(Car);
    TestTrue(TEXT("Rear lamp failure changes only its own quarter"),
             Tail.Body[3]==EBodySkin::Dented && Tail.Body[2]==EBodySkin::Clean &&
             Tail.Body[0]==EBodySkin::Torn && Tail.Body[1]==EBodySkin::Torn);
    Car.Repair();
    const FDamagePose Clean(Car);
    TestTrue(TEXT("Repair restores all corners"), Clean.Affected==std::array<bool,4>{});
    FRaceDynamics Nudge;
    Nudge.Reset(ERaceModel::GT,-4.);
    Nudge.SetSpeed(2.);
    for (int I=0; I<240 && Nudge.Impacts.empty(); ++I) Nudge.Advance(Nudge.StepSeconds,{},&Stack,1);
    TestTrue(TEXT("Small centred bump leaves both lamps lit"), !Nudge.Impacts.empty() &&
             Nudge.Wheels[0].Parts.Lamp==ELampStage::Lit && Nudge.Wheels[1].Parts.Lamp==ELampStage::Lit);
    Car.Wheels[0].Parts.Apply({0.,0.,0.,0.,true,true});
    Car.Wheels[1].Zone.CrushM = .15;
    Car.Wheels[1].Parts.Apply({0.,0.,19000.});
    const FDamagePose Mixed(Car);
    TestTrue(TEXT("Shared splitter and legacy body resolve independently"),
             Mixed.PrimaryFront==0 && Mixed.LipSide==1 && Mixed.Lip==EGrilleStage::Detached &&
             Mixed.Body[1]==EBodySkin::Dented && Mixed.Body[0]==EBodySkin::Torn);
    return !HasAnyErrors();
}

#endif
