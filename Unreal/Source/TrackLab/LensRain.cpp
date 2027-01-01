#include "TrackLabDrive.h"
#include "GlassWiper.h"

#include "Camera/CameraActor.h"
#include "Camera/CameraComponent.h"
#include "Components/StaticMeshComponent.h"
#include "Engine/LocalPlayer.h"
#include "GameFramework/PlayerController.h"
#include "HAL/IConsoleManager.h"
#include "Materials/MaterialInterface.h"
#include "ProceduralMeshComponent.h"
#include "SceneView.h"
#include <algorithm>
#include <cmath>

// Port of the tagged Editor/LensRain.cs. Advance simulation only while the
// live camera runs. Surface wetness belongs to the road, never to the lens.
namespace TrackLab::Glass
{
constexpr int Capacity=154;
struct FSample { float X, Y, Z; };
struct FBead
{
    float X, Y, Radius, Slant, Trail, Opacity, Shape;
};

float Fraction(float V) { return V-std::floor(V); }

FSample Noise(float I,float J)
{
    float X=Fraction(I*.1031f), Y=Fraction(J*.1030f), Z=Fraction(I*.0973f);
    const float D=X*(Y+33.33f)+Y*(Z+33.33f)+Z*(X+33.33f);
    X+=D; Y+=D; Z+=D;
    return {Fraction((X+Y)*Z),Fraction((X+Z)*Y),Fraction((Y+Z)*X)};
}

float Smooth(float A,float B,float Value)
{
    const float T=std::clamp((Value-A)/(B-A),0.f,1.f);
    return T*T*(3.f-2.f*T);
}

struct FFilm
{
    double Clock=0.;
    float Water=0.f;
    float Rush=0.f;

    void Step(float Seconds,float Rain,float Speed,bool bMounted,bool bReduced)
    {
        const float Dt=std::clamp(Seconds,0.f,.1f);
        Rush=bMounted && !bReduced ? Smooth(4.f,74.f,Speed) : 0.f;
        Water=Rain>=Water ? Rain : Rain+(Water-Rain)*std::exp(-Dt*(.85f+.35f*Rush));
        if (Water<.007f) Water=Rain;
        if (Water>0.f) Clock+=Dt*(bReduced ? .28f : .8f+.85f*Rush);
    }

    bool Sample(int Index,int Feed,float Width,float Height,bool bReduced,FBead& B) const
    {
        const float Id=float(Index+1);
        const auto Seed=Noise(Id,float(Feed+17));
        const double Life=Clock*(.12+.22*Seed.X)+Seed.Y;
        const float Age=float(Life-std::floor(Life));
        const float Fade=Smooth(.52f,1.f,Age);
        const float Threshold=Seed.Z*.92f;
        const float Birth=Smooth(Threshold,Threshold+.08f,Water)*Smooth(0.f,.12f,Age)*(1.f-Fade);
        if (Birth<.004f) return false;
        const auto Spot=Noise(Id+Feed*23.f,float(std::floor(Life)+9.));
        const auto Shape=Noise(Id+31.f,float(std::floor(Life)+3.));
        const float Size=Spot.Z*Spot.Z;
        const float Growth=.80f+.25f*Smooth(0.f,.48f,Age)-.35f*Fade;
        const float Radius=(1.05f+7.5f*Size)*(.72f+.28f*Water)*Growth;
        const float Run=Smooth(.47f,.92f,Size)*Smooth(.18f,1.f,Age);
        const float Slant=(Shape.X-.5f)*.20f+(Spot.X-.5f)*Rush*.35f;
        const float Drift=(Age*(12.f+22.f*Shape.Y+26.f*Size)+Run*(26.f+58.f*Shape.Z))*(bReduced ? .35f : 1.f);
        const float X=Spot.X*1.04f-.02f+Slant*Drift/Width;
        const float Y=Spot.Y*1.04f-.07f+Drift/Height;
        const float Trail=Run*(2.5f+3.8f*Shape.Z)*(bReduced ? .4f : 1.f);
        if (X<-.02f || X>1.02f || Y<-.02f || Y>1+(1.5f+Trail)*Radius/Height) return false;
        const float U=X-.5f,V=(Y-.53f)*.88f;
        const float Visibility=Birth*Smooth(.20f,.43f,std::sqrt(U*U+V*V));
        if (Visibility<.004f) return false;
        B={X,Y,Radius,Slant,Trail,Visibility,Shape.X};
        return true;
    }
};
}

