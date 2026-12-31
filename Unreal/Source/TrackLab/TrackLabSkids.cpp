#include "TrackLabSkids.h"
#include "RangeSurface.h"

#include "Materials/MaterialInterface.h"
#include "ProceduralMeshComponent.h"
#include "TrackLabCircuit.h"
#include "WorkshopTerrain.h"

namespace TrackLab::Skids
{
// Match the contact widths in TrackLabTread, excluding rounded shoulders.
double HalfWidth(double Radius, bool bFront)
{
    switch (FMath::RoundToInt(1000.*Radius))
    {
        case 288: return .092;
        case 309: return .097;
        case 325: return .114;
        case 360: return bFront ? .136 : .143;
        case 445: return .117;
        case 500: return .165;
        case 840: return .49;
        default: return .137;
    }
}

double Deposit(const FRaceWheel& W, double StaticN)
{
    const auto& Slip = W.PeakSlip;
    if (W.bWheelReleased || Slip.LoadN<20. || Slip.WorkJ<=0. ||
        (W.Surface!=ERaceSurface::Asphalt && W.Surface!=ERaceSurface::Kerb)) return 0.;
    // Work is per 120 Hz physics step. Dividing by normal load and step time
    // gives a sliding speed equivalent, independent of render frame rate.
    const double Scrub = Slip.WorkJ / (Slip.LoadN*FRaceDynamics::StepSeconds);
    const double Side = FMath::SmoothStep(.075,.245,FMath::Abs(Slip.AngleRad));
    const double Along = Slip.bLocked ? 1. : FMath::SmoothStep(.11,.42,FMath::Abs(Slip.Ratio));
    // RouteOverlay retains a faint trace even on fully wet pavement.
    const double Water = 1.-.91*FMath::Clamp(W.Wetness,0.,1.);
    const double Pressure = FMath::Sqrt(FMath::Clamp(Slip.LoadN/StaticN,0.,1.4));
    return FMath::Min(.87,.86*FMath::Max(Side,Along)*FMath::SmoothStep(.18,2.1,Scrub)*Pressure*Water);
}

// Each side of the contact strip follows its own ground height.
bool Seat(FVector& P, const FRaceRoute* Route, const AWorkshopTerrain* Site, const ATrackLabCircuit* Venue)
{
    if (Site)
    {
        FRaceWheel Patch;
        P.Z = Site->Project(P.X,P.Y,&Patch).Z+.004;
        return Patch.Surface!=ERaceSurface::Grass;
    }
    if (Route)
    {
        if (Venue)
        {
            bool bPaved = false;
            P.Z = Venue->SurfaceZMetres(P.X,P.Y,&bPaved)+.004;
            return bPaved;
        }
        const auto Road = Route->Project(P.X,P.Y);
        const double Outside = FMath::Abs(Road.OffsetM)-Road.HalfWidth;
        const double Pit = Road.OffsetM>0. ? Route->PitExtensionM(Road.DistanceM) : 0.;
        P.Z = Road.Z+.009;
        if (Outside<=Pit) return true;
        if (Outside>2.25 || !(Road.OffsetM<0. ? Road.bLeftKerb : Road.bRightKerb)) return false;
        P.Z += FRaceRoute::KerbHeightM(Outside);
        return true;
    }
    P.Z = RangeSurface::SeatM(P.X,P.Y)+.003;
    return RangeSurface::At(P.X,P.Y)!=ERaceSurface::Grass;
}
}

ATrackLabSkids::ATrackLabSkids()
{
    PrimaryActorTick.bCanEverTick = false;
    Mesh = CreateDefaultSubobject<UProceduralMeshComponent>(TEXT("Rubber"));
    SetRootComponent(Mesh);
    Mesh->SetMobility(EComponentMobility::Movable);
    Mesh->SetCanEverAffectNavigation(false);
    Mesh->SetCollisionEnabled(ECollisionEnabled::NoCollision);
    Mesh->SetGenerateOverlapEvents(false);
    Mesh->SetCastShadow(false);
}

