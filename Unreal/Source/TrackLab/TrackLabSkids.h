#pragma once

#include "CoreMinimal.h"
#include "GameFramework/Actor.h"
#include "RaceRoute.h"
#include "TrackLabSkids.generated.h"

class AWorkshopTerrain;
class ATrackLabCircuit;
class UProceduralMeshComponent;

// Visual deposits only. The tyre solver owns slip, wear and grip.
UCLASS()
class ATrackLabSkids : public AActor
{
    GENERATED_BODY()

public:
    ATrackLabSkids();
    virtual void BeginPlay() override;
    void ResetMarks();
    void Step(const TrackLab::FRaceDynamics& Car, const TrackLab::FRaceRoute* Route,
              const AWorkshopTerrain* Workshop, double Dt, const ATrackLabCircuit* Venue = nullptr,
              bool bRival = false);

private:
    struct FTrail
    {
        FVector Centre = FVector::ZeroVector, L = FVector::ZeroVector, R = FVector::ZeroVector;
        double Alpha = 0., V = 0., PendingAlpha = 0., IdleSeconds = 0.;
        bool bContact = false, bGouge = false;
    };
    struct FPage
    {
        TArray<FVector> P, N;
        TArray<FVector2D> UV;
        TArray<FColor> Colors;
        bool bShown = false, bDirty = false;
    };
    static constexpr int32 PageSize = 192, PageCount = 8;
    FTrail Trails[8];
    FPage Pages[PageCount];
    UPROPERTY() TObjectPtr<UProceduralMeshComponent> Mesh;
    int32 Cursor = 0;
    bool bReady = false;
    void Stamp(const FTrail& Start, const FTrail& End);
};
