#if WITH_DEV_AUTOMATION_TESTS
#include "Engine/GameViewportClient.h"
#include "Misc/CommandLine.h"
#include "Misc/Parse.h"
#include "TrackLabGameMode.h"
#include "TrackLabDrive.h"
#include "InputKeyEventArgs.h"
#include "Engine/World.h"
#include "GameFramework/PlayerController.h"
#include "InputCoreTypes.h"
#include "UnrealClient.h"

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
            UE_LOG(LogTemp,Display,TEXT("InputProbe key=shot blocked=%d speed=%.3f x=%.3f y=%.3f lit=%d theme=%d"),
                R->bControlsBlocked,R->Car.SpeedMps,R->Car.X,R->Car.Y,bLit,HUD ? HUD->ThemeIndex : -1);
            FScreenshotRequest::RequestScreenshot(true);
        }
        else PC->InputKey(FInputKeyEventArgs(nullptr,FInputDeviceId::CreateFromInternalId(0),FKey(FName(*Args[0])),
                Args.Num()==1?IE_Pressed:IE_Released,FPlatformTime::Cycles64()));
    }));
#endif
