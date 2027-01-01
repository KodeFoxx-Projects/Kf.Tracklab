#pragma once

#include "CoreMinimal.h"

namespace TrackLab
{
constexpr int32 ProfileCount = 8;
int32 ActiveProfile();
FString ProfileDir();
FString ProfileSettings();
FString ProfileLocation();
FString ProfileLabel(int32 Slot);
bool SwitchProfile(int32 Slot);
}
