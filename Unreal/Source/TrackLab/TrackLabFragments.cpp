#include "TrackLabFragments.h"

#include "RaceDynamics.h"
#include "Components/BoxComponent.h"
#include "Components/StaticMeshComponent.h"
#include "Engine/StaticMesh.h"
#include "Engine/World.h"
#include "Materials/MaterialInterface.h"
#include "ProceduralMeshComponent.h"

namespace TrackLab::Fragments
{
// Local centimetres on the left quarter, mirrored for the right. Follow the
// Ply_fracture rim and the outboard edge of Broken_rear_optic in race_quarters.
// The housing remains on the body. Only its cracked cover sheds a piece.
struct FMounts
{
    FVector Strip, Lens;
    double Scale = 1.;
};

static FMounts Mounts(ERaceModel Model, const FString& Package)
{
    switch (Model)
    {
    case ERaceModel::GT:
        if (Package.Contains(TEXT("/Volante/"))) return {{-176,-63,35},{-204,-67,62},.69};
        if (Package.Contains(TEXT("/Mirage/"))) return {{-193,-68,70},{-203,-76,49}};
        return {{-223,-72,42},{-218,-66,55}};
    case ERaceModel::Ironvale:
        if (Package.Contains(TEXT("/Kessel/"))) return {{-236,-84,77},{-278,-81,48}};
        if (Package.Contains(TEXT("/Boreal/"))) return {{-236,-84,77},{-280,-89,82}};
        return {{-236,-84,75},{-311,-73,55}};
    case ERaceModel::FunCup:    return {{-163,-64,41},{-158,-63,53},.78};
    case ERaceModel::Vela:      return {{-221,-30,83},{-237,-48,98},.86};
    case ERaceModel::Ridgeback: return {{-270,-88,209},{-266,-88,225},1.13};
    case ERaceModel::Clio:      return {{-184,-63,47},{-180,-76,76},.91};
    case ERaceModel::M2:        return {{-172,-82,49},{-201,-69,72},.83};
    case ERaceModel::Apex:      return {{-200,-96,83},{-203,-89,120},.72};
    }
    return {};
}

struct FLayer
{
    TArray<FVector> P, N;
    TArray<int32> Indices;

