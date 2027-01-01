#pragma once

#include "CoreMinimal.h"
#include "GameFramework/Actor.h"
#include "RaceOpponent.h"
#include "RaceRumble.h"
#include "RacePad.h"
#include "TrackLabTread.h"
#include "TrackLabPaint.h"
#include "CarPaint.h"
#include "TrackLabDrive.generated.h"

class ACameraActor;
class ATrackLabCircuit;
class AWorkshopTerrain;
class ATrackLabWildlife;
class ATrackLabPitCrew;
class UDecalComponent;
class ATrackLabEffects;
class ATrackLabSkids;
class ATrackLabAudio;
class UDirectionalLightComponent;
class UMaterialInstanceDynamic;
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
    void WorkshopDrive(AWorkshopTerrain* Site);
    void CycleModel(int32 Direction);
    int32 SavedPaint() const { return AppliedPaint.Choice; }
    int32 CurrentPaint() const { return DraftPaint.Choice; }
    bool CanPaint() const { return bPaintAvailable; }
    const TrackLab::FLivery& CurrentLivery() const { return DraftPaint; }
    void PreviewLivery(const TrackLab::FLivery& Design);
    void PreviewPaint(int32 Choice);
    void ReloadDriver();
    void LoadControls();
    void FinishPaint(bool bApply);
    void SelectLayout(int32 Direction);
    void StartTrial(bool bGuided);
    void ShowSelection(bool bVisible);
    UPROPERTY() TObjectPtr<ATrackLabAudio> Audio;

    TrackLab::FRaceDynamics Car;
    FString CarId;
    FString Status;
    int32 CameraMode = 0;
    int32 PartsReleased = 0;
    double Elapsed = 0.0;
    double FirstHit = -1.0;
    struct FImpactFrame
    {
        double Time = -1., NormalNs = 0., FrictionNs = 0., NormalJ = 0., FrictionJ = 0.;
    } LastImpact;
    bool bReady = false;
    bool bControlsBlocked = false;
    bool bPadLost = false;
    void PadConnectionChanged(bool bConnected);
    void ArmControls() { bAwaitPadNeutral = true; StopRumble(); }
    int32 RumblePercent() const { return RumbleLevel; }
    void AdjustRumble(int32 Direction);
    TrackLab::FRacePad Pad;
    void SavePadAxis();
    bool bDemo = false;
    bool bGuide = true;
    bool bTelemetry = false;
    bool bScriptedBenchmark = false;
    TrackLab::FRaceRoute Route;
    TrackLab::FRacePoint Road;
    bool bCircuit = false;
    bool bRivalEnabled = false;
    const ATrackLabDrive* RivalDriver() const { return Rival.Get(); }
    int32 CompletedLaps = 0;
    double LapStart = -1.;
    double LastLap = 0., BestLap = 0.;
    float Wetness = 0.f;
    TrackLab::FRaceWater TrackWater;
    double SweptM = 0.;
    bool bRaining = false;
    bool bSelecting = false;
    double ServiceTime = -1.;
    const ATrackLabPitCrew* ActiveCrew() const { return ServiceTime>=0. && !Workshop ? Crew.Get() : nullptr; }
    bool CanService() const;

private:
    struct FVisual
    {
        UStaticMeshComponent* Mesh = nullptr;
        FVector Centre = FVector::ZeroVector;
    };
    TMap<FName,FVisual> Visuals;
    TrackLab::FRaceTyreVisuals Tread;
    TrackLab::FPaintTransfer Paint;
    UPROPERTY() TObjectPtr<AWorkshopTerrain> Workshop;
    TrackLab::FRaceDynamics Parked;
    TrackLab::FRacePoint ParkedRoad;
    int32 ParkedView = 0;
    void DrivePrototype(float DeltaSeconds);
    UPROPERTY() TObjectPtr<ACameraActor> Camera;
    UPROPERTY() TObjectPtr<APlayerController> Driver;
    UPROPERTY() TArray<TObjectPtr<AActor>> Debris;
    UPROPERTY() TObjectPtr<UStaticMeshComponent> Wall;
    UPROPERTY() TObjectPtr<ATrackLabCircuit> Venue;
    UPROPERTY() TObjectPtr<ATrackLabDrive> Rival;
    TrackLab::FRaceOpponent Brain;
    bool bIsRival = false;
    void CreateFootprints();
    void ResetRival();
    void AdvanceSession(double Dt, bool bInService);
    void FinishStep(double Dt);
    UPROPERTY() TObjectPtr<ATrackLabWildlife> Wildlife;
    UPROPERTY() TObjectPtr<ATrackLabPitCrew> Crew;
    UPROPERTY() TArray<TObjectPtr<UDecalComponent>> AmbientShadows;
    FVector WildlifeEye = FVector::ZeroVector;
    bool bWatchWildlife = false;
    bool bGroundCheck = false;
    void StartService();
    void Service(float DeltaSeconds);
    UPROPERTY() TObjectPtr<ATrackLabEffects> Effects;
    UPROPERTY() TObjectPtr<ATrackLabSkids> Skids;
    bool bAwaitPadNeutral = true;
    bool bPadDriving = false;
    bool bPadFeedback = false;
    bool bCanRumble = false;
    int32 RumbleLevel = 0;
    uint64 LargeMotor = 0, SmallMotor = 0;
    TrackLab::FRaceRumble Rumble;
    void UpdateRumble(double Dt);
    void StopRumble();
    UPROPERTY() TObjectPtr<UMaterialInstanceDynamic> Surface;
    TWeakObjectPtr<UDirectionalLightComponent> CircuitSun;
    float DryIntensity = 0.f, DrySoftAngle = 0.f;
    void UpdateCircuitSun();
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
    int32 StrikeSide = -1;
    bool bRearTrial = false;
    bool bLockBeforeImpact = false;
    bool bBarrier = true;
    FString Scenario;
    bool bCrestTrial = false;

    UStaticMeshComponent* MakeMesh(UStaticMesh* Asset);
    int32 ModelIndex = 0;
    TrackLab::FLivery AppliedPaint, DraftPaint;
    bool bPaintAvailable = false;
    void LoadPaint();
    void RestoreGraphics();
    void PositionGraphics(const FTransform& Chassis);
    void MountRacePlates(UMaterialInterface* Vinyl, bool bNumber);
    void TransferRacePlate(UStaticMeshComponent* Original,UStaticMeshComponent* ReleasedMesh);
    TWeakObjectPtr<USceneComponent> PlateFrame;
    UPROPERTY(Transient) TObjectPtr<class UTextureRenderTarget2D> LivePlateInk;
    TArray<TWeakObjectPtr<UDecalComponent>> RacePlates;
    UPROPERTY(Transient) TObjectPtr<UMaterialInterface> PatternMaterial;
    UPROPERTY(Transient) TObjectPtr<UMaterialInterface> PlateMaterial;
    void RefreshGraphics(const TrackLab::FLivery& Design);
    bool SetPaint(const TrackLab::FLivery& Design);
    bool LoadModel(int32 Index);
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
