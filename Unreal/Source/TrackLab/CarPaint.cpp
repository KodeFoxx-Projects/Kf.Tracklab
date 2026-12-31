#include "CarPaint.h"

#include "TrackLabDrive.h"
#include "Components/StaticMeshComponent.h"
#include "Materials/MaterialInstanceConstant.h"
#include "Materials/MaterialInstanceDynamic.h"
#include "Misc/ConfigCacheIni.h"

void ATrackLabDrive::LoadPaint()
{
    AppliedPaint = DraftPaint = 0;
    bPaintAvailable = !bIsRival && SetPaint(0);
    if (!bPaintAvailable) return;
    FString Saved;
    if (GConfig->GetString(TEXT("TrackLab.Paint"),*CarId,Saved,GGameUserSettingsIni))
    {
        for (int32 I=1; I<UE_ARRAY_COUNT(TrackLab::Paints); ++I)
            if (Saved==TrackLab::Paints[I].Name) { PreviewPaint(I); AppliedPaint=DraftPaint; break; }
    }
}

void ATrackLabDrive::PreviewPaint(int32 Choice)
{
    if (bPaintAvailable && Choice!=DraftPaint && Choice>=0 && Choice<UE_ARRAY_COUNT(TrackLab::Paints) &&
        SetPaint(Choice)) DraftPaint=Choice;
}

void ATrackLabDrive::FinishPaint(bool bApply)
{
    if (DraftPaint==AppliedPaint) return;
    if (!bApply) { PreviewPaint(AppliedPaint); return; }
    AppliedPaint=DraftPaint;
    GConfig->SetString(TEXT("TrackLab.Paint"),*CarId,TrackLab::Paints[AppliedPaint].Name,GGameUserSettingsIni);
    GConfig->Flush(false,GGameUserSettingsIni);
}

bool ATrackLabDrive::SetPaint(int32 Choice)
{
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
    if (Choice)
    {
        for (auto& Pair : Instances)
        {
            if (!Pair.Value.Material) Pair.Value.Material=UMaterialInstanceDynamic::Create(Pair.Key,this);
            if (!Pair.Value.Material) return false;
        }
        const auto& Scheme=TrackLab::Paints[Choice];
        for (auto& Pair : Instances)
        {
            const auto Colour=TrackLab::PaintColour(Pair.Value.bTrim ? Scheme.Trim : Scheme.Body);
            Pair.Value.Material->SetVectorParameterValue(Parameter,Colour);
        }
    }
    for (const auto& Slot : Slots)
    {
        auto* Finish=Choice ? Instances.FindChecked(Slot.Base).Material : Slot.Base;
        if (Slot.Mesh->GetMaterial(Slot.Index)!=Finish) Slot.Mesh->SetMaterial(Slot.Index,Finish);
    }
    return true;
}
