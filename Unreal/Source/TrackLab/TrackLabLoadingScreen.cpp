#include "TrackLabLoadingScreen.h"

#if PLATFORM_WINDOWS && !UE_SERVER
#include "TrackLabTheme.h"
#include "Brushes/SlateColorBrush.h"
#include "Framework/Application/SlateApplication.h"
#include "HAL/PlatformTime.h"
#include "Misc/App.h"
#include "Misc/CommandLine.h"
#include "Misc/Parse.h"
#include "MoviePlayer.h"
#include "Rendering/DrawElements.h"
#include "Styling/CoreStyle.h"
#include "Widgets/SLeafWidget.h"

namespace TrackLab
{
// MoviePlayer paints on its loading thread. Build the artwork and fonts
// once on the game thread. No world, texture loads or game ticks are needed.
class SStartupGT final : public SLeafWidget
{
public:
    SLATE_BEGIN_ARGS(SStartupGT) {}
    SLATE_END_ARGS()

    void Construct(const FArguments&)
    {
        ForceVolatile(true);
        const FTheme& Palette = Theme(0);
        const FLinearColor Steel(.22f,.30f,.44f);
        const FLinearColor Edge(.62f,.76f,.96f);
        auto Stroke = [this](const FLinearColor& Tint, float Weight, TArray<FVector2f> Points)
        {
            Ink.Add(FStroke{Tint,Weight,MoveTemp(Points)});
        };
        // Cubic splines along the wing, roof and long descending bonnet.
        auto Curve = [](FVector2f A, FVector2f B, FVector2f C, FVector2f D)
        {
            TArray<FVector2f> Points;
            Points.Reserve(25);
            for (int32 I=0; I<=24; ++I)
            {
                const float T = I/24.f, U = 1.f-T;
                Points.Add(A*(U*U*U)+B*(3*U*U*T)+C*(3*U*T*T)+D*(T*T*T));
            }
            return Points;
        };
        Stroke(Steel,1,{{98,370},{861,370}});
        Stroke(Edge,3,{{110,195},{202,205},{198,210},{110,207},{110,195}});
        Stroke(Steel,3,{{154,210},{180,239}});
        Stroke(Edge,2,Curve({127,251},{271,234},{323,173},{438,174}));
        Stroke(Edge,2,Curve({438,174},{501,174},{559,217},{603,229}));
        Stroke(Edge,2,Curve({603,229},{750,231},{782,247},{830,289}));
        Stroke(Steel,2,{{831,290},{816,318},{843,340},{766,346}});
        Stroke(Steel,2,{{126,257},{143,280},{128,305},{146,332},{199,345}});
        Stroke(Steel,2,Curve({253,239},{388,222},{437,248},{576,231}));
        Stroke(Steel,2,Curve({457,187},{499,190},{540,218},{576,231}));
        Stroke(Steel,2,{{373,195},{346,230},{358,272},{368,312},{556,310},{584,249}});
        Stroke(Steel,2,Curve({364,283},{438,279},{529,293},{610,246}));
        Stroke(Edge,2,{{345,345},{619,345},{592,337},{385,337}});
        Stroke(Palette.Primary,5,{{133,262},{183,259},{206,260}});
        Stroke(Palette.Text,4,{{758,258},{795,269},{817,283}});
        Stroke(Steel,2,{{770,297},{807,300},{799,315},{777,320}});
        for (const float X : {272.f,692.f})
        {
            const FVector2f Hub(X,309);
            for (const float Radius : {69.f,59.f,43.f,9.f})
            {
                TArray<FVector2f> Ring;
                const bool bArch = Radius>60.f;
                const int32 Count = bArch ? 32 : 64;
                for (int32 I=0; I<=Count; ++I)
                {
                    const float Angle = PI*I/32.f;
                    Ring.Add(Hub+FVector2f(FMath::Cos(Angle),-FMath::Sin(Angle))*Radius);
                }
                Stroke(Radius==43.f ? Edge : Steel,Radius==9.f ? 4.f : 2.f,MoveTemp(Ring));
            }
            for (int32 I=0; I<5; ++I)
            {
                const float A = I*2.f*PI/5.f;
                const FVector2f Axis(FMath::Sin(A),-FMath::Cos(A));
                const FVector2f Fork(-Axis.Y,Axis.X);
                Stroke(Steel,1.5f,{Hub+Axis*40.f-Fork*12.f,Hub+Axis*9.f,Hub+Axis*40.f+Fork*12.f});
            }
        }
        for (const float X : {110.f,127.f,144.f})
            Stroke(Palette.Primary,10,{{X,123},{X+17,86}});
    }

    virtual FVector2D ComputeDesiredSize(float) const override { return FVector2D(960,540); }

