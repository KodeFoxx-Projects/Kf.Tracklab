#include "TrackLabDrive.h"
#include "ReviewClock.h"
#include "TrackLabSkids.h"
#include "TrackLabWildlife.h"
#include "TrackLabPitCrew.h"
#include "Camera/CameraActor.h"
#include "Camera/CameraComponent.h"
#include "Camera/PlayerCameraManager.h"
#include "Components/DecalComponent.h"
#include "Components/StaticMeshComponent.h"
#include "Engine/World.h"
#include "GameFramework/PlayerController.h"
#include "ProceduralMeshComponent.h"

struct ATrackLabDrive::FReviewData
{
    struct FFrame
    {
        FTransform3f Lens;
        FVector3f Origin;
        float Spin[8]{};
        float Yaw, Fov, Width, Speed, Film;
        int32 Mode, Grade;
        bool bOrtho, bCut;
    };
    struct FSlot
    {
        TWeakObjectPtr<USceneComponent> Mesh;
        int32 Wheel;
        FTransform Home = FTransform::Identity;
        bool bVisible = false;
    };

    TrackLab::FReviewClock Clock;
    TArray<FFrame> Frames;
    TArray<FSlot> Slots;
    TArray<FTransform3f> Poses;
    TArray<uint8> Visible;
    TrackLab::FLivery Livery;
    TWeakObjectPtr<ACameraActor> Lens;
    TWeakObjectPtr<AActor> OldView;
    TArray<TWeakObjectPtr<AActor>> Hidden;
    TArray<TWeakObjectPtr<UProceduralMeshComponent>> Overlays;
    bool bRivalHidden = false, bCut = true;
    int32 Last = INDEX_NONE, Grade = INDEX_NONE;
    float AppliedFilm = -1.f;

    void Bind(ATrackLabDrive& Run, int32 FirstWheel)
    {
        static const FName Keys[] = {TEXT("WheelFL"),TEXT("WheelFR"),TEXT("WheelRL"),TEXT("WheelRR")};
        for (const auto& Pair : Run.Visuals)
        {
            int32 Wheel = INDEX_NONE;
            for (int32 I=0; I<4; ++I) if (Pair.Key==Keys[I]) Wheel=FirstWheel+I;
            Slots.Add(FSlot{Pair.Value.Mesh,Wheel});
        }
        for (const auto& Shadow : Run.AmbientShadows) Slots.Add(FSlot{Shadow.Get(),INDEX_NONE});
        if (Run.PlateFrame.IsValid()) Slots.Add(FSlot{Run.PlateFrame,INDEX_NONE});
    }

    void Hide(AActor* Item)
    {
        if (IsValid(Item) && !Item->IsHidden())
        {
            Hidden.Add(Item);
            Item->SetActorHiddenInGame(true);
        }
    }

    // Only the mounted meshes are recorded. Suppress future tread deposits,
    // loose actors and road marks rather than making them precede a collision.
    void HideTransient(ATrackLabDrive& Run)
    {
        Hide(Run.Skids);
        for (auto& Loose : Run.Debris) Hide(Loose);
        TInlineComponentArray<UProceduralMeshComponent*> Meshes(&Run);
        for (auto* Mesh : Meshes) if (!Mesh->bHiddenInGame)
        {
            Overlays.Add(Mesh);
            Mesh->SetHiddenInGame(true);
        }
    }
};

void ATrackLabDrive::ResetReview()
{
    EndReview();
    ReviewData.Reset();
    Review = {};
}

void ATrackLabDrive::CutReview()
{
    if (ReviewData) ReviewData->bCut=true;
}

