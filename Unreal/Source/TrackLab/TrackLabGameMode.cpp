#include "TrackLabGameMode.h"
#include "LocalProfile.h"
#include "PreviewCheck.h"
#include "TrackLabDrive.h"
#include "TrackLabAudio.h"
#include "TrackLabTheme.h"
#include "CarPaint.h"

#include "Camera/PlayerCameraManager.h"
#include "DynamicRHI.h"
#include "Engine/Canvas.h"
#include "Engine/Engine.h"
#include "Engine/World.h"
#include "EngineUtils.h"
#include "GameFramework/PlayerController.h"
#include "HAL/IConsoleManager.h"
#include "InputCoreTypes.h"
#include "Misc/App.h"
#include "Misc/CommandLine.h"
#include "Misc/ConfigCacheIni.h"
#include "Misc/CoreDelegates.h"
#include "Misc/CoreMisc.h"
#include "Misc/Parse.h"
#include "RHIGlobals.h"
#include "SceneInterface.h"
#include "Scalability.h"
#include "RenderTimer.h"
#include "Engine/GameViewportClient.h"
#include "HAL/FileManager.h"
#include "Misc/FileHelper.h"
#include "Misc/Paths.h"
#include "UnrealClient.h"
#if PLATFORM_WINDOWS
#include "Windows/WindowsHWrapper.h"
#endif

ATrackLabGameMode::ATrackLabGameMode()
{
    HUDClass = ATrackLabHUD::StaticClass();
}

void ATrackLabGameMode::StartPlay()
{
    Super::StartPlay();
    if (UWorld::RemovePIEPrefix(GetWorld()->GetMapName()) == TEXT("DrivingRange"))
    {
        Drive = GetWorld()->SpawnActor<ATrackLabDrive>();
    }
}

void ATrackLabHUD::ReloadProfile(ATrackLabDrive& Run)
{
    Workshop.Close();
    Workshop = {};
    PaintGroup = 0;
    GraphicsResults.Reset();
    GraphicsMessage.Reset();
    LoadDisplay();
    Run.ReloadDriver();
}

void ATrackLabHUD::LoadDisplay()
{
    ThemeIndex = 0;
    bShowFPS = true;
    GConfig->GetInt(TEXT("TrackLab.Display"),TEXT("Theme"),ThemeIndex,TrackLab::ProfileSettings());
    ThemeIndex = FMath::Clamp(ThemeIndex,0,3);
    GConfig->GetBool(TEXT("TrackLab.Display"), TEXT("ShowFPS"), bShowFPS, TrackLab::ProfileSettings());
    if (FParse::Param(FCommandLine::Get(), TEXT("TrackLabHideFPS")))
    {
        bShowFPS = false;
    }
}

void ATrackLabHUD::BeginPlay()
{
    Super::BeginPlay();
    bDiagnosticsVisible = FParse::Param(FCommandLine::Get(), TEXT("TrackLabDiagnostics"));
    Workshop.bOpen = FParse::Param(FCommandLine::Get(), TEXT("TrackLabWorkshop"));
    LoadDisplay();
    SetOptionsVisible(FParse::Param(FCommandLine::Get(), TEXT("TrackLabOptions")));
    bTyreStudio = UWorld::RemovePIEPrefix(GetWorld()->GetMapName()) == TEXT("TyreInspection");
    if (bTyreStudio)
    {
        FString Steps;
        FParse::Value(FCommandLine::Get(), TEXT("TyreSteps="), Steps);
        TArray<FString> Commands;
        Steps.ParseIntoArray(Commands, TEXT("+"), true);
        ApplyInspectionStep(TEXT("Reset"));
        for (const FString& Command : Commands)
        {
            ApplyInspectionStep(FName(*Command));
        }
    }

    if (IsRunningGame() && !GIsEditor && GEngine && PlayerOwner && PlayerOwner->IsPrimaryPlayer() &&
        FParse::Param(FCommandLine::Get(), TEXT("TrackLabBenchmark")))
    {
#if PLATFORM_WINDOWS && defined(PROCESS_POWER_THROTTLING_IGNORE_TIMER_RESOLUTION)
        // Windows can ignore Unreal's existing 1 ms timer request for invisible windows.
        // Keep this process's frame limiter precise for the duration of the offscreen test.
        if (FParse::Param(FCommandLine::Get(), TEXT("RenderOffScreen")))
        {
            PROCESS_POWER_THROTTLING_STATE TimerPolicy{};
            TimerPolicy.Version = PROCESS_POWER_THROTTLING_CURRENT_VERSION;
            TimerPolicy.ControlMask = PROCESS_POWER_THROTTLING_IGNORE_TIMER_RESOLUTION;
            if (!::SetProcessInformation(::GetCurrentProcess(), ProcessPowerThrottling, &TimerPolicy, sizeof(TimerPolicy)))
            {
                UE_LOG(LogTemp, Warning, TEXT("TrackLab could not request foreground timer precision"));
            }
        }
#endif
        Workshop.bOpen = false;
        SetOptionsVisible(false);
        bUncapped = FParse::Param(FCommandLine::Get(), TEXT("TrackLabUncapped"));
        bAutoBenchmark = !bUncapped && FParse::Param(FCommandLine::Get(), TEXT("TrackLabAuto"));
        FString Quality;
        if (!FParse::Value(FCommandLine::Get(), TEXT("TrackLabQuality="), Quality))
        {
            Quality = (bAutoBenchmark || bUncapped) ? TEXT("epic") : TEXT("high");
        }
        if (Quality == TEXT("epic")) BenchmarkQuality = 3;
        else if (Quality == TEXT("high")) BenchmarkQuality = 2;
        else if (Quality == TEXT("balanced")) BenchmarkQuality = 1;
        else
        {
            UE_LOG(LogTemp, Error, TEXT("TrackLabQualityMismatch unknown preset"));
            RequestEngineExit(TEXT("Invalid TrackLab benchmark preset"));
            return;
        }
        StartBenchmark();
    }
}

void ATrackLabHUD::ResetBenchmarkSamples()
{
    FrameTimesMs.Reset(320);
    GPUTimesMs.Reset(320);
    GameMs.Reset();
    RenderMs.Reset();
    IdleTimesMs.Reset();
    OvershootMs.Reset();
    FramesOver20 = 0;
    SampleStart = 0.;
}

void ATrackLabHUD::StartBenchmark()
{
    if (!ConfigureBenchmark(true)) return;
    // Shipping has no normal log. Keep stationary and guided samples distinct.
    const FString Directory = TrackLab::ProfileDir()/TEXT("Benchmarks");
    BenchmarkFile.Reset();
    BenchmarkRows.LeftInline(BenchmarkRows.Find(TEXT("\n"))+1);
    if (IFileManager::Get().MakeDirectory(*Directory,true))
        BenchmarkFile = Directory/(FDateTime::UtcNow().ToString(TEXT("%Y%m%d-%H%M%S"))+
            (bGraphicsTest ? TEXT("-stationary.csv") : TEXT(".csv")));
    ResetBenchmarkSamples();
    WarmupEnd = 0.;
    BenchmarkHandle = FCoreDelegates::OnBeginFrame.AddUObject(this, &ATrackLabHUD::SampleBenchmark);
}

