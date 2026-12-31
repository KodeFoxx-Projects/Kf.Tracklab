#pragma once

#include "CoreMinimal.h"

class AActor;
class UStaticMeshComponent;

namespace TrackLab
{
enum class ERaceModel;
struct FRaceImpact;

// Rear is the visible, already posed quarter. The caller owns cleanup on reset.
int32 ReleaseRearFragments(UStaticMeshComponent& Rear, ERaceModel Model, const FRaceImpact& Hit,
                           TArray<TObjectPtr<AActor>>& Debris, TSet<FName>& Released);
}
