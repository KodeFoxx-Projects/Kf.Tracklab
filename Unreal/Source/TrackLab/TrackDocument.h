#pragma once

#include "CoreMinimal.h"
#include "Async/Future.h"
#include "WorkshopPaving.h"
#include "WorkshopWater.h"
#include "WorkshopPit.h"

class FJsonObject;

namespace TrackLab
{
enum class ETrackBarrier : uint8 { Open, Concrete, SteelRail, Belted, Modular, SteelFoam, PitEnd, Auto };
enum class ETrackRunoff : uint8 { Auto, Paved, Gravel };
enum class ETrackKerb : uint8 { Auto, None, Left, Right, Both };
inline constexpr const TCHAR* KerbNames[] = {TEXT("auto"),TEXT("none"),TEXT("left"),TEXT("right"),TEXT("both")};

enum class EKerbPattern : uint8 { Classic, Tricolour, Grouped };
enum class EKerbMark : uint8 { Slashes, Chevron, Diamond, Bolt, Chequer, Ring };

struct FKerbPaint
{
    uint32 Stripe=0xf03029, Band=0xfcf7eb, Accent=0xffd833;
    EKerbPattern Pattern=EKerbPattern::Classic;
    EKerbMark Mark=EKerbMark::Slashes;
    bool bEmblem=false, bDaytona=false;
    bool VenuePaint() const
    {
        return bDaytona && Pattern==EKerbPattern::Classic && !bEmblem &&
            ((Stripe==0x1363ba && Band==0xffce22) || (Stripe==0xffce22 && Band==0xfcf7eb));
    }
    bool operator==(const FKerbPaint&) const = default;
};

struct FTrackKnot
{
    double X = 0., Y = 0., Radius = 30., Elevation = 0., Banking = 0., Width = 0.;
    // Width zero inherits the layout width. Banking is in degrees.
    int32 SourceIndex = INDEX_NONE;
    ETrackKerb Kerb = ETrackKerb::Auto;
    // A split inherits the old span's finish, never the corner's hardware.
    ERoadFinish Paving = ERoadFinish::Auto, VenuePaving = ERoadFinish::Auto;
    ERoadStrip Strip = ERoadStrip::Full;
    ETrackRunoff Runoff = ETrackRunoff::Auto;
    // Independent protection choices for this knot's outgoing section.
    ETrackBarrier LeftBarrier=ETrackBarrier::Auto, RightBarrier=ETrackBarrier::Auto;
    bool operator==(const FTrackKnot&) const = default;
};

struct FTrackDesign
{
    FString Name;
    double Width = 12.;
    bool bClosed = true;
    TArray<FTrackKnot> Points;
    TArray<WorkshopWater::FBasin> Basins;
    TArray<WorkshopWater::FRiverKnot> Rivers;
    int32 PitSegment = INDEX_NONE, PitSide = 1;
    TOptional<FPitAnchors> Pit;
    TOptional<double> StartDistance; // metres from the first fitted apex, independent of pit placement
    bool bAutoKerbs = true;
    FKerbPaint KerbPaint;
    bool bSpeedway = false;
    double TerrainBase(double East, double South) const;
    ERoadFinish Paving = ERoadFinish::Auto, VenuePaving = ERoadFinish::Auto;
    uint8 PatchSeed = 0, DressingSeed = 0, Venue = 10, LandSeed = 0;
    int32 Dressing() const { return LandSeed+17*Venue+DressingSeed; }
    ERoadFinish Base(int32 I,double South,double BankDegrees) const
    {
        return Paving!=ERoadFinish::Auto ? Paving :
            TrackLab::Paving::Base(Venue,VenuePaving,Points[I].VenuePaving,I,South,BankDegrees);
    }
    ERoadFinish Finish(int32 I,double South,double BankDegrees,double Station,double U) const
    {
        return TrackLab::Paving::At(Base(I,South,BankDegrees),Points[I].Paving,Points[I].Strip,
                                    Station,U,PatchSeed+256*Venue);
    }
    bool operator==(const FTrackDesign& Other) const;
};

namespace WorkshopRoad { const TCHAR* ValidateSpeedway(const FTrackDesign& Design); }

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
    bool SetBarriers(const FTrackDesign& Draft);
    bool SetKerbPaint(FKerbPaint Paint);
    bool SetPaving(const FTrackDesign& Draft);
    bool SetAutoKerbs(bool bEnabled);
    bool SetPit(int32 Side, TOptional<FPitAnchors> Anchors, double LengthM);
    bool SetClosed(bool bClosed);
    bool SetTimingLine(TOptional<double> Station,double LengthM);
    bool Rename(const FString& Name);
    void BeginEdit();
    bool CommitEdit(); // True when the drag added one history entry.
    void CancelEdit();
    bool Undo();
    bool Redo();
    void Cancel();
    bool ListFiles(const FString& Directory, TArray<FString>& Files);
    bool Import(const FString& Path);
    static bool HasStock(const TCHAR* RouteId);
    bool OpenStock(const TCHAR* RouteId);
    bool ExportNew(const FString& Path);

private:
    FTrackDesign Current, Baseline;
    TOptional<FTrackDesign> BeforeEdit;
    TArray<FTrackDesign> Past, Future;
    TSharedPtr<FJsonObject> Source;
    FString LastError;
    bool Fail(const TCHAR* Reason);
    bool Adopt(const FString& Text, FStringView StockId = {});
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