namespace
{
const FName GraphicsTestTag(TEXT("TrackLabGraphicsTest"));
const FName GraphicsSessionTag(TEXT("TrackLabGraphicsSession"));
}

void ATrackLabHUD::StartGraphicsTest()
{
    if (BenchmarkHandle.IsValid() || bGraphicsTest || GIsEditor) return;
    bGraphicsTest = bAutoBenchmark = true;
    bApplyFocused = bCanApply = false;
    GraphicsResults.Reset();
    BenchmarkQuality = 3;
    auto* View = GetWorld()->GetGameViewport();
    if (!View || !View->Viewport || !GetWorld()->Scene)
    {
        FinishGraphicsTest(TEXT("No active game view. Try again in the game window."));
        return;
    }
    TestSize = View->Viewport->GetSizeXY();
    StartBenchmark();
}

void ATrackLabHUD::ReleaseTestOverrides(bool bKeep)
{
    for (const auto& Entry : OriginalSettings)
    {
        if (auto* CVar = IConsoleManager::Get().FindConsoleVariable(*Entry.Key))
        {
            // Unset alone skips scalability group callbacks. Restore the group
            // first so its child settings also return to their previous values.
            if (bKeep) CVar->Set(*CVar->GetString(),ECVF_SetByTemp,GraphicsSessionTag);
            else CVar->Set(*Entry.Value,ECVF_SetByTemp,GraphicsTestTag);
            CVar->Unset(ECVF_SetByTemp,GraphicsTestTag);
            if (!bKeep && CVar->GetString()!=Entry.Value)
                UE_LOG(LogTemp,Warning,TEXT("TrackLab graphics restore mismatch %s"),*Entry.Key);
        }
    }
    // Keep an accepted preset temporary until this standalone process exits.
    // A later test must not end that earlier session override on cancellation.
    if (bOwnsTestQuality && !bKeep) Scalability::ToggleTemporaryQualityLevels(false);
    bOwnsTestQuality = false;
    OriginalSettings.Reset();
}

void ATrackLabHUD::FinishGraphicsTest(const FString& Message)
{
    if (BenchmarkHandle.IsValid()) FCoreDelegates::OnBeginFrame.Remove(BenchmarkHandle);
    BenchmarkHandle.Reset();
    ReleaseTestOverrides(false);
    GraphicsMessage = Message;
    bApplyFocused = bCanApply = false;
}

void ATrackLabHUD::ChooseGraphicsResult(bool bApply)
{
    if (BenchmarkHandle.IsValid()) FinishGraphicsTest(TEXT(""));
    else if (bApply && bCanApply)
    {
        const auto* View = GetWorld()->GetGameViewport();
        if (!View || !View->Viewport || View->Viewport->GetSizeXY()!=TestSize)
        {
            FinishGraphicsTest(TEXT("Window size changed. Test again at the new size."));
            return;
        }
        if (!ConfigureBenchmark(true)) return;
        ReleaseTestOverrides(true);
    }
    bGraphicsTest = false;
    MenuRow = 13;
}

void ATrackLabHUD::EndPlay(const EEndPlayReason::Type EndPlayReason)
{
    ReleaseTestOverrides(false);
    Workshop.Close();
    SetOptionsVisible(false);
    if (BenchmarkHandle.IsValid())
    {
        FCoreDelegates::OnBeginFrame.Remove(BenchmarkHandle);
    }
    Super::EndPlay(EndPlayReason);
}

// Match inspect_tyre.py. Console priority lets later trials replace earlier overrides.
// Read the values again after settling so a rejected preset cannot produce a labelled result.
bool ATrackLabHUD::ConfigureBenchmark(bool bApply)
{
    const int32 Level = BenchmarkQuality;
    struct FSetting { const TCHAR* Name; int32 Value; };
    const FSetting BenchmarkSettings[] = {
        {TEXT("sg.ViewDistanceQuality"), Level},
        {TEXT("sg.AntiAliasingQuality"), Level},
        {TEXT("sg.ShadowQuality"), Level},
        {TEXT("sg.GlobalIlluminationQuality"), Level},
        {TEXT("sg.ReflectionQuality"), Level},
        {TEXT("sg.PostProcessQuality"), Level},
        {TEXT("sg.TextureQuality"), FMath::Max(Level, 2)},
        {TEXT("sg.EffectsQuality"), Level},
        {TEXT("sg.FoliageQuality"), Level},
        {TEXT("sg.ShadingQuality"), Level},
        {TEXT("sg.LandscapeQuality"), Level},
        {TEXT("r.AntiAliasingMethod"), 4},
        {TEXT("r.ScreenPercentage"), Level == 1 ? 85 : 100},
        {TEXT("t.MaxFPS"), bUncapped ? 0 : 60}
    };
    if (bApply && bGraphicsTest && OriginalSettings.IsEmpty())
    {
        // Fullscreen changes can call SaveSettings before the next sample.
        // The native temporary state keeps the trial out of ScalabilityGroups.
        bOwnsTestQuality = !Scalability::IsTemporaryQualityLevelActive();
        if (bOwnsTestQuality) Scalability::ToggleTemporaryQualityLevels(true);
        for (const auto& Setting : BenchmarkSettings)
            if (const auto* CVar = IConsoleManager::Get().FindConsoleVariable(Setting.Name))
                OriginalSettings.Add(Setting.Name,CVar->GetString());
    }
    for (const FSetting& Setting : BenchmarkSettings)
    {
        IConsoleVariable* Variable = IConsoleManager::Get().FindConsoleVariable(Setting.Name);
        if (bApply && Variable)
        {
            if (bGraphicsTest) Variable->Set(Setting.Value,ECVF_SetByTemp,GraphicsTestTag);
            else Variable->Set(Setting.Value, ECVF_SetByConsole);
        }
        if (!Variable || Variable->GetFloat() != static_cast<float>(Setting.Value))
        {
            if (bGraphicsTest)
            {
                FinishGraphicsTest(TEXT("A graphics setting is locked or unavailable."));
                return false;
            }
            UE_LOG(LogTemp, Error, TEXT("TrackLabQualityMismatch setting=%s expected=%d actual=%s"),
                Setting.Name, Setting.Value, Variable ? *Variable->GetString() : TEXT("unavailable"));
            RequestEngineExit(TEXT("Invalid TrackLab benchmark settings"));
            return false;
        }
    }
    return true;
}

