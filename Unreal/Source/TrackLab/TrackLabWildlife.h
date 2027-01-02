#pragma once

#include "CoreMinimal.h"
#include "GameFramework/Actor.h"
#include "RaceRoute.h"
#include "TrackLabWildlife.generated.h"

class ATrackLabCircuit;
class UStaticMeshComponent;

// Rare trackside encounters. The drive owns time, including pause and intro.
UCLASS()
class ATrackLabWildlife : public AActor
{
    GENERATED_BODY()

public:
    ATrackLabWildlife();
    bool Start(const TrackLab::FRaceRoute& Route, ATrackLabCircuit* Venue);
    void Advance(const TrackLab::FRaceDynamics& Car, double DeltaSeconds);
    FVector ViewTarget() const;

private:
    struct FAnimal
    {
        UStaticMeshComponent* Body = nullptr;
        UStaticMeshComponent* Folded = nullptr;
        UStaticMeshComponent* Wings[2]{};
        UStaticMeshComponent* Hands[2]{};
        UStaticMeshComponent* Head = nullptr;
        UStaticMeshComponent* Tail = nullptr;
        UStaticMeshComponent* Legs[4]{};
        FVector StartM, Escape;
        double Phase = 0., Rate = 1., Delay = 0., Look = 0.;
        bool bAirborne = false, bGone = false;
    };

    UPROPERTY() TArray<TObjectPtr<UStaticMeshComponent>> Pieces;
    TArray<FAnimal> Group;
    TWeakObjectPtr<ATrackLabCircuit> Ground;
    double Clock = 0., FleeAt = -1.;
    bool bBeaver = false, bForced = false;
    bool CreateAnimal(FAnimal& Animal);
    void Pose(FAnimal& Animal, double Age);
    void ClearGroup();
};
