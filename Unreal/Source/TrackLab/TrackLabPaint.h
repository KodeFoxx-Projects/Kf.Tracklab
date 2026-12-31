#pragma once

#include "CoreMinimal.h"

class AActor;
class UProceduralMeshComponent;

namespace TrackLab
{
struct FRaceDynamics;
enum class ERaceModel;

// TLPS stores only a sparse exterior paint grid, never complete CPU mesh buffers.
class FPaintTransfer
{
public:
    void Load(AActor* Owner, const FString& Folder);
    void Reset();
    void Accumulate(const FRaceDynamics& Car, ERaceModel Model, double Dt);
    void Position(const FTransform& Chassis, bool bParked);

private:
    struct FGrid
    {
        uint8 Corner, Pose, Face, Pitch;
        int16 U, Z;
        uint16 Columns, Rows;
        int32 Offset;
    };
    struct FMark
    {
        double X, Y, Z, DX, DY, Work, Span;
        uint8 Face, Seed;
    };

    TWeakObjectPtr<UProceduralMeshComponent> Mesh;
    TArray<uint8> Profile;
    TArray<FGrid> Grids;
    TArray<FMark> Marks;
    int32 Cursor = 0;
    uint8 PrevPose = 0;
    bool bDirty = false;
    double Cooldown = 0.;
    bool Decode();
    void Refresh(const FRaceDynamics& Car);
};
}
