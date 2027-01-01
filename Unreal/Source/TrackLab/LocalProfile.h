#pragma once

#include "CoreMinimal.h"

namespace TrackLab
{
constexpr int32 ProfileCount = 8;
constexpr int32 ProfileNameLimit = 16;
int32 ActiveProfile();
FString ProfileDir();
FString ProfileSettings();
FString ProfileLocation();
FString ProfileLabel(int32 Slot);
bool RenameProfile(int32 Slot, const FString& Name);
bool SwitchProfile(int32 Slot);
}
