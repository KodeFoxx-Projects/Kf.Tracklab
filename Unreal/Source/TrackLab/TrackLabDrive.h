#pragma once

#include "CoreMinimal.h"
#include "GameFramework/Actor.h"
#include "RaceOpponent.h"
#include "RaceLapClock.h"
#include "RaceSignals.h"
#include "LocalProfile.h"
#include "RaceRumble.h"
#include "RacePad.h"
#include "RaceRecovery.h"
#include "TrackLabTread.h"
#include "TrackLabPaint.h"
#include "CarPaint.h"
#include "TrackLabDrive.generated.h"

namespace TrackLab::MotorAudio { struct FControls; struct FStrikes; }
class ACameraActor;
class ATrackLabCircuit;
class AWorkshopTerrain;
class ATrackLabWildlife;
class ATrackLabPitCrew;
class UDecalComponent;
class ATrackLabEffects;
class ATrackLabRecoveryRig;
class ATrackLabSkids;
class ATrackLabAudio;
class UExponentialHeightFogComponent;
class UDirectionalLightComponent;
class USkyLightComponent;
class USkyAtmosphereComponent;
class UTextureCube;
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
    void ToggleMenuWeather();

    struct FReviewStatus
    {
        bool bAvailable = false, bActive = false, bPlaying = false;
        int32 Frames = 0, Dropped = 0, Camera = 0; // recorded, chase, overhead
        double Seconds = 0., Duration = 0., SpeedMps = 0.;
        bool bCockpitView = false;
        int32 Gear = 0;
        float Rpm = 0.f, Throttle = 0.f, Brake = 0.f;
        FString Reason = TEXT("Drive a little longer");
    } Review;
    bool BeginReview();
    void EndReview();
    void PauseReview();
    void SeekReview(double Seconds);
    void CycleReviewCamera();

    UPROPERTY() TObjectPtr<ATrackLabAudio> Audio;

    TrackLab::FRaceDynamics Car;
    TrackLab::FRaceInput LastInput{};
    FString CarId;
    FString Status;
    int32 CameraMode = 0;
    static constexpr int32 CockpitMode = 5;
    bool InstrumentFrame(FTransform& Out) const;
    bool CockpitActive() const { return bCockpit; }
    static bool HasScreen(const FString& Id) { return Id!=TEXT("Vela") && Id!=TEXT("Montier"); }
    bool CabinActive() const { return bCockpit && HasScreen(CarId); }
    int32 BroadcastEra = 0; // Clean, 80s, 90s, 2000s
    int32 TapeStrength = 1; // Subtle, Classic, Worn
    bool bReduceMotion = false;
    bool bLensDrops = true;
    // Snapshot when writing the frame report, outside the timed interval.
    int32 SubmittedDroplets = 0;
    bool HasBladeInMotion() const { return Visuals.Contains(TEXT("Wiper")) && WiperSweep()>0.f; }
    void SetBroadcast(int32 Era, int32 Tape);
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
    TrackLab::FRaceProgress LapProgress;
    TrackLab::FRaceLapClock Timing;
    TrackLab::FRaceSignals Signals;
    TrackLab::FRaceNotice RaceSignal() const;
    TrackLab::FDriverBests DriverBests;
    int32 CompletedLaps = 0;
    double LapStart = -1.;
    double LastLap = 0., BestLap = 0.;
    float Wetness = 0.f;
    TrackLab::FRaceWater TrackWater;
    double SweptM = 0.;
    bool bRaining = false;
    bool RainOnVehicle() const { return Workshop ? bTestRain : bRaining; }
    float CabinSweep() const
    {
        return CabinActive() ? WiperSweep() : 0.f;
    }
    bool bSelecting = false;
    double ServiceTime = -1.;
    TrackLab::ERaceTyre PitTyre = TrackLab::ERaceTyre::Baseline;
    bool bTyreOnRelease = false;
    const ATrackLabPitCrew* ActiveCrew() const { return ServiceTime>=0. && !Workshop ? Crew.Get() : nullptr; }
    bool CanService() const;

    TrackLab::FRaceRecovery Recovery;
    TrackLab::ERecoveryCue RecoveryCue = TrackLab::ERecoveryCue::Silent;
    double RecoveryCueSeconds = 0.; // seconds left for captions, including when muted
    bool CanRequestRecovery() const;
    bool RequestRecovery();
    bool DecideRecovery(bool bAccept);
    // World pose of the road or carrier deck under the axle midpoint, in cm.
    FTransform RecoveryPickupPose() const;
    FTransform RecoveryPitPose() const;
    void SetRecoveryPose(const FTransform& Pose);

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
    UPROPERTY() TObjectPtr<ATrackLabEffects> TestEffects;
    bool bTestRain = false;
    double TestElapsed = 0.;
    float TestBodyWater = 0.f;
    TrackLab::FRaceDynamics Parked;
    TrackLab::FRacePoint ParkedRoad;
    int32 ParkedView = 0;
    int32 ParkedPartCount = 0;
    TSet<FName> ParkedReleased;
    UPROPERTY() TArray<TObjectPtr<AActor>> ParkedDebris;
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
    friend class ATrackLabAudio;
    TrackLab::MotorAudio::FStrikes* CaptureReviewHits();
    void ReadReviewAudio(TrackLab::MotorAudio::FControls& Mix, TrackLab::MotorAudio::FStrikes& Events) const;
    struct FReviewData;
    TSharedPtr<FReviewData> ReviewData;
    void RecordReview(double Dt);
    void ResetReview();
    void CutReview();
    void AdvanceReview(float Dt);
    void DrawReview(bool bSeek);
    UPROPERTY() TObjectPtr<ATrackLabWildlife> Wildlife;
    UPROPERTY() TObjectPtr<ATrackLabPitCrew> Crew;
    UPROPERTY() TArray<TObjectPtr<UDecalComponent>> AmbientShadows;
    FVector WildlifeEye = FVector::ZeroVector;
    bool bWatchWildlife = false;
    bool bCockpit = false;
    FTransform ChassisFrame = FTransform::Identity;
    bool bGroundCheck = false;
    UPROPERTY() TObjectPtr<ATrackLabRecoveryRig> RecoveryRig;
    bool bAwaitRecoveryRelease = false, bHoldPitBox = false;
    void StepRecovery(double Dt);
    void ReturnToPit();
    void ClearRecovery();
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
    TWeakObjectPtr<UExponentialHeightFogComponent> CircuitFog;
    TWeakObjectPtr<UDirectionalLightComponent> CircuitSun;
    float DryIntensity = 0.f, DrySoftAngle = 0.f, DrySpecular = 1.f;
    TWeakObjectPtr<USkyLightComponent> CircuitSky;
    UPROPERTY(Transient) TObjectPtr<UMaterialInstanceDynamic> CloudMaterial;
    TWeakObjectPtr<class AStaticMeshActor> SkyDome;
    UPROPERTY(Transient) TObjectPtr<UMaterialInterface> RangeClearSky;
    TWeakObjectPtr<USkyAtmosphereComponent> Atmosphere;
    UPROPERTY(Transient)
    TObjectPtr<UTextureCube> RainSky;
    float DryScattering = 0.f, DryAnisotropy = 0.f;
    float DisplayWetness() const;
    float BodyWater = 0.f;
    float DisplayBodyWater() const;
    void RefreshWeather(float OverrideFilm = -1.f, float OverrideBody = -1.f);
    void PrepareWeatherLights();
    void UpdateCircuitSun(float Film);
    TrackLab::ERaceModel Model = TrackLab::ERaceModel::GT;
    TArray<TrackLab::FRaceBarrier> Barriers;
    TSet<FName> Released;
    int32 ShotIndex = 0;
    int32 RequestedLaps = 1;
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
    struct FRainFinish
    {
        TWeakObjectPtr<UMaterialInstanceDynamic> Material;
        float Base, Coat;
    };
    TArray<FRainFinish> RainFinishes;
    UPROPERTY(Transient) TObjectPtr<UMaterialInterface> WetPaintMaterial;
    UPROPERTY(Transient) TObjectPtr<UMaterialInterface> WetGlassMaterial;
    UPROPERTY(Transient) TMap<TObjectPtr<UMaterialInterface>,TObjectPtr<UMaterialInstanceDynamic>> WetSurfaces;
    bool bWetSurfaces = false;
    void LoadWetMaterials();
    void UseWetSurfaces(bool bWet);
    void UpdateRainFinish(float Film);
    // Downward and rearward travel in centimetres, plus signed air shear.
    FLinearColor Runoff = FLinearColor::Transparent;
    FLinearColor TestRunoff = FLinearColor::Transparent;
    void StepRunoff(float Seconds, float Water);
    void ApplyRunoff(const FLinearColor& Flow, bool bBonnet=false);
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
    void BindDriverBests();
    void UpdateLap(double PreviousM, double Dt);
    void InterruptLap();
    void PlaceScenery();
    void PositionVehicle();
    int32 AppliedBroadcast = 0;
    TSharedPtr<struct FPostProcessSettings> CleanPost;
    void RefreshBroadcast();
    void SpeedBlur(FPostProcessSettings& Post, float Speed, int32 Mode, int32 Era) const;
    void GradeCamera(FPostProcessSettings& Settings,int32 Era,int32 Tape) const;
    FVector AerialFacing = FVector::ZeroVector;
    double AerialTime = -1., AerialSpeed = 0.;
    void PositionCamera();
    void HideHelmet(bool bHide);
    struct FLensState;
    TSharedPtr<FLensState> LensState;
    TSharedPtr<FLensState> TestLens;
    float WiperSweep() const;
    static FQuat BladeRotation(double Sweep);
    void PositionWiper();
    void UpdateLensDrops(float Seconds);
    void HideLensDrops(bool bClear=false);
    void Contact(const TrackLab::FRaceImpact& Hit);
    void ReleasePart(FName Name, const TrackLab::FRaceImpact& Hit, float MassKg);
    void ClearDebris();
    void Evidence();
    TrackLab::FRaceInput Controls();
};
