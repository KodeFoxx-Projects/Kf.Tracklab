#pragma once

#include "CoreMinimal.h"
#include "GameFramework/Actor.h"
#include "RaceSafety.h"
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
    void NearbyBarriers(const TrackLab::FRaceDynamics& Car, TArray<TrackLab::FRaceBarrier>& Out) const;

private:
    TrackLab::FRaceSafety Safety;
    TArray<float> Terrain;
};