    void Quad(FVector A, FVector B, FVector C, FVector D, bool bMirror)
    {
        if (bMirror) Swap(B,C);
        const int32 I = P.Num();
        const FVector Normal = FVector::CrossProduct(C+D-A-B,B+D-A-C).GetSafeNormal();
        P.Append({A,B,C,D});
        N.Append({Normal,Normal,Normal,Normal});
        Indices.Append({I,I+1,I+2,I+2,I+1,I+3});
    }
};

// A curled laminate with uneven torn edges. Generate sealed faces once, then
// let the rigid body carry the entire shell, exposed plies and inner lining.
static FVector MakeStrip(UProceduralMeshComponent& Skin, UStaticMeshComponent& Rear,
                         double Scale, double Side, bool bLens, bool bWing)
{
    constexpr int32 Across = 10, High = 4;
    constexpr double Tear[] = {.14,.42,-.19,.25,-.11,.03,.35,-.28,.08,-.14,.36};
    FVector V[2][Across+1][High+1];
    FBox Bounds(ForceInit);
    for (int32 I=0; I<=Across; ++I)
    for (int32 J=0; J<=High; ++J)
    {
        const double U = 2.*I/Across-1., Z = 2.*J/High-1.;
        const double Y = U*(bLens ? 7. : 12.) + U*U*(2.*Tear[J]+Z);
        const double H = (bLens ? 2.4 : 5.)*(Z*(1.-.27*U*U)+.22*U+.4*Z*Z*Tear[I]);
        const double Curl = bLens ? .8*U*U+.17*(I%2) : 3.2*U*U+.9*Z*Z+1.9*U*Z-1.6*FMath::Abs(U+.2);
        for (int32 K=0; K<2; ++K)
        {
            const double X = Curl+K*(bLens ? .65 : .77+.65*Z*Z);
            V[K][I][J] = FVector(X,Side*Y,H)*Scale;
            Bounds += V[K][I][J];
        }
    }
    FLayer Layers[3];
    const FVector Centre = Bounds.GetCenter();
    const bool bFlip = Side < 0.;
    for (int32 K=0; K<2; ++K)
    for (int32 I=0; I<Across; ++I)
    for (int32 J=0; J<High; ++J)
        Layers[K].Quad(V[K][I][J]-Centre,V[K][I+1][J]-Centre,
                       V[K][I][J+1]-Centre,V[K][I+1][J+1]-Centre,bFlip != (K==1));
    auto Rim = [&](int32 I,int32 J,int32 X,int32 Y)
    {
        Layers[2].Quad(V[0][I][J]-Centre,V[1][I][J]-Centre,
                       V[0][X][Y]-Centre,V[1][X][Y]-Centre,bFlip);
    };
    for (int32 I=0; I<Across; ++I) { Rim(I,0,I+1,0); Rim(I+1,High,I,High); }
    for (int32 J=0; J<High; ++J) { Rim(Across,J,Across,J+1); Rim(0,J+1,0,J); }

    // Reuse loaded material instances. No synchronous asset loads during impact.
    UMaterialInterface* Outer = nullptr, *Inner = nullptr, *Edge = nullptr, *Optic = nullptr;
    for (int32 I=0; I<Rear.GetNumMaterials(); ++I)
    {
        UMaterialInterface* M = Rear.GetMaterial(I);
        if (!M) continue;
        // The component may have a player-specific dynamic colour override.
        // Identify the original slot, then carry its current finish onto the shard.
        const auto* Base = Rear.GetStaticMesh()->GetMaterial(I);
        const FName Name = Base ? Base->GetFName() : M->GetFName();
        if (Name==TEXT("Body_paint") || Name==TEXT("TrackLab_Midnight_indigo_pearl")) Outer = M;
        if (Name==TEXT("Fibre_and_seals") || Name==TEXT("Aero_dry_carbon")) Inner = M;
        if (Name==TEXT("Split_coating") || Name==TEXT("Ply_fracture")) Edge = M;
        if (Name==TEXT("Broken_rear_optic")) Optic = M;
    }
    UMaterialInterface* Materials[] = {bLens ? (bWing ? Inner : Optic) : Outer,Inner,Edge};
    for (int32 K=0; K<3; ++K)
    {
        auto& L = Layers[K];
        Skin.SetMaterial(K,Materials[K] ? Materials[K] : Rear.GetMaterial(0));
        Skin.CreateMeshSection(K,L.P,L.Indices,L.N,{},{},{},false);
    }
    return Bounds.GetExtent().ComponentMax(FVector(1.1));
}
}

