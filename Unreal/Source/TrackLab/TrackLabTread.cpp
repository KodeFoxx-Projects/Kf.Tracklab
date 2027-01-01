#include "TrackLabTread.h"

#include "RaceDynamics.h"
#include "Components/StaticMeshComponent.h"
#include "Engine/StaticMesh.h"
#include "GameFramework/Actor.h"
#include "Materials/MaterialInterface.h"
#include "ProceduralMeshComponent.h"

namespace TrackLab::Tread
{
// Local centimetres. Match the crowns authored in gt_wheel.py and race_*.py.
// On knobbly tyres ride the continuous carcass between the raised lugs.
struct FProfile
{
    double R, HalfWidth;
    int32 Mm;

    FProfile(const UStaticMesh& Wheel, int32 Corner)
    {
        const FVector Extent = Wheel.GetBoundingBox().GetExtent();
        R = Extent.Z;
        Mm = FMath::RoundToInt(R * 10.);
        switch (Mm)
        {
            case 288: HalfWidth = 10.25; break;
            case 309: HalfWidth = 10.75; break;
            case 325: HalfWidth = 12.7; break;
            case 340: HalfWidth = 15.25; break;
            case 360: HalfWidth = Corner < 2 ? 15.1 : 15.9; break;
            case 500: HalfWidth = 18.35; break;
            case 445: HalfWidth = 13.; break;
            case 840: HalfWidth = 50.; break;
            default: HalfWidth = Extent.Y * .95; break;
        }
    }

    double Crown(double Y) const
    {
        const double U = FMath::Abs(Y) / HalfWidth;
        switch (Mm)
        {
            case 340: return R - .2 * FMath::Pow(FMath::Abs(Y) / 12., 3.);
            case 360: return R - .2 * FMath::Clamp((U - .52) / .22, 0., 1.);
            case 445: return 42.1 - .4 * FMath::Clamp((FMath::Abs(Y) - 5.4) / 4.4, 0., 1.);
            case 840: return 77.7 - .9 * FMath::Clamp((FMath::Abs(Y) - 21.6) / 15.9, 0., 1.);
            default: return R * (1. - .006 * FMath::Clamp((U - .518) / .282, 0., 1.));
        }
    }
};

struct FMarks
{
    // Grass 80, soil 64, dust 16, grain 48, rub 48, locked patch 24.
    static constexpr int32 Capacity = 280;
    TArray<FVector> P, N;
    TArray<FColor> Colors;
    const FProfile& Profile;

    explicit FMarks(const FProfile& Shape) : Profile(Shape)
    {
        P.Reserve(5 * Capacity);
        N.Reserve(5 * Capacity);
        Colors.Reserve(5 * Capacity);
    }

    // Small tapered facets. Edges penetrate the crown, so no strip can float
    // off a curved shoulder. Width and skew are fractions of the half tread.
    void Mark(double Angle, double Across, double Arc, double Width, double Skew, double Lift, FColor Color)
    {
        auto Vertex = [&](double A, double U, double Offset)
        {
            const FVector Normal(FMath::Sin(A), 0., -FMath::Cos(A));
            const double Y = Profile.HalfWidth * U;
            P.Add(Normal * (Profile.Crown(Y) + Offset) + FVector(0., Y, 0.));
            N.Add(Normal);
            Colors.Add(Color);
        };
        Vertex(Angle, Across, Lift);
        Vertex(Angle - Arc, Across - Skew, -.035);
        Vertex(Angle - Arc * .14, Across - Width, -.035);
        Vertex(Angle + Arc, Across + Skew, -.035);
        Vertex(Angle + Arc * .17, Across + Width, -.035);
    }

