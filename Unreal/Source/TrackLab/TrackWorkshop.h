#pragma once

#include "CoreMinimal.h"
#include "TrackDocument.h"

class AHUD;
class ACameraActor;
class AWorkshopTerrain;
class ATrackLabDrive;
class APlayerController;

namespace TrackLab
{
class FTrackWorkshop
{
public:
    bool bOpen = false, bTesting = false;
    void Draw(AHUD& HUD, APlayerController& Controller, ATrackLabDrive& Run, float Width, float Height);
    void Close();

private:
    enum class EDialog { None, Files, Open, New, Revert };
    FTrackDocument Document;
    TWeakObjectPtr<APlayerController> Active;
    EDialog Dialog = EDialog::None;
    TArray<FString> Files;
    FString Message;
    int32 Selected = 0, Focus = 0, FileIndex = 0, RepeatKey = 0;
    double RepeatAt = 0.;
    bool bCursor = false, bDragging = false, bAccept = false, bError = false, bPad = false;
    TWeakObjectPtr<AActor> Previous;
    TWeakObjectPtr<ACameraActor> Camera;
    TWeakObjectPtr<AWorkshopTerrain> Venue;
    TWeakObjectPtr<ATrackLabDrive> Vehicle;
    bool bPan = false, bDraw = false, bTilt = false, bMore = false, bFit = true;
    FVector2D DragOffset{}, Centre{}, PanAnchor{}, LastClick{-100.,-100.};
    double Zoom = 1., ViewWidth = 720., ClickTime = -1., NextRebuild = 0.;
    bool bPlayable = false;
    void TestDrive(bool bStart);

    void Apply(int32 Action, int32 Direction, bool bFine);
    void Confirm();
    void Report(bool bSuccess, const FString& Success = FString());
};
}
