#pragma once

#include "CoreMinimal.h"
#include "GameFramework/Actor.h"
#include "RaceDynamics.h"
#include "TrackLabEffects.generated.h"

class UProceduralMeshComponent;

// Visual particles only. Released panels and wheels remain separate Chaos bodies.
// The drive actor supplies the post-simulation camera, contacts and road height.
UCLASS()
class ATrackLabEffects : public AActor
{
    GENERATED_BODY()

public:
    ATrackLabEffects();
    virtual void BeginPlay() override;
    void ResetEffects();
    void Step(const TrackLab::FRaceDynamics& Car, const FTransform& CameraPose,
              const FQuat& BodyRotation, double GroundM, double Dt, float Wetness, float PanelFilm, bool bShowRain,
              const TrackLab::FRaceDynamics* Rival = nullptr, double RivalGroundM = 0., bool bInService = false);
    FVector WindMps() const { return Wind; }

    struct FReviewSpray
    {
        FVector Contact, Velocity; // metres and m/s
        double Age;
        int32 Seed;
        uint8 Strength;
    };
    static constexpr int32 MaxRunoff = 12;
    struct FReviewDrops
    {
        struct FDrop
        {
            FVector3f P, Relative;
            float Radius;
            uint16 Id;
            uint8 Alpha;
        };
        FDrop Values[MaxRunoff];
        uint8 Count = 0;
    };
    void CaptureDrops(FReviewDrops& Dest) const;
    void DrawReviewWeather(const FTransform& Lens, FVector Motion, FVector Breeze, double GroundM,
                           double Seconds, float RainAmount, float Backlight, TConstArrayView<FReviewSpray> Spray,
                           const FReviewDrops& From, const FReviewDrops& To, float Blend);

private:
    void DrawMist(const FVector& Right, const FVector& Up);
    // Positions and velocities are in SI units until copied to the render buffer.
    struct FParticle
    {
        FVector P, V;
        FColor Tint;
        double Size, Lifetime, Floor, Age = 0., Angle = 0.;
    };

    struct FBatch
    {
        TArray<FVector> Points;
        TArray<FColor> Colors;
        TArray<FParticle> Particles;
        int32 Index = 0;
        bool bShown = false;
        bool bFallback = false;
        void Init(UProceduralMeshComponent* Mesh, int32 Section, int32 Count, const TCHAR* Name,
                  FLinearColor FallbackTint);
        void Add(const FParticle& Particle);
        void Quad(int32 I, FVector P, FVector X, FVector Y, FColor Color);
        void Submit(UProceduralMeshComponent* Mesh, int32 ExtraQuads = 0);
    };

    UPROPERTY() TObjectPtr<UProceduralMeshComponent> Mesh;
    FBatch Rain, Mist, Sparks, Chips;
    // Panel drops share the rain material, not the camera-relative rain simulation.
    static constexpr int32 SkyDrops = 260;
    struct FDrain : FParticle { uint16 Id; };
    TArray<FDrain,TInlineAllocator<MaxRunoff>> Runoff;
    uint16 DropSequence = 0;
    FVector DropTravel = FVector::ZeroVector;
    void DrawDrop(int32 I, FVector Sight, FVector P, FVector Relative, double Radius, uint8 Alpha);
    double DropCredit = 0.;
    FRandomStream DripRandom;
    void Shed(const TrackLab::FRaceDynamics& Car, const FTransform& Lens, const FQuat& BodyRotation,
              double GroundM, double Dt, float PanelFilm);
    FRandomStream Random;
    FVector Wind = FVector::ZeroVector;
    FVector LastEye = FVector::ZeroVector;
    bool bHasEye = false;
    double Time = 0., NextBurst = 0.;
    double Emission[8]{};
    double ScrapeJ[8]{};
    void Wheels(const TrackLab::FRaceDynamics& Car, double GroundM, double Dt, double Wet, int32 First);
    void Strike(const TrackLab::FRaceImpact& Hit, double GroundM, double Wet);
    void Shower(const FTransform& CameraPose, double GroundM, double Dt, bool bShowRain);
    void Advance(FBatch& Batch, double Dt, double Drag, double Gravity, double Bounce);
};