void ATrackLabDrive::RecordReview(double Dt)
{
    if (!bCircuit || bIsRival || bTelemetry || bScriptedBenchmark || Workshop || Review.bActive) return;
    if (ReviewData && ReviewData->Livery!=AppliedPaint) ResetReview();
    if (!ReviewData)
    {
        ReviewData=MakeShared<FReviewData>();
        auto& D=*ReviewData;
        D.Bind(*this,0);
        if (IsValid(Rival)) D.Bind(*Rival,4);
        D.Livery = AppliedPaint;
        // Upper bound 128 * 602 * (48+1) B for projected components of both cars.
        if (D.Slots.Num()>128 || !D.Slots.Num())
        {
            Review.Reason=TEXT("Vehicle unavailable");
            return;
        }
        D.Frames.SetNum(D.Clock.Capacity);
        D.Poses.SetNum(D.Clock.Capacity*D.Slots.Num());
        D.Visible.SetNumUninitialized(D.Poses.Num());
    }
    auto& D = *ReviewData;
    if (!D.Frames.Num()) return;
    const int32 At = D.Clock.Record(Dt,Timing.bFinished || D.bCut);
    if (At<0) return;
    auto& Frame = D.Frames[At];
    const auto* CameraLens = Camera->GetCameraComponent();
    Frame.Lens = FTransform3f(Camera->GetActorTransform());
    Frame.Origin = FVector3f(Car.X*100.,Car.Y*100.,Road.Z*100.);
    Frame.Yaw = float(Car.YawRad);
    Frame.Mode = CameraMode;
    Frame.Grade = AppliedBroadcast;
    Frame.Fov = CameraLens->FieldOfView;
    Frame.bOrtho = CameraLens->ProjectionMode==ECameraProjectionMode::Orthographic;
    Frame.Width = CameraLens->OrthoWidth;
    Frame.Speed = float(Car.SpeedMps);
    Frame.Film = Wetness;
    Frame.bCut = D.bCut;
    for (int32 I=0; I<D.Slots.Num(); ++I)
    {
        const auto& Slot = D.Slots[I];
        const auto* Mesh = Slot.Mesh.Get();
        if (!Mesh) { ResetReview(); return; }
        const int32 J = At*D.Slots.Num()+I;
        D.Visible[J] = Mesh->GetVisibleFlag();
        if (!D.Visible[J]) continue;
        FTransform Pose = Mesh->GetComponentTransform();
        if (Slot.Wheel!=INDEX_NONE)
        {
            if (Slot.Wheel>=4 && !IsValid(Rival)) { ResetReview(); return; }
            // Preserve unwrapped spin even when the wheel exceeds half a turn per picture.
            const auto& W = (Slot.Wheel<4 ? Car : Rival->Car).Wheels[Slot.Wheel%4];
            Frame.Spin[Slot.Wheel] = float(W.SpinRad);
            Pose.SetRotation(Pose.GetRotation()*FQuat(FVector::RightVector,-W.SpinRad));
        }
        D.Poses[J] = FTransform3f(Pose);
    }
    D.bCut = false;
    Review.Frames = D.Clock.Count;
    Review.Dropped = D.Clock.Dropped;
    Review.Duration = D.Clock.Duration();
    Review.bAvailable = Review.Frames>=2;
    if (Review.bAvailable) Review.Reason.Reset();
}

bool ATrackLabDrive::BeginReview()
{
    if (Review.bActive) return true;
    if (!Review.bAvailable || !ReviewData) return false;
    if (!bSelecting || !bControlsBlocked || !IsValid(Driver) || !IsValid(Camera) ||
        !GetWorld() || Workshop || Recovery.Committed())
    {
        Review.Reason=TEXT("Review unavailable");
        return false;
    }
    auto& D = *ReviewData;
    if (D.Livery!=AppliedPaint) { ResetReview(); return false; }
    for (auto& Slot : D.Slots)
    {
        const auto* Mesh = Slot.Mesh.Get();
        if (!Mesh) { ResetReview(); return false; }
        Slot.Home = Mesh->GetComponentTransform();
        Slot.bVisible = Mesh->GetVisibleFlag();
    }
    auto* View = GetWorld()->SpawnActor<ACameraActor>();
    if (!View) { Review.Reason=TEXT("Camera unavailable"); return false; }
    D.Lens = View;
    D.OldView = Driver->GetViewTarget();
    View->GetCameraComponent()->bConstrainAspectRatio = false;
    D.Grade = INDEX_NONE;
    D.Hide(Wildlife);
    D.Hide(Crew);
    D.HideTransient(*this);
    if (IsValid(Rival))
    {
        D.bRivalHidden = Rival->IsHidden();
        Rival->SetActorHiddenInGame(false);
        D.HideTransient(*Rival);
    }
    D.Clock.Seek(0.);
    D.Clock.Toggle();
    D.Last = INDEX_NONE;
    Review.Reason.Reset();
    Review.Camera = 0;
    Review.bActive = true;
    Driver->SetViewTarget(View);
    DrawReview(true);
    return Review.bActive;
}

