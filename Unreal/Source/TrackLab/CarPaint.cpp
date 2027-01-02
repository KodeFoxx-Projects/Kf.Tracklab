#include "CarPaint.h"

#include "LocalProfile.h"
#include "TrackLabDrive.h"
#include "Components/StaticMeshComponent.h"
#include "Materials/MaterialInstanceConstant.h"
#include "Materials/MaterialInstanceDynamic.h"
#include "Misc/App.h"
#include "Misc/ConfigCacheIni.h"

namespace TrackLab::Livery
{
static bool ValidScheme(int32 Scheme, bool bGT)
{
    return Scheme>=-1 && Scheme<=18 && (Scheme!=9 || bGT);
}

// Per-design colour edits survive a switch to an authored finish and back.
// The active design ID in the INI uses the original zero-based catalogue.
static FString PaletteSection(const FString& Car, int32 Choice)
{
    return FString::Printf(TEXT("TrackLab.Livery.%s.Palette.%d"),*Car,Choice-1);
}

static FLivery Palette(const FString& File, const FString& Car, int32 Choice, bool bGT)
{
    if (Choice<=0 || Choice>=UE_ARRAY_COUNT(Paints)) return {};
    const auto& Base=Paints[Choice];
    FLivery Out{Choice,-1,-1,Base.Scheme,Base.Body,Base.Trim,Base.Accent};
    const FString Section=PaletteSection(Car,Choice);
    int32 Value;
    if (GConfig->GetInt(*Section,TEXT("Scheme"),Value,File) && ValidScheme(Value,bGT)) Out.Scheme=Value;
    auto ReadColour = [&](const TCHAR* Key, uint32& Channel)
    {
        if (GConfig->GetInt(*Section,Key,Value,File) && Value>=0 && Value<=0xffffff) Channel=uint32(Value);
    };
    ReadColour(TEXT("Body"),Out.Body);
    ReadColour(TEXT("Trim"),Out.Trim);
    ReadColour(TEXT("Accent"),Out.Accent);
    return Out;
}

static FLivery Read(const FString& File, const FString& Car, bool bGT)
{
    const FString Section=TEXT("TrackLab.Livery.")+Car;
    int32 Id=-1;
    if (!GConfig->GetInt(*Section,TEXT("DesignId"),Id,File))
    {
        // Older preview builds stored the name in this profile.
        FString Saved;
        if (GConfig->GetString(TEXT("TrackLab.Paint"),*Car,Saved,File))
            for (int32 I=1; I<UE_ARRAY_COUNT(Paints); ++I)
                if (Saved==Paints[I].Name) { Id=I-1; break; }
    }
    const int32 Choice=Id>=0 && Id<UE_ARRAY_COUNT(Paints)-1 ? Id+1 : 0;
    FLivery Out=Palette(File,Car,Choice,bGT);
    int32 Value;
    if (GConfig->GetInt(*Section,TEXT("Number"),Value,File) && Value>=0 && Value<=99) Out.Number=Value;
    if (GConfig->GetInt(*Section,TEXT("Sponsor"),Value,File) && Value>=0 && Value<SponsorCount) Out.Sponsor=Value;
    return Out;
}

static void Write(const FString& File, const FString& Car, const FLivery& Design)
{
    const FString Section=TEXT("TrackLab.Livery.")+Car;
    GConfig->SetInt(*Section,TEXT("DesignId"),Design.Choice-1,File);
    GConfig->SetInt(*Section,TEXT("Number"),Design.Number,File);
    GConfig->SetInt(*Section,TEXT("Sponsor"),Design.Sponsor,File);
    if (Design.Choice)
    {
        const FString PaletteKey=PaletteSection(Car,Design.Choice);
        GConfig->SetInt(*PaletteKey,TEXT("Scheme"),Design.Scheme,File);
        GConfig->SetInt(*PaletteKey,TEXT("Body"),int32(Design.Body),File);
        GConfig->SetInt(*PaletteKey,TEXT("Trim"),int32(Design.Trim),File);
        GConfig->SetInt(*PaletteKey,TEXT("Accent"),int32(Design.Accent),File);
    }
    GConfig->Flush(false,File);
}
}