struct ATrackLabDrive::FLensState
{
    // Project the curved GT blade into lens slopes once. A bead inside a
    // swept triangle inherits its interpolated motor position. No render
    // target, per-frame scene query or second visible blade is required.
    struct FGTPath
    {
        static constexpr int32 Strokes=24, Segments=6;
        FVector2D Edge[Strokes+1][Segments+1];

        FGTPath(const FTransform& CarToLens,const FVector& Pivot)
        {
            // Every seventh ring of GT | Wiper edge, centimetres in the chassis.
            const FVector Points[Segments+1] = {
                {87.7695,8.5089,79.4751},{77.6469,3.9835,87.3562},{67.3419,-.3660,94.7661},
                {56.8988,-4.4749,101.4800},{46.3621,-8.2573,107.4029},
                {35.7763,-11.6324,112.5841},{25.1856,-14.5505,117.2053}};
            for (int32 I=0; I<=Strokes; ++I)
            {
                const FQuat Spin=BladeRotation(double(I)/Strokes);
                for (int32 J=0; J<=Segments; ++J)
                {
                    const FVector Q=CarToLens.TransformPosition(Pivot+Spin.RotateVector(Points[J]-Pivot));
                    Edge[I][J]=FVector2D(Q.Y/Q.X,Q.Z/Q.X);
                }
            }
        }

        double SweepAt(const FVector2D& P) const
        {
            // A and B share a stroke. Return the weight of the opposite vertex.
            auto Weight=[P](FVector2D A,FVector2D B,FVector2D C)
            {
                const double Area=(B-A)^(C-A);
                if (FMath::Abs(Area)<1.e-12) return -1.;
                const double V=((B-A)^(P-A))/Area;
                if (V<-.0002 || V>1.0002) return -1.;
                const double U=((P-A)^(C-A))/Area;
                return U>=-.0002 && U+V<=1.0002 ? FMath::Clamp(V,0.,1.) : -1.;
            };
            for (int32 I=0; I<Strokes; ++I)
                for (int32 J=0; J<Segments; ++J)
                {
                    const auto* A=&Edge[I][J];
                    const auto* B=&Edge[I+1][J];
                    const double F=Weight(A[0],A[1],B[0]);
                    if (F>=0.) return (I+F)/Strokes;
                    const double R=Weight(B[0],B[1],A[1]);
                    if (R>=0.) return (I+1.-R)/Strokes;
                }
            return -1.;
        }
    };
    TUniquePtr<FGTPath> GTPath;
    TrackLab::Glass::FFilm Film;
    TrackLab::Glass::FWiper Wiper;
    TWeakObjectPtr<UProceduralMeshComponent> Mesh;
    TArray<FVector> Positions;
    TArray<FVector2D> Local,Radius;
    TArray<FColor> Colors;
    bool bTried=false;

    UProceduralMeshComponent* Prepare(ACameraActor* GlassCamera)
    {
        if (bTried) return Mesh.Get();
        bTried=true;
        const TCHAR* Path=TEXT("/Game/Inspection/Effects/LensRain.LensRain");
        auto* Material=LoadObject<UMaterialInterface>(nullptr,Path,nullptr,LOAD_Quiet | LOAD_NoWarn);
        if (!Material) return nullptr;

        auto* Sheet=NewObject<UProceduralMeshComponent>(GlassCamera);
        Sheet->SetupAttachment(GlassCamera->GetCameraComponent());
        Sheet->SetCanEverAffectNavigation(false);
        Sheet->SetCollisionEnabled(ECollisionEnabled::NoCollision);
        Sheet->SetGenerateOverlapEvents(false);
        Sheet->SetCastShadow(false);
        Sheet->SetReceivesDecals(false);
        Sheet->SetHiddenInSceneCapture(true);
        Sheet->SetVisibleInRayTracing(false);
        Sheet->SetTranslucentSortPriority(500);
        Sheet->SetVisibility(false);
        Sheet->SetMaterial(0,Material);

        constexpr int32 N=(TrackLab::Glass::Capacity+1)*4; // Last quad is the cabin blade.
        Positions.Init(FVector::ZeroVector,N);
        Local.Init(FVector2D::ZeroVector,N);
        Radius.Init(FVector2D::ZeroVector,N);
        Colors.Init(FColor::Transparent,N);
        TArray<int32> Indices;
        Indices.Reserve(TrackLab::Glass::Capacity*6);
        for (int32 I=0;I<N;I+=4) Indices.Append({I,I+1,I+2,I+2,I+1,I+3});
        Sheet->CreateMeshSection(0,Positions,Indices,{},Local,Radius,{},{},Colors,{},false);
        GlassCamera->AddInstanceComponent(Sheet);
        Sheet->RegisterComponent();
        Mesh=Sheet;
        return Sheet;
    }