    virtual int32 OnPaint(const FPaintArgs&, const FGeometry& Area, const FSlateRect&,
                          FSlateWindowElementList& Draw, int32 Layer, const FWidgetStyle&, bool) const override
    {
        const FVector2f Size(Area.GetLocalSize());
        const float Zoom = FMath::Min(Size.X/960.f,Size.Y/540.f);
        if (Zoom<=0) return Layer;
        const FVector2f Centre = (Size-FVector2f(960,540)*Zoom)*.5f;
        const auto Frame = [&](float X,float Y)
        {
            return Area.ToPaintGeometry(FVector2f(960,540),
                FSlateLayoutTransform(Zoom,Centre+FVector2f(X,Y)*Zoom));
        };
        const FLinearColor White = FLinearColor::White;
        const FTheme& Palette = Theme(0);
        constexpr auto Effect = ESlateDrawEffect::None;
        FSlateDrawElement::MakeBox(Draw,Layer,Area.ToPaintGeometry(),&Background,Effect,Palette.Well);
        const FPaintGeometry Art = Frame(0,0);
        for (const FStroke& Line : Ink)
            FSlateDrawElement::MakeLines(Draw,Layer+1,Art,Line.Points,Effect,Line.Tint,true,Line.Weight);
        FSlateDrawElement::MakeText(Draw,Layer+2,Frame(173,68),Title,Wordmark,Effect,White);
        FSlateDrawElement::MakeText(Draw,Layer+2,Frame(110,422),Caption,Label,Effect,Palette.Muted);

        // A travelling highlight indicates activity without inventing a percentage.
        const float Phase = float(FMath::Fmod(FPlatformTime::Seconds()-Start,2.4)/2.4);
        const float Head = 320.f+Phase*620.f;
        const float End = FMath::Min(Head,844.f);
        const float Tail = FMath::Max(320.f,Head-96.f);
        FSlateDrawElement::MakeLines(Draw,Layer+1,Art,TArray<FVector2f>{{320,439},{844,439}},
                                    Effect,Palette.Divider,true,2.f);
        if (End>Tail)
            FSlateDrawElement::MakeLines(Draw,Layer+2,Art,TArray<FVector2f>{{Tail,439},{End,439}},
                                        Effect,Palette.Primary,true,4.f);
        return Layer+2;
    }

private:
    struct FStroke { FLinearColor Tint; float Weight; TArray<FVector2f> Points; };
    TArray<FStroke> Ink;
    const FSlateColorBrush Background{FLinearColor::White};
    const FString Title = TEXT("TRACKLAB");
    const FString Caption = TEXT("Loading circuit");
    const FSlateFontInfo Wordmark = FCoreStyle::GetDefaultFontStyle(TEXT("BlackItalic"),43);
    const FSlateFontInfo Label = FCoreStyle::GetDefaultFontStyle(TEXT("Regular"),17);
    const double Start = FPlatformTime::Seconds();
};

void ShowStartupScreen()
{
    if (!FPlatformProperties::RequiresCookedData() || GIsEditor || IsRunningCommandlet() ||
        IsRunningDedicatedServer() || FApp::IsUnattended() || !FApp::CanEverRender() ||
        !FSlateApplication::IsInitialized() || !IsMoviePlayerEnabled()) return;

    for (const TCHAR* Flag : {TEXT("NoLoadingScreen"), TEXT("NullRHI"), TEXT("RenderOffScreen"),
         TEXT("Benchmark"), TEXT("TrackLabBenchmark"), TEXT("TrackLabTrace"), TEXT("TrackLabShots"),
         TEXT("TrackLabMovie"), TEXT("TrackLabPreviewCheck"), TEXT("TrackLabUITest")})
        if (FParse::Param(FCommandLine::Get(),Flag)) return;

    IGameMoviePlayer* Player = GetMoviePlayer();
    if (!Player || !Player->IsInitialized() || Player->IsMovieCurrentlyPlaying() ||
        Player->LoadingScreenIsPrepared()) return;

    // At Default phase the engine has already attempted startup playback.
    // Start once here. LaunchEngineLoop completes it after GEngine->Start().
    FLoadingScreenAttributes Screen;
    // SNew embeds the absolute compiler path in the Windows Shipping binary.
    // Keep Slate's normal construction and give diagnostics a portable filename.
    Screen.WidgetLoadingScreen = (MakeTDecl<SStartupGT>("SStartupGT", "TrackLabLoadingScreen.cpp",
        __LINE__, RequiredArgs::MakeRequiredArgs()) <<= SStartupGT::FArguments());
    Screen.MinimumLoadingScreenDisplayTime = -1.f;
    Screen.bAutoCompleteWhenLoadingCompletes = true;
    Player->SetupLoadingScreen(Screen);
    if (!Player->PlayMovie())
        Player->SetupLoadingScreen(FLoadingScreenAttributes());
}
}
#endif
