#pragma once

#include "CoreMinimal.h"
#include "GameFramework/GameModeBase.h"
#include "GameFramework/HUD.h"
#include "TyrePickup.h"
#include "TrackLabGameMode.generated.h"

UCLASS()
class ATrackLabGameMode : public AGameModeBase
{
    GENERATED_BODY()

public:
    ATrackLabGameMode();
    virtual void StartPlay() override;

    UPROPERTY() TObjectPtr<class ATrackLabDrive> Drive;
};

UCLASS()
class ATrackLabHUD : public AHUD
{
    GENERATED_BODY()

public:
    virtual void BeginPlay() override;
    virtual void EndPlay(const EEndPlayReason::Type EndPlayReason) override;
    virtual void DrawHUD() override;
    virtual void NotifyHitBoxClick(FName BoxName) override;

private:
    void SampleBenchmark();
    bool ConfigureBenchmark(bool bApply);
    int32 BenchmarkQuality = 2;
    bool bAutoBenchmark = false;
    FDelegateHandle BenchmarkHandle;
    double WarmupEnd = 0.0;
    double SampleStart = 0.0;
    double LastSample = 0.0;
    TArray<double> FrameTimesMs;
    TArray<double> GPUTimesMs;
    int32 FramesOver20 = 0;

    void ApplyInspectionStep(FName Step);
    TrackLab::FTyrePickup Pickup;
    bool bTyreStudio = false;
    bool bDiagnosticsVisible = false;
    void SetOptionsVisible(bool bOpen);
    void ToggleFPS();
    void DrawPerformanceOptions();
    bool bShowFPS = !UE_BUILD_SHIPPING;
    bool bOptionsVisible = false;
    bool bPreviousCursor = false;
    double CounterStart = 0.0;
    int32 CounterFrames = 0;
    int32 DisplayFPS = 0;
    uint64 PreviousFrame = MAX_uint64;
    double PreviousTime = 0.0;
};