    // Hide the physical assembly only while its cockpit substitute is actually
    // drawn. Keep component visibility intact for recorded exterior views.
    TWeakObjectPtr<UStaticMeshComponent> HiddenWipers;
    void Substitute(UStaticMeshComponent* Parked)
    {
        if (HiddenWipers.Get()==Parked) return;
        if (auto* Previous=HiddenWipers.Get()) Previous->SetHiddenInGame(false);
        if (Parked) Parked->SetHiddenInGame(true);
        HiddenWipers=Parked;
    }

    void Hide()
    {
        Substitute(nullptr);
        if (auto* Sheet=Mesh.Get(); Sheet && Sheet->IsVisible()) Sheet->SetVisibility(false);
    }
};

float ATrackLabDrive::WiperSweep() const
{
    using TrackLab::Glass::FWiper;
    if (!LensState || LensState->Wiper.IsParked() || Review.bActive || Workshop || bSelecting) return 0.f;
    return (LensState->Wiper.Angle-FWiper::ParkAngle)/(FWiper::FarAngle-FWiper::ParkAngle);
}

void ATrackLabDrive::HideLensDrops(bool bClear)
{
    if (!LensState) return;
    LensState->Hide();
    if (bClear) { LensState->Film={}; LensState->Wiper={}; }
}

