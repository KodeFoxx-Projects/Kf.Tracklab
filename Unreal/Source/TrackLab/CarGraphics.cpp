#include "TrackLabDrive.h"
#include "CarPaint.h"
#include "CanvasItem.h"
#include "CanvasTypes.h"
#include "Components/DecalComponent.h"
#include "Components/StaticMeshComponent.h"
#include "Engine/Engine.h"
#include "Engine/StaticMesh.h"
#include "Engine/TextureRenderTarget2D.h"
#include "Engine/World.h"
#include "Materials/MaterialInstanceDynamic.h"
#include "Styling/CoreStyle.h"
#include "UObject/SoftObjectPath.h"

namespace TrackLab::Graphics
{
constexpr const TCHAR* WrapPath = TEXT("/Game/Inspection/Effects/Livery.Livery");
constexpr const TCHAR* PlatePath = TEXT("/Game/Inspection/Effects/RacePlate.RacePlate");

static UMaterialInterface* SelectedMaterial(TObjectPtr<UMaterialInterface>& Cached, const TCHAR* Path)
{
    if (!Cached) Cached = LoadObject<UMaterialInterface>(nullptr,Path,nullptr,LOAD_Quiet|LOAD_NoWarn);
#if WITH_EDITOR
    // A cold DDC can still be building the selected shader when the player
    // opens Paint. Resolve just this material before replacing the stock finish.
    if (Cached) Cached->EnsureIsComplete();
#endif
    return Cached.Get();
}

// Body-space centimetres, measured at the authored side film or intake.
// The projection box must stop before it reaches the opposite door or road.
struct FMount
{
    double X,Y,Z,Width,Height,Depth;
};

static FMount PlateMount(const FString& Car)
{
    if (Car==TEXT("GT"))       return {14,87,49,49,39,10};
    if (Car==TEXT("FunCup"))   return {21,66,53,45,45,7};
    if (Car==TEXT("Clio"))     return {13.8,87,51.5,52,46,12};
    if (Car==TEXT("M2"))       return {13.8,90,51.5,52,46,12};
    if (Car==TEXT("Apex"))     return {3.7,102,107.3,71,59,8};
    if (Car==TEXT("Volante"))  return {-1,91,55.3,46,46,7};
    if (Car==TEXT("Mirage"))   return {-10.7,97,28.2,68,26,7};
    if (Car==TEXT("Vela"))     return {-2,76,46,51,18,14};
    if (Car==TEXT("Montier"))  return {1.3,39,43.4,55,33,7};
    if (Car==TEXT("Aster"))    return {-68.6,86,30.4,30,20,7};
    if (Car==TEXT("Ironvale")) return {31.5,100,130,53,53,8};
    if (Car==TEXT("Boreal"))   return {75.8,117,81.4,71,55,7};
    if (Car==TEXT("Kessel"))   return {13.4,117,67.4,79,71,8};
    if (Car==TEXT("Ridgeback"))return {0,111,200,116,49,9};
    // The nine exhibition trucks use the same vertical door badge.
    return {50.5,112,204.3,26,36,7};
}

// Draw once per changed inscription. Both sides share the same small target.
// Use the HUD typeface, including accents in sponsor names, without logos.
static UTextureRenderTarget2D* RaceInk(UWorld* World, const FLivery& Design, double Aspect)
{
    const UFont* Face = UEngine::GetMediumFont();
    if (!Face || !World || !FApp::CanEverRender()) return nullptr;
    auto* Ink = NewObject<UTextureRenderTarget2D>();
    const FLinearColor Black = PaintColour(0x101822), Ivory = PaintColour(0xf8f8ef);
    Ink->ClearColor = Black;
    Ink->InitCustomFormat(512,512,PF_B8G8R8A8,false);
    Ink->UpdateResourceImmediate(true);
    FCanvas Surface(Ink->GameThread_GetRenderTargetResource(),nullptr,World,World->GetFeatureLevel());
    auto Text = [&](const FString& Copy, double Mid, float Points, FLinearColor Colour)
    {
        struct FLabel : FCanvasTextItem
        {
            using FCanvasTextItem::FCanvasTextItem;
            using FCanvasTextItem::GetTextSize;
        };
        FLabel Item(FVector2D::ZeroVector,FText::FromString(Copy),Face,Colour);
        const FName Weight(TEXT("BlackItalic"));
        Item.SlateFontInfo = FCoreStyle::GetDefaultFontStyle(Weight,Points);
        FVector2D Size = Item.GetTextSize(1.f);
        // The narrow monster plate and broad prototype sidepod use the
        // same artwork. Keep the letterforms proportional on both.
        const double Width = 462.*Aspect;
        if (Size.X>Width)
        {
            Item.SlateFontInfo = FCoreStyle::GetDefaultFontStyle(Weight,FMath::FloorToFloat(float(Points*Width/Size.X)));
            Size = Item.GetTextSize(1.f);
        }
        Item.Scale.X = 1./Aspect;
        Item.Position = FVector2D(256.-Size.X*.5/Aspect,Mid-Size.Y*.5);
        Surface.DrawItem(Item);
    };
    auto Tile = [&](double Y,double H,FLinearColor Colour)
    {
        FCanvasTileItem Rect(FVector2D(7.,Y),FVector2D(498.,H),Colour);
        Rect.BlendMode = SE_BLEND_Opaque;
        Surface.DrawItem(Rect);
    };
    if (Design.Number>=0)
    {
        Tile(101,404,Ivory);
        Tile(92,9,Design.Choice ? PaintColour(Design.Accent) : PaintColour(0x20cad8));
        Text(Design.Sponsor<0 ? TEXT("TRACKLAB") : SponsorName(Design.Sponsor),48,46,Ivory);
        Text(FString::FromInt(Design.Number),298,267,Black);
    }
    else
    {
        Tile(91,330,Ivory);
        Text(SponsorName(Design.Sponsor),256,92,Black);
    }
    Surface.Flush_GameThread();
    return Ink;
}
}

