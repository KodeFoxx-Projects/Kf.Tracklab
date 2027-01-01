#pragma once

#include "CoreMinimal.h"
#include "Async/Future.h"

class FJsonObject;

namespace TrackLab
{
enum class ETrackKerb : uint8 { Auto, None, Left, Right, Both };
inline constexpr const TCHAR* KerbNames[] = {TEXT("auto"),TEXT("none"),TEXT("left"),TEXT("right"),TEXT("both")};

struct FTrackKnot
{
    double X = 0., Y = 0., Radius = 30., Elevation = 0., Banking = 0., Width = 0.;
    // Width zero inherits the layout width. Banking is in degrees.
    int32 SourceIndex = INDEX_NONE;
    ETrackKerb Kerb = ETrackKerb::Auto;
    // A split inherits the old span's finish, never the corner's hardware.
    int32 PavingSourceIndex = INDEX_NONE;
    bool operator==(const FTrackKnot&) const = default;
};

struct FTrackDesign
{
    FString Name;
    double Width = 12.;
    bool bClosed = true;
    TArray<FTrackKnot> Points;
    int32 PitSegment = INDEX_NONE;
    bool bAutoKerbs = true;
    bool operator==(const FTrackDesign& Other) const;
};

// A portable circuit copy, independent of user profiles, autosaves and sessions.
class FTrackDocument
{
public:
    FTrackDocument() { New(); }
    void New(bool bStarterLoop = true);
    const FTrackDesign& Get() const { return Current; }
    const FString& Error() const { return LastError; }
    bool Dirty() const { return !(Current == Baseline); }
    bool CanUndo() const { return !BeforeEdit.IsSet() && !Past.IsEmpty(); }
    bool CanRedo() const { return !BeforeEdit.IsSet() && !Future.IsEmpty(); }
    bool SetPoint(int32 I, FTrackKnot P);
    bool InsertPoint(int32 I, FTrackKnot P);
    bool RemovePoint(int32 I);
    bool SetWidth(double Width);
    bool SetAutoKerbs(bool bEnabled);
    bool SetClosed(bool bClosed);
    bool Rename(const FString& Name);
    void BeginEdit();
    void CommitEdit();
    void CancelEdit();
    bool Undo();
    bool Redo();
    void Cancel();
    bool ListFiles(const FString& Directory, TArray<FString>& Files);
    bool Import(const FString& Path);
    bool ExportNew(const FString& Path);

private:
    FTrackDesign Current, Baseline;
    TOptional<FTrackDesign> BeforeEdit;
    TArray<FTrackDesign> Past, Future;
    TSharedPtr<FJsonObject> Source;
    FString LastError;
    bool Fail(const TCHAR* Reason);
    bool Change(FTrackDesign Next);
    void Remember(FTrackDesign Previous);
};

// The worker owns a fresh document. Only the active workshop can accept it.
class FTrackLoad
{
public:
    enum class EResult { Waiting, Cancelled, Failed, Opened };
    bool StartLarge(const FString& Path, int32 Driver);
    bool IsReady() const { return Pending.IsReady(); }
    EResult Poll(int32 Driver, FTrackDocument& Draft, FString& Error);
    void Cancel() { Pending = {}; }

private:
    int32 Owner = 0;
    TFuture<FTrackDocument> Pending;
};
}