void ATrackLabSkids::BeginPlay()
{
    Super::BeginPlay();
    auto* Material = LoadObject<UMaterialInterface>(nullptr,TEXT("/Game/Inspection/Effects/Skid.Skid"),
                                                     nullptr,LOAD_Quiet|LOAD_NoWarn);
    if (!Material)
    {
        UE_LOG(LogTemp,Warning,TEXT("TrackLabSkids disabled, Skid material missing"));
        return;
    }
    // Fixed topology. Only pages with new deposits are uploaded.
    TArray<int32> Indices;
    Indices.Reserve(6*PageSize);
    for (int32 I=0; I<4*PageSize; I+=4)
        Indices.Append({I,I+1,I+2, I+2,I+1,I+3});
    for (int32 I=0; I<PageCount; ++I)
    {
        auto& Page = Pages[I];
        Page.P.Init(FVector::ZeroVector,4*PageSize);
        Page.N.Init(FVector::UpVector,4*PageSize);
        Page.UV.Init(FVector2D::ZeroVector,4*PageSize);
        Page.Colors.Init(FColor::Transparent,4*PageSize);
        Mesh->CreateMeshSection(I,Page.P,Indices,Page.N,Page.UV,Page.Colors,{},false);
        Mesh->SetMaterial(I,Material);
        Mesh->SetMeshSectionVisible(I,false);
    }
    bReady = true;
}

void ATrackLabSkids::ResetMarks()
{
    Cursor = 0;
    for (auto& Trail : Trails) Trail = {};
    for (int32 I=0; I<PageCount; ++I)
    {
        auto& Page = Pages[I];
        if (Page.bShown) Mesh->SetMeshSectionVisible(I,false);
        Page.bShown = Page.bDirty = false;
    }
}

void ATrackLabSkids::Stamp(const FTrail& Start, const FTrail& End)
{
    auto& Page = Pages[Cursor/PageSize];
    const int32 V = 4*(Cursor%PageSize);
    Cursor = (Cursor+1)%(PageSize*PageCount);
    if (!Page.bShown && !Page.bDirty)
    {
        Page.P.Init(100.*Start.L,4*PageSize);
        Page.Colors.Init(FColor::Transparent,4*PageSize);
    }
    const FVector Normal = FVector::CrossProduct(End.L-Start.L,Start.R-Start.L).GetSafeNormal();
    const double Origin = 4.*FMath::FloorToDouble(.25*Start.V);
    auto Row = [&](const FTrail& Point, int32 I)
    {
        Page.P[I] = 100.*Point.L;
        Page.P[I+1] = 100.*Point.R;
        Page.N[I] = Page.N[I+1] = Normal;
        const double U = Point.bGouge ? 2. : 0.;
        Page.UV[I] = FVector2D(U,Point.V-Origin);
        Page.UV[I+1] = FVector2D(U+1.,Point.V-Origin);
        const uint8 A = uint8(255.*Point.Alpha);
        Page.Colors[I] = Page.Colors[I+1] = Point.bGouge ? FColor(164,152,134,A) : FColor(32,29,27,A);
    };
    Row(Start,V);
    Row(End,V+2);
    Page.bDirty = true;
}

