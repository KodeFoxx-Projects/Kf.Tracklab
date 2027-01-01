#pragma once

#include "CoreMinimal.h"
#include "GameFramework/Actor.h"
#include "RaceRoute.h"
#include "TrackDocument.h"
#include "WorkshopTerrain.generated.h"

class UInstancedStaticMeshComponent;
class UProceduralMeshComponent;

namespace TrackLab
{
double WorkshopHeight(double East, double South);
namespace WorkshopRoad
{
struct FMarker
{
    FRacePoint Road;
    int32 Metres, Side;
};
}
}

// Coordinates below are local metres, even if the actor is moved to another site.
UCLASS()
class AWorkshopTerrain : public AActor
{
    GENERATED_BODY()

public:
    AWorkshopTerrain();
    bool Build(const TrackLab::FTrackDesign& Design);
    static double MakePath(const TrackLab::FTrackDesign& Design, TArray<TrackLab::FRacePoint>& Out);
    TArray<TrackLab::FRacePoint> Path;
    TArray<TrackLab::WorkshopRoad::FMarker> BrakeBoards;
    bool bGridPlaced = false;
    double StartDistanceM = 0.;
    double LengthM() const { return Path.IsEmpty() ? 0. : Path.Last().DistanceM; }
    TrackLab::FRacePoint Sample(double DistanceM, double OffsetM = 0.) const;
    // Local metres. Z includes the raised kerb at this exact contact patch.
    TrackLab::FRacePoint Project(double X, double Y, TrackLab::FRaceWheel* Wheel = nullptr) const;
    TrackLab::FRacePoint ApplySurface(TrackLab::FRaceDynamics& Car) const;
    double GroundZMetres(double X, double Y) const;

private:
    UPROPERTY() TObjectPtr<UProceduralMeshComponent> Surface;
    UPROPERTY() TObjectPtr<UInstancedStaticMeshComponent> Trees;
    UPROPERTY() TObjectPtr<UInstancedStaticMeshComponent> Rocks;
    TrackLab::FTrackDesign Cached;
    double X0 = 0., Y0 = 0., Cell = 0.;
    TArray<double> Land, Base;
    TArray<FColor> Turf;
    TArray<int32> TreeIds;
    // First vertex in each ribbon material at a given path sample.
    struct FRow { int32 First[5]; };
    TArray<FRow> Rows;
    bool bPlayable = false;
    void BuildHills();
    void BuildRibbon();
};
