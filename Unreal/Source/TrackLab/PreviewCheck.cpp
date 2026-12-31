#include "PreviewCheck.h"
#include "TrackLabDrive.h"
#include "GameFramework/PlayerController.h"
#include "HAL/FileManager.h"
#include "InputCoreTypes.h"
#include "InputKeyEventArgs.h"
#include "Misc/CommandLine.h"
#include "Misc/CoreMisc.h"
#include "Misc/FileHelper.h"
#include "Misc/Parse.h"
#include "Misc/Paths.h"
#include "UnrealClient.h"

namespace TrackLab
{
namespace Preview
{
static bool IsIsolated()
{
    const TCHAR* Cmd = FCommandLine::Get();
    FString Profile;
    if (GIsEditor || !FPlatformProperties::RequiresCookedData() ||
        !FParse::Param(Cmd,TEXT("TrackLabPreviewCheck")) || !FParse::Param(Cmd,TEXT("RenderOffScreen")) ||
        !FParse::Param(Cmd,TEXT("unattended")) || FParse::Param(Cmd,TEXT("nullrhi")) ||
        !FParse::Value(Cmd,TEXT("UserDir="),Profile) || Profile.IsEmpty() || FPaths::IsRelative(Profile)) return false;
    return FPaths::IsUnderDirectory(FPaths::ConvertRelativePathToFull(FPaths::ProjectSavedDir()),
                                    FPaths::ConvertRelativePathToFull(Profile));
}

enum class EStep { Menu, Start, WaitDrive, Accelerate, StartBrake, Brake, OpenWorkshop, Workshop, Finish, Done };

struct FSequence
{
    const FString Folder = FPaths::ConvertRelativePathToFull(FPaths::ProjectSavedDir()/TEXT("PreviewCheck"));
    const double Started = FPlatformTime::Seconds();
    EStep Step = EStep::Menu;
    int32 Frames = 0;
    FString Pending;
    double Speed = 0., Slowed = 0., Braking = 0., Travel = 0.;

    FSequence()
    {
        auto& Files = IFileManager::Get();
        if (Files.DirectoryExists(*Folder) || !Files.MakeDirectory(*Folder,true))
        {
            Step = EStep::Done;
            RequestEngineExit(TEXT("TrackLab preview check requires a fresh profile"));
        }
    }

    void Next(EStep Stage)
    {
        Step = Stage;
        Frames = 0;
    }

    void Capture(const TCHAR* Filename, EStep Stage)
    {
        Pending = Folder/Filename;
        FScreenshotRequest::RequestScreenshot(Pending,true,false);
        Next(Stage);
    }

    void Finish(bool bPassed)
    {
        const FString Summary = FString::Printf(
            TEXT("passed=%d step=%d drive_mps=%.3f brake_mps=%.3f brake_n=%.1f travel_m=%.3f\n"),
            int32(bPassed),int32(Step),Speed,Slowed,Braking,Travel);
        FFileHelper::SaveStringToFile(Summary,*(Folder/TEXT("result.txt")),FFileHelper::EEncodingOptions::ForceUTF8WithoutBOM);
        Next(EStep::Done);
        RequestEngineExit(TEXT("TrackLab preview check complete"));
    }

    void Tick(APlayerController& Controller, const ATrackLabDrive* Run, bool bMenu, bool bWorkshop)
    {
        if (Step == EStep::Done) return;
        if (FPlatformTime::Seconds()-Started > 45.) return Finish(false);
        if (!Run || !Run->bReady || FScreenshotRequest::IsScreenshotRequested()) return;
        if (!Pending.IsEmpty() && IFileManager::Get().FileSize(*Pending) < 100) return;
        Pending.Reset();
        // Only this process's player controller receives the four fixed keys.
        auto Key = [&](FKey Button, EInputEvent Event)
        {
            Controller.InputKey(FInputKeyEventArgs(nullptr,FInputDeviceId::CreateFromInternalId(0),
                                                    Button,Event,FPlatformTime::Cycles64()));
        };
        ++Frames;
        const auto& Car = Run->Car;
        switch (Step)
        {
        case EStep::Menu:
            if (Frames >= 40 && bMenu && Run->bSelecting && Run->bControlsBlocked &&
                !Run->bDemo && !Run->bTelemetry && !bWorkshop) Capture(TEXT("01-Menu.png"),EStep::Start);
            break;
        case EStep::Start:
            Key(EKeys::Enter,IE_Pressed);
            Next(EStep::WaitDrive);
            break;
        case EStep::WaitDrive:
            if (Frames == 2) Key(EKeys::Enter,IE_Released);
            if (Frames >= 4 && !bMenu && !Run->bControlsBlocked && !Run->bSelecting && !Run->bDemo)
            {
                if (Car.ForwardMps > 1.) return Finish(false);
                Key(EKeys::W,IE_Pressed);
                Next(EStep::Accelerate);
            }
            break;
        case EStep::Accelerate:
            if (Car.ForwardMps >= 8.)
            {
                Speed = Car.ForwardMps;
                Key(EKeys::W,IE_Released);
                Capture(TEXT("02-Drive.png"),EStep::StartBrake);
            }
            break;
        case EStep::StartBrake:
            Key(EKeys::S,IE_Pressed);
            Next(EStep::Brake);
            break;
        case EStep::Brake:
            if (Car.ForwardMps <= 3.)
            {
                Key(EKeys::S,IE_Released);
                Slowed = Car.ForwardMps;
                Travel = Car.DistanceM;
                for (const auto& Wheel : Car.Wheels) Braking += Wheel.BrakeN;
                if (Braking <= 0. || Travel <= 0. || Slowed < 0.) return Finish(false);
                Capture(TEXT("03-Brake.png"),EStep::OpenWorkshop);
            }
            break;
        case EStep::OpenWorkshop:
            Key(EKeys::F4,IE_Pressed);
            Next(EStep::Workshop);
            break;
        case EStep::Workshop:
            if (Frames == 2) Key(EKeys::F4,IE_Released);
            if (Frames >= 40 && bWorkshop && !bMenu && Run->bControlsBlocked)
                Capture(TEXT("04-Workshop.png"),EStep::Finish);
            break;
        case EStep::Finish: Finish(true); break;
        case EStep::Done: break;
        }
    }
};
}

void TickPreviewCheck(APlayerController& Controller, const ATrackLabDrive* Run, bool bMenu, bool bWorkshop)
{
    static const bool bAllowed = Preview::IsIsolated();
    if (!bAllowed) return;
    static Preview::FSequence Sequence;
    Sequence.Tick(Controller,Run,bMenu,bWorkshop);
}
}
