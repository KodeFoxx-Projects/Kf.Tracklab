#if WITH_DEV_AUTOMATION_TESTS

#include "WorkshopTerrain.h"
#include "Engine/World.h"
#include "Misc/AutomationTest.h"
#include "Misc/ScopeExit.h"

IMPLEMENT_SIMPLE_AUTOMATION_TEST(FTrackLabPitContacts, "TrackLab.Workshop.PitContacts",
    EAutomationTestFlags_ApplicationContextMask | EAutomationTestFlags::ProductFilter)

bool FTrackLabPitContacts::RunTest(const FString&)
{
    using namespace TrackLab;
    UWorld* World = UWorld::CreateWorld(EWorldType::Game,false);
    if (!TestNotNull(TEXT("Transient test world"),World)) return false;
    ON_SCOPE_EXIT { World->DestroyWorld(false); };
    auto* Site = World->SpawnActor<AWorkshopTerrain>(FVector(2000000.,0.,0.),FRotator::ZeroRotator);
    FTrackDocument Silver;
    if (!TestTrue(TEXT("Silver Basin with lane and lake"),Site && Silver.OpenStock(TEXT("SilverBasin")) &&
        Silver.Get().Basins.Num()==1 && Site->Build(Silver.Get()) && Site->Pit.Length>0.)) return false;
    const auto LaneAt = [Site](double Station)
    {
        const auto P = Site->Sample(Station);
        return Site->Sample(Station,Site->Pit.Side*Site->Pit.Offset(P.DistanceM,P.HalfWidth));
    };
    const auto Start = LaneAt(Site->Pit.Ends.Entry+.45*Site->Pit.Length);
    FTrackDesign Shore = Silver.Get();
    auto& Lake = Shore.Basins[0];
    TestTrue(TEXT("Lake bed carved under water"),Site->GroundZMetres(Lake.Centre.X,Lake.Centre.Y)<Lake.Surface);
    FWorkshopPit Preview;
    Lake.Centre = FVector2D(Start.X,Start.Y)-Lake.Rim(0.);
    TestTrue(TEXT("Reject a shoreline crossing in the draft"),Site->PreviewPit(Shore,Preview)!=nullptr);

    // DrivePrototype uses the same Project query for all four tyres and crest detection.
    FRaceDynamics GT;
    GT.Reset(ERaceModel::GT,Start.X,Start.Y,Start.YawRad);
    GT.SetSpeed(14.);
    const FRaceContacts Contacts{Site,nullptr,[](const void* Ground,double X,double Y)
        { return static_cast<const AWorkshopTerrain*>(Ground)->Project(X,Y).Z; }};
    const auto OnLane = [&GT,Site](double Film)
    {
        const auto P = Site->ApplySurface(GT,1./60.);
        for (const auto& W : GT.Wheels)
            if (W.Surface!=ERaceSurface::Asphalt || W.SurfaceGrip!=.88 || W.Wetness!=Film) return false;
        return Site->Pit.Contains(P.DistanceM,P.HalfWidth,P.OffsetM) && P.Z>=Site->GroundZMetres(GT.X,GT.Y);
    };
    TestTrue(TEXT("Four dry contacts"),OnLane(0.));
    Site->SetTestWater(true);
    int32 Frames = 0;
    for (; Frames<60 && OnLane(.75); ++Frames) GT.Advance(1./60.,{},nullptr,0,Contacts);
    TestTrue(TEXT("Coast a full wet second on the paved lane"),
        Frames==60 && std::hypot(GT.X-Start.X,GT.Y-Start.Y)>10.);
    const auto Main = Site->Sample(Start.DistanceM);
    GT.X=Main.X;
    GT.Y=Main.Y;
    Site->ApplySurface(GT);
    for (const auto& W : GT.Wheels)
        TestTrue(TEXT("Main road restores grip and retains film"),W.SurfaceGrip>.95 && W.Wetness>.7);

    FTrackDocument Loop;
    TArray<FRacePoint> Path;
    const double Lap = AWorkshopTerrain::MakePath(Loop.Get(),Path);
    if (!TestTrue(TEXT("Manual left lane wraps through zero"),
        Loop.SetPit(-1,FPitAnchors{Lap-68.,220.},Lap) && Site->Build(Loop.Get()) && Site->Pit.Side==-1)) return false;
    for (double D : {-2.,0.,2.})
    {
        const auto At = LaneAt(D);
        GT.Reset(ERaceModel::GT,At.X,At.Y,At.YawRad);
        TestTrue(TEXT("Seated wet axle pairs on both sides of the wrap"),OnLane(.75));
    }
    FTrackDesign Compact;
    Compact.PitSegment = 1;
    Compact.Points = {{0.,0.},{50.,0.},{100.,0.},{100.,90.},{0.,90.}};
    if (!TestTrue(TEXT("Recover a pinned 72.1 m straight without editing radii"),
        Site->Build(Compact) && std::abs(Site->Pit.Length-64.89)<.001)) return false;
    const auto Generated = Site->Pit.Ends;
    const auto Manual = Site->AlternatePit();
    Compact.Pit = FPitAnchors{1.,81.};
    if (!TestTrue(TEXT("Manual preview uses the unreserved road before Apply"),
        Manual && !Site->PreviewPit(Compact,Preview,Manual.Get()) && Preview.Lap<Site->LengthM() &&
        Site->Build(Compact) && Site->LengthM()==Preview.Lap && Site->Pit.Ends==Preview.Ends)) return false;
    const auto Automatic = Site->AlternatePit();
    Compact.Pit.Reset();
    TestTrue(TEXT("Reset restores the original generated pair in preview and on Apply"),
        Automatic && !Site->PreviewPit(Compact,Preview,Automatic.Get()) && Preview.Ends==Generated &&
        Site->Build(Compact) && Site->Pit.Ends==Generated);
    return true;
}
#endif