void ATrackLabDrive::EndReview()
{
    if (!Review.bActive || !ReviewData) return;
    Review.bActive = Review.bPlaying = false;
    auto& D = *ReviewData;
    for (const auto& Slot : D.Slots)
        if (auto* Mesh=Slot.Mesh.Get())
        {
            Mesh->SetWorldTransform(Slot.Home);
            if (Mesh->GetVisibleFlag()!=Slot.bVisible) Mesh->SetVisibility(Slot.bVisible,true);
        }
    for (auto& Item : D.Hidden) if (Item.IsValid()) Item->SetActorHiddenInGame(false);
    for (auto& Item : D.Overlays) if (Item.IsValid()) Item->SetHiddenInGame(false);
    D.Hidden.Reset();
    D.Overlays.Reset();
    if (IsValid(Rival)) Rival->SetActorHiddenInGame(D.bRivalHidden);
    if (IsValid(Driver) && (D.OldView.IsValid() || IsValid(Camera)) && Driver->GetViewTarget()==D.Lens.Get())
        Driver->SetViewTarget(D.OldView.IsValid() ? D.OldView.Get() : Camera.Get());
    if (D.Lens.IsValid()) D.Lens->Destroy();
    D.Lens.Reset();
    D.AppliedFilm=-1.f;
    if (GetWorld() && !GetWorld()->bIsTearingDown && (!Rival || IsValid(Rival))) RefreshWeather();
}

void ATrackLabDrive::PauseReview()
{
    if (!Review.bActive || !ReviewData) return;
    ReviewData->Clock.Toggle();
    DrawReview(ReviewData->Clock.Cursor==0.);
}

void ATrackLabDrive::SeekReview(double Seconds)
{
    if (!Review.bActive || !ReviewData) return;
    ReviewData->Clock.Seek(Seconds);
    DrawReview(true);
}

void ATrackLabDrive::CycleReviewCamera()
{
    if (!Review.bActive) return;
    Review.Camera=(Review.Camera+1)%3;
    DrawReview(true);
}

void ATrackLabDrive::AdvanceReview(float Dt)
{
    if (!ReviewData || !bControlsBlocked || !bSelecting || !IsValid(Driver) || !ReviewData->Lens.IsValid())
        return EndReview();
    if (!ReviewData->Clock.bPlaying) return;
    ReviewData->Clock.Advance(FMath::Min(double(Dt),.1));
    DrawReview(false);
}

