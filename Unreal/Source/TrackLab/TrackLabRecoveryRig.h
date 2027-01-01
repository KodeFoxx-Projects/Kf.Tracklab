#pragma once

#include "CoreMinimal.h"
#include "GameFramework/Actor.h"
#include "TrackLabRecoveryRig.generated.h"

class ATrackLabCircuit;
class ATrackLabDrive;
class UStaticMeshComponent;

// Driven solely by FRaceRecovery's clock. Pausing and skipping require no independent timers.
UCLASS()
class ATrackLabRecoveryRig : public AActor
{
    GENERATED_BODY()

public:
    ATrackLabRecoveryRig();
    bool Update(ATrackLabDrive& Drive);
    void Stop();
    virtual void EndPlay(const EEndPlayReason::Type Reason) override;
    virtual void CalcCamera(float DeltaTime, FMinimalViewInfo& OutResult) override;

private:
    UPROPERTY() TArray<TObjectPtr<UStaticMeshComponent>> Parts;
    TWeakObjectPtr<AActor> PreviousView;
    TWeakObjectPtr<ATrackLabCircuit> Venue;
    FTransform Pickup, Pit;
    FVector Eye = FVector::ZeroVector, Aim = FVector::ZeroVector;
    double Station = 0., WreckOffset = 0., LaneOffset = 0., SwingSide = 1.;
    int32 Shot = INDEX_NONE;
    bool bNarrow = false;

    bool Assemble();
    FTransform RoadFrame(const ATrackLabDrive& Drive, double Along, bool bPit) const;
    void Stretch(int32 Index, const FVector& A, const FVector& B);
    void Hoist(const FTransform& LocalCar, const ATrackLabDrive& Drive, double Reach, bool bAttached, bool bTied);
};