    void Submit(UProceduralMeshComponent* Mesh, bool bSnapshot)
    {
        check(!P.IsEmpty() && P.Num() <= 5 * Capacity);
        // Keep one persistent vertex/index buffer, collapsing unused triangles.
        const FVector Collapsed = P[0];
        // A released wheel never grows new marks, so omit the unused buffer.
        while (!bSnapshot && P.Num() < 5 * Capacity)
        {
            P.Add(Collapsed);
            N.Add(FVector::UpVector);
            Colors.Add(FColor::Black);
        }
        if (Mesh->GetNumSections() == 0)
        {
            TArray<int32> Indices;
            Indices.Reserve(12 * (P.Num()/5));
            for (int32 I=0; I<P.Num(); I+=5)
                Indices.Append({I,I+1,I+2, I,I+2,I+3, I,I+3,I+4, I,I+4,I+1});
            Mesh->CreateMeshSection(0,P,Indices,N,{},Colors,{},false);
        }
        else Mesh->UpdateMeshSection(0,P,N,{},Colors,{});
        Mesh->SetVisibility(true);
    }
};

static UProceduralMeshComponent* Attach(UStaticMeshComponent* Hub)
{
    constexpr uint32 Quiet = LOAD_NoWarn | LOAD_Quiet;
    auto* Material = LoadObject<UMaterialInterface>(nullptr,
        TEXT("/Game/Inspection/Effects/Tread.Tread"), nullptr, Quiet);
    if (!Material) Material = LoadObject<UMaterialInterface>(nullptr,
        TEXT("/Game/Inspection/Effects/Chip.Chip"), nullptr, Quiet);
    if (!Material) return nullptr;
    auto* Mesh = NewObject<UProceduralMeshComponent>(Hub->GetOwner());
    Mesh->SetMobility(EComponentMobility::Movable);
    Mesh->SetCanEverAffectNavigation(false);
    Mesh->SetCollisionEnabled(ECollisionEnabled::NoCollision);
    Mesh->SetGenerateOverlapEvents(false);
    Mesh->SetCastShadow(false);
    Mesh->SetupAttachment(Hub);
    Mesh->SetMaterial(0,Material);
    Mesh->RegisterComponent();
    return Mesh;
}
}

double TrackLab::FRaceTyreVisuals::SupportRadiusCm(const UStaticMesh& Mesh, int32 Corner, double CamberRad)
{
    const double R = -Mesh.GetBoundingBox().Min.Z;
    if (CamberRad==0.) return R;
    // Project the crown and shoulder onto the road normal. The outer lugs
    // on off-road tyres sit above the underlying carcass used for the marks.
    const Tread::FProfile Profile(Mesh,Corner);
    const double C = FMath::Cos(CamberRad), S = FMath::Abs(FMath::Sin(CamberRad));
    if (Profile.Mm==445) return R*C + 6.5*S;
    if (Profile.Mm==840) return R*C + FMath::Max(2.4*S,31.7*S-.1*C);
    const double W = Profile.HalfWidth;
    if (Profile.Mm==360) return R*C + FMath::Max(.52*W*S,.74*W*S-.2*C);
    return R*C + FMath::Max(.518*W*S,.8*W*S-.006*R*C);
}

void TrackLab::FRaceTyreVisuals::Update(int32 Corner, UStaticMeshComponent* Hub, const FRaceWheel& Wheel)
{
    if (Corner < 0 || Corner >= 4) return;
    auto& Overlay = Tyres[Corner];
    if (Wheel.bWheelReleased)
    {
        if (auto* Mesh = Overlay.Mesh.Get()) Mesh->DestroyComponent();
        Overlay = {};
        return;
    }
    BuildMarks(Overlay,Corner,Hub,Wheel);
}

void TrackLab::FRaceTyreVisuals::AttachReleased(int32 Corner, UStaticMeshComponent* Skin, const FRaceWheel& Wheel)
{
    if (Corner < 0 || Corner >= 4 || !Wheel.bWheelReleased) return;
    // Register the snapshot under the loose actor. Repairing the car or
    // changing its tyres must never update this wheel again.
    FOverlay Snapshot;
    BuildMarks(Snapshot,Corner,Skin,Wheel);
}