void ATrackLabDrive::LoadPaint()
{
    if (FApp::CanEverRender()) LoadWetMaterials();
    AppliedPaint = DraftPaint = {};
    RainFinishes.Reset();
    // The rival shares the weather response, never the driver's saved colours.
    bPaintAvailable = SetPaint(DraftPaint) && !bIsRival;
    if (!bPaintAvailable) return;
    PreviewLivery(TrackLab::Livery::Read(TrackLab::ProfileSettings(),CarId,Model==TrackLab::ERaceModel::GT));
    AppliedPaint=DraftPaint;
}

void ATrackLabDrive::PreviewPaint(int32 Choice)
{
    if (!bPaintAvailable || Choice==DraftPaint.Choice || Choice<0 || Choice>=UE_ARRAY_COUNT(TrackLab::Paints)) return;
    auto Next=TrackLab::Livery::Palette(TrackLab::ProfileSettings(),CarId,Choice,Model==TrackLab::ERaceModel::GT);
    Next.Number=DraftPaint.Number;
    Next.Sponsor=DraftPaint.Sponsor;
    PreviewLivery(Next);
}

void ATrackLabDrive::PreviewLivery(const TrackLab::FLivery& Design)
{
    if (!bPaintAvailable || Design==DraftPaint || Design.Choice<0 || Design.Choice>=UE_ARRAY_COUNT(TrackLab::Paints) ||
        Design.Number< -1 || Design.Number>99 || Design.Sponsor< -1 || Design.Sponsor>=TrackLab::SponsorCount ||
        !TrackLab::Livery::ValidScheme(Design.Scheme,Model==TrackLab::ERaceModel::GT) ||
        (Design.Body|Design.Trim|Design.Accent)>0xffffff) return;
    if (SetPaint(Design)) DraftPaint=Design;
}

void ATrackLabDrive::FinishPaint(bool bApply)
{
    if (DraftPaint==AppliedPaint) return;
    if (!bApply) { PreviewLivery(AppliedPaint); return; }
    TrackLab::Livery::Write(TrackLab::ProfileSettings(),CarId,DraftPaint);
    AppliedPaint=DraftPaint;
}

void ATrackLabDrive::LoadWetMaterials()
{
    constexpr uint32 Quiet=LOAD_Quiet | LOAD_NoWarn;
    if (!WetPaintMaterial) WetPaintMaterial=LoadObject<UMaterialInterface>(nullptr,
        TEXT("/Game/Inspection/Effects/WetPaint.WetPaint"),nullptr,Quiet);
    if (!WetGlassMaterial) WetGlassMaterial=LoadObject<UMaterialInterface>(nullptr,
        TEXT("/Game/Inspection/Effects/WetGlass.WetGlass"),nullptr,Quiet);
#if WITH_EDITOR
    // Finish cold shader maps while loading the car. A parent can still
    // have an incomplete shader map after IsCompiling returns false.
    if (WetPaintMaterial) WetPaintMaterial->EnsureIsComplete();
    if (WetGlassMaterial) WetGlassMaterial->EnsureIsComplete();
#endif
}

void ATrackLabDrive::UseWetSurfaces(bool bWet)
{
    // One replacement per dry material, including the hidden damage poses.
    // Keep the dry MIDs alive while the meshes point at their wet substitutes.
    if (bWet==bWetSurfaces) return;
    bWetSurfaces=bWet;
    auto Visit=[&](UMeshComponent* Mesh)
    {
        for (int32 I=0; I<Mesh->GetNumMaterials(); ++I)
        {
            auto* Active=Mesh->GetMaterial(I);
            if (!Active) continue;
            auto* MID=Cast<UMaterialInstanceDynamic>(Active);
            if (!bWet)
            {
                if (MID)
                    if (const auto* Dry=WetSurfaces.FindKey(MID)) Mesh->SetMaterial(I,Dry->Get());
                continue;
            }
            if (const auto* Existing=WetSurfaces.Find(Active))
            {
                Mesh->SetMaterial(I,Existing->Get());
                continue;
            }
            if (MID && MID->GetOuter()!=this) continue;
            const auto* Base=MID ? MID->Parent.Get() : Active;
            if (!Cast<UMaterialInstanceConstant>(Base)) continue;
            const FName Key=Base->GetFName();
            const bool bPane=Key==TEXT("GT_Laminated_windscreen") ||
                Key==TEXT("GT_Tinted_polycarbonate") || Key==TEXT("Solar_glazing");
            if (!bPane && Key!=TEXT("Body_paint") && Key!=TEXT("Team_accents") &&
                Key!=TEXT("TrackLab_Midnight_indigo_pearl") && Key!=TEXT("Glacier_blue") &&
                Key!=TEXT("GT_Glacier_blue_lacquer")) continue;
            auto* Parent=bPane ? WetGlassMaterial.Get() : WetPaintMaterial.Get();
            const FName Tint(TEXT("BaseColorFactor"));
            FLinearColor Colour;
            if (!Parent || !Active->GetVectorParameterValue(Tint,Colour)) continue;
            auto* Wet=UMaterialInstanceDynamic::Create(Parent,this);
            if (!Wet) continue;
            Wet->SetVectorParameterValue(Tint,Colour);
            for (const FName Parameter : {FName(TEXT("MetallicFactor")), FName(TEXT("RoughnessFactor")),
                    FName(TEXT("ClearCoatFactor")), FName(TEXT("ClearCoatRoughnessFactor"))})
            {
                float Value;
                if (Base->GetScalarParameterValue(Parameter,Value)) Wet->SetScalarParameterValue(Parameter,Value);
            }
            WetSurfaces.Add(Active,Wet);
            Mesh->SetMaterial(I,Wet);
        }
    };
    // The cockpit rim shares the livery accent but is sheltered from rain.
    for (auto& Pair : Visuals)
        if (Pair.Key!=TEXT("Steering")) Visit(Pair.Value.Mesh);
    // ReleasePart copies the mounted component's current overrides, so parts
    // lost after the shower started must also participate in restoration.
    for (const auto& Piece : Debris)
    {
        if (!IsValid(Piece)) continue;
        TInlineComponentArray<UMeshComponent*> Parts(Piece.Get());
        for (auto* Mesh : Parts) Visit(Mesh);
    }
    if (!bWet) WetSurfaces.Reset();
}