void ATrackLabSkids::Step(const TrackLab::FRaceDynamics& Car, const TrackLab::FRaceRoute* Route,
                         const AWorkshopTerrain* Workshop, double Dt, const ATrackLabCircuit* Venue, bool bRival)
{
    using namespace TrackLab::Skids;
    if (!bReady || Dt<=0.) return;
    const FVector Origin = Workshop ? Workshop->GetActorLocation() : FVector::ZeroVector;
    if (!GetActorLocation().Equals(Origin))
    {
        ResetMarks();
        SetActorLocation(Origin);
    }
    const FVector Forward(FMath::Cos(Car.YawRad),FMath::Sin(Car.YawRad),0.);
    const FVector Right(-Forward.Y,Forward.X,0.);
    const bool bRange = !Route && !Workshop;
    for (int32 I=0; I<4; ++I)
    {
        auto& Last = Trails[I+(bRival ? 4 : 0)];
        const auto& Wheel = Car.Wheels[I];
        const auto& G = Wheel.Ground;
        const bool bFloor = Wheel.bWheelReleased;
        const double StaticN = 4.903325*Car.Spec.MassKg*(I<2 ? Car.Spec.FrontShare : 1.-Car.Spec.FrontShare);
        const double Current = bFloor ? .86*FMath::SmoothStep(.04,.40,G.DragN/StaticN)*
            FMath::SmoothStep(.5,6.,G.SpeedMps) : Deposit(Wheel,StaticN);
        // A rotating corner may scrub hard before crossing the 10 cm stamp
        // interval. Keep the peak until stamped, but never across a long stop.
        Last.IdleSeconds = Current>0. ? 0. : Last.IdleSeconds+Dt;
        const double Alpha = FMath::Max(Current,Last.PendingAlpha);
        const double Setback = .25*FMath::Abs(Wheel.ToeRad);
        const double X = bFloor ? G.LocalX : (I<2 ? 1. : -1.)*(.5*Car.Spec.Wheelbase-Setback);
        const double Y = bFloor ? G.LocalY : (I%2 ? 1. : -1.)*(.5*Car.Spec.TrackWidth+.5*Setback);
        const FVector Centre = FVector(Car.X,Car.Y,0.) + Forward*X + Right*Y;
        const FVector Delta = Centre-Last.Centre;
        const double Length = Delta.Size();
        const double Speed = FMath::Max(Car.SpeedMps,Wheel.PeakSlip.SpeedMps);
        const bool bJump = Length>FMath::Min(6.,1.5+2.*Speed*Dt);
        if (Last.bGouge!=bFloor || (bFloor ? G.LoadN : Wheel.LoadN)<20. || bJump || Last.IdleSeconds>.2 ||
            (Alpha<=0. && Last.Alpha<=0.))
        {
            Last = {};
            Last.bGouge = bFloor;
            Last.Centre = Centre;
            continue;
        }
        if (Length<.10)
        {
            Last.PendingAlpha = Alpha;
            continue;
        }
        // Follow the swept footprint even if the car is sliding broadside.
        const FVector Axis(-Delta.Y/Length,Delta.X/Length,0.);
        const double Width = bFloor ? .034 : HalfWidth(Car.Spec.WheelRadius,I<2);
        if (Last.bContact && FVector::DotProduct(Axis,Last.R-Last.L)<=0.) Last.bContact = false;
        auto SeatStrip = [&](FTrail& Point)
        {
            Point.L = Point.Centre-Axis*Width;
            Point.R = Point.Centre+Axis*Width;
            return TrackLab::Skids::Seat(Point.L,Route,Workshop,Venue) &&
                   TrackLab::Skids::Seat(Point.R,Route,Workshop,Venue) &&
                   (!bRange || FMath::Abs(Point.L.Z-Point.R.Z)<.01);
        };
        if (!Last.bContact)
        {
            Last.Alpha = 0.;
            Last.bContact = SeatStrip(Last);
        }
        const FVector Start = Last.Centre;
        const double From = Last.Alpha;
        const int32 Steps = FMath::CeilToInt(Length/.55);
        for (int32 J=1; J<=Steps; ++J)
        {
            FTrail Next;
            Next.bGouge = bFloor;
            const double T = double(J)/Steps;
            Next.Centre = Start+Delta*T;
            Next.V = Last.V+Length/Steps;
            Next.bContact = SeatStrip(Next);
            Next.Alpha = Next.bContact ? FMath::Lerp(From,Alpha,T) : 0.;
            // Stamp stores alpha in bytes. Ignore strips with two transparent ends.
            if (Next.bContact && Last.bContact && 255.*FMath::Max(Last.Alpha,Next.Alpha)>=1. &&
                (!bRange || FMath::Abs(Next.L.Z-Last.L.Z)<.01)) Stamp(Last,Next);
            Last = Next;
        }
    }
    for (int32 I=0; I<PageCount; ++I)
    {
        auto& Page = Pages[I];
        if (!Page.bDirty) continue;
        Mesh->UpdateMeshSection(I,Page.P,Page.N,Page.UV,Page.Colors,{});
        if (!Page.bShown) Mesh->SetMeshSectionVisible(I,true);
        Page.bDirty = false;
        Page.bShown = true;
    }
}