void TrackLab::FRaceTyreVisuals::BuildMarks(FOverlay& Overlay, int32 Corner, UStaticMeshComponent* Hub, const FRaceWheel& Wheel)
{
    if (!Hub || !Hub->GetStaticMesh()) return;
    auto Steps = [](double Value, int32 Count)
    {
        return FMath::RoundToInt(FMath::Clamp(Value,0.,1.) * Count);
    };
    const int32 Grass = Steps(Wheel.Pickup.Grass, 20);
    const int32 Dirt = Steps(Wheel.Pickup.Dirt, 16);
    const int32 Wear = Steps(Wheel.Wear, 16);
    const int32 Flat = Steps(FMath::Sqrt(FMath::Max(0.,Wheel.LockDamage)), 16);
    const bool bLoose = Wheel.Surface == ERaceSurface::Dirt || Wheel.Surface == ERaceSurface::Gravel;
    const int32 Dust = bLoose && !Wheel.bWheelReleased && Wheel.LoadN > 20. ? Steps((1.-Wheel.Wetness) *
        FMath::Clamp((FMath::Abs(Wheel.RimMps)-1.)/18.,0.,1.),4) : 0;
    const int32 Patch = Flat ? FMath::RoundToInt((Wheel.FlatSpotRad + UE_DOUBLE_PI) * 64.) : 0;
    const uint64 State = uint64(Grass) | (uint64(Dirt)<<5) | (uint64(Wear)<<10) | (uint64(Flat)<<15) |
        (uint64(Dust)<<20) | (uint64(Patch)<<23);
    if (Overlay.State == State) return;
    Overlay.State = State;
    auto* Mesh = Overlay.Mesh.Get();
    if (!State)
    {
        if (Mesh) Mesh->SetVisibility(false);
        return;
    }
    if (!Mesh)
    {
        Mesh = Tread::Attach(Hub);
        if (!Mesh) return;
        Overlay.Mesh = Mesh;
    }

    const Tread::FProfile Profile(*Hub->GetStaticMesh(),Corner);
    Tread::FMarks Marks(Profile);
    // Independent seeds keep existing flecks stationary as another layer grows.
    FRandomStream Random;
    auto Draw = [&Random](double Low,double High) { return Low + (High-Low) * Random.FRand(); };
    for (int32 Layer=0; Layer<3; ++Layer)
    {
        Random.Initialize(1789 + 173*Corner + 431*Layer);
        const int32 Count = (Layer==0 ? Grass : Layer==1 ? Dirt : Dust) * 4;
        for (int32 I=0; I<Count; ++I)
        {
            const double A = Draw(0.,UE_DOUBLE_TWO_PI), U = Draw(-.59,.59);
            if (Layer == 0)
                Marks.Mark(A,U,Draw(.03,.094),.023,Draw(-.11,.11),.28,I%3 ? FColor(29,51,7) : FColor(74,82,16));
            else if (Layer == 1)
                Marks.Mark(A,U,Draw(.04,.11),Draw(.045,.13),.04,.31,I%3 ? FColor(34,18,8) : FColor(61,37,15));
            else Marks.Mark(A,U,.078,.09,.024,.13,FColor(69,49,28));
        }
    }
    Random.Initialize(1427 + 197*Corner);
    for (int32 I=0; I<Wear*3; ++I)
    {
        const double A = Draw(0.,UE_DOUBLE_TWO_PI);
        Marks.Mark(A,(I%2 ? 1. : -1.) * Draw(.55,.69),Draw(.017,.051),.039,.016,.16,FColor(13,13,14));
        Marks.Mark(A,Draw(-.43,.43),.106,.054,.013,.095,FColor(10,10,11));
    }
    if (Flat)
    {
        // Inverse of the hub's +Y spin at lock. The centre of this patch
        // points straight down when the axle returns to that angle.
        for (int32 I=0; I<24; ++I)
        {
            const double U = (I-11.5)*.05;
            Marks.Mark(Wheel.FlatSpotRad + U*.017,U,(.062 + Flat*.006)*(1.-U*U),
                       .054,.012,.12,I%3 ? FColor(24,22,19) : FColor(17,16,15));
        }
    }
    Marks.Submit(Mesh,Wheel.bWheelReleased);
}

void TrackLab::FRaceTyreVisuals::Reset()
{
    for (FOverlay& Overlay : Tyres)
    {
        if (auto* Mesh = Overlay.Mesh.Get()) Mesh->DestroyComponent();
        Overlay = {};
    }
}