int32 TrackLab::ReleaseRearFragments(UStaticMeshComponent& Rear, ERaceModel Model, const FRaceImpact& Hit,
                                     TArray<TObjectPtr<AActor>>& Debris, TSet<FName>& Released)
{
    if (Hit.Corner<2 || Hit.Corner>3 || !Rear.GetStaticMesh() || !Rear.GetWorld()) return 0;
    const bool bRight = Hit.Corner==3;
    const double Side = bRight ? 1. : -1.;
    const auto Mount = Fragments::Mounts(Model,Rear.GetStaticMesh()->GetPathName());
    const FTransform Pose = Rear.GetComponentTransform();
    int32 Count = 0;
    auto Shed = [&](FName Name, bool bLens)
    {
        if (Released.Contains(Name)) return;
        AActor* Loose = Rear.GetWorld()->SpawnActor<AActor>();
        if (!Loose) return;
        auto* Solid = NewObject<UBoxComponent>(Loose);
        Loose->SetRootComponent(Solid);
        Solid->SetMobility(EComponentMobility::Movable);
        Solid->SetCollisionProfileName(TEXT("PhysicsActor"));
        Solid->SetCollisionResponseToChannel(ECC_Pawn,ECR_Ignore);
        // Adjacent shards can leave overlapping mounts. Never let the initial
        // contact solver catapult them away from one another.
        Solid->SetCollisionResponseToChannel(ECC_PhysicsBody,ECR_Ignore);
        Solid->SetGenerateOverlapEvents(false);
        auto* Skin = NewObject<UProceduralMeshComponent>(Loose);
        Skin->SetMobility(EComponentMobility::Movable);
        Skin->SetCollisionEnabled(ECollisionEnabled::NoCollision);
        Skin->SetGenerateOverlapEvents(false);
        Skin->SetCanEverAffectNavigation(false);
        Skin->SetupAttachment(Solid);
        const bool bWing = Model==ERaceModel::Vela;
        Solid->ComponentTags.Add(bLens && !bWing ? TEXT("Lens") : TEXT("Composite"));
        Solid->SetBoxExtent(Fragments::MakeStrip(*Skin,Rear,Mount.Scale,Side,bLens,bWing));
        FVector Local = bLens ? Mount.Lens : Mount.Strip;
        Local.Y *= -Side;
        const FVector Start = Pose.TransformPosition(Local);
        Solid->SetWorldLocationAndRotation(Start,Pose.GetRotation());
        Solid->RegisterComponent();
        Skin->RegisterComponent();
        const float Mass = float(Mount.Scale*Mount.Scale*(bLens ? .095 : .36));
        Solid->SetMassOverrideInKg(NAME_None,Mass);
        Solid->SetLinearDamping(bLens ? .46f : .28f);
        Solid->SetAngularDamping(.8f);
        Solid->SetEnableGravity(true);
        Solid->SetUseCCD(true);
        Solid->SetSimulatePhysics(true);

        const FVector Arm = Start-FVector(Hit.X*100.,Hit.Y*100.,0.);
        const FVector Normal(Hit.NormalX,Hit.NormalY,0.);
        FVector Velocity = FVector(Hit.VelocityX,Hit.VelocityY,Hit.VelocityZ)*100.
                         + FVector(-Arm.Y,Arm.X,0.)*Hit.AttachmentYawRate;
        // The safety obstacle is resolved by RaceDynamics, not a Chaos wall.
        // Shed residual inward motion at the contact plane, retaining tangent.
        Velocity -= Normal*(1.09*FMath::Min(0.,FVector::DotProduct(Normal,Velocity)));
        const double Kick = FMath::Min(1.,Hit.ClosingMps/14.);
        if (bLens) Velocity += Pose.TransformVectorNoScale(FVector(0.,50.*Side,44.)*Kick);
        const FVector Spin = FVector(Hit.AngularX,Hit.AngularY,Hit.AngularZ) +
            Pose.TransformVectorNoScale(FVector(Side*(bLens ? -6. : 4.),3.,-Side)*Kick);
        Solid->SetPhysicsLinearVelocity(Velocity.GetClampedToMaxSize(4500.));
        Solid->SetPhysicsAngularVelocityInRadians(Spin.GetClampedToMaxSize(11.));
        Released.Add(Name);
        Debris.Add(Loose);
        ++Count;
        UE_LOG(LogTemp,Display,TEXT("TrackLabPart name=%s mass_kg=%.2f sim=%d start_cm=%s velocity_cmps=%s"),
            *Name.ToString(),Mass,int32(Solid->IsSimulatingPhysics()),*Start.ToCompactString(),
            *Solid->GetPhysicsLinearVelocity().ToCompactString());
    };
    if (Hit.bPanelReleased) Shed(bRight ? TEXT("RearStripR") : TEXT("RearStripL"),false);
    if (Hit.bLampReleased) Shed(bRight ? TEXT("RearLensR") : TEXT("RearLensL"),true);
    return Count;
}
