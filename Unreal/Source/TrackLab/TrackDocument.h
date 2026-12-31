#pragma once

#include "CoreMinimal.h"

class FJsonObject;

namespace TrackLab
{
struct FTrackKnot
{
    double X = 0., Y = 0., Radius = 30., Elevation = 0., Banking = 0., Width = 0.;
    // Width zero inherits the layout width. Banking is in degrees.
    int32 SourceIndex = INDEX_NONE;
    bool operator==(const FTrackKnot&) const = default;
};

struct FTrackDesign
{
    FString Name;
    double Width = 12.;
    bool bClosed = true;
    TArray<FTrackKnot> Points;
    int32 PitSegment = INDEX_NONE;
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
    bool SetClosed(bool bClosed);
    bool Rename(const FString& Name);
    void BeginEdit();
    void CommitEdit();
    void CancelEdit();
    bool Undo();
    bool Redo();
    void Cancel();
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
}