void ATrackLabDrive::DrawReview(bool bSeek)
{
    if (!ReviewData || !ReviewData->Lens.IsValid()) return EndReview();
    auto& D = *ReviewData;
    Review.Seconds = D.Clock.Cursor;
    Review.bPlaying = D.Clock.bPlaying;
    const auto Pair = D.Clock.Sample();
    const auto& A = D.Frames[Pair.A];
    const auto& B = D.Frames[Pair.B];
    const float T = B.bCut ? 0.f : float(Pair.Alpha);
    Review.SpeedMps = FMath::Lerp(A.Speed,B.Speed,T);
    for (int32 I=0; I<D.Slots.Num(); ++I)
    {
        auto* Mesh = D.Slots[I].Mesh.Get();
        if (!Mesh) return ResetReview();
        const int32 J = Pair.A*D.Slots.Num()+I, K = Pair.B*D.Slots.Num()+I;
        if (Mesh->GetVisibleFlag()!=bool(D.Visible[J])) Mesh->SetVisibility(D.Visible[J]!=0,true);
        if (!D.Visible[J]) continue;
        FTransform3f Pose = D.Poses[J];
        if (D.Visible[K] && Pose.GetScale3D().Equals(D.Poses[K].GetScale3D()))
            Pose.Blend(D.Poses[J],D.Poses[K],T);
        const int32 W = D.Slots[I].Wheel;
        if (W!=INDEX_NONE)
            Pose.SetRotation(Pose.GetRotation()*FQuat4f(FVector3f::RightVector,FMath::Lerp(A.Spin[W],B.Spin[W],D.Visible[K] ? T : 0.f)));
        Mesh->SetWorldTransform(FTransform(Pose));
    }
    if (D.AppliedFilm!=A.Film)
    {
        D.AppliedFilm=A.Film;
        RefreshWeather(A.Film);
    }
    auto* Lens = D.Lens->GetCameraComponent();
    // Match the driving exposure even when the recorded camera changes
    // mid-lap. Alternate review views always use the driver's clean lens.
    const int32 Grade = Review.Camera==0 ? A.Grade : 0;
    if (D.Grade!=Grade)
    {
        D.Grade=Grade;
        auto& Post=Lens->PostProcessSettings;
        Post=Camera->GetCameraComponent()->PostProcessSettings;
        if (Grade>=8) GradeCamera(Post,Grade/8,(Grade%8)/2);
    }
    const bool bMap = Review.Camera==0 && A.bOrtho;
    Lens->SetProjectionMode(bMap ? ECameraProjectionMode::Orthographic : ECameraProjectionMode::Perspective);
    Lens->bOverrideAspectRatioAxisConstraint=bMap;
    if (bMap)
    {
        Lens->SetAspectRatioAxisConstraint(AspectRatio_MaintainYFOV);
        Lens->SetAutoCalculateOrthoPlanes(false);
        Lens->SetUpdateOrthoPlanes(false);
        Lens->SetOrthoNearClipPlane(80.f);
        Lens->SetOrthoFarClipPlane(180000.f);
    }
    const auto Cut = [](const auto& X,const auto& Y)
    {
        return X.Mode!=Y.Mode || X.bOrtho!=Y.bOrtho || Y.bCut ||
            FVector3f::DistSquared(X.Lens.GetLocation(),Y.Lens.GetLocation())>4000000.f;
    };
    if ((bSeek || (D.Last!=INDEX_NONE && Pair.A!=D.Last && Cut(D.Frames[D.Last],A))) &&
        IsValid(Driver) && Driver->PlayerCameraManager) Driver->PlayerCameraManager->SetGameCameraCutThisFrame();
    D.Last=Pair.A;
    if (Review.Camera==0)
    {
        const float Blend = Cut(A,B) ? 0.f : T;
        FTransform3f Pose;
        Pose.Blend(A.Lens,B.Lens,Blend);
        D.Lens->SetActorTransform(FTransform(Pose));
        Lens->SetFieldOfView(FMath::Lerp(A.Fov,B.Fov,Blend));
        if (bMap) Lens->SetOrthoWidth(FMath::Lerp(A.Width,B.Width,Blend));
    }
    else
    {
        const FVector Origin(FMath::Lerp(A.Origin,B.Origin,T));
        const double Yaw=FMath::Lerp(A.Yaw,B.Yaw,T);
        const FVector Forward(std::cos(Yaw),std::sin(Yaw),0.);
        const double Rig=FMath::Max(1.,Car.Spec.HalfLength/2.42);
        const bool bChase=Review.Camera==1;
        const FVector Eye=Origin+Rig*((bChase ? -780. : -160.)*Forward+FVector(0,0,bChase ? 320. : 1700.));
        // Leave space below the rear wheels for the transport controls.
        const FVector Target=Origin+Rig*(70.*Forward+FVector(0,0,bChase ? 48. : 85.));
        D.Lens->SetActorLocationAndRotation(Eye,(Target-Eye).Rotation());
        Lens->SetFieldOfView(bChase ? 66.f : 54.f);
    }
}
