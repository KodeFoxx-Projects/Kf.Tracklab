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

// Redraw the same target when the inscription or accent changes. Clear old
// glyphs before drawing a shorter number or sponsor using the HUD typeface.
static UTextureRenderTarget2D* RaceInk(UWorld* World, const FLivery& Design,
                                      double Aspect, UTextureRenderTarget2D* Ink)
{
    const UFont* Face = UEngine::GetMediumFont();
    if (!Face || !World || !FApp::CanEverRender()) return nullptr;
    const FLinearColor Black = PaintColour(0x101822), Ivory = PaintColour(0xf8f8ef);
    if (!Ink)
    {
        Ink = NewObject<UTextureRenderTarget2D>();
        Ink->ClearColor = Black;
        Ink->InitCustomFormat(512,512,PF_B8G8R8A8,false);
        Ink->UpdateResourceImmediate(true);
    }
    FCanvas Surface(Ink->GameThread_GetRenderTargetResource(),nullptr,World,World->GetFeatureLevel());
    Surface.Clear(Black);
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

namespace TrackLab::Graphics
{
static UDecalComponent* Film(USceneComponent* Anchor, UMaterialInterface* Ink,
                             const FVector& Extent, const FTransform& Mount, float Fade)
{
    auto* Piece = NewObject<UDecalComponent>(Anchor->GetOwner());
    Piece->SetMobility(EComponentMobility::Movable);
    Piece->DecalSize = Extent;
    Piece->SetDecalMaterial(Ink);
    Piece->SetFadeScreenSize(Fade);
    Piece->SetSortOrder(3);
    Piece->SetupAttachment(Anchor);
    Piece->SetRelativeTransform(Mount);
    Piece->SetVisibility(Anchor->IsVisible());
    Piece->RegisterComponent();
    return Piece;
}
}

void ATrackLabDrive::MountRacePlates(UMaterialInterface* Vinyl, bool bNumber)
{
    using namespace TrackLab::Graphics;
    auto* Frame = NewObject<USceneComponent>(this);
    Frame->SetMobility(EComponentMobility::Movable);
    Frame->SetupAttachment(GetRootComponent());
    Frame->RegisterComponent();
    PlateFrame = Frame;

    // DeferredDecal.usf maps local Z to U and local Y to V. Keep the two
    // faces upright and project roof numbers for reading from the nose.
    auto Mark = [&](FMount M, int32 Sign, bool bTop, FName Part, float Fade)
    {
        USceneComponent* Parent = Frame;
        FVector Centre(M.X,Sign*M.Y,M.Z);
        if (!Part.IsNone())
        {
            const FVisual* Source = Visuals.Find(Part);
            if (!Source) return;
            Centre -= Source->Centre;
            Source->Mesh->SetReceivesDecals(true);
            Parent = Source->Mesh;
        }
        const auto Axes = bTop ? FRotationMatrix::MakeFromYZ(FVector::ForwardVector,-FVector::RightVector) :
            FRotationMatrix::MakeFromYZ(-FVector::UpVector,FVector::ForwardVector*Sign);
        const FVector Extent(M.Depth,.5*M.Height,.5*M.Width);
        RacePlates.Add(Film(Parent,Vinyl,Extent,FTransform(Axes.ToQuat(),Centre),Fade));
    };
    for (int32 Sign : {-1,1}) Mark(PlateMount(CarId),Sign,false,NAME_None,.001f);
    if (!bNumber) return;

    // Existing printed geometry in race_*.py is part of each original mesh.
    // Reuse the same target over its small wing, roof and nose panels.
    auto Top = [&](FMount M) { Mark(M,1,true,NAME_None,.003f); };
    // Wing endplates are built into each rear quarter. Their lettering
    // moves up to 25 cm as the rear crushes. Derive the half-crush pose
    // between measured bounds and let the visible quarter select its film.
    auto Rear = [&](FMount A, FMount B)
    {
        const FMount Mid{.5*(A.X+B.X),.5*(A.Y+B.Y),.5*(A.Z+B.Z),
                         .5*(A.Width+B.Width),.5*(A.Height+B.Height),.5*(A.Depth+B.Depth)};
        for (int32 Sign : {-1,1})
        {
            const FString ID = Sign < 0 ? TEXT("BodyRL") : TEXT("BodyRR");
            Mark(A,Sign,false,FName(*ID),.003f);
            Mark(Mid,Sign,false,FName(*(TEXT("Hurt")+ID)),.003f);
            Mark(B,Sign,false,FName(*(TEXT("Wreck")+ID)),.003f);
        }
    };
    auto Front = [&](FMount Clean, FMount Hurt, bool bTop)
    {
        for (int32 Sign : {-1,1})
        {
            const FString ID = bTop ? TEXT("Corner") : TEXT("Lamp");
            const FString Part = ID + (Sign < 0 ? TEXT("L") : TEXT("R"));
            Mark(Clean,Sign,bTop,FName(*Part),.003f);
            Mark(Hurt,Sign,bTop,FName(*(TEXT("Hurt")+Part)),.003f);
        }
    };
    if (CarId==TEXT("FunCup")) Rear({-178.7,77.4,124.6,17,12,1.3},{-159.9,77.2,117.6,11,17,1.8});
    else if (CarId==TEXT("M2")) Rear({-207.3,83.3,119.6,17.2,10.6,1.6},{-182.5,83.9,114.6,13,15,2});
    else if (CarId==TEXT("Apex")) Top({-11.7,0,213.6,74,71,2});
    else if (CarId==TEXT("Volante")) Top({-21.8,0,133.5,59,53,2});
    else if (CarId==TEXT("Kessel")) Top({166.4,0,255.1,91,93,2});
    else if (CarId==TEXT("Boreal")) Rear({-252.1,112.9,171,44,32,3},{-231.9,113.2,173.9,29,37,3});
    else if (CarId==TEXT("Thunderhead")) Rear({-244.1,120.1,302.7,34,22,3},{-234.5,121.5,306.6,24,22,3});
    else if (CarId==TEXT("WildComet")) Rear({-235.3,125.8,331.8,27,17,3},{-228.6,126.8,334.2,18,17,3});
    else if (CarId==TEXT("Montier"))
    {
        Top({141.1,0,68.7,32,32,6});
        Rear({-204.3,57.2,83.6,21,15,1.8},{-199.3,58.2,85.4,16,17,1.8});
    }
    else if (CarId==TEXT("Mirage"))
    {
        Rear({-206.3,97.8,101.3,36,28,2.1},{-185.2,98.1,100,26,34,3.8});
        Front({163.8,74.2,81.7,25,22,5},{161,74.2,81.3,25,22,5},true);
    }
    else if (CarId==TEXT("Aster"))
    {
        Top({138.3,0,49.5,25,22,6});
        Rear({-239.6,79.7,94.2,24,20,1.9},{-217.1,79.6,86.5,16,27,2.5});
        Front({233.4,96.2,23.7,15,12,4.9},{228.1,100.3,38.1,14,12,3},false);
    }
    else if (CarId==TEXT("Vela"))
    {
        Top({140.3,0,57.5,26,32,9});
        for (int32 Sign : {-1,1}) Mark({-138.3,1.1,84.2,22,14,.6},Sign,false,NAME_None,.003f);
        Front({231.1,96,21.4,18,13,5},{221,94.7,36.5,19,18,3},false);
    }
}

void ATrackLabDrive::TransferRacePlate(UStaticMeshComponent* Original,UStaticMeshComponent* ReleasedMesh)
{
    // Match the springing panel's pivot. The loose actor owns the copy, so
    // releasing or resetting the car cannot leave a mark hanging in space.
    if (!Original->GetNumChildrenComponents()) return;
    for (USceneComponent* Child : Original->GetAttachChildren())
        if (auto* Mark = Cast<UDecalComponent>(Child); Mark && RacePlates.Contains(Mark))
        {
            TrackLab::Graphics::Film(ReleasedMesh,Mark->GetDecalMaterial(),
                Mark->DecalSize,Mark->GetRelativeTransform(),.003f);
            // The loose component owns this version. At the next edit, give
            // only the still-mounted films new ink. No copying during impact.
            LivePlateInk = nullptr;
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
    const bool bNumber = Design.Number>=0;
    const bool bBadge = bNumber || Design.Sponsor>=0;
    const bool bReuse = bBadge && PlateFrame.IsValid() && (DraftPaint.Number>=0)==bNumber;
    const bool bRedraw = bBadge && (!bReuse || DraftPaint.Number!=Design.Number ||
        DraftPaint.Sponsor!=Design.Sponsor || (bNumber && (DraftPaint.Accent!=Design.Accent ||
        bool(DraftPaint.Choice)!=bool(Design.Choice))));
    if (!bReuse)
    {
        for (auto& Plate : RacePlates)
        {
            if (!Plate.IsValid()) continue;
            if (auto* Mesh = Cast<UStaticMeshComponent>(Plate->GetAttachParent()); Mesh && Mesh->GetOwner()==this)
                Mesh->SetReceivesDecals(false);
            Plate->DestroyComponent();
        }
        RacePlates.Reset();
        if (PlateFrame.IsValid()) PlateFrame->DestroyComponent();
        PlateFrame.Reset();
        LivePlateInk = nullptr;
    }
    if (bRedraw)
    {
        auto* Parent = bReuse ? PlateMaterial.Get() :
            TrackLab::Graphics::SelectedMaterial(PlateMaterial,TrackLab::Graphics::PlatePath);
        if (Parent)
        {
            const auto Mount = TrackLab::Graphics::PlateMount(CarId);
            auto* Ink = TrackLab::Graphics::RaceInk(GetWorld(),Design,Mount.Width/Mount.Height,LivePlateInk.Get());
            if (Ink && Ink!=LivePlateInk.Get())
            {
                LivePlateInk = Ink;
                auto* Vinyl = UMaterialInstanceDynamic::Create(Parent,this);
                Vinyl->SetTextureParameterValue(TEXT("RaceInk"),Ink);
                if (!bReuse) MountRacePlates(Vinyl,bNumber);
                else for (auto& Plate : RacePlates)
                    if (Plate.IsValid()) Plate->SetDecalMaterial(Vinyl);
            }
        }
    }
    // All twelve body alternatives share the same origin. Keep the clean
    // envelope through every damage pose, so graphics meet at panel seams.
    FBox Envelope(ForceInit);
    TArray<UStaticMeshComponent*,TInlineAllocator<12>> Bodies;
    bool bPlaceNow = !bReuse && PlateFrame.IsValid();
    for (auto& Pair : Visuals)
    {
        const FString Key = Pair.Key.ToString();
        if (!Key.Contains(TEXT("Body"))) continue;
        auto* Mesh = Pair.Value.Mesh;
        Mesh->SetReceivesDecals(PlateFrame.IsValid());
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
    bool bFinishSet = false;
    for (auto* Mesh : Bodies)
        for (int32 I=0; I<Mesh->GetNumMaterials(); ++I)
        {
            auto* Active = Cast<UMaterialInstanceDynamic>(Mesh->GetMaterial(I));
            if (!Active || Active->GetOuter()!=this || !Active->Parent) continue;
            const FName Channel = Active->Parent->GetFName();
            if (Channel==TEXT("Body_paint") || Channel==TEXT("TrackLab_Midnight_indigo_pearl"))
            {
                if (!bFinishSet)
                {
                    // The wrap replaces colour only. Read the dry parent, never a rain-adjusted instance.
                    const auto* Source = Active->Parent.Get();
                    auto Copy = [&](FName Key, float Default)
                    {
                        float Value;
                        if (!Source->GetScalarParameterValue(Key,Value)) Value=Default;
                        Wrap->SetScalarParameterValue(Key,Value);
                        return Value;
                    };
                    Copy(TEXT("MetallicFactor"),.55f);
                    Copy(TEXT("ClearCoatFactor"),.89f);
                    const float Base=Copy(TEXT("RoughnessFactor"),.235f);
                    const float Coat=Copy(TEXT("ClearCoatRoughnessFactor"),.105f);
                    if (bCircuit) RainFinishes.Add(FRainFinish{Wrap,Base,Coat});
                    bFinishSet = true;
                }
                Mesh->SetMaterial(I,Wrap);
            }
        }
}

void ATrackLabDrive::PositionGraphics(const FTransform& Chassis)
{
    if (PlateFrame.IsValid()) PlateFrame->SetWorldTransform(Chassis);
}