void ATrackLabDrive::UpdateLensDrops(float Seconds)
{
    if (!bRaining && !LensState) return;
    if (bIsRival || !Camera || !Driver || bScriptedBenchmark || Workshop || bSelecting ||
        Recovery.Committed() || ServiceTime>=0. || bWatchWildlife || bGroundCheck || Review.bActive ||
        Driver->GetViewTarget()!=Camera.Get())
    {
        HideLensDrops();
        return;
    }
    if (!LensState) LensState=MakeShared<FLensState>();
    FLensState& State=*LensState;
    const bool bCabin=CabinActive();
    const bool bMounted=CameraMode==0 || CameraMode==3 || CockpitActive();
    // Keep the motor in phase when looking at a different camera.
    if (HasScreen(CarId))
    {
        const float Previous=WiperSweep();
        State.Wiper.Step(Seconds,bRaining);
        // PositionVehicle ran before the motor advanced. Also move during countdown.
        if (Previous!=WiperSweep()) PositionWiper();
    }
    State.Film.Step(Seconds,bRaining ? 1.f : 0.f,float(Car.SpeedMps),bMounted,bReduceMotion);
    auto* View=Camera->GetCameraComponent();
    static const auto* Quality=IConsoleManager::Get().FindConsoleVariable(TEXT("sg.EffectsQuality"));
    const int32 Tier=Quality ? Quality->GetInt() : 2;
    // The cockpit blade shares the sheet with the optional optical effect.
    // Keep its motor visible until it parks, even on Low or with drops off.
    const bool bDrops=bLensDrops && Tier>0 && State.Film.Water>0.f;
    const auto* Blade=bCabin && CarId==TEXT("GT") ? Visuals.Find(TEXT("Wiper")) : nullptr;
    const bool bOverlay=bCabin && !Blade && !State.Wiper.IsParked();
    if ((!bDrops && !bOverlay) || View->ProjectionMode!=ECameraProjectionMode::Perspective)
    {
        State.Hide();
        return;
    }

    int32 W=0,H=0;
    Driver->GetViewportSize(W,H);
    auto* Player=Driver->GetLocalPlayer();
    if (!Player || W<1 || H<1) { State.Hide(); return; }
    auto* Sheet=State.Prepare(Camera.Get());
    if (!Sheet) { State.Hide(); return; }

    // Project in lens-local space. Using the engine's axis constraint prevents
    // sliding or stretching when TV cuts change focal length or aspect ratio.
    FMinimalViewInfo Info;
    Info.FOV=View->FieldOfView;
    Info.AspectRatio=View->AspectRatio;
    Info.bConstrainAspectRatio=false;
    FSceneViewProjectionData Projection;
    const FIntRect Rect(0,0,W,H);
    Projection.SetViewRectangle(Rect);
    FMinimalViewInfo::CalculateProjectionMatrixGivenViewRectangle(Info,Player->AspectRatioAxisConstraint,Rect,Projection);
    const double Depth=bCabin ? 16. : 40.;
    const double SpanY=2.*Depth/Projection.ProjectionMatrix.M[0][0];
    const double SpanZ=2.*Depth/Projection.ProjectionMatrix.M[1][1];
    const float Scale=FMath::Min(W/1280.f,H/800.f);
    const float Width=W/Scale, Height=H/Scale;

    const bool bTV=CameraMode==2;
    const int32 Feed=bTV ? 1+(bCircuit ? FMath::FloorToInt(Road.DistanceM/65.)%83 : 0) : 0;
    const int32 Count=!bDrops ? 0 : Tier==1 ? 104 : TrackLab::Glass::Capacity;
    // Anchor the swept area to the 90-degree cockpit projection, so changes
    // of aspect ratio do not move the spindle relative to the dashboard.
    const float GlassScale=.38f*float(SpanY/SpanZ);
    if (Blade && !State.GTPath)
        State.GTPath=MakeUnique<FLensState::FGTPath>(
            ChassisFrame.GetRelativeTransform(Camera->GetActorTransform()),Blade->Centre);
    const float SpindleX=.53f;
    const float SpindleY=.5f+.124f*float(SpanY/SpanZ);
    int32 Vertex=0;
    for (int32 I=0;I<(bTV ? Count*2/3 : Count);++I)
    {
        TrackLab::Glass::FBead B;
        if (!State.Film.Sample(I,Feed,Width,Height,bReduceMotion,B)) continue;
        if (bCabin)
        {
            // Invert the projected blade geometry, including constrained views.
            const float X=(B.X-SpindleX)*float(SpanY/SpanZ)/GlassScale;
            const float Y=(SpindleY-B.Y)/GlassScale;
            const float Border=TrackLab::Glass::Smooth(.03f,.12f,Y)*
                (1.f-TrackLab::Glass::Smooth(.99f,1.22f,std::abs(X)));
            const FVector2D Ray((B.X-.5)*SpanY/Depth,(.5-B.Y)*SpanZ/Depth);
            B.Opacity*=Border*(Blade ? State.Wiper.Refill(State.GTPath->SweepAt(Ray)) : State.Wiper.Amount(X,Y));
            if (B.Opacity<.004f) continue;
        }
        const FColor Shape=FLinearColor(B.Opacity,B.Trail/8.f,B.Shape,1.f).ToFColor(false);
        const FVector2D R(B.Radius/Width,B.Radius/Height);
        for (int32 K=0;K<4;++K)
        {
            const float X=(K&1) ? 1.325f : -1.325f;
            const float Y=(K&2) ? 1.5f : -1.5f-B.Trail;
            const double U=B.X+(X+Y*B.Slant)*R.X;
            const double V=B.Y+Y*R.Y;
            State.Positions[Vertex]=FVector(Depth,SpanY*(U-.5),SpanZ*(.5-V));
            State.Local[Vertex]=FVector2D(X,Y);
            State.Radius[Vertex]=R;
            State.Colors[Vertex++]=Shape;
        }
    }
    const auto* RestAssembly=bOverlay ? Visuals.Find(TEXT("ParkedWipers")) : nullptr;
    State.Substitute(RestAssembly ? RestAssembly->Mesh : nullptr);
    if (bOverlay)
    {
        const double C=std::cos(State.Wiper.Angle), S=std::sin(State.Wiper.Angle);
        for (int32 K=0; K<4; ++K)
        {
            const double T=(K&1) ? TrackLab::Glass::FWiper::Outer+.012 : 0.;
            const double Side=(K&2) ? .046 : -.02;
            const double X=(SpindleX-.5)*SpanY+GlassScale*SpanZ*(C*T-S*Side);
            const double Z=(.5-SpindleY)*SpanZ+GlassScale*SpanZ*(S*T+C*Side);
            State.Positions[Vertex]=FVector(Depth,X,Z);
            State.Local[Vertex]=FVector2D(T,Side);
            State.Radius[Vertex]=FVector2D(-1.,0.);
            State.Colors[Vertex++]=FColor::White;
        }
    }
    if (!Vertex) { State.Hide(); return; }
    // A fixed index buffer, no collision, no full-screen procedural shader.
    for (;Vertex<State.Positions.Num();++Vertex) State.Positions[Vertex]=State.Positions[0];
    Sheet->UpdateMeshSection(0,State.Positions,{},State.Local,State.Radius,{},{},State.Colors,{});
    if (!Sheet->IsVisible()) Sheet->SetVisibility(true);
}
