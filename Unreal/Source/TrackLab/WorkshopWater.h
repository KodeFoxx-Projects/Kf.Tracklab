#pragma once

#include "CoreMinimal.h"

class FJsonObject;
class AWorkshopTerrain;
class UProceduralMeshComponent;

namespace TrackLab
{
struct FRacePoint;
struct FTrackDesign;

namespace WorkshopWater
{
enum class EShape : uint8 { Classic, Round, Crescent, Bay, Long, Twin, Elbow };

// Immutable projection of validated source props. The portable document is
// still authoritative for saving and never receives generated scenery.
struct FBasin
{
    FVector2D Centre, Half, Right, Along;
    EShape Shape = EShape::Classic;
    bool bLake = true, bDecorative = false;
    double Surface = 0., BankReach = 50.;
    bool operator==(const FBasin&) const = default;
    FVector2D Rim(double Angle) const;
    double Ratio(FVector2D Point) const;
};

void Decode(const FJsonObject& Document, FTrackDesign& Design, FStringView StockId);
TArray<FBasin> Fit(const TArray<FBasin>& Source, const TArray<FRacePoint>& Road,
                   FVector2D& Low, FVector2D& High);
TArray<float> Carve(const TArray<FBasin>& Water, TArray<double>& Land, int32 Grid, double Cell, double X0, double Y0);
bool Occupied(const TArray<FBasin>& Water, FVector2D P, double Margin);
void Draw(const TArray<FBasin>& Water, AWorkshopTerrain& Site, UProceduralMeshComponent& Mesh, double Cell);
}
}
