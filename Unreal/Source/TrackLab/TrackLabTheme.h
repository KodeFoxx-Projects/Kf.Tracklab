#pragma once
#include "CoreMinimal.h"

namespace TrackLab
{
struct FTheme
{
    const TCHAR* Name;
    FLinearColor Base, Surface, Well, Hover, Divider, Text, Muted, Primary, OnPrimary, Active, Highlight;
};

inline const FTheme& Theme(int32 Index)
{
    const auto C = [](uint32 RGB) { return FLinearColor::FromSRGBColor(FColor(0xff000000u|RGB)); };
    // These are the four player palettes from Editor/Appearance.cs.
    static const FTheme Choices[] = {
        {TEXT("Grand Prix"),C(0x14141e),C(0x1d1d29),C(0x101018),C(0x2d2d3f),C(0x383847),C(0xfafafd),C(0xabaabc),C(0xed1826),C(0xffffff),C(0x49242e),C(0xff5961)},
        {TEXT("Papaya"),C(0x10151c),C(0x19212a),C(0x0b1017),C(0x253442),C(0x354350),C(0xf5f7fb),C(0xa2afbb),C(0xff8900),C(0x151923),C(0x412f1c),C(0xff9e38)},
        {TEXT("Midnight"),C(0x081437),C(0x101f4a),C(0x060f2d),C(0x192e62),C(0x294078),C(0xf7f9ff),C(0xa7b3d9),C(0xffd134),C(0x111c42),C(0x44274a),C(0xff5875)},
        {TEXT("Heritage"),C(0xfffefa),C(0xf0f0ec),C(0xe2e3e3),C(0xe2e3e6),C(0xc9ccd0),C(0x191b20),C(0x535b68),C(0xed2534),C(0xffffff),C(0xffd4d6),C(0xbd1220)},
    };
    return Choices[FMath::Clamp(Index,0,3)];
}
}