void ATrackLabDrive::StepRunoff(float Seconds,float Water)
{
    FLinearColor& Flow = Workshop ? TestRunoff : Runoff;
    if (Water<=0.f) { Flow=FLinearColor::Transparent; return; }
    const float Speed = float(Car.ForwardMps);
    const float Air = FMath::SmoothStep(2.f,38.f,FMath::Abs(Speed));
    Flow.R += Seconds*(8.f+7.f*Water);
    Flow.G += Seconds*FMath::Clamp(Speed*2.7f,-160.f,160.f);
    Flow.B = FMath::Sign(Speed)*Air;
    const bool bMounted=CameraMode==3 && !bIsRival && (Workshop ||
        (!bSelecting && ServiceTime<0. && !bWatchWildlife && !Recovery.Parked()));
    ApplyRunoff(Flow,bMounted);
}

void ATrackLabDrive::ApplyRunoff(const FLinearColor& Flow, bool bBonnet)
{
    // Keep the camera flag out of the physical stream and interpolated frames.
    FLinearColor PaintFlow=Flow;
    PaintFlow.A=bBonnet ? 1.f : 0.f;
    for (const auto& Pair : WetSurfaces)
        Pair.Value->SetVectorParameterValue(TEXT("Runoff"),Pair.Value->Parent==WetGlassMaterial ? Flow : PaintFlow);
    for (const auto& Finish : RainFinishes)
        if (auto* Instance=Finish.Material.Get())
            if (Instance->Parent && Instance->Parent->GetFName()==TEXT("Livery"))
                Instance->SetVectorParameterValue(TEXT("Runoff"),PaintFlow);
}

void ATrackLabDrive::UpdateRainFinish(float Film)
{
    UseWetSurfaces(Film>0.f);
    for (const auto& Pair : WetSurfaces)
        Pair.Value->SetScalarParameterValue(TEXT("RainBeads"),Film);
    // Broaden the two paint highlights in rain. Never make a matte finish
    // glossier or feed adjusted values back into the dry finish.
    for (const auto& Finish : RainFinishes)
    {
        if (auto* Instance = Finish.Material.Get())
        {
            if (const auto* Wet=WetSurfaces.Find(Instance)) Instance=Wet->Get();
            else if (Instance->Parent && Instance->Parent->GetFName()==TEXT("Livery"))
                Instance->SetScalarParameterValue(TEXT("RainBeads"),Film);
            Instance->SetScalarParameterValue(TEXT("RoughnessFactor"),
                FMath::Lerp(Finish.Base,FMath::Max(Finish.Base,.355f),Film));
            Instance->SetScalarParameterValue(TEXT("ClearCoatRoughnessFactor"),
                FMath::Lerp(Finish.Coat,FMath::Max(Finish.Coat,.245f),Film));
        }
    }
}

