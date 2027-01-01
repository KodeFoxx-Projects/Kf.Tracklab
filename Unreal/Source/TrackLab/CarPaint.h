#pragma once

#include "CoreMinimal.h"

namespace TrackLab
{
// Entry zero restores authored materials. Entries 1..216 keep the persisted
// Storage/RaceDesigns.cs ID + 1, independent of the vehicle or paint menu row.
struct FCarPaint
{
    const TCHAR* Name;
    const TCHAR* Group;
    uint32 Body, Trim, Accent; // sRGB, 0xRRGGBB
    int32 Scheme, Sponsor;
};
inline constexpr int32 PaintGroupSize = 9;
inline constexpr int32 SponsorCount = 154;
extern const FCarPaint Paints[217];
const TCHAR* SponsorName(int32 Id);

struct FLivery
{
    int32 Choice = 0, Number = -1, Sponsor = -1, Scheme = -1;
    uint32 Body = 0, Trim = 0, Accent = 0;
    bool operator==(const FLivery&) const = default;
};

constexpr int32 PaintMenu = 23;
constexpr int32 CameraMenu = PaintMenu+1;
constexpr int32 FirstPaint = CameraMenu+6;
constexpr int32 ApplyPaint = FirstPaint+UE_ARRAY_COUNT(Paints)+9;
constexpr int32 CancelPaint = ApplyPaint+1;

inline FLinearColor PaintColour(uint32 RGB)
{
    return FLinearColor::FromSRGBColor(FColor(0xff000000u | RGB));
}
}