// Use frame boundaries even when the HUD is hidden or the game clock is scaled.
void ATrackLabHUD::SampleBenchmark()
{
    const double Now = FPlatformTime::Seconds();
    if (bGraphicsTest)
    {
        const auto* View = GetWorld()->GetGameViewport();
        const auto* Scene = GetWorld()->Scene;
        // A rendered unattended capture has no foreground window. Still
        // reject a stalled scene, disabled rendering or a resolution change.
        static const bool bOffscreen = FApp::IsUnattended() &&
            FParse::Param(FCommandLine::Get(),TEXT("RenderOffScreen"));
        if ((!bOffscreen && !FApp::HasFocus()) || !View || !View->Viewport || View->bDisableWorldRendering ||
            View->Viewport->GetSizeXY()!=TestSize || !Scene ||
            (SampleStart>0. && TestSceneFrame==Scene->GetFrameNumber()))
        {
            FinishGraphicsTest(TEXT("Test stopped. Keep this window active and at one size."));
            return;
        }
        TestSceneFrame = Scene->GetFrameNumber();
    }
    if (WarmupEnd == 0.) WarmupEnd = Now+2.;
    if (Now < WarmupEnd)
    {
        return;
    }
    if (SampleStart == 0.0)
    {
        if (!ConfigureBenchmark(false))
        {
            return;
        }
        if (const auto* Mode = GetWorld()->GetAuthGameMode<ATrackLabGameMode>(); !bGraphicsTest && Mode && Mode->Drive)
        {
            Mode->Drive->RestartBenchmark();
        }
        const auto* View = GetWorld()->GetGameViewport();
        const auto* Scene = GetWorld()->Scene;
        TestSize = View && View->Viewport ? View->Viewport->GetSizeXY() : FIntPoint::ZeroValue;
        TestSceneFrame = Scene ? Scene->GetFrameNumber() : 0;
        bStableView = Scene && TestSize.X > 0 && TestSize.Y > 0 && FApp::HasFocus();
        SampleStart = LastSample = Now;
        UE_LOG(LogTemp, Display, TEXT("TrackLabSampling"));
        return;
    }

    if (!bGraphicsTest)
    {
        const auto* View = GetWorld()->GetGameViewport();
        const auto* Scene = GetWorld()->Scene;
        bStableView &= FApp::HasFocus() && View && View->Viewport && !View->bDisableWorldRendering &&
            View->Viewport->GetSizeXY()==TestSize && Scene && Scene->GetFrameNumber()!=TestSceneFrame;
        if (Scene) TestSceneFrame = Scene->GetFrameNumber();
    }
    const double FrameMs = (Now - LastSample) * 1000.0;
    LastSample = Now;
    FrameTimesMs.Add(FrameMs);
    if (GGameThreadTime) GameMs.Add(FPlatformTime::ToMilliseconds(GGameThreadTime));
    if (GRenderThreadTime) RenderMs.Add(FPlatformTime::ToMilliseconds(GRenderThreadTime));
    IdleTimesMs.Add(FApp::GetIdleTime()*1000.);
    OvershootMs.Add(FApp::GetIdleTimeOvershoot()*1000.);
    FramesOver20 += FrameMs > 20.0 ? 1 : 0;
    const uint32 GPUCycles = GDynamicRHI ? RHIGetGPUFrameCycles() : 0;
    if (GPUCycles > 0)
    {
        GPUTimesMs.Add(FPlatformTime::ToMilliseconds(GPUCycles));
    }

    const double Elapsed = Now - SampleStart;
    if (Elapsed < 5.0 || !ConfigureBenchmark(false))
    {
        return;
    }

    // Keep actual frame order for the per-attempt evidence file.
    TArray<double> Sorted = FrameTimesMs;
    Sorted.Sort();
    GameMs.Sort();
    RenderMs.Sort();
    GPUTimesMs.Sort();
    IdleTimesMs.Sort();
    OvershootMs.Sort();
    const auto Percentile = [](const TArray<double>& Sorted, int32 Percent)
    {
        // Nearest rank. Zero denotes an unavailable GPU timer.
        return Sorted.IsEmpty() ? 0.0 : Sorted[(Sorted.Num() * Percent + 99) / 100 - 1];
    };
    const double FPS = FrameTimesMs.Num() / Elapsed;
    const double P95 = Percentile(Sorted, 95);
    const double GPUP95 = Percentile(GPUTimesMs, 95);
    const bool bMeasured = GPUTimesMs.Num()*10 >= FrameTimesMs.Num()*9;
    const bool bQuickFit = bMeasured && FPS >= 59.0 && P95 <= 18.0 && GPUP95 <= 13.3 && FramesOver20 * 50 < FrameTimesMs.Num();
    const auto* VSync = IConsoleManager::Get().FindConsoleVariable(TEXT("r.VSync"));
    // Timing eligibility only. The report cannot certify frame generation or presentation.
    const bool bPassed = bUncapped
        ? bStableView && !FApp::UseFixedTimeStep() && !FParse::Param(FCommandLine::Get(),TEXT("RenderOffScreen"))
          && VSync && VSync->GetInt()==0 && bMeasured && FPS >= 60. && P95 <= 16.67
        : bQuickFit;
    const TCHAR* Quality = BenchmarkQuality == 3 ? TEXT("epic") : BenchmarkQuality == 2 ? TEXT("high") : TEXT("balanced");
    UE_LOG(LogTemp, Display, TEXT("TrackLabBenchmark samples=%d seconds=%.3f fps=%.3f p50_ms=%.3f p95_ms=%.3f p99_ms=%.3f gpu_p95_ms=%.3f over20=%d quality=%s passed=%d"),
        FrameTimesMs.Num(), Elapsed, FPS, Percentile(Sorted, 50), P95, Percentile(Sorted, 99),
        GPUP95, FramesOver20, Quality, bPassed ? 1 : 0);

    UE_LOG(LogTemp,Display,TEXT("TrackLabPacing gpu_samples=%d idle_p95_ms=%.3f overshoot_p95_ms=%.3f max_ms=%.3f"),
        GPUTimesMs.Num(),Percentile(IdleTimesMs,95),Percentile(OvershootMs,95),Sorted.Last());
    if (!BenchmarkFile.IsEmpty())
    {
        const auto* View = GetWorld()->GetGameViewport();
        const FIntPoint Size = View && View->Viewport ? View->Viewport->GetSizeXY() : FIntPoint(0,0);
        BenchmarkRows += FString::Printf(
            TEXT("%s,%d,%d,%d,%d,%.3f,%.3f,%.3f,%.3f,%.3f,%.3f,%d,%d,%.3f,%.3f,%.3f,%.3f,%.3f,%d\n"),
            Quality,Size.X,Size.Y,BenchmarkQuality==1 ? 85 : 100,FrameTimesMs.Num(),Elapsed,FPS,
            Percentile(Sorted,50),P95,Percentile(Sorted,99),Sorted.Last(),FramesOver20,
            GPUTimesMs.Num(),GPUP95,Percentile(GameMs,95),Percentile(RenderMs,95),Percentile(IdleTimesMs,95),
            Percentile(OvershootMs,95),bPassed ? 1 : 0);
        WriteFrameReport(Quality,Sorted,FPS,P95);
        if (!FFileHelper::SaveStringToFile(BenchmarkRows,*BenchmarkFile,FFileHelper::EEncodingOptions::ForceUTF8WithoutBOM))
            UE_LOG(LogTemp,Warning,TEXT("TrackLab timing report unavailable"));
    }
    if (bGraphicsTest)
    {
        const TCHAR* Label = BenchmarkQuality==3 ? TEXT("Epic") : BenchmarkQuality==2 ? TEXT("High") : TEXT("Balanced");
        GraphicsResults.Add(FGraphicsResult{Label,FPS,P95,bMeasured ? GPUP95 : 0.});
    }
    if (bAutoBenchmark && bMeasured && GPUP95 > 13.3 && BenchmarkQuality > 1)
    {
        --BenchmarkQuality;
        if (ConfigureBenchmark(true))
        {
            ResetBenchmarkSamples();
            WarmupEnd = FPlatformTime::Seconds() + 1.0;
        }
        return;
    }
    if (bGraphicsTest)
    {
        FinishGraphicsTest(!bMeasured ? TEXT("GPU timing unavailable. No recommendation.") :
            bPassed ? TEXT("Quick check passed. Verify on track.") :
                      TEXT("Quick check missed the pacing budget."));
        bCanApply = bPassed;
        return;
    }
    FCoreDelegates::OnBeginFrame.Remove(BenchmarkHandle);
    BenchmarkHandle.Reset();
    RequestEngineExit(TEXT("TrackLab benchmark complete"));
}