bool ATrackLabDrive::SetPaint(const TrackLab::FLivery& Design)
{
    UseWetSurfaces(false);
    RestoreGraphics();
    // Validate both channels before changing any visible material. A partial
    // import stays in its original colours. Never edit a shared asset.
    struct FSlot { UMeshComponent* Mesh; int32 Index; UMaterialInterface* Base; };
    struct FFinish { UMaterialInstanceDynamic* Material; bool bTrim; };
    TArray<FSlot> Slots;
    TMap<UMaterialInterface*,FFinish> Instances;
    bool bBody=false, bTrim=false, bValid=true;
    const FName Parameter(TEXT("BaseColorFactor"));
    auto Collect = [&](UMeshComponent* Mesh)
    {
        for (int32 I=0; I<Mesh->GetNumMaterials(); ++I)
        {
            auto* Current=Mesh->GetMaterial(I);
            auto* Dynamic=Cast<UMaterialInstanceDynamic>(Current);
            if (Dynamic && Dynamic->GetOuter()!=this) continue;
            auto* Base=Dynamic ? Dynamic->Parent.Get() : Current;
            if (!Base) continue;
            const FName Name=Base->GetFName();
            const bool bPrimary=Name==TEXT("Body_paint") || Name==TEXT("TrackLab_Midnight_indigo_pearl") ||
                                Name==TEXT("Scuffed_TrackLab_Midnight_indigo_pearl");
            const bool bSecondary=Name==TEXT("Team_accents") || Name==TEXT("GT_Glacier_blue_lacquer") ||
                                  Name==TEXT("Glacier_blue");
            if (!bPrimary && !bSecondary) continue;
            bBody |= bPrimary;
            bTrim |= bSecondary;
            if (!Instances.Contains(Base))
            {
                FLinearColor Value;
                if (!Cast<UMaterialInstanceConstant>(Base) || !Base->GetVectorParameterValue(Parameter,Value))
                {
                    bValid=false;
                    return;
                }
                Instances.Add(Base,FFinish{Dynamic,bSecondary});
            }
            Slots.Add({Mesh,I,Base});
        }
    };
    for (auto& Pair : Visuals) Collect(Pair.Value.Mesh);
    for (auto& Actor : Debris)
    {
        if (!IsValid(Actor)) continue;
        TInlineComponentArray<UMeshComponent*> Parts(Actor.Get());
        for (auto* Mesh : Parts) Collect(Mesh);
    }
    if (!bValid || !bBody || !bTrim) return false;
    if (Design.Choice)
    {
        for (auto& Pair : Instances)
        {
            if (!Pair.Value.Material) Pair.Value.Material=UMaterialInstanceDynamic::Create(Pair.Key,this);
            if (!Pair.Value.Material) return false;
        }
        for (auto& Pair : Instances)
        {
            const auto Colour=TrackLab::PaintColour(Pair.Value.bTrim ? Design.Trim : Design.Body);
            Pair.Value.Material->SetVectorParameterValue(Parameter,Colour);
        }
    }
    RainFinishes.Reset();
    if (bCircuit)
    {
        // Share one local instance across clean, dented and detached panels.
        // On restoring Original, discard any colour overrides from the last preview.
        for (auto& Pair : Instances)
        {
            if (!Design.Choice) Pair.Value.Material=nullptr;
            float Base=0.f, Coat=0.f;
            if (!Pair.Key->GetScalarParameterValue(FName(TEXT("RoughnessFactor")),Base) ||
                !Pair.Key->GetScalarParameterValue(FName(TEXT("ClearCoatRoughnessFactor")),Coat)) continue;
            if (!Design.Choice) Pair.Value.Material=UMaterialInstanceDynamic::Create(Pair.Key,this);
            if (Pair.Value.Material) RainFinishes.Add(FRainFinish{Pair.Value.Material,Base,Coat});
        }
    }
    for (const auto& Slot : Slots)
    {
        const auto& Channel=Instances.FindChecked(Slot.Base);
        auto* Finish=Design.Choice || (bCircuit && Channel.Material)
            ? Channel.Material : Slot.Base;
        if (Slot.Mesh->GetMaterial(Slot.Index)!=Finish) Slot.Mesh->SetMaterial(Slot.Index,Finish);
    }
    if (!bIsRival) RefreshGraphics(Design);
    // RefreshGraphics can replace the imported paint with a patterned clear coat.
    UpdateRainFinish(DisplayBodyWater());
    return true;
}
