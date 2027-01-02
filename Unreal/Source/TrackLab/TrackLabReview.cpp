#include "TrackLabDrive.h"
#include "TrackLabAudio.h"
#include "ReviewClock.h"
#include "TrackLabSkids.h"
#include "TrackLabEffects.h"
#include "Components/DirectionalLightComponent.h"
#include "Misc/App.h"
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
        float Yaw, Fov, Width, Speed, Film, BodyFilm;
        FLinearColor Runoff, RivalRunoff;
        int32 Mode, Grade;
        bool bOrtho, bCut, bRaining, bInside;
        int8 WindX, WindY;
        uint8 Spray[8]{}, Throttle = 0, Brake = 0;
        ATrackLabEffects::FReviewDrops Drops;
        TrackLab::MotorAudio::FControls Mix;
        TrackLab::MotorAudio::FStrikes Hits;

        void WheelSpray(int32 Wheel, const TrackLab::FRaceDynamics& Run)
        {
            const auto& W = Run.Wheels[Wheel%4];
            if (W.bWheelReleased || W.LoadN<20. || W.GapM>.05) return;
            const double Pace = FMath::Clamp((Run.SpeedMps-1.)/18.,0.,1.);
            Spray[Wheel] = uint8(255.*Pace*FMath::Clamp(W.Wetness,0.,double(Film)));
        }
    };
    struct FSlot
    {
        TWeakObjectPtr<USceneComponent> Mesh;
        int32 Wheel;
        FTransform Home = FTransform::Identity;
        bool bVisible = false;
    };

    TrackLab::FReviewClock Clock;
    TrackLab::MotorAudio::FStrikes NextHits;
    int32 SoundSlot = 0;
    TArray<FFrame> Frames;
    TArray<FSlot> Slots;
    TArray<FTransform3f> Poses;
    TArray<uint8> Visible;
    TrackLab::FLivery Livery;
    TWeakObjectPtr<ACameraActor> Lens;
    TWeakObjectPtr<AActor> OldView;
    TWeakObjectPtr<ATrackLabEffects> Weather;
    bool bWet = false;
    TArray<int32> WheelSlots;
    TArray<ATrackLabEffects::FReviewSpray> Spray;
    TArray<TWeakObjectPtr<AActor>> Hidden;
    TArray<TWeakObjectPtr<UProceduralMeshComponent>> Overlays;
    bool bRivalHidden = false, bCut = true;
    int32 Last = INDEX_NONE, Grade = INDEX_NONE;
    float AppliedFilm = -1.f, AppliedBody = -1.f;

    void Bind(ATrackLabDrive& Run, int32 FirstWheel)
    {
        static const FName Keys[] = {TEXT("WheelFL"),TEXT("WheelFR"),TEXT("WheelRL"),TEXT("WheelRR")};
        for (const auto& Pair : Run.Visuals)
        {
            int32 Wheel = INDEX_NONE;
            for (int32 I=0; I<4; ++I) if (Pair.Key==Keys[I]) Wheel=FirstWheel+I;
            if (Wheel!=INDEX_NONE) WheelSlots.Add(Slots.Num());
            Slots.Add(FSlot{Pair.Value.Mesh,Wheel});
        }
        for (const auto& Shadow : Run.AmbientShadows) Slots.Add(FSlot{Shadow.Get(),INDEX_NONE});
        if (Run.PlateFrame.IsValid()) Slots.Add(FSlot{Run.PlateFrame,INDEX_NONE});
    }

    void GatherSpray(double Radius, double OtherRadius, double At)
    {
        // At most 17 batches of eight drops. Sample real recorded times even
        // at low frame rates and across a wrapped buffer, never a future pose.
        Spray.Reset(136);
        for (int32 Tick=int32(At*Clock.Hz); Tick>=0; --Tick)
        {
            const double Born = double(Tick)/Clock.Hz;
            const double Age = At-Born;
            if (Age>=.55) break;
            const auto Pair = Clock.Sample(Born);
            if (Frames[Pair.B].bCut && Pair.A!=Pair.B)
            {
                // Stop at a recovery or pit cut once playback has reached it.
                if (Age>=(1.-Pair.Alpha)*Clock.Span(Pair)) break;
                continue;
            }
            const double Dt = Clock.Span(Pair);
            if (Dt<=0. || Dt>.11) continue;
            for (const int32 Slot : WheelSlots)
            {
                const int32 W = Slots[Slot].Wheel;
                const uint8 Strength = Frames[Pair.A].Spray[W];
                const int32 J = Pair.A*Slots.Num()+Slot, K = Pair.B*Slots.Num()+Slot;
                if (!Strength || !Visible[J] || !Visible[K]) continue;
                const FVector Start = FVector(Poses[J].GetLocation())*.01;
                const FVector Delta = FVector(Poses[K].GetLocation())*.01-Start;
                FVector V = Delta/Dt;
                if (V.SizeSquared()>125.*125.) continue;
                V.Z = 0.;
                FVector Contact = Start+Delta*Pair.Alpha-V.GetSafeNormal()*.11;
                Contact.Z += .068-(W<4 ? Radius : OtherRadius);
                Spray.Add(ATrackLabEffects::FReviewSpray{Contact,V,Age,Tick*8+W,Strength});
            }
        }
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
        Hide(Run.Effects);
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
    if (ReviewData)
    {
        ReviewData->bCut=true;
        ReviewData->NextHits={};
    }
}

