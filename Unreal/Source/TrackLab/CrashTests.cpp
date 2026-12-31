#if WITH_DEV_AUTOMATION_TESTS

#include "Misc/AutomationTest.h"
#include "CrashZone.h"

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

#endif
