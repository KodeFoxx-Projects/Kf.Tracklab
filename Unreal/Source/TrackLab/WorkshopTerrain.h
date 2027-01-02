#pragma once
#include "CoreMinimal.h"
#include "GameFramework/Actor.h"
#include "RaceSafety.h"
#include "TrackDocument.h"
#include "WorkshopClock.h"
#include "WorkshopTerrain.generated.h"

class UInstancedStaticMeshComponent;
class UProceduralMeshComponent;

namespace TrackLab
{
namespace WorkshopRoad
{
struct FHandle
{
    int32 Sample = INDEX_NONE, Turn = 0;
};

// Only a compact automatic straight needs a different path in the
// manual picker. The published road and collision mesh stay untouched.
struct FPitAlternative
{
    TArray<FRacePoint> Path;
    TArray<FHandle> Handles;
    FWorkshopPit Automatic;
};
FRacePoint SampleRoad(const TArray<FRacePoint>& Path,bool bClosed,double DistanceM,double OffsetM);

struct FMarker
{
    FRacePoint Road;
    int32 Metres, Side;
};
}
}

// Coordinates below are local metres, even if the actor is moved to another site.
UCLASS()
class AWorkshopTerrain : public AActor
{
    GENERATED_BODY()

public:
    AWorkshopTerrain();
    bool Build(const TrackLab::FTrackDesign& Design);
    void SetDebrisCollision(bool bDriving);
    void PreviewKerbs(const TrackLab::FKerbPaint& Scheme);
    static double MakePath(const TrackLab::FTrackDesign& Design, TArray<TrackLab::FRacePoint>& Out);
    TArray<TrackLab::FRacePoint> Path;
    // Outgoing document knot for each sampled interval, including turn halves.
    TArray<int32> Sections;
    TSet<int32> RunoffSections; // Lower bridge approaches with room outside the paved throat.
    TArray<TrackLab::WorkshopRoad::FHandle> Handles;
    const TrackLab::FRacePoint* Apex(int32 Knot) const
    {
        const int32 At = Handles.IsValidIndex(Knot) ? Handles[Knot].Sample : INDEX_NONE;
        return Path.IsValidIndex(At) ? &Path[At] : nullptr;
    }
    int32 SectionAt(double Station) const;
    float TestWater = 0.f;
    double JointPitchRad = 0.;
    std::array<TrackLab::ERoadFinish,4> Finishes{};
    void SetTestWater(bool bWet);
    void SetTestRain(bool bRain);
    TArray<TrackLab::WorkshopRoad::FMarker> BrakeBoards;
    TrackLab::FWorkshopClock TestClock;
    // Open drafts have no approach before the start stripe. Keep the whole
    // chassis on the ribbon and hold it on a grade until a driving request.
    struct FTestLaunch
    {
        bool bHolding = false;

        double Begin(bool bClosed, double Stripe, double Length, double HalfLength)
        {
            bHolding = !bClosed;
            return bClosed ? Stripe : FMath::Min(Length*.5,HalfLength+.5);
        }

        bool Released(const TrackLab::FRaceInput& Input)
        {
            if (Input.Throttle>0.) bHolding = false; // includes reverse torque
            return !bHolding;
        }
    };
    FTestLaunch Launch;
    void FollowDeck(double Station); // Negative clears the test-drive hint before editor picking.
    TrackLab::FRacePoint LaunchPoint(double HalfLength)
    {
        auto Start=Sample(Launch.Begin(Cached.bClosed,StartDistanceM,LengthM(),HalfLength));
        FollowDeck(Start.DistanceM);
        return Start;
    }
    TrackLab::FWorkshopPit Pit;
    TOptional<TrackLab::FRaceBarrier> PitWall;
    const std::vector<TrackLab::FRaceBarrier>& BendWalls() const { return Safety.Walls; }
    TrackLab::FRaceWalls NearbyBarriers(const TrackLab::FRaceDynamics& Car);
    const TCHAR* PitWarning = nullptr;
    TSharedPtr<TrackLab::WorkshopRoad::FPitAlternative> AlternatePit() const;
    const TCHAR* PreviewPit(const TrackLab::FTrackDesign& Draft,TrackLab::FWorkshopPit& Preview,
                            const TrackLab::WorkshopRoad::FPitAlternative* Other=nullptr) const;
    bool bGridPlaced = false;
    double StartDistanceM = 0.;
    // World positions in cm, from the player camera to the centre of the car.
    void UpdateGantryView(const FVector& Eye, const FVector& Focus);
    void RestoreGantry();
    double LengthM() const { return Path.IsEmpty() ? 0. : Path.Last().DistanceM; }
    TrackLab::FRacePoint Sample(double DistanceM, double OffsetM = 0.) const;
    // Local metres. Z includes the raised kerb at this exact contact patch.
    TrackLab::FRacePoint Project(double X, double Y, TrackLab::FRaceWheel* Wheel = nullptr) const;
    TrackLab::FRacePoint ApplySurface(TrackLab::FRaceDynamics& Car,double Dt=0.);
    double GroundZMetres(double X, double Y) const;
    double PaintedHalf(const TrackLab::FRacePoint& P) const;

private:
    bool bBankedMonza = false;
    UPROPERTY() TObjectPtr<UProceduralMeshComponent> Surface;
    UPROPERTY() TObjectPtr<UInstancedStaticMeshComponent> Trees;
    UPROPERTY() TObjectPtr<UInstancedStaticMeshComponent> Rocks;
    UPROPERTY() TObjectPtr<UInstancedStaticMeshComponent> Crowns[3];
    int32 SpanAt(double Station) const;
    TArray<int8> Decks;
    int8 DrivingDeck = 0;
    TrackLab::FRaceSafety Safety, Supports;
    TArray<uint8> Approaches;
    TArray<TrackLab::FRaceBarrier> Candidates;
    TArray<TrackLab::ETrackBarrier> Shields;
    TrackLab::FTrackDesign Cached;
    TOptional<TrackLab::FRacePoint> Gantry;
    bool bGantryHidden = false;
    TrackLab::FWorkshopPit AutomaticPit;
    double X0 = 0., Y0 = 0., Cell = 0.;
    TArray<double> Land, Base;
    TArray<FColor> Turf;
    TArray<int32> TreeIds;
    // First vertex in each ribbon material at a given path sample.
    struct FRow { int32 First[6]; };
    TArray<FRow> Rows;
    bool bPlayable = false;
    void BuildHills(const TArray<FVector2D>& Beds);
    void BuildRibbon(const TArray<FVector2D>& Beds);
};