// Game thread only. Actual player contacts and separation types survive
// skipped capture ticks. Loose actors are hidden during review, so their
// later Chaos bounces and all radio calls stay off the timeline.
TrackLab::MotorAudio::FStrikes* ATrackLabDrive::CaptureReviewHits()
{
    return ReviewData && bCircuit && !Workshop && !bControlsBlocked && !Review.bActive ?
        &ReviewData->NextHits : nullptr;
}

void ATrackLabDrive::ReadReviewAudio(TrackLab::MotorAudio::FControls& Mix,
                                     TrackLab::MotorAudio::FStrikes& Events) const
{
    auto& D = *ReviewData;
    const int32 At = D.Clock.Sample().A;
    // The slot cursor is anchored at the new pose on entry and every
    // seek. Advance it even while muted. Never fire a future hit early.
    while (D.SoundSlot!=At)
    {
        D.SoundSlot=(D.SoundSlot+1)%D.Clock.Capacity;
        Events.MergeContact(D.Frames[D.SoundSlot].Hits);
    }
    Mix=D.Frames[At].Mix;
    if (Review.Camera!=0)
    {
        Mix.Cabin=0.;
        Mix.Tripod={};
        Mix.Wipe[0]=Mix.Wipe[1]=0.;
    }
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
    Frame.Mix = ATrackLabAudio::DrivingMix(this,1.);
    Frame.Hits = D.NextHits;
    D.NextHits = {};
    const auto* CameraLens = Camera->GetCameraComponent();
    Frame.Lens = FTransform3f(Camera->GetActorTransform());
    Frame.Origin = FVector3f(Car.X*100.,Car.Y*100.,Road.Z*100.);
    Frame.Yaw = float(Car.YawRad);
    Frame.Mode = CameraMode;
    Frame.bInside = bCockpit;
    Frame.Throttle = uint8(FMath::RoundToInt32(255.*FMath::Clamp(double(LastInput.Throttle),0.,1.)));
    Frame.Brake = uint8(FMath::RoundToInt32(255.*FMath::Clamp(double(LastInput.Brake),0.,1.)));
    Frame.Grade = AppliedBroadcast;
    Frame.Fov = CameraLens->FieldOfView;
    Frame.bOrtho = CameraLens->ProjectionMode==ECameraProjectionMode::Orthographic;
    Frame.Width = CameraLens->OrthoWidth;
    Frame.Speed = float(Car.SpeedMps);
    Frame.Film = Wetness;
    Frame.BodyFilm = BodyWater;
    Frame.Runoff = Runoff;
    Frame.RivalRunoff = Rival ? Rival->Runoff : FLinearColor::Transparent;
    Frame.bRaining = bRaining;
    Frame.Drops.Count = 0; // A dry frame can overwrite a wet ring slot.
    if (Effects) Effects->CaptureDrops(Frame.Drops);
    D.bWet |= bRaining || Wetness>0.f || Frame.Drops.Count>0;
    const FVector Wind = Effects ? Effects->WindMps() : FVector::ZeroVector;
    Frame.WindX = int8(FMath::Clamp(Wind.X*16.,-127.,127.));
    Frame.WindY = int8(FMath::Clamp(Wind.Y*16.,-127.,127.));
    // A hidden wheel can reuse a previously wet slot in the ring.
    FMemory::Memzero(Frame.Spray);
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
            if (Wetness>0.f) Frame.WheelSpray(Slot.Wheel,Slot.Wheel<4 ? Car : Rival->Car);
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
    D.SoundSlot = D.Clock.Sample().A;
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
    if (Audio) Audio->SilenceReview();
    auto& D = *ReviewData;
    for (const auto& Slot : D.Slots)
        if (auto* Mesh=Slot.Mesh.Get())
        {
            Mesh->SetWorldTransform(Slot.Home);
            if (Mesh->GetVisibleFlag()!=Slot.bVisible) Mesh->SetVisibility(Slot.bVisible,true);
        }
    for (auto& Item : D.Hidden) if (Item.IsValid()) Item->SetActorHiddenInGame(false);
    for (auto& Item : D.Overlays) if (Item.IsValid()) Item->SetHiddenInGame(false);
    HideHelmet(bCockpit);
    D.Hidden.Reset();
    D.Overlays.Reset();
    if (IsValid(Rival)) Rival->SetActorHiddenInGame(D.bRivalHidden);
    if (IsValid(Driver) && (D.OldView.IsValid() || IsValid(Camera)) && Driver->GetViewTarget()==D.Lens.Get())
        Driver->SetViewTarget(D.OldView.IsValid() ? D.OldView.Get() : Camera.Get());
    if (D.Weather.IsValid()) D.Weather->Destroy();
    D.Weather.Reset();
    if (D.Lens.IsValid()) D.Lens->Destroy();
    D.Lens.Reset();
    D.AppliedFilm=D.AppliedBody=-1.f;
    if (GetWorld() && !GetWorld()->bIsTearingDown && (!Rival || IsValid(Rival)))
    {
        RefreshWeather();
        ApplyRunoff(Runoff,CameraMode==3);
        if (Rival) Rival->ApplyRunoff(Rival->Runoff);
    }
}

