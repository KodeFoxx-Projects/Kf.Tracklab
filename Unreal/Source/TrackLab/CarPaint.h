#pragma once

#include "CoreMinimal.h"

namespace TrackLab
{
// Body and secondary sRGB colours from Storage/RaceDesigns.cs. Original
// restores the authored materials, including their different surface finishes.
struct FCarPaint { const TCHAR* Name; uint32 Body, Trim; };
inline constexpr FCarPaint Paints[] = {
    {TEXT("Original"),  0,        0},
    {TEXT("Suncrest"),  0x185aa7, 0xffe030},
    {TEXT("Vermilion"), 0xce1627, 0xf8f2e6},
    {TEXT("Fern"),      0x00503d, 0xf9dc40},
    {TEXT("Papaya"),    0xff880c, 0x152139},
    {TEXT("Gilt"),      0x101119, 0xdaaf56},
    {TEXT("Nightwave"), 0x672fc1, 0x00f6ff}
};
constexpr int32 PaintMenu = 23;
constexpr int32 FirstPaint = PaintMenu+1;
constexpr int32 ApplyPaint = FirstPaint+UE_ARRAY_COUNT(Paints);
constexpr int32 CancelPaint = ApplyPaint+1;

inline FLinearColor PaintColour(uint32 RGB)
{
    return FLinearColor::FromSRGBColor(FColor(0xff000000u | RGB));
}
}
