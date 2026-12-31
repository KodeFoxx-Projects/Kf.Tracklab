#pragma once

#include "CoreMinimal.h"

class UProceduralMeshComponent;
class UStaticMeshComponent;

namespace TrackLab
{
struct FRaceWheel;

// Each section spins with its parent hub. A change in the surface state is
// the only reason to update geometry, independent of the vehicle frame rate.
class FRaceTyreVisuals
{
public:
    void Update(int32 Corner, UStaticMeshComponent* Hub, const FRaceWheel& Wheel);
    void Reset();

private:
    struct FOverlay
    {
        TWeakObjectPtr<UProceduralMeshComponent> Mesh;
        uint64 State = 0;
    };
    FOverlay Tyres[4];
};
}