void ATrackLabDrive::RestoreGraphics()
{
    // SetPaint validates the original import before editing either colour channel.
    // Only undo overrides created by this car's presentation.
    for (auto& Pair : Visuals)
    {
        if (!Pair.Key.ToString().Contains(TEXT("Body"))) continue;
        auto* Mesh = Pair.Value.Mesh;
        for (int32 I=0; I<Mesh->GetNumMaterials(); ++I)
        {
            auto* Active = Cast<UMaterialInstanceDynamic>(Mesh->GetMaterial(I));
            if (Active && Active->GetOuter()==this && Active->Parent && Active->Parent->GetFName()==TEXT("Livery"))
                Mesh->SetMaterial(I,Mesh->GetStaticMesh()->GetMaterial(I));
        }
    }
}

void ATrackLabDrive::RefreshGraphics(const TrackLab::FLivery& Design)
{
    if (!FApp::CanEverRender()) return;
    // Initial SetPaint runs before bPaintAvailable is set. Ask for the two
    // small shared assets while the showroom loads, even on an original car.
    if (!bPaintAvailable)
    {
        auto Warm = [this](const TCHAR* Path, TObjectPtr<UMaterialInterface> ATrackLabDrive::* Slot)
        {
            if (this->*Slot) return;
            FSoftObjectPath(Path).LoadAsync(FLoadSoftObjectPathAsyncDelegate::CreateWeakLambda(
                this,[this,Slot](const FSoftObjectPath&, UObject* Asset)
                {
                    if (auto* Material = Cast<UMaterialInterface>(Asset)) this->*Slot = Material;
                }));
        };
        Warm(TrackLab::Graphics::WrapPath,&ATrackLabDrive::PatternMaterial);
        Warm(TrackLab::Graphics::PlatePath,&ATrackLabDrive::PlateMaterial);
    }
    const bool bBadge = Design.Number>=0 || Design.Sponsor>=0;
    const bool bReuse = bBadge && RacePlates[0].IsValid() && RacePlates[1].IsValid() &&
        DraftPaint.Number==Design.Number && DraftPaint.Sponsor==Design.Sponsor &&
        DraftPaint.Accent==Design.Accent && bool(DraftPaint.Choice)==bool(Design.Choice);
    if (!bReuse)
    {
        for (auto& Plate : RacePlates)
        {
            if (Plate.IsValid()) Plate->DestroyComponent();
            Plate.Reset();
        }
    }
    if (bBadge && !bReuse)
    {
        auto* Parent = TrackLab::Graphics::SelectedMaterial(PlateMaterial,TrackLab::Graphics::PlatePath);
        if (Parent)
        {
            const auto Mount = TrackLab::Graphics::PlateMount(CarId);
            if (auto* Ink = TrackLab::Graphics::RaceInk(GetWorld(),Design,Mount.Width/Mount.Height))
            {
                auto* Vinyl = UMaterialInstanceDynamic::Create(Parent,this);
                Vinyl->SetTextureParameterValue(TEXT("RaceInk"),Ink);
                for (auto& Plate : RacePlates)
                {
                    auto* Component = NewObject<UDecalComponent>(this);
                    Component->SetMobility(EComponentMobility::Movable);
                    Component->DecalSize = FVector(Mount.Depth,Mount.Height*.5,Mount.Width*.5);
                    Component->SetDecalMaterial(Vinyl);
                    Component->SetFadeScreenSize(.001f);
                    Component->SetSortOrder(3);
                    Component->SetupAttachment(GetRootComponent());
                    Component->RegisterComponent();
                    Plate = Component;
                }
            }
        }
    }
    // All twelve body alternatives share the same origin. Keep the clean
    // envelope through every damage pose, so graphics meet at panel seams.
    FBox Envelope(ForceInit);
    TArray<UStaticMeshComponent*,TInlineAllocator<12>> Bodies;
    bool bPlaceNow = !bReuse && RacePlates[0].IsValid();
    for (auto& Pair : Visuals)
    {
        const FString Key = Pair.Key.ToString();
        if (!Key.Contains(TEXT("Body"))) continue;
        auto* Mesh = Pair.Value.Mesh;
        Mesh->SetReceivesDecals(RacePlates[0].IsValid());
        // The garage pauses vehicle ticks. Preview a new number immediately.
        if (bPlaceNow && Mesh->IsVisible())
        {
            PositionGraphics(FTransform(Mesh->GetComponentQuat(),Mesh->GetComponentLocation()));
            bPlaceNow = false;
        }
        Bodies.Add(Mesh);
        if (Key.StartsWith(TEXT("Body"))) Envelope += Mesh->GetStaticMesh()->GetBoundingBox();
    }
    if (!Design.Choice || Design.Scheme<0 || !Envelope.IsValid) return;
    auto* Parent = TrackLab::Graphics::SelectedMaterial(PatternMaterial,TrackLab::Graphics::WrapPath);
    if (!Parent) return;
    auto* Wrap = UMaterialInstanceDynamic::Create(Parent,this);
    Wrap->SetVectorParameterValue(TEXT("Coat"),TrackLab::PaintColour(Design.Body));
    Wrap->SetVectorParameterValue(TEXT("Stripe"),TrackLab::PaintColour(Design.Trim));
    Wrap->SetVectorParameterValue(TEXT("Accent"),TrackLab::PaintColour(Design.Accent));
    const FVector Span = Envelope.Min.GetAbs().ComponentMax(Envelope.Max.GetAbs()).ComponentMax(FVector::OneVector);
    Wrap->SetVectorParameterValue(TEXT("Scale"),FLinearColor(1./Span.X,1./Span.Y,1./Span.Z,1.));
    Wrap->SetScalarParameterValue(TEXT("Scheme"),float(Design.Scheme));
    for (auto* Mesh : Bodies)
        for (int32 I=0; I<Mesh->GetNumMaterials(); ++I)
        {
            auto* Active = Cast<UMaterialInstanceDynamic>(Mesh->GetMaterial(I));
            if (!Active || Active->GetOuter()!=this || !Active->Parent) continue;
            const FName Channel = Active->Parent->GetFName();
            if (Channel==TEXT("Body_paint") || Channel==TEXT("TrackLab_Midnight_indigo_pearl"))
                Mesh->SetMaterial(I,Wrap);
        }
}

void ATrackLabDrive::PositionGraphics(const FTransform& Chassis)
{
    if (!RacePlates[0].IsValid()) return;
    const auto Mount = TrackLab::Graphics::PlateMount(CarId);
    for (int32 Side=0; Side<2; ++Side)
    {
        if (!RacePlates[Side].IsValid()) continue;
        const double Sign = Side ? 1. : -1.;
        // DeferredDecal.usf maps local Z to U and local Y to V.
        const FQuat Frame = FRotationMatrix::MakeFromYZ(-FVector::UpVector,Sign*FVector::ForwardVector).ToQuat();
        RacePlates[Side]->SetWorldLocationAndRotation(
            Chassis.TransformPosition(FVector(Mount.X,Sign*Mount.Y,Mount.Z)),Chassis.GetRotation()*Frame);
    }
}
