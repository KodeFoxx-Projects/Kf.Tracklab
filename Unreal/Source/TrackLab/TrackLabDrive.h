#pragma once

#include "CoreMinimal.h"
#include "GameFramework/Actor.h"
#include "RaceRoute.h"
#include "TrackLabDrive.generated.h"

class ACameraActor;
class ATrackLabCircuit;
class UStaticMeshComponent;
class APlayerController;

// Own the inspection vehicle and the loose Chaos bodies for this driving session.
UCLASS()
class ATrackLabDrive : public AActor
{
    GENERATED_BODY()

public:
    ATrackLabDrive();
    virtual void BeginPlay() override;
    virtual void EndPlay(const EEndPlayReason::Type Reason) override;
    virtual void Tick(float DeltaSeconds) override;
    void RestartBenchmark();

    TrackLab::FRaceDynamics Car;
    FString CarId;
    FString Status;
    int32 CameraMode = 0;
    int32 PartsReleased = 0;
    double Elapsed = 0.0;
    double FirstHit = -1.0;
    bool bReady = false;
    bool bControlsBlocked = false;
    bool bDemo = false;
    bool bGuide = true;
    bool bTelemetry = false;
    TrackLab::FRaceRoute Route;
    TrackLab::FRacePoint Road;
    bool bCircuit = false;
    int32 CompletedLaps = 0;
    double LapStart = -1.;
    double LastLap = 0.;

private:
    struct FVisual
    {
        UStaticMeshComponent* Mesh = nullptr;
        FVector Centre = FVector::ZeroVector;
    };
    TMap<FName,FVisual> Visuals;
    UPROPERTY() TObjectPtr<ACameraActor> Camera;
    UPROPERTY() TObjectPtr<APlayerController> Driver;
    UPROPERTY() TArray<TObjectPtr<AActor>> Debris;
    UPROPERTY() TObjectPtr<UStaticMeshComponent> Wall;
    UPROPERTY() TObjectPtr<ATrackLabCircuit> Venue;
    TrackLab::ERaceModel Model = TrackLab::ERaceModel::GT;
    TArray<TrackLab::FRaceBarrier> Barriers;
    TSet<FName> Released;
    int32 ShotIndex = 0;
    int32 RequestedLaps = 1;
    int32 NextSector = 0;
    double RoadPitch = 0., RoadRoll = 0.;
    double MaxOffset = 0.;
    double StartDelay = 0.0;
    double EndTime = 0.0;
    double LaunchSpeed = 0.0;
    double LastTrace = 0.0;
    bool bCapture = false;
    bool bMovie = false;
    bool bControlTrial = false;
    bool bBarrier = true;
    FString Scenario;

    UStaticMeshComponent* MakeMesh(UStaticMesh* Asset);
    bool LoadModel(TrackLab::ERaceModel NewModel);
    void ResetRun();
    void UpdateLap(double PreviousM);
    void PlaceScenery();
    void PositionVehicle();
    void PositionCamera();
    void Contact(const TrackLab::FRaceImpact& Hit);
    void ReleasePart(FName Name, const TrackLab::FRaceImpact& Hit, float MassKg);
    void ClearDebris();
    void Evidence();
    TrackLab::FRaceInput Controls();
};