// Controlled wheel inputs for the inspection map only. Driving will supply real contact patches.
void ATrackLabHUD::ApplyInspectionStep(FName Step)
{
    using TrackLab::EPickupSurface;
    if (Step == TEXT("Reset"))
    {
        Pickup = {};
    }
    else if (Step == TEXT("Grass"))
    {
        Pickup.Step(EPickupSurface::Grass, 10.f, 0.f, true);
    }
    else if (Step == TEXT("Dirt"))
    {
        Pickup.Step(EPickupSurface::Dirt, 10.f, 0.6f, true);
    }
    else if (Step == TEXT("Road") || Step == TEXT("Wet"))
    {
        Pickup.Step(EPickupSurface::Pavement, 25.f, Step == TEXT("Wet") ? 1.f : 0.f, true);
    }
    else
    {
        UE_LOG(LogTemp, Warning, TEXT("Unknown tyre inspection step"));
        return;
    }

    int32 Shown = 0;
    for (TActorIterator<AActor> It(GetWorld()); It; ++It)
    {
        const bool bGrass = It->ActorHasTag(TEXT("Grass"));
        if (bGrass || It->ActorHasTag(TEXT("Dirt")))
        {
            // Studio meshes contain eight interleaved sets of complete clods or blades.
            const int32 Count = FMath::RoundToInt(8.f * (bGrass ? Pickup.Grass : Pickup.Dirt));
            const bool bShow = It->Tags.Num() == 2 && FCString::Atoi(*It->Tags[1].ToString()) <= Count;
            It->SetActorHiddenInGame(!bShow);
            Shown += bShow ? 1 : 0;
        }
    }
    UE_LOG(LogTemp, Display, TEXT("Tyre fixture %s grass=%.3f dirt=%.3f visible=%d"),
        *Step.ToString(), Pickup.Grass, Pickup.Dirt, Shown);
}

void ATrackLabHUD::SetOptionsVisible(bool bOpen)
{
    if (bOpen == bOptionsVisible || !PlayerOwner)
    {
        return;
    }
    if (bOpen)
    {
        bPreviousCursor = PlayerOwner->bShowMouseCursor;
    }
    PlayerOwner->bShowMouseCursor = bOpen || bMenu || bPreviousCursor;
    bOptionsVisible = bOpen;
}

void ATrackLabHUD::ToggleFPS()
{
    bShowFPS = !bShowFPS;
    GConfig->SetBool(TEXT("TrackLab.Display"), TEXT("ShowFPS"), bShowFPS, TrackLab::ProfileSettings());
    GConfig->Flush(false, TrackLab::ProfileSettings());
}

void ATrackLabHUD::NotifyHitBoxClick(FName BoxName)
{
    if (SessionPage!=ESessionPage::Drive)
    {
        if (BoxName.ToString().StartsWith(TEXT("Finish_")))
            if (auto* Mode=GetWorld()->GetAuthGameMode<ATrackLabGameMode>(); Mode && Mode->Drive)
                ChooseFinish(*Mode->Drive,FCString::Atoi(*BoxName.ToString().RightChop(7)));
    }
    else if (bRecoveryPrompt)
    {
        if (BoxName==TEXT("TowYes") || BoxName==TEXT("TowNo"))
            if (auto* Mode=GetWorld()->GetAuthGameMode<ATrackLabGameMode>(); Mode && Mode->Drive)
                ResolveRecovery(*Mode->Drive,BoxName==TEXT("TowYes"));
    }
    else if (bGraphicsTest)
    {
        if (BoxName==TEXT("GraphicsKeep")) ChooseGraphicsResult(false);
        else if (BoxName==TEXT("GraphicsApply") && bCanApply) ChooseGraphicsResult(true);
    }
    else if (bMenu && !Workshop.bOpen && !bOptionsVisible && BoxName.ToString().StartsWith(TEXT("Session_")))
    {
        if (auto* Mode = GetWorld()->GetAuthGameMode<ATrackLabGameMode>(); Mode && Mode->Drive)
        {
            const int32 Slot = FCString::Atoi(*BoxName.ToString().RightChop(8));
            MenuRow = Slot/2;
            SelectAction(*Mode->Drive,Slot%2 == 0 ? -1 : 1);
        }
    }
    if (bOptionsVisible && BoxName == TEXT("DisplayFPS"))
    {
        ToggleFPS();
    }
    else if (bOptionsVisible && BoxName == TEXT("CloseDisplay"))
    {
        SetOptionsVisible(false);
    }
    Super::NotifyHitBoxClick(BoxName);
}

