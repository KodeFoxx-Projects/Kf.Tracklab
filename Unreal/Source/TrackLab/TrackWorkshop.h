#pragma once

#include "CoreMinimal.h"
#include "TrackDocument.h"
#include "UObject/StrongObjectPtr.h"

class UTexture2D;

class AHUD;
class ACameraActor;
class AWorkshopTerrain;
class ATrackLabDrive;
class APlayerController;

namespace TrackLab
{
namespace WorkshopRoad { struct FPitAlternative; }
class FTrackWorkshop
{
public:
    bool bOpen = false, bTesting = false;
    bool HasUnsavedChanges() const { return Document.Dirty(); }
    void Draw(AHUD& HUD, APlayerController& Controller, ATrackLabDrive& Run, float Width, float Height);
    void Close();
    void OpenStock(const TCHAR* RouteId);

private:
    enum class EDialog { None, Files, Open, Loading, New, Revert, Paving, Pits, Barriers, KerbPaint };
    FTrackDesign Draft;
    int32 PitRow = 0, PitAction = 3, PitPoint = 0, PitEnd = 0;
    FWorkshopPit PitPreview;
    TSharedPtr<WorkshopRoad::FPitAlternative> PitAlternate;
    FString PitIssue;
    void UpdatePitPreview();
    TArray<int32> Starts;
    TStrongObjectPtr<UTexture2D> SurfaceImage;
    int32 Section = 0, SurfaceRow = 0, SurfaceAction = 3;
    FTrackDocument Document;
    FTrackLoad Load;
    TWeakObjectPtr<APlayerController> Active;
    EDialog Dialog = EDialog::None;
    TArray<FString> Files;
    FString Message;
    int32 Selected = 0, Focus = 0, FileIndex = 0, RepeatKey = 0;
    double RepeatAt = 0.;
    bool bCursor = false, bDragging = false, bAccept = false, bError = false;
    TWeakObjectPtr<AActor> Previous;
    TWeakObjectPtr<ACameraActor> Camera;
    TWeakObjectPtr<AWorkshopTerrain> Venue;
    TWeakObjectPtr<ATrackLabDrive> Vehicle;
    int32 Tool = INDEX_NONE;
    bool bPan = false, bTilt = false, bFit = true, bGrid = false, bPins = true;
    bool bPreview = false, bPaused = false;
    double PreviewM = 0.;
    bool bDragMoved = false;
    FVector2D DragGrab{}, DragOffset{}, Centre{}, PanAnchor{}, LastClick{-100.,-100.};
    double Zoom = 1., ViewWidth = 720., ClickTime = -1., NextRebuild = 0.;
    bool bPlayable = false;
    void TestDrive(bool bStart);

    void Apply(int32 Action, int32 Direction, bool bFine);
    bool TrackDirectory(FString& Directory);
    void Confirm();
    void ResetView();
    void Report(bool bSuccess, const FString& Success = FString());
};
}
