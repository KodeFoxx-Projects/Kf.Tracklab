#pragma once

#include "CoreMinimal.h"
#include "GameFramework/Actor.h"
#include "TrackLabCircuit.generated.h"

// Both Brands layouts use the same physical track. The selected route owns timing.
UCLASS()
class ATrackLabCircuit : public AActor
{
    GENERATED_BODY()

public:
    ATrackLabCircuit();
    virtual void BeginPlay() override;

    // Sample the grass triangles for scenery placement in venue metres.
    double GroundZMetres(double X, double Y) const;

private:
    TArray<float> Terrain;
};
