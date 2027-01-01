#include "TrackLabGameMode.h"
#include "TrackLabDrive.h"
#include "DynamicRHI.h"
#include "Engine/World.h"
#include "HAL/IConsoleManager.h"
#include "Misc/App.h"
#include "Misc/CommandLine.h"
#include "Misc/FileHelper.h"
#include "Misc/Paths.h"
#include "RHIGlobals.h"
#include "Serialization/JsonWriter.h"

// A separate file per quality attempt preserves the established CSV reader.
// Serialize only after the timed interval, never inside a sampled frame.
void ATrackLabHUD::WriteFrameReport(const TCHAR* Quality, const TArray<double>& Sorted, double FPS, double P95,
        double GPUP95, const TCHAR* Decision) const
{
    const int32 Count = Sorted.Num();
    if (!Count) return;
    const int32 Tail = (Count+99)/100;
    double SlowMs = 0., OverMs = 0., ExcessMs = 0., LongestMs = 0., RunMs = 0.;
    int32 Over = 0;
    for (int32 I=Count-Tail; I<Count; ++I) SlowMs += Sorted[I];
    for (double Ms : FrameTimesMs)
    {
        if (Ms > 16.67)
        {
            ++Over;
            OverMs += Ms;
            ExcessMs += Ms-16.67;
            RunMs += Ms;
            LongestMs = FMath::Max(LongestMs,RunMs);
        }
        else RunMs = 0.;
    }

    const auto* Mode = GetWorld()->GetAuthGameMode<ATrackLabGameMode>();
    const ATrackLabDrive* Run = Mode ? Mode->Drive.Get() : nullptr;
    const bool bOffscreen = FParse::Param(FCommandLine::Get(),TEXT("RenderOffScreen"));
    const auto* VSync = IConsoleManager::Get().FindConsoleVariable(TEXT("r.VSync"));
    FString Data;
    auto Json = TJsonWriterFactory<>::Create(&Data);
    Json->WriteObjectStart();
    Json->WriteValue(TEXT("schema"),TEXT("tracklab.frames.v1"));
    Json->WriteValue(TEXT("preset"),Quality);
    Json->WriteValue(TEXT("automatic"),bAutoBenchmark);
    Json->WriteValue(TEXT("decision"),Decision);
    Json->WriteValue(TEXT("capture_requested"),FParse::Param(FCommandLine::Get(),TEXT("TrackLabShots")) ||
        FParse::Param(FCommandLine::Get(),TEXT("TrackLabMovie")));
    Json->WriteValue(TEXT("case"),bGraphicsTest ? TEXT("stationary") :
        !Run ? TEXT("inspection") : !Run->bCircuit ? TEXT("range") :
        Run->Route.bGP ? TEXT("brands-gp") : TEXT("brands-indy"));
    if (Run)
    {
        Json->WriteValue(TEXT("vehicle"),Run->CarId);
        Json->WriteValue(TEXT("camera"),Run->CameraMode);
        Json->WriteValue(TEXT("rain"),Run->bRaining);
        Json->WriteValue(TEXT("lens_drops_enabled"),Run->bLensDrops);
        Json->WriteValue(TEXT("last_frame_droplets"),Run->SubmittedDroplets);
        Json->WriteValue(TEXT("last_frame_wiper_active"),Run->HasBladeInMotion());
        Json->WriteValue(TEXT("rival_present"),Run->RivalDriver()!=nullptr);
        Json->WriteValue(TEXT("parts_released"),Run->PartsReleased);
        Json->WriteValue(TEXT("impact"),Run->FirstHit>=0.);
    }
    Json->WriteValue(TEXT("adapter"),GRHIAdapterName);
    Json->WriteValue(TEXT("driver"),GRHIAdapterUserDriverVersion);
    Json->WriteValue(TEXT("rhi"),GDynamicRHI ? GDynamicRHI->GetName() : TEXT("unknown"));
    Json->WriteValue(TEXT("width"),TestSize.X);
    Json->WriteValue(TEXT("height"),TestSize.Y);
    Json->WriteValue(TEXT("requested_scale_percent"),BenchmarkQuality==1 ? 85 : 100);
    Json->WriteValue(TEXT("requested_aa"),TEXT("TSR"));
    Json->WriteValue(TEXT("cap_fps"),bUncapped ? 0 : 60);
    if (VSync) Json->WriteValue(TEXT("vsync"),VSync->GetInt()!=0);
    Json->WriteValue(TEXT("offscreen"),bOffscreen);
    Json->WriteValue(TEXT("fixed_step"),FApp::UseFixedTimeStep());
    Json->WriteValue(TEXT("stable_focused_view"),bStableView && !bOffscreen);
    Json->WriteValue(TEXT("game_samples"),GameMs.Num());
    Json->WriteValue(TEXT("render_samples"),RenderMs.Num());
    Json->WriteValue(TEXT("gpu_samples"),GPUTimesMs.Num());
    if (GPUTimesMs.IsEmpty()) Json->WriteNull(TEXT("gpu_p95_ms"));
    else Json->WriteValue(TEXT("gpu_p95_ms"),GPUP95);
    Json->WriteValue(TEXT("fps"),FPS);
    Json->WriteValue(TEXT("p95_ms"),P95);
    Json->WriteValue(TEXT("meets_mean_and_p95"),FPS>=60. && P95<=16.67);
    Json->WriteValue(TEXT("slowest_one_percent_fps"),1000.*Tail/SlowMs);
    Json->WriteValue(TEXT("over_budget_frames"),Over);
    Json->WriteValue(TEXT("over_budget_percent"),100.*Over/Count);
    // Keep duration in slow frames distinct from just their excess.
    Json->WriteValue(TEXT("over_budget_ms"),OverMs);
    Json->WriteValue(TEXT("over_budget_excess_ms"),ExcessMs);
    Json->WriteValue(TEXT("longest_over_budget_run_ms"),LongestMs);
    // These are frame boundaries. Do not infer presentation or interpolation.
    Json->WriteValue(TEXT("frame_generation"),TEXT("unverified"));
    Json->WriteArrayStart(TEXT("frame_ms"));
    for (double Ms : FrameTimesMs) Json->WriteValue(Ms);
    Json->WriteArrayEnd();
    Json->WriteObjectEnd();
    Json->Close();
    const FString File = FPaths::ChangeExtension(BenchmarkFile,FString(Quality)+TEXT(".frames.json"));
    if (!FFileHelper::SaveStringToFile(Data,*File,FFileHelper::EEncodingOptions::ForceUTF8WithoutBOM))
        UE_LOG(LogTemp,Warning,TEXT("TrackLab frame evidence unavailable"));
}
