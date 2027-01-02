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

struct FRiverKnot
{
    FVector2D P;
    double Radius;
    bool bFirst;
    bool operator==(const FRiverKnot&) const = default;
};

// Terrain-aligned visual coverage only. No river triangles enter tyre queries.
struct FRiverField
{
    FVector2D Origin;
    double Step = 0.;
    int32 Columns = 0, Rows = 0;
    TArray<float> Depth;
    FVector2D Point(int32 K) const { return Origin+FVector2D(K%Columns,K/Columns)*Step; }
    bool Near(FVector2D P, double Margin) const;
};
FRiverField PaintRivers(const TArray<FRiverKnot>& Knots,const AWorkshopTerrain& Site,
    const TArray<FBasin>& Water,FVector2D Origin,int32 Grid,double Cell);

void Decode(const FJsonObject& Document, FTrackDesign& Design, FStringView StockId);
TArray<FBasin> Fit(const TArray<FBasin>& Source, const TArray<FRacePoint>& Road,
                   FVector2D& Low, FVector2D& High);
TArray<float> Carve(const TArray<FBasin>& Water, TArray<double>& Land, int32 Grid, double Cell, double X0, double Y0);
bool Occupied(const TArray<FBasin>& Water, FVector2D P, double Margin);
void Draw(const TArray<FBasin>& Water, const FRiverField& Rivers,
          AWorkshopTerrain& Site, UProceduralMeshComponent& Mesh, double Cell);
}
}