void ATrackLabHUD::DrawPerformanceOptions()
{
    const double Now = FPlatformTime::Seconds();
    if (CounterStart == 0.0)
    {
        CounterStart = Now;
    }
    else
    {
        ++CounterFrames;
    }
    if (Now - CounterStart >= 0.5)
    {
        DisplayFPS = FMath::RoundToInt(CounterFrames / (Now - CounterStart));
        CounterFrames = 0;
        CounterStart = Now;
    }
    if (!BenchmarkHandle.IsValid() && PlayerOwner->WasInputKeyJustPressed(EKeys::F7))
    {
        SetOptionsVisible(!bOptionsVisible);
    }
    if (bOptionsVisible)
    {
        if (PlayerOwner->WasInputKeyJustPressed(EKeys::Enter) ||
            PlayerOwner->WasInputKeyJustPressed(EKeys::Gamepad_FaceButton_Bottom))
        {
            ToggleFPS();
        }
        if (PlayerOwner->WasInputKeyJustPressed(EKeys::Escape) ||
            PlayerOwner->WasInputKeyJustPressed(EKeys::Gamepad_FaceButton_Right))
        {
            SetOptionsVisible(false);
        }
    }
    const float S = FMath::Clamp(FMath::Min(Canvas->SizeX / 1280.f, Canvas->SizeY / 800.f), 1.f, bMenu || bOptionsVisible ? 3.f : 2.f);
    const float Right = Canvas->SizeX - 20.f * S;
    const auto& T = TrackLab::Theme(ThemeIndex);
    if (bShowFPS)
    {
        RoundPanel(Right-104*S,20*S,104*S,40*S,10*S,T.Base.CopyWithNewOpacity(bMenu || bOptionsVisible ? 1.f : .74f));
        const FString Rate = DisplayFPS ? FString::FromInt(DisplayFPS) : FString(TEXT("--"));
        Type(Rate,Right-48*S,40*S,23*S,T.Text,49*S,1,true);
        Type(TEXT("FPS"),Right-41*S,40*S,15*S,bMenu || bOptionsVisible ? T.Muted : T.Text,35*S);
    }
    if (bOptionsVisible)
    {
        const float X = Right - 308*S;
        RoundPanel(X,70*S,308*S,148*S,14*S,T.Base);
        Type(TEXT("Display options"),X+16*S,93*S,20*S,T.Text,275*S,0,true);
        RoundPanel(X+10*S,116*S,288*S,44*S,9*S,T.Active);
        Type(TEXT("Frame rate counter"),X+20*S,138*S,17*S,T.Text,204*S);
        Type(bShowFPS ? TEXT("On") : TEXT("Off"),Right-22*S,138*S,17*S,T.Text,50*S,1,true);
        Type(bUsingPad ? TEXT("A   Toggle") : TEXT("Enter   Toggle"),X+16*S,190*S,16*S,T.Muted,150*S);
        Type(bUsingPad ? TEXT("B   Back") : TEXT("Esc   Back"),Right-20*S,190*S,16*S,T.Text,110*S,1);
        AddHitBox({X + 10*S, 116*S}, {288*S, 44*S}, TEXT("DisplayFPS"), true);
        AddHitBox({X + 176*S, 166*S}, {128*S, 48*S}, TEXT("CloseDisplay"), true);
    }
}

void ATrackLabHUD::ReadNavigation()
{
    const auto Press = [&](const FKey& Key) { return PlayerOwner->WasInputKeyJustPressed(Key); };
    float X = 0.f, Y = 0.f;
    const bool bHasPointer = PlayerOwner->bShowMouseCursor && PlayerOwner->GetMousePosition(X,Y);
    const bool bMoved = bHasPointer && bHadPointer &&
        FVector2D::DistSquared(LastPointer,FVector2D(X,Y))>2.;
    LastPointer = FVector2D(X,Y);
    bHadPointer = bHasPointer;
    if (bMoved) { bPointer = true; bUsingPad = false; }

    // Sample all registered digital pad buttons only on edges. A keyboard
    // press always restores keyboard hints even with a pad still connected.
    if (Press(EKeys::AnyKey))
    {
        static const TArray<FKey> Buttons = [] {
            TArray<FKey> Keys;
            EKeys::GetAllKeys(Keys);
            Keys.RemoveAll([](const FKey& Key) { return !Key.IsGamepadKey() || Key.IsAnalog(); });
            return Keys;
        }();
        bUsingPad = Buttons.ContainsByPredicate(Press);
        bPointer = Press(EKeys::LeftMouseButton) || Press(EKeys::RightMouseButton) ||
                   Press(EKeys::MouseScrollUp) || Press(EKeys::MouseScrollDown);
    }

    const auto Axis = [&](const FKey& Key) { return PlayerOwner->GetInputAnalogKeyState(Key); };
    const float StickX = Axis(EKeys::Gamepad_LeftX), StickY = Axis(EKeys::Gamepad_LeftY);
    const float Magnitude = FMath::Max(FMath::Abs(StickX),FMath::Abs(StickY));
    const bool bTrigger = FMath::Max(Axis(EKeys::Gamepad_LeftTriggerAxis),Axis(EKeys::Gamepad_RightTriggerAxis))>.15f;
    PadStep = 0;
    if (!bStickHeld)
    {
        if (Magnitude>.55f)
            PadStep = FMath::Abs(StickX)>FMath::Abs(StickY) ? (StickX>0 ? 4 : 3) : (StickY>0 ? 1 : 2);
        else if (Press(EKeys::Gamepad_LeftStick_Up)) PadStep=1;
        else if (Press(EKeys::Gamepad_LeftStick_Down)) PadStep=2;
        else if (Press(EKeys::Gamepad_LeftStick_Left)) PadStep=3;
        else if (Press(EKeys::Gamepad_LeftStick_Right)) PadStep=4;
    }
    if (PadStep || (bTrigger && !bTriggerHeld)) { bUsingPad = true; bPointer = false; }
    bTriggerHeld = bTrigger;
    bStickHeld = PadStep!=0 || (bStickHeld && Magnitude>.32f);
}

