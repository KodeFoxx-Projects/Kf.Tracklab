#pragma once

#include "CoreMinimal.h"
#include "GameFramework/Actor.h"
#include "RaceSafety.h"
#include "TrackLabCircuit.generated.h"

class UInstancedStaticMeshComponent;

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
    // Visible top surface, including markings, pits, kerbs, verge and both layouts.
    double SurfaceZMetres(double X, double Y, bool* bPaved = nullptr, TrackLab::FRaceWheel* Wheel = nullptr) const;
    TrackLab::FRaceContacts Contacts() const;
    void AddWoodland(UInstancedStaticMeshComponent* Trees) const;
    void NearbyBarriers(const TrackLab::FRaceDynamics& Car, TArray<TrackLab::FRaceBarrier>& Out) const;

private:
    TrackLab::FRaceSafety Safety;
    TArray<float> Terrain;
    struct FFaceLink { int32 Face, Next; };
    TArray<int32> First;
    TArray<FFaceLink> Links;
    int32 VergeSection = INDEX_NONE;
    void IndexSurface(int32 Section, int32 Start, int32 End, const TArray<uint8>* Kerbs = nullptr);
};