void ATrackLabDrive::PauseReview()
{
    if (!Review.bActive || !ReviewData) return;
    ReviewData->Clock.Toggle();
    if (!ReviewData->Clock.bPlaying && Audio) Audio->SilenceReview();
    ReviewData->SoundSlot = ReviewData->Clock.Sample().A;
    DrawReview(ReviewData->Clock.Cursor==0.);
}

void ATrackLabDrive::SeekReview(double Seconds)
{
    if (!Review.bActive || !ReviewData) return;
    ReviewData->Clock.Seek(Seconds);
    if (Audio) Audio->SilenceReview();
    ReviewData->SoundSlot = ReviewData->Clock.Sample().A;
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
    // A recorded camera cut holds the whole frame. Advancing the car,
    // wheels or blade under a stationary cockpit lens moves the eye out
    // of its seat. Chase and overhead ignore cuts in the recorded lens.
    const auto Cut = [this](const auto& X,const auto& Y)
    {
        return Y.bCut || (Review.Camera==0 && (X.Mode!=Y.Mode || X.bInside!=Y.bInside || X.bOrtho!=Y.bOrtho ||
            FVector3f::DistSquared(X.Lens.GetLocation(),Y.Lens.GetLocation())>4000000.f));
    };
    const bool bHold = Cut(A,B);
    const float T = bHold ? 0.f : float(Pair.Alpha);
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
    if (D.AppliedFilm!=A.Film || D.AppliedBody!=A.BodyFilm)
    {
        D.AppliedFilm=A.Film;
        D.AppliedBody=A.BodyFilm;
        RefreshWeather(A.Film,A.BodyFilm);
    }
    if (A.BodyFilm>0.f)
    {
        const float Mix = B.BodyFilm>0.f ? T : 0.f;
        ApplyRunoff(FMath::Lerp(A.Runoff,B.Runoff,Mix),Review.Camera==0 && A.Mode==3);
        if (Rival) Rival->ApplyRunoff(FMath::Lerp(A.RivalRunoff,B.RivalRunoff,Mix));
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
    SpeedBlur(Lens->PostProcessSettings,float(Review.SpeedMps),Review.Camera==0 ? A.Mode : 0,Grade/8);
    Review.bCockpitView = Review.Camera==0 && A.bInside;
    HideHelmet(Review.bCockpitView);
    Review.Gear = A.Mix.Gear;
    Review.Rpm = float(FMath::Lerp(A.Mix.Rpm,B.Mix.Rpm,T));
    Review.Throttle = A.Throttle/255.f;
    Review.Brake = A.Brake/255.f;
    const bool bMap = Review.Camera==0 && A.bOrtho;
    Lens->SetProjectionMode(bMap ? ECameraProjectionMode::Orthographic : ECameraProjectionMode::Perspective);
    // Keep the entire length in view at ultrawide aspect ratios as well.
    Lens->bOverrideAspectRatioAxisConstraint=bMap || Review.Camera==2;
    if (Lens->bOverrideAspectRatioAxisConstraint)
        Lens->SetAspectRatioAxisConstraint(AspectRatio_MaintainYFOV);
    if (bMap)
    {
        Lens->SetAutoCalculateOrthoPlanes(false);
        Lens->SetUpdateOrthoPlanes(false);
        Lens->SetOrthoNearClipPlane(80.f);
        Lens->SetOrthoFarClipPlane(180000.f);
    }
    if ((bSeek || (D.Last!=INDEX_NONE && Pair.A!=D.Last && Cut(D.Frames[D.Last],A))) &&
        IsValid(Driver) && Driver->PlayerCameraManager) Driver->PlayerCameraManager->SetGameCameraCutThisFrame();
    D.Last=Pair.A;
    if (Review.Camera==0)
    {
        FTransform3f Pose;
        Pose.Blend(A.Lens,B.Lens,T);
        D.Lens->SetActorTransform(FTransform(Pose));
        Lens->SetFieldOfView(FMath::Lerp(A.Fov,B.Fov,T));
        if (bMap) Lens->SetOrthoWidth(FMath::Lerp(A.Width,B.Width,T));
    }
    else
    {
        const FVector Origin(FMath::Lerp(A.Origin,B.Origin,T));
        const double Yaw=FMath::Lerp(A.Yaw,B.Yaw,T);
        const FVector Forward(std::cos(Yaw),std::sin(Yaw),0.);
        const double Rig=FMath::Max(1.,Car.Spec.HalfLength/2.42);
        const bool bChase=Review.Camera==1;
        const FVector Eye=Origin+Rig*((bChase ? -780. : -160.)*Forward+FVector(0,0,bChase ? 320. : 1700.));
        // The transport bar occupies the lower 18.5% at 16:10. Look
        // behind centre overhead so even truck tail lamps stay clear.
        const FVector Target=Origin+Rig*((bChase ? 70. : -85.)*Forward+FVector(0,0,bChase ? 48. : 85.));
        D.Lens->SetActorLocationAndRotation(Eye,(Target-Eye).Rotation());
        Lens->SetFieldOfView(bChase ? 66.f : 54.f);
    }

    if (!FApp::CanEverRender()) return;
    if (!D.bWet) return;
    if (!D.Weather.IsValid() && !bMap)
        D.Weather = GetWorld()->SpawnActor<ATrackLabEffects>();
    if (auto* Weather = D.Weather.Get())
    {
        Weather->SetActorHiddenInGame(bMap);
        if (bMap) return;
        const FTransform View = D.Lens->GetActorTransform();
        const double Dt = D.Clock.Span(Pair);
        FVector Motion = FVector::ZeroVector;
        if (Dt>0. && !bHold)
        {
            const FVector3f Delta = Review.Camera==0 ? B.Lens.GetLocation()-A.Lens.GetLocation() : B.Origin-A.Origin;
            Motion = (FVector(Delta)*(.01/Dt)).GetClampedToMaxSize(125.);
        }
        float Backlight = 0.f;
        if (const auto* Sun = CircuitSun.Get())
        {
            const double Facing = FVector::DotProduct(View.GetUnitAxis(EAxis::X),-Sun->GetForwardVector());
            Backlight = float(FMath::SmoothStep(.55,1.,Facing))*(1.f-.74f*A.Film);
        }
        const double WeatherTime = bHold ? FMath::Max(0.,Review.Seconds-Pair.Alpha*Dt) : Review.Seconds;
        D.GatherSpray(Car.Spec.WheelRadius,IsValid(Rival) ? Rival->Car.Spec.WheelRadius : 0.,WeatherTime);
        Weather->DrawReviewWeather(View,Motion,FVector(A.WindX,A.WindY,0.)/16.,A.Origin.Z*.01,
                                   WeatherTime,A.bRaining ? 1.f : 0.f,Backlight,D.Spray,A.Drops,B.Drops,T);
    }
}
