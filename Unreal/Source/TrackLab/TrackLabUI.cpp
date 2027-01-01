#include "TrackLabGameMode.h"
#include "CanvasItem.h"
#include "Engine/Canvas.h"
#include "Engine/Engine.h"
#include "Styling/CoreStyle.h"
#include "Fonts/CompositeFont.h"
#include "Misc/Paths.h"
#include "HAL/FileManager.h"

static TSharedPtr<const FCompositeFont> DrivingTypeface()
{
    const FString Root = FPaths::ProjectContentDir() / TEXT("Fonts");
    const FString File = TEXT("BarlowCondensed-SemiBoldItalic.ttf");
    FString Path = Root / File;
#if WITH_EDITOR
    Path = FPaths::ProjectDir() / TEXT("../Assets") / File;
#endif
    if (!IFileManager::Get().FileExists(*Path)) return nullptr;
    return MakeShared<FStandaloneCompositeFont>(NAME_None,Path,EFontHinting::Default,EFontLoadingPolicy::LazyLoad);
}

// Request glyphs at output resolution so 960-wide windows and high DPI screens
// both use the font rasterizer at their actual size.
void ATrackLabHUD::Type(const FString& Text,float X,float Mid,float Height,FLinearColor Color,
                       float Limit,float Align,bool bBold,bool bRace)
{
    if (!Canvas || Text.IsEmpty() || Limit<=0.f) return;
    const FName Weight(bBold ? TEXT("Bold") : TEXT("Regular"));
    float Points = FMath::Max(8.f,FMath::RoundToFloat(Height*.66f));
    struct FLabel : FCanvasTextItem
    {
        using FCanvasTextItem::FCanvasTextItem;
        using FCanvasTextItem::GetTextSize;
    };
    // Canvas checks UFont's cache and blend mode even with a Slate typeface.
    const UFont* Face = UEngine::GetMediumFont();
    if (!Face) return;
    FLabel Item(FVector2D::ZeroVector,FText::FromString(Text),Face,Color);
    Item.SlateFontInfo = FCoreStyle::GetDefaultFontStyle(Weight,Points);
    if (bRace)
    {
        static const TSharedPtr<const FCompositeFont> RaceFont=DrivingTypeface();
        if (RaceFont) Item.SlateFontInfo = FSlateFontInfo(RaceFont,Points);
    }
    FVector2D Size = Item.GetTextSize(1.f);
    if (Size.X>Limit)
    {
        Points = FMath::Max(7.f,FMath::FloorToFloat(float(Points*Limit/Size.X)));
        Item.SlateFontInfo.GetValue().Size = Points;
        Size = Item.GetTextSize(1.f);
    }
    Item.Position = {FMath::RoundToDouble(X-Size.X*Align),FMath::RoundToDouble(Mid-Size.Y*.5)};
    Canvas->DrawItem(Item);
}

void ATrackLabHUD::RoundPanel(float X,float Y,float W,float H,float Radius,FLinearColor Color)
{
    const int32 L = FMath::RoundToInt(X), T = FMath::RoundToInt(Y);
    const int32 Width = FMath::RoundToInt(X+W)-L, Height = FMath::RoundToInt(Y+H)-T;
    const int32 R = FMath::Clamp(FMath::RoundToInt(Radius),0,FMath::Max(0,FMath::Min(Width,Height)/2));
    if (Height>2*R) DrawRect(Color,L,T+R,Width,Height-2*R);
    for (int32 J=0; J<R; ++J)
    {
        const float Skip = R-FMath::Sqrt(float(R*R)-FMath::Square(R-J-.5f));
        const int32 Inset = FMath::CeilToInt(Skip);
        FLinearColor Edge = Color;
        Edge.A *= Inset-Skip;
        for (int32 Row : {T+J,T+Height-1-J})
        {
            DrawRect(Color,L+Inset,Row,Width-2*Inset,1);
            DrawRect(Edge,L+Inset-1,Row,1,1);
            DrawRect(Edge,L+Width-Inset,Row,1,1);
        }
    }
}