void ATrackLabHUD::DrawHUD()
{
    Super::DrawHUD();
    if (!PlayerOwner || !Canvas || Canvas->SizeX <= 0 || Canvas->SizeY <= 0)
    {
        return;
    }

    ATrackLabGameMode* Mode = GetWorld()->GetAuthGameMode<ATrackLabGameMode>();
    ATrackLabDrive* Run = Mode ? Mode->Drive.Get() : nullptr;
    const bool bScripted = BenchmarkHandle.IsValid() && !bGraphicsTest;
    if (!bScripted) ReadNavigation();
    if (bMenu || Workshop.bOpen || bOptionsVisible || bGraphicsTest || (Run && Run->bPadLost) ||
        (!FApp::HasFocus() && !FApp::IsUnattended())) bPageOnRelease=false;
    if (!bScripted && Run && bFirstFrame)
    {
        bFirstFrame = false;
        const bool bDefault = FPlatformProperties::RequiresCookedData() && !Run->bDemo && !Run->bTelemetry;
        if (!Workshop.bOpen && (bDefault || FParse::Param(FCommandLine::Get(),TEXT("TrackLabMenu")) ||
            Mode->OptionsString.Contains(TEXT("?Menu")))) OpenSelection(*Run,true);
    }
    static const bool bPreviewCheck = FParse::Param(FCommandLine::Get(),TEXT("TrackLabPreviewCheck"));
    if (!bScripted && bPreviewCheck) TrackLab::TickPreviewCheck(*PlayerOwner,Run,bMenu,Workshop.bOpen && !Workshop.bTesting);
    if (bGraphicsTest)
    {
        DrawGraphicsTest();
        return;
    }
    if (!bScripted && Run && !Run->bTelemetry && Run->bCircuit && !Workshop.bOpen)
    {
        if (SessionPage!=ESessionPage::Drive)
        {
            DrawFinish(*Run);
            return;
        }
        if (!bMenu && Run->Timing.bFinished)
        {
            SetOptionsVisible(false);
            OpenSelection(*Run,true);
            SessionPage=ESessionPage::Results;
            SessionChoice=0;
            return;
        }
        if (!bMenu && !bOptionsVisible && Run->bReady && !Run->bControlsBlocked &&
            !Run->Recovery.Committed() && PlayerOwner->WasInputKeyJustPressed(EKeys::X))
            Run->Timing.bFinishRequested = !Run->Timing.bFinishRequested;
    }
    if (!bScripted && Run && Run->bPadLost && !Workshop.bOpen)
    {
        if (Run->Recovery.Stage==TrackLab::ERecoveryStage::Confirm) ResolveRecovery(*Run,false);
        Run->bPadLost = false;
        if (!bMenu && !Run->bTelemetry)
        {
            SetOptionsVisible(false);
            bStarted = bPausedForPad = true;
            OpenSelection(*Run,true);
            return;
        }
    }
    if (Run && Run->Recovery.Stage==TrackLab::ERecoveryStage::Confirm)
    {
        DrawRecoveryPrompt(*Run);
        return;
    }
    if (!bScripted && Run && !Run->Recovery.Committed() && !bNaming && !Workshop.bOpen &&
        !bOptionsVisible && (PlayerOwner->WasInputKeyJustPressed(EKeys::F4) ||
        PlayerOwner->WasInputKeyJustPressed(EKeys::Gamepad_Special_Left)))
    {
        if (bMenu && MenuRow>TrackLab::CancelPaint) MenuRow=0;
        if (bMenu && MenuRow>=TrackLab::FirstPaint && MenuRow<=TrackLab::CancelPaint)
        {
            Run->FinishPaint(false);
            MenuRow=TrackLab::PaintMenu;
        }
        Workshop.bOpen = true;
    }
    if (Run && Workshop.bOpen)
    {
        Workshop.Draw(*this,*PlayerOwner,*Run,Canvas->SizeX,Canvas->SizeY);
        if (!Workshop.bOpen && !bMenu) Run->ArmControls();
        Run->bControlsBlocked = Workshop.bOpen ? !Workshop.bTesting : bMenu;
        return;
    }
    if (!bScripted && Run && !bMenu && !bOptionsVisible && !Run->bTelemetry &&
        (PlayerOwner->WasInputKeyJustPressed(EKeys::Escape) || PlayerOwner->WasInputKeyJustPressed(EKeys::F1) ||
         PlayerOwner->WasInputKeyJustPressed(EKeys::Gamepad_DPad_Left) ||
         PlayerOwner->WasInputKeyJustPressed(EKeys::Gamepad_Special_Right)))
    {
        bStarted = true;
        OpenSelection(*Run,true);
        return;
    }
    if (Run && bMenu)
    {
        DrawSelection(*Run);
        DrawPerformanceOptions();
        return;
    }
    DrawPerformanceOptions();
    if (Run)
    {
        if (Run->bControlsBlocked && !bOptionsVisible) Run->ArmControls();
        Run->bControlsBlocked = bOptionsVisible;
        if (Run->Recovery.Committed())
        {
            DrawRecoveryStatus(*Run);
            return;
        }
        if (Run->Recovery.bAdvised && Run->CanRequestRecovery()) DrawRecoveryStatus(*Run);
        if (Run->bGuide || !Run->bReady)
        {
            const auto& T = TrackLab::Theme(ThemeIndex);
            const float S = FMath::Clamp(FMath::Min(Canvas->SizeX/1280.f, Canvas->SizeY/800.f),1.f,2.f);
            // As in the original timing tower, separate continuous readings
            // from non-critical shortcuts. Keep text and warning colours solid.
            const FLinearColor Glass=T.Base.CopyWithNewOpacity(.74f);
            const FLinearColor Hint=T.Base.CopyWithNewOpacity(.66f);
            const FLinearColor Detail=FMath::Lerp(T.Muted,T.Text,.82f);
            const float Y = Canvas->SizeY-94*S;
            RoundPanel(20*S,20*S,610*S,40*S,10*S,Hint);
            RoundPanel(27*S,27*S,55*S,26*S,6*S,T.Primary);
            Type(Run->bRaining ? TEXT("RAIN") : TEXT("DRY"),54*S,40*S,15*S,T.OnPrimary,48*S,.5f,true);
            const TCHAR* Shortcuts = bUsingPad ?
                TEXT("D-pad up   Weather     View   Workshop     Menu   Pause") :
                TEXT("V   Weather     Esc   Pause     F4   Workshop     F6   Data     F7   FPS");
            Type(Shortcuts,94*S,40*S,16*S,T.Text,399*S);
            DrawRect(Detail.CopyWithNewOpacity(.46f),503*S,29*S,S,22*S);
            const FString Level = !Run->Audio || Run->Audio->IsMuted() ? FString(TEXT("Muted")) :
                Run->Audio->VolumePercent()==0 ? FString(TEXT("Silent")) :
                FString::Printf(TEXT("Sound %d%%"),Run->Audio->VolumePercent());
            Type(bUsingPad ? Level : TEXT("M   ")+Level,566*S,40*S,15*S,T.Text,108*S,.5f,true);

            if (Run->bCircuit)
            {
                // A compact edge column leaves the centre open in chase view.
                RoundPanel(20*S,68*S,206*S,30*S,8*S,Glass);
                Type(Run->Timing.bFinishRequested ?
                    (Run->LapStart<0. ? TEXT("Finish next valid lap") : TEXT("Finish this lap")) : Run->Status,
                    32*S,83*S,17*S,T.Text,182*S,0,true);
                DrawRect(T.Primary,26*S,98*S,194*S,2*S);
                RoundPanel(20*S,103*S,206*S,39*S,8*S,Glass);
                Type(FString::Printf(TEXT("LAP  %02d"),Run->CompletedLaps+1),
                    32*S,122*S,15*S,Detail,58*S,0,true);
                Type(LapClock(Run->LapStart<0. ? -1. : Run->Elapsed-Run->LapStart),
                    214*S,122*S,28*S,T.Text,120*S,1,true);
                const auto* Other=Run->RivalDriver();
                const bool bPair=IsValid(Other) && Other->bReady && Other->Route.bGP==Run->Route.bGP;
                RoundPanel(20*S,145*S,206*S,(bPair ? 62 : 42)*S,8*S,Hint);
                Type(TEXT("LAST"),32*S,156*S,14*S,Detail,50*S,0,true);
                Type(LapClock(Run->LastLap>0. ? Run->LastLap : -1.),214*S,156*S,16*S,T.Text,120*S,1,true);
                Type(TEXT("BEST"),32*S,176*S,14*S,Detail,50*S,0,true);
                Type(LapClock(Run->BestLap>0. ? Run->BestLap : -1.),214*S,176*S,16*S,T.Text,120*S,1,true);
                if (bPair)
                {
                    const auto Lead=Run->LapProgress.LeadM(Other->LapProgress);
                    const bool bRanked=Lead && *Lead!=0.;
                    const TCHAR* Rank=!bRanked ? TEXT("RIVAL") : *Lead>0. ? TEXT("P1 / 2") : TEXT("P2 / 2");
                    const FString Gap=bRanked ? FString::Printf(TEXT("%.1f m %s"),FMath::Abs(*Lead),
                        *Lead>0. ? TEXT("ahead") : TEXT("behind")) : FString(Lead ? TEXT("Level") : TEXT("Untimed"));
                    Type(Rank,32*S,196*S,14*S,Detail,58*S,0,true);
                    Type(Gap,214*S,196*S,16*S,T.Text,120*S,1,true);
                }
                const auto Notice=Run->RaceSignal();
                using EFlag=TrackLab::ERaceFlag;
                if (Notice.Flag!=EFlag::None)
                {
                    const float Top=(bPair ? 215.f : 195.f)*S;
                    const FLinearColor Yellow(1.f,.67f,.025f);
                    FLinearColor Colour=Yellow;
                    const TCHAR* Title=TEXT("Yellow");
                    const TCHAR* Action=TEXT("Slow down");
                    switch (Notice.Flag)
                    {
                    case EFlag::White:
                        Colour=FLinearColor::White;
                        Title=TEXT("White");
                        Action=Notice.bRival ? TEXT("Slow car ahead") : TEXT("Slow on track");
                        break;
                    case EFlag::DoubleYellow:
                        Title=TEXT("Double yellow");
                        Action=TEXT("Prepare to stop");
                        break;
                    case EFlag::Green:
                        Colour=FLinearColor(.06f,.93f,.34f);
                        Title=TEXT("Green");
                        Action=TEXT("Track clear");
                        break;
                    case EFlag::Warning:
                        Title=TEXT("Track limits");
                        Action=TEXT("Stay inside the lines");
                        break;
                    case EFlag::Mechanical:
                        Colour=FLinearColor(1.f,.3f,.03f);
                        Title=TEXT("Damage");
                        Action=TEXT("Pit for inspection");
                        break;
                    case EFlag::Black:
                        Colour=FLinearColor::Black;
                        Title=TEXT("Black flag");
                        Action=TEXT("Return to pits");
                        break;
                    case EFlag::Red:
                        Colour=FLinearColor(1.f,.01f,.025f);
                        Title=TEXT("Stop safely");
                        Action=bUsingPad ? TEXT("Menu   Call flatbed") : TEXT("G   Call flatbed");
                        break;
                    case EFlag::Chequered:
                        Colour=FLinearColor::White;
                        Title=TEXT("Finish");
                        Action=TEXT("Lap complete");
                        break;
                    default:
                        if (Run->Signals.bWrongWay) Action=TEXT("Wrong way");
                        else if (Notice.bRival) Action=TEXT("Car in trouble");
                        break;
                    }
                    const FString Heading=Notice.Sector ?
                        FString::Printf(TEXT("%s   /   S%d"),Title,Notice.Sector) : FString(Title);
                    RoundPanel(20*S,Top,206*S,55*S,8*S,Glass);
                    RoundPanel(30*S,Top+10*S,9*S,35*S,4*S,T.Text);
                    RoundPanel(31*S,Top+11*S,7*S,33*S,3*S,Colour);
                    Type(Heading,49*S,Top+16*S,17*S,T.Text,167*S,0,true);
                    Type(Action,49*S,Top+38*S,16*S,Detail,167*S);
                }
            }
            const float Readout=Run->bCircuit ? 243.f : 400.f;
            RoundPanel(20*S,Y,Readout*S,74*S,12*S,Glass);
            Type(FString::FromInt(FMath::RoundToInt32(Run->Car.SpeedMps*3.6)),68*S,Y+27*S,41*S,T.Text,82*S,.5f,true);
            Type(TEXT("KM/H"),68*S,Y+56*S,14*S,Detail,75*S,.5f,true);
            RoundPanel(115*S,Y+14*S,39*S,46*S,9*S,T.Primary);
            const FString Gear=Run->Car.Gear<0 ? FString(TEXT("R")) : FString::FromInt(Run->Car.Gear);
            Type(Gear,134.5f*S,Y+37*S,28*S,T.OnPrimary,34*S,.5f,true);
            if (Run->bCircuit)
            {
                Type(Run->CarId,167*S,Y+25*S,18*S,T.Text,84*S,0,true);
                Type(TEXT("RPM"),167*S,Y+50*S,13*S,Detail,30*S);
                Type(FString::FromInt(FMath::RoundToInt32(Run->Car.EngineRpm)),251*S,Y+50*S,16*S,T.Text,52*S,1,true);
            }
            else
            {
                Type(Run->CarId+TEXT("   /   ")+Run->Status,168*S,Y+23*S,19*S,T.Text,238*S,0,true);
                Type(FString::Printf(TEXT("FL toe %+.1f deg     Loose %d"),
                    FMath::RadiansToDegrees(Run->Car.Wheels[0].ToeRad),Run->PartsReleased),
                    168*S,Y+51*S,17*S,Detail,238*S);
            }
            const bool bWatching = Run->bCircuit && Run->bDemo;
            const TCHAR* DriveKeys = bUsingPad ? TEXT("RT / LT   Drive / brake    B   Reverse    A   Handbrake") :
                TEXT("WASD   Drive    S   Reverse    Space   Handbrake    C   Camera");
            const TCHAR* SessionKeys = bUsingPad ? TEXT("RB   Camera    LB   Car    Y   Reset    X   Impact") :
                TEXT("T   Impact    R   Reset    Tab   Car    B   Barrier");
            if (Run->bCircuit && Run->bTelemetry)
            {
                DriveKeys = bWatching ? TEXT("Guided lap") : TEXT("Circuit drive");
                SessionKeys = bUsingPad ? TEXT("RB   Camera") : TEXT("C   Camera");
            }
            else if (bWatching)
            {
                DriveKeys = bUsingPad ? TEXT("Guided lap     X   Take control     Y   Reset") :
                    TEXT("Guided lap     T   Take control     R   Reset");
                SessionKeys = bUsingPad ? TEXT("RB   Camera     LB   Car     D-pad down   Layout") :
                    TEXT("C   Camera     Tab   Car     L   Layout");
            }
            else if (Run->bCircuit)
            {
                if (bUsingPad) DriveKeys = TEXT("RT / LT  Gas / brake    B  Reverse    A  Handbrake    RB  Cam");
                if (Run->CanRequestRecovery())
                    SessionKeys = bUsingPad ? TEXT("X  Guide   Y  Reset   LB  Car   D-pad right  Pit   Menu  Flatbed") :
                        TEXT("T  Guide   R  Reset   Tab  Car   L  Layout   P  Pit   G  Flatbed");
                else
                    SessionKeys = bUsingPad ? TEXT("X  Give AI control    Y  Reset    LB  Car    D-pad right  Pit") :
                        TEXT("T  Give AI control   R  Reset   Tab  Car   L  Layout   P  Pit");
            }
            const float Help=Run->bCircuit && Run->bTelemetry ? 141.f : 395.f;
            const float Left=Canvas->SizeX-(20+Help)*S;
            RoundPanel(Left,Y+9*S,Help*S,65*S,11*S,Hint);
            Type(DriveKeys,Left+13*S,Y+28*S,16*S,T.Text,(Help-26)*S);
            Type(SessionKeys,Left+13*S,Y+54*S,16*S,Detail,(Help-26)*S);
        }
    }
    if (!bScripted) ReadDiagnosticInput(Run!=nullptr);
    if (!bScripted && bTyreStudio)
    {
        if (PlayerOwner->WasInputKeyJustPressed(EKeys::One)) ApplyInspectionStep(TEXT("Grass"));
        if (PlayerOwner->WasInputKeyJustPressed(EKeys::Two)) ApplyInspectionStep(TEXT("Dirt"));
        if (PlayerOwner->WasInputKeyJustPressed(EKeys::Three)) ApplyInspectionStep(TEXT("Road"));
        if (PlayerOwner->WasInputKeyJustPressed(EKeys::Four)) ApplyInspectionStep(TEXT("Wet"));
        if (PlayerOwner->WasInputKeyJustPressed(EKeys::Zero)) ApplyInspectionStep(TEXT("Reset"));
    }
    if (!bDiagnosticsVisible || bOptionsVisible)
    {
        return;
    }
    if (Run && bImpactView)
    {
        DrawImpactDiagnostics(*Run);
        return;
    }

    // Measure real elapsed time between consecutive draws, independent of game time dilation.
    const double Now = FPlatformTime::Seconds();
    const double Seconds = PreviousFrame + 1 == GFrameCounter && PreviousTime > 0.0 ? Now - PreviousTime : 0.0;
    PreviousFrame = GFrameCounter;
    PreviousTime = Now;

    // Diagnostics are opt-in during a run. Keep both data pages below
    // FPS and beside the timing tower, never over the lap or input text.
    const auto& T=TrackLab::Theme(ThemeIndex);
    const float Scale=FMath::Min3(Canvas->SizeX/1160.f,Canvas->SizeY/590.f,2.f);
    const float Width=500*Scale, RowHeight=24*Scale;
    const float X=Run ? Canvas->SizeX-520*Scale : 20*Scale;
    const float Top=Run ? 70*FMath::Max(1.f,Scale) : 20*Scale;
    const FLinearColor Detail=FMath::Lerp(T.Muted,T.Text,.78f);
    RoundPanel(X,Top,Width,RowHeight*(Run ? 15 : bTyreStudio ? 12 : 9)+16*Scale,
               12*Scale,T.Base.CopyWithNewOpacity(.8f));
    float Y=Top+20*Scale;
    auto Line = [&](const TCHAR* Name, const FString& Value, bool bHeading = false)
    {
        Type(Name,X+14*Scale,Y,17*Scale,bHeading ? T.Text : Detail,104*Scale,0,bHeading);
        Type(Value,X+126*Scale,Y,17*Scale,T.Text,360*Scale,0,bHeading);
        Y+=RowHeight;
    };

    Line(TEXT("TRACKLAB"), !Run ? TEXT("Diagnostics    F6 / L3 + R3") :
        bUsingPad ? TEXT("Diagnostics    R3  Impact    L3 + R3  Close") :
                    TEXT("Diagnostics    I  Impact    F6  Close"), true);
    Line(TEXT("Frame"), FString::Printf(TEXT("%llu"), static_cast<unsigned long long>(GFrameCounter)));
    Line(TEXT("Interval"), Seconds > 0.0
        ? FString::Printf(TEXT("%.2f ms"), Seconds * 1000.0)
        : FString(TEXT("Sampling")));
    Line(TEXT("World"), UWorld::RemovePIEPrefix(GetWorld()->GetMapName()));
    Line(TEXT("Viewport"), FString::Printf(TEXT("%d x %d    %s"), Canvas->SizeX, Canvas->SizeY,
        GDynamicRHI ? GDynamicRHI->GetName() : TEXT("RHI unavailable")));
    Line(TEXT("Adapter"), GRHIAdapterName.IsEmpty() ? FString(TEXT("Unavailable")) : GRHIAdapterName);
    const uint32 GPUCycles = GDynamicRHI ? RHIGetGPUFrameCycles() : 0;
    Line(TEXT("GPU time"), GPUCycles ? FString::Printf(TEXT("%.2f ms"), FPlatformTime::ToMilliseconds(GPUCycles))
        : FString(TEXT("Unavailable")));
    if (const APlayerCameraManager* Camera = PlayerOwner->PlayerCameraManager)
    {
        const FVector Position = Camera->GetCameraLocation() * 0.01;
        const FRotator Rotation = Camera->GetCameraRotation();
        Line(TEXT("Camera m"), FString::Printf(TEXT("X %.1f   Y %.1f   Z %.1f"), Position.X, Position.Y, Position.Z));
        Line(TEXT("View deg"), FString::Printf(TEXT("Yaw %.1f   Pitch %.1f   FOV %.1f"),
            Rotation.Yaw, Rotation.Pitch, Camera->GetFOVAngle()));
    }
    if (Run)
    {
        Line(*Run->CarId, FString::Printf(TEXT("%.0f RPM    Steer %+.1f deg"),Run->Car.EngineRpm,FMath::RadiansToDegrees(Run->Car.SteeringRad)),true);
        const TCHAR* Names[] = {TEXT("Front left"),TEXT("Front right"),TEXT("Rear left"),TEXT("Rear right")};
        for (int32 I=0; I<4; ++I)
        {
            const auto& Wheel = Run->Car.Wheels[I];
            Line(Names[I], Wheel.bWheelReleased ? FString(TEXT("Detached")) :
                FString::Printf(TEXT("%.0f N   %+.1f deg   %.0f C   %.2f%% wear"),Wheel.LoadN,
                FMath::RadiansToDegrees(Wheel.ToeRad),Wheel.TemperatureC,Wheel.Wear*100.));
        }
        Line(TEXT("Front left"), FString::Printf(TEXT("Grass %.1f%%    Dirt %.1f%%    Crush %.0f mm"),
            Run->Car.Wheels[0].Pickup.Grass*100.,Run->Car.Wheels[0].Pickup.Dirt*100.,Run->Car.Wheels[0].Zone.CrushM*1000.));
    }
    if (bTyreStudio)
    {
        Line(TEXT("Tyre fixture"), FString::Printf(TEXT("Grass %.1f%%     Soil %.1f%%"), Pickup.Grass * 100.f, Pickup.Dirt * 100.f), true);
        Line(TEXT("Add 10 m"), TEXT("1 Grass     2 Dirt     0 Reset"));
        Line(TEXT("Clean 25 m"), TEXT("3 Dry road     4 Wet road"));
    }
}
