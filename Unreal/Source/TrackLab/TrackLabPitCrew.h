#pragma once

#include "CoreMinimal.h"
#include "GameFramework/Actor.h"
#include "TrackLabPitCrew.generated.h"

namespace TrackLab { struct FRaceDynamics; }
class UStaticMeshComponent;

// The pit-stop clock drives the actors. Pause, replay and a skipped frame all
// sample the same pose without accumulating animation or tool drift.
UCLASS()
class ATrackLabPitCrew : public AActor
{
    GENERATED_BODY()

public:
    struct FToolActivity
    {
        double Wrench[2]{}, Cloth[2]{};
    };
    const FToolActivity& ToolActivity() const { return Tools; }
    ATrackLabPitCrew();
    bool Start();
    // Bay or vehicle ground transform in cm. Negative progress stages the team.
    void Sample(const FTransform& CarToWorld, const TrackLab::FRaceDynamics& Car,
                double Progress, const FString& CarId = FString());
    void Hide();

private:
    FToolActivity Tools;
    UPROPERTY() TArray<TObjectPtr<UStaticMeshComponent>> Pieces;
};
