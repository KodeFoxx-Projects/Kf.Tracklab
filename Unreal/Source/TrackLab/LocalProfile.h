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

// Session timing can include the guide. Only complete manual laps reach this table.
struct FDriverBests
{
    void Bind(const FString& DriverDir, const FString& Car, bool bGP, uint64 Layout, bool bTraffic);
    void Interrupt() { Candidate = -1; }
    void Observe(bool bManual, bool bRain, float Film, bool bCrossing, int64 LapMs);
    void Flush();
    int32 TimeMs(bool bRain) const { return Times[bRain]; }
    bool Unsaved(bool bRain) const { return Dirty[bRain]; }

private:
    FString Prefix;
    int32 Times[2]{};
    bool Dirty[2]{};
    int32 Candidate = -1;
};
}
