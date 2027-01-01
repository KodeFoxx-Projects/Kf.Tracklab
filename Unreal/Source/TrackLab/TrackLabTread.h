#pragma once

#include "CoreMinimal.h"

class UProceduralMeshComponent;
class UStaticMesh;
class UStaticMeshComponent;

namespace TrackLab
{
struct FRaceWheel;

// Each section spins with its parent hub. A change in the surface state is
// the only reason to update geometry, independent of the vehicle frame rate.
class FRaceTyreVisuals
{
public:
    static double SupportRadiusCm(const UStaticMesh& Mesh, int32 Corner, double CamberRad);
    void Update(int32 Corner, UStaticMeshComponent* Hub, const FRaceWheel& Wheel);
    static void AttachReleased(int32 Corner, UStaticMeshComponent* Skin, const FRaceWheel& Wheel);
    void Reset();

private:
    struct FOverlay
    {
        TWeakObjectPtr<UProceduralMeshComponent> Mesh;
        uint64 State = 0;
    };
    static void BuildMarks(FOverlay& Overlay, int32 Corner, UStaticMeshComponent* Hub, const FRaceWheel& Wheel);
    FOverlay Tyres[4];
};
}
