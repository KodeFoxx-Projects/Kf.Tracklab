#pragma once

#include "CoreMinimal.h"
#include "GameFramework/GameModeBase.h"
#include "Engine/GameViewportClient.h"
#include "GameFramework/HUD.h"
#include "TyrePickup.h"
#include "TrackWorkshop.h"
#include "TrackLabGameMode.generated.h"

// Receive composed keyboard characters from the platform instead of
// guessing text from physical keys on international keyboard layouts.
UCLASS()
class UTrackLabViewport : public UGameViewportClient
{
    GENERATED_BODY()
public:
    virtual bool InputChar(FViewport* Viewport,int32 ControllerId,TCHAR Character) override;
};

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
    void RoundPanel(float X,float Y,float W,float H,float Radius,FLinearColor Color);
    int32 ThemeIndex = 0;
    bool TypeDriverCharacter(TCHAR Character);
    bool UsingPad() const { return bUsingPad; }
    // One digital direction per stick excursion. Zero until recentered.
    int32 StickStep() const { return PadStep; }
    void Type(const FString& Text,float X,float Mid,float Height,FLinearColor Color,
              float Limit,float Align = 0.f,bool bBold = false,bool bRace = false);
    void RaceType(const FString& Text,float X,float Mid,float Pixels,FLinearColor Ink,float MaxWidth,float Align=0.f)
    {
        Type(Text,X,Mid,Pixels,Ink,MaxWidth,Align,true,true);
    }

private:
    UPROPERTY(Transient) TMap<int32,TObjectPtr<class UTexture2D>> VenueCards;
    int32 VenueIndex=INDEX_NONE, VenueLayout=INDEX_NONE;
    bool bVenueDetail=false;
    void VenueAction(ATrackLabDrive& Run,int32 Slot);
    void DrawVenues(ATrackLabDrive& Run,int32 SlotBase);
    TrackLab::FTrackWorkshop Workshop;
    FString ProfileMessage, DriverDraft;
    bool bNaming = false, bLowerCase = false;
    void BeginDriverName();
    void EditDriverName(int32 Key);
    int32 PendingProfile = 1;
    int32 PaintGroup = 0;
    void LoadDisplay();
    void ReloadProfile(ATrackLabDrive& Run);
    void ReadNavigation();
    int32 PadStep = 0;
    bool bUsingPad = false, bStickHeld = false, bTriggerHeld = false;
    bool bPointer = false, bHadPointer = false;
    FVector2D LastPointer = FVector2D::ZeroVector;
    bool bRecoveryPrompt = false, bCallFocused = false;
    void DrawRecoveryPrompt(ATrackLabDrive& Run);
    void ResolveRecovery(ATrackLabDrive& Run, bool bAccept);
    void DrawRecoveryStatus(const ATrackLabDrive& Run);
    enum class ESessionPage : uint8 { Drive, Finish, Results, Review };
    ESessionPage SessionPage = ESessionPage::Drive;
    int32 SessionChoice = 0;
    void ChooseFinish(ATrackLabDrive& Run, int32 Choice);
    void DrawFinish(ATrackLabDrive& Run);
    void DrawLapReview(ATrackLabDrive& Run);
    bool DrawInstruments(const ATrackLabDrive& Run);
    bool bInstrumentsVisible = false;
    void DrawCluster(const ATrackLabDrive& Run,float S);
    void DrawDriving(const ATrackLabDrive& Run);
    void DrawRaceFlag(const ATrackLabDrive& Run,float S,float Top);
    void DrawCircuitMap(const ATrackLabDrive& Run,float S);
    static FString LapClock(double Seconds);
    void DrawSelection(ATrackLabDrive& Run);
    void SelectAction(ATrackLabDrive& Run, int32 Direction);
    void OpenSelection(ATrackLabDrive& Run, bool bOpen);
    bool bMenu = false, bPausedForPad = false;
    bool bFirstFrame = true;
    bool bStarted = false;
    int32 MenuRow = 0;
    bool bMenuSettings = false;
    void StartGraphicsTest();
    void FinishGraphicsTest(const FString& Message);
    void ChooseGraphicsResult(bool bApply);
    void DrawGraphicsTest();
    void ReleaseTestOverrides(bool bKeep);
    void ResetBenchmarkSamples();
    void StartBenchmark();
    bool bGraphicsTest = false, bCanApply = false, bApplyFocused = false;
    bool bOwnsTestQuality = false;
    FString GraphicsMessage;
    struct FGraphicsResult { FString Quality; double FPS, P95, GPUP95; };
    TArray<FGraphicsResult> GraphicsResults;
    TMap<FString,FString> OriginalSettings;
    FIntPoint TestSize = FIntPoint::ZeroValue;
    uint32 TestSceneFrame = 0;
    void SampleBenchmark();
    bool ConfigureBenchmark(bool bApply);
    int32 BenchmarkQuality = 2;
    bool bAutoBenchmark = false;
    bool bUncapped = false;
    bool bStableView = false;
    void WriteFrameReport(const TCHAR* Quality, const TArray<double>& Sorted, double FPS, double P95,
        double GPUP95, const TCHAR* Decision) const;
    FDelegateHandle BenchmarkHandle;
    double WarmupEnd = 0.0;
    double SampleStart = 0.0;
    double LastSample = 0.0;
    TArray<double> FrameTimesMs;
    TArray<double> GPUTimesMs, GameMs, RenderMs;
    FString BenchmarkFile;
    FString BenchmarkRows = TEXT("quality,width,height,scale_percent,frames,seconds,fps,p50_ms,p95_ms,p99_ms,max_ms,over20,gpu_samples,gpu_p95_ms,game_p95_ms,render_p95_ms,idle_p95_ms,overshoot_p95_ms,passed\n");
    TArray<double> IdleTimesMs, OvershootMs;
    int32 FramesOver20 = 0;

    void ApplyInspectionStep(FName Step);
    TrackLab::FTyrePickup Pickup;
    bool bTyreStudio = false;
    bool bDiagnosticsVisible = false;
    bool bImpactView = false, bPageOnRelease = false;
    void ReadDiagnosticInput(bool bHasCar);
    void DrawImpactDiagnostics(const ATrackLabDrive& Run);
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
