#if WITH_DEV_AUTOMATION_TESTS
#include "Engine/GameViewportClient.h"
#include "Misc/CommandLine.h"
#include "Misc/Parse.h"
#include "TrackLabGameMode.h"
#include "TrackLabDrive.h"
#include "TrackLabAudio.h"
#include "InputKeyEventArgs.h"
#include "Engine/World.h"
#include "GameFramework/PlayerController.h"
#include "InputCoreTypes.h"
#include "UnrealClient.h"
#include "TimerManager.h"

// S and pad B request reverse, but neither should shift during forward braking.
static_assert(!TrackLab::FRaceInput::Driver(2.894,0.,true,0.,0.,false).bReverse);
static_assert(TrackLab::FRaceInput::Driver(-2.,1.,false,0.,0.,false).bReverse);
static_assert(TrackLab::FRaceInput::Driver(0.,0.,true,0.,0.,false).bReverse);
static_assert(TrackLab::FRaceInput::Driver(0.,1.,true,0.,0.,false).Throttle == 0.);

static void ReplayAxis(APlayerController* PC, FKey Key, float Amount, int32 Frames)
{
    PC->InputKey(FInputKeyEventArgs(nullptr,FInputDeviceId::CreateFromInternalId(0),Key,
        Frames ? Amount : 0.f,PC->GetWorld()->GetDeltaSeconds(),1,FPlatformTime::Cycles64()));
    if (Frames>0)
        PC->GetWorldTimerManager().SetTimerForNextTick(FTimerDelegate::CreateWeakLambda(PC,[=]()
        {
            ReplayAxis(PC,Key,Amount,Frames-1);
        }));
}

static FAutoConsoleCommandWithWorldAndArgs CheckTrackUI(TEXT("TrackTest"),TEXT("Replay a desktop regression step in an isolated Unreal game process."),
    FConsoleCommandWithWorldAndArgsDelegate::CreateLambda([](const TArray<FString>& Args,UWorld* W){
        const TCHAR* Cmd = FCommandLine::Get();
        if (!W || Args.IsEmpty() || !FParse::Param(Cmd,TEXT("TrackLabUITest")) ||
            !FParse::Param(Cmd,TEXT("RenderOffScreen")) || !FParse::Param(Cmd,TEXT("unattended"))) return;
        auto* PC = W->GetFirstPlayerController();
        auto* Game = W->GetAuthGameMode<ATrackLabGameMode>();
        if(!PC || !Game || !Game->Drive) return;
        auto* R = Game->Drive.Get();
        if (Args[0]==TEXT("shot"))
        {
            const auto* HUD = Cast<ATrackLabHUD>(PC->GetHUD());
            const bool bLit = W->GetGameViewport() && W->GetGameViewport()->ViewModeIndex == VMI_Lit;
            UE_LOG(LogTemp,Display,TEXT("InputProbe key=shot blocked=%d speed=%.3f x=%.3f y=%.3f lit=%d theme=%d pad=%d forward=%.3f stick=%.4f rack=%.6f limit=%.6f yaw=%.6f muted=%d volume=%d"),
                R->bControlsBlocked,R->Car.SpeedMps,R->Car.X,R->Car.Y,bLit,HUD ? HUD->ThemeIndex : -1,HUD && HUD->UsingPad(),R->Car.ForwardMps,
                PC->GetInputAnalogKeyState(EKeys::Gamepad_LeftX),R->Car.SteeringRad,R->Car.SteeringLimitRad(),R->Car.YawRad,
                R->Audio && R->Audio->IsMuted(), R->Audio ? R->Audio->VolumePercent() : -1);
            if (const auto* Other = R->RivalDriver())
            {
                UE_LOG(LogTemp,Display,TEXT("RivalProbe paused=%d player_s=%.6f rival_s=%.6f player_m=%.6f rival_m=%.6f player_laps=%d rival_laps=%d parts=%d ticking=%d"),
                    int32(R->bControlsBlocked),R->Elapsed,Other->Elapsed,R->Car.DistanceM,Other->Car.DistanceM,
                    R->CompletedLaps,Other->CompletedLaps,R->PartsReleased+Other->PartsReleased,int32(Other->IsActorTickEnabled()));
            }
            FScreenshotRequest::RequestScreenshot(true);
        }
        else if (Args[0]==TEXT("disconnect")) R->PadConnectionChanged(false);
        else if (Args[0]==TEXT("reconnect")) R->PadConnectionChanged(true);
        else if (Args.Num()==4 && Args[1]==TEXT("axis"))
        {
            const FKey Key{FName(*Args[0])};
            if (Key.IsGamepadKey() && Key.IsAxis1D())
                ReplayAxis(PC,Key,FMath::Clamp(FCString::Atof(*Args[2]),-1.f,1.f), FMath::Clamp(FCString::Atoi(*Args[3]),1,600));
        }
        else PC->InputKey(FInputKeyEventArgs(nullptr,FInputDeviceId::CreateFromInternalId(0),FKey(FName(*Args[0])),
                Args.Num()==1?IE_Pressed:IE_Released,FPlatformTime::Cycles64()));
    }));
#endif
