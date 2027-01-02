#if WITH_DEV_AUTOMATION_TESTS

#include "WorkshopTerrain.h"
#include "ProceduralMeshComponent.h"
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
    // The camera crossed a gantry post during the Silver Basin pit impact.
    const auto Beam=Site->Sample(Site->StartDistanceM+24.);
    const FVector Mid=Site->GetActorLocation()+100.*FVector(Beam.X,Beam.Y,Beam.Z+2.);
    const FVector GantryAxis=FVector(-std::sin(Beam.YawRad),std::cos(Beam.YawRad),0.);
    const FVector Foot=Mid+100.*(Beam.HalfWidth+3.)*GantryAxis;
    auto* Mesh=Site->FindComponentByClass<UProceduralMeshComponent>();
    if (!TestNotNull(TEXT("Workshop furniture"),Mesh)) return false;
    Site->UpdateGantryView(Foot-200.*GantryAxis,Foot+200.*GantryAxis);
    TestTrue(TEXT("Clear obstructing gantry but keep the wall"),!Mesh->IsMeshSectionVisible(11) &&
        Mesh->IsMeshSectionVisible(7));
    Site->UpdateGantryView(Mid-200.*GantryAxis,Mid+200.*GantryAxis);
    TestTrue(TEXT("Restore gantry on clear sight line"),Mesh->IsMeshSectionVisible(11));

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
    if (!TestTrue(TEXT("Silver Basin wall matches the tagged 17-bay layout"),
        Site->PitWall.IsSet() && std::abs(Site->PitWall->X+21.601)<.02 && std::abs(Site->PitWall->Y-243.5)<.02 &&
        Site->PitWall->HalfLength==110. && Site->PitWall->HalfWidth==.35)) return false;
    const auto Wall=Site->PitWall.GetValue();
    TestEqual(TEXT("No duplicate shields through pit access"),Site->NearbyBarriers(GT).Count,1);
    for (; Frames<60 && OnLane(.75); ++Frames) GT.Advance(1./60.,{},&Wall,1,Contacts);
    TestTrue(TEXT("Coast a full wet second on the paved lane"),
        Frames==60 && std::hypot(GT.X-Start.X,GT.Y-Start.Y)>10.);
    const auto Main = Site->Sample(Start.DistanceM);
    GT.X=Main.X;
    GT.Y=Main.Y;
    Site->ApplySurface(GT);
    for (const auto& W : GT.Wheels)
        TestTrue(TEXT("Main road restores grip and retains film"),W.SurfaceGrip>.95 && W.Wetness>.7);

    for (double Side : {-1.,1.})
    {
        GT.Reset(ERaceModel::GT,Wall.X,Wall.Y+Side*6.5,-Side*UE_DOUBLE_PI*.5);
        GT.SetSpeed(8.);
        double Work=0.;
        for (int32 I=0; I<60; ++I)
        {
            Site->ApplySurface(GT,1./60.);
            GT.Advance(1./60.,{},&Wall,1,Contacts);
            for (const auto& Hit : GT.Impacts) Work+=Hit.NormalJ;
        }
        TestTrue(TEXT("Either face prevents crossing and dissipates impact energy"),
            (GT.Y-Wall.Y)*Side>2. && Work>10000. && GT.SpeedMps<2.);
    }

    const auto AtOffset=[Site](double Station,double Offset)
    {
        FRaceWheel Probe;
        const auto P=Site->Sample(Station,Offset);
        Site->Project(P.X,P.Y,&Probe);
        return Probe.Surface;
    };
    TestTrue(TEXT("Silver Basin transitions from apron through gravel to grass"),
        Site->RunoffSections.IsEmpty() && AtOffset(0.,12.)==ERaceSurface::Asphalt && AtOffset(0.,18.)==ERaceSurface::Gravel &&
        AtOffset(0.,27.)==ERaceSurface::Grass);
    const auto Bed=Site->Sample(0.,18.);
    GT.Reset(ERaceModel::GT,Bed.X,Bed.Y,Bed.YawRad);
    GT.SetSpeed(14.);
    Site->ApplySurface(GT,1./60.);
    GT.Advance(1./60.,{},nullptr,0,Contacts);
    for (const auto& W : GT.Wheels)
        TestTrue(TEXT("Wet loaded tyres collect stones and dirt without grass"),
            W.Surface==ERaceSurface::Gravel && W.Wetness==.75 && W.LoadN>0. &&
            W.Pickup.Dirt>0. && W.Pickup.Grass==0.);

    // Drive outwards across the gravel at the track seam, toward the
    // v0.7 belted wall 24.964 m from the centre of Silver Basin.
    GT.Reset(ERaceModel::GT,Bed.X,Bed.Y,Bed.YawRad+.5*UE_DOUBLE_PI);
    GT.SetSpeed(14.);
    double BarrierWork=0.;
    for (int32 I=0; I<60; ++I)
    {
        Site->ApplySurface(GT,1./60.);
        const auto Near=Site->NearbyBarriers(GT);
        GT.Advance(1./60.,{},Near.Data,Near.Count,Contacts);
        for (const auto& Hit : GT.Impacts) if (Hit.BarrierId!=Wall.Id) BarrierWork+=Hit.NormalJ;
    }
    const double Across=Site->Project(GT.X,GT.Y).OffsetM;
    TestTrue(TEXT("Bend protection arrests a wet outward strike, clear of the pit"),
        BarrierWork>50000. && Across>21. && Across<23. && GT.SpeedMps<2.);

    // The automatic pit occupies the right verge of the home straight.
    // An authored tyre wall fits on the left only, 8 m beyond the 9 m half-width.
    auto ProtectedStraight=Silver.Get();
    ProtectedStraight.Points[0].LeftBarrier=ETrackBarrier::Belted;
    ProtectedStraight.Points[0].RightBarrier=ETrackBarrier::Modular;
    if (!TestTrue(TEXT("A manual barrier keeps the pit driveable"),Site->Build(ProtectedStraight))) return false;
    bool bLeft=false, bRight=false;
    for (const auto& W : Site->BendWalls())
    {
        if (std::abs(W.X)>3.) continue;
        bLeft|=std::abs(W.Y+W.HalfWidth-205.)<.01;
        bRight|=std::abs(W.Y-W.HalfWidth-239.)<.01;
    }
    TestTrue(TEXT("A reserved pit gap overrides the opposite manual choice"),bLeft && !bRight);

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
    FTrackDocument Speedway;
    if (!TestTrue(TEXT("Editable banked pit wrap"),Speedway.OpenStock(TEXT("DaytonaSportsCar")) &&
        Speedway.Get().Pit.IsSet())) return false;
    const auto& Daytona=Speedway.Get();
    TestTrue(TEXT("No invented hills between authored speedway heights"),
        Daytona.TerrainBase(-432.,15.)==Daytona.TerrainBase(140.,-230.) &&
        FTrackDesign{}.TerrainBase(-432.,15.)!=FTrackDesign{}.TerrainBase(140.,-230.));
    auto Ends=*Speedway.Get().Pit;
    const double OriginalLap=Ends.Entry+245.;
    Ends.Entry+=10.;
    Ends.Exit-=1.;
    if (!TestTrue(TEXT("Edited anchors retain their own stripe"),Speedway.SetPit(-1,Ends,OriginalLap) &&
        Speedway.SetTimingLine(45.,OriginalLap) && Site->Build(Speedway.Get()) &&
        Site->StartDistanceM==45. && Site->Pit.Ends==Ends)) return false;
    for (double D : {-2.,0.,2.})
    {
        const auto At=LaneAt(D);
        GT.Reset(ERaceModel::GT,At.X,At.Y,At.YawRad);
        const auto Road=Site->ApplySurface(GT);
        TestTrue(TEXT("Left lane stays on station across banked seam"),
            std::abs(std::remainder(Road.DistanceM-D,Site->LengthM()))<.02 && Road.OffsetM<-20.);
        for (const auto& W : GT.Wheels)
            TestTrue(TEXT("Four wet pit contacts"),W.Surface==ERaceSurface::Asphalt && W.SurfaceGrip==.88 && W.Wetness==.75);
    }
    // Lake Lloyd is one six-knot decorative stream. Its mask reserves
    // both decks even when a user draws another river across the seam.
    auto Rivers=Speedway.Get().Rivers;
    if (!TestTrue(TEXT("Factory watercourse retained"),Rivers.Num()==6 && Rivers[0].bFirst)) return false;
    const auto MainAtZero=Site->Sample(0.), PitAtZero=LaneAt(0.);
    const FVector2D MainXY(MainAtZero.X,MainAtZero.Y), PitXY(PitAtZero.X,PitAtZero.Y);
    Rivers.Add({MainXY,50.,true});
    Rivers.Add({PitXY,50.,false});
    const auto Mask=WorkshopWater::PaintRivers(Rivers,*Site,{},FVector2D(-1024.,-1024.),129,16.);
    TestTrue(TEXT("No painted water on either driving surface"),!Mask.Near(MainXY,0.) && !Mask.Near(PitXY,0.) &&
        Mask.Near({-120.,-226.},0.) && !Mask.Near({-120.,-130.},0.));
    FTrackDesign Compact;
    Compact.PitSegment = 1;
    Compact.Points = {{0.,0.},{50.,0.},{100.,0.},{100.,90.},{0.,90.}};
    if (!TestTrue(TEXT("Recover a pinned 72.1 m straight without editing radii"),
        Site->Build(Compact) && !Site->PitWall.IsSet() && std::abs(Site->Pit.Length-64.89)<.001)) return false;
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
    // Only the lower approach at a crossing is eligible for the authored override.
    FTrackDocument Crossing;
    if (!TestTrue(TEXT("Suzuka lower approach"),Crossing.OpenStock(TEXT("Suzuka")) &&
                  Crossing.Get().Points.IsValidIndex(9))) return false;
    auto Design=Crossing.Get();
    Design.Points[9].Runoff=ETrackRunoff::Paved;
    Site->Build(Design);
    TestTrue(TEXT("Runoff available on the lower approach when paved"),
        Site->RunoffSections.Contains(9) && AtOffset(2530.,15.)!=ERaceSurface::Gravel);
    // At Suzuka the crossing is about 11 m tall. A small lateral offset
    // puts a wheel closer to the opposite centreline in plan view.
    for (double Station : {2594.62,5049.63})
    {
        Site->FollowDeck(-1.);
        const auto Approach=Site->Sample(Station-14.);
        GT.Reset(ERaceModel::GT,Approach.X,Approach.Y,Approach.YawRad);
        Site->ApplySurface(GT);
        const auto Patch=Site->Sample(Station,3.);
        const auto Hit=Site->Project(Patch.X,Patch.Y);
        TestTrue(TEXT("Wheel remains on its own deck crossing the other centreline"),
            std::abs(Hit.DistanceM-Station)<.15 && std::abs(Hit.Z-Patch.Z)<.05);
    }
    // At 64 m/s the sweep reaches the upper rail in XY from both roads.
    // The underpass must stay clear of that collision candidate.
    for (double Station : {2594.62,5049.63})
    {
        const auto Point=Site->Sample(Station);
        Site->FollowDeck(Station);
        GT.Reset(ERaceModel::GT,Point.X,Point.Y,Point.YawRad);
        GT.SetSpeed(64.);
        const auto Near=Site->NearbyBarriers(GT);
        bool bRail=false;
        for (int32 I=0; I<Near.Count; ++I) bRail|=Near.Data[I].HalfWidth==.12;
        TestEqual(TEXT("Only the upper drive meets the parapet"),bRail,Station>4000.);
    }

    // From the lower centreline, aim along the overhead road at a support.
    // Nearest-XY picking used to lift the car onto the deck before the strike.
    const auto Lower=Site->Sample(2594.62);
    Site->FollowDeck(Lower.DistanceM);
    GT.Reset(ERaceModel::GT,Lower.X,Lower.Y,Site->Sample(5049.63).YawRad);
    GT.SetSpeed(20.);
    double Rise=0., ImpactWork=0.;
    for (int32 I=0; I<84; ++I)
    {
        const auto Point=Site->ApplySurface(GT,1./60.);
        Rise=FMath::Max(Rise,std::abs(Point.Z-Lower.Z));
        const auto Near=Site->NearbyBarriers(GT);
        GT.Advance(1./60.,{},Near.Data,Near.Count,Contacts);
        for (const auto& Hit : GT.Impacts) ImpactWork+=Hit.NormalJ;
    }
    TestTrue(TEXT("Lower approach hits the support without snapping onto the upper road"),
        Rise<2. && ImpactWork>100000. && GT.SpeedMps<8.);

    Design.Points[9].Runoff=ETrackRunoff::Gravel;
    Site->Build(Design);
    TestTrue(TEXT("Gravel on the same portal leaves the road clear"),
        AtOffset(2530.,15.)==ERaceSurface::Gravel && AtOffset(2530.,0.)==ERaceSurface::Asphalt);
    FTrackDocument Historic;
    if (!TestTrue(TEXT("Load the banked Monza layout"),Historic.OpenStock(TEXT("Monza1955")) &&
        Site->Build(Historic.Get()))) return false;
    TestTrue(TEXT("Historic approach narrows both kerb contacts without narrowing the bank or pit envelope"),
        Site->Sample(2100.).HalfWidth==6. && Site->PaintedHalf(Site->Sample(2100.))<5.43 &&
        Site->PaintedHalf(Site->Sample(0.))==6. && AtOffset(2100.,5.2)==ERaceSurface::Asphalt &&
        AtOffset(2100.,5.7)==ERaceSurface::Kerb && AtOffset(3500.,-5.7)==ERaceSurface::Kerb);
    // A long banked straight used to carve an eight-metre trench on both sides.
    FTrackDesign Bank;
    Bank.bClosed=Bank.bAutoKerbs=false;
    Bank.Width=13.;
    Bank.Points={{0.,0.,0.,0.,22.},{2000.,0.,0.,0.,22.}};
    if (!TestTrue(TEXT("Open banked road"),Site->Build(Bank))) return false;
    for (double Side : {-1.,1.})
        TestTrue(TEXT("Banked shoulder joins the verge without a cliff"),
            std::abs(Site->Project(55.,6.5*Side).Z-Site->Project(55.,11.*Side).Z)<3.);
    return true;
}
#endif
