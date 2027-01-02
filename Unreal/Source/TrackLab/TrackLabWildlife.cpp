#include "TrackLabWildlife.h"

#include "TrackLabCircuit.h"
#include "Components/StaticMeshComponent.h"
#include "Engine/StaticMesh.h"
#include "Misc/CommandLine.h"
#include "Misc/Parse.h"

namespace TrackLab::Wildlife
{
// Check both branches and the pit apron. Escape paths lead away from the
// racing surface, including when a tight bend doubles back on itself.
static bool ClearVerge(const FVector& Start, const FVector& Escape)
{
    for (const FRaceRoute Route : {FRaceRoute{false},FRaceRoute{true}})
    for (int32 I=0; I<=10; ++I)
    {
        const FVector At = Start+Escape*(2.*I);
        const auto P = Route.Project(At.X,At.Y);
        const double Extra = P.OffsetM>0. ? Route.PitExtensionM(P.DistanceM) : 0.;
        if (FMath::Abs(P.OffsetM)<P.HalfWidth+Extra+4.) return false;
        if (P.DistanceM<64. || P.DistanceM>Route.LengthM()-140.) return false;
    }
    return true;
}
}

ATrackLabWildlife::ATrackLabWildlife()
{
    SetRootComponent(CreateDefaultSubobject<USceneComponent>(TEXT("Habitat")));
}

void ATrackLabWildlife::ClearGroup()
{
    for (UStaticMeshComponent* Part : Pieces) if (Part) Part->DestroyComponent();
    Pieces.Reset();
    Group.Reset();
}

bool ATrackLabWildlife::CreateAnimal(FAnimal& Animal)
{
    auto Attach = [&](const TCHAR* Name, FVector Pivot, USceneComponent* Parent = nullptr)
    {
        const FString Path = FString::Printf(TEXT("/Game/Inspection/Racers/Wildlife/StaticMeshes/%s.%s"),Name,Name);
        UStaticMesh* Asset = LoadObject<UStaticMesh>(nullptr,*Path,nullptr,LOAD_Quiet|LOAD_NoWarn);
        if (!Asset) return static_cast<UStaticMeshComponent*>(nullptr);
        auto* Part = NewObject<UStaticMeshComponent>(this);
        Part->SetMobility(EComponentMobility::Movable);
        Part->SetStaticMesh(Asset);
        Part->SetCollisionEnabled(ECollisionEnabled::NoCollision);
        Part->SetGenerateOverlapEvents(false);
        Part->SetCanEverAffectNavigation(false);
        Part->SetupAttachment(Parent ? Parent : (Animal.Body ? Animal.Body : GetRootComponent()));
        Part->SetRelativeLocation(Pivot);
        Part->RegisterComponent();
        Pieces.Add(Part);
        return Part;
    };
    Animal.Body = Attach(bBeaver ? TEXT("Beaver") : TEXT("Jackdaw"),FVector::ZeroVector);
    if (!Animal.Body) return false;
    if (!bBeaver)
    {
        Animal.Folded = Attach(TEXT("JackdawFolded"),FVector::ZeroVector);
        Animal.Wings[0] = Attach(TEXT("JackdawL"),FVector(1.,-3.5,13.));
        Animal.Wings[1] = Attach(TEXT("JackdawR"),FVector(1.,3.5,13.));
        if (!Animal.Folded || !Animal.Wings[0] || !Animal.Wings[1]) return false;
        // The wing meshes end at the carpus. Hand pivots are in shoulder
        // space, from the two rest origins in race_wildlife.py (centimetres).
        Animal.Head = Attach(TEXT("JackdawHead"),FVector(4.4,0.,15.2));
        Animal.Hands[0] = Attach(TEXT("JackdawHandL"),FVector(-.3,-13.45,1.2),Animal.Wings[0]);
        Animal.Hands[1] = Attach(TEXT("JackdawHandR"),FVector(-.3,13.45,1.2),Animal.Wings[1]);
        if (!Animal.Head || !Animal.Hands[0] || !Animal.Hands[1]) return false;
        for (auto* Wing : Animal.Wings) Wing->SetVisibility(false,true);
    }
    else
    {
        Animal.Head = Attach(TEXT("BeaverHead"),FVector(24.,0.,22.));
        Animal.Tail = Attach(TEXT("BeaverTail"),FVector(-26.,0.,11.));
        if (!Animal.Head || !Animal.Tail) return false;
        const TCHAR* Keys[] = {TEXT("BeaverFL"),TEXT("BeaverFR"),TEXT("BeaverRL"),TEXT("BeaverRR")};
        for (int32 I=0; I<4; ++I)
        {
            Animal.Legs[I] = Attach(Keys[I],FVector(I<2 ? 17. : -17.,I%2 ? 10. : -10.,12.));
            if (!Animal.Legs[I]) return false;
        }
    }
    return true;
}

bool ATrackLabWildlife::Start(const TrackLab::FRaceRoute& Route, ATrackLabCircuit* Venue)
{
    ClearGroup();
    Ground = Venue;
    Clock = 0.;
    FleeAt = -1.;
    if (!Venue) return false;
    FRandomStream Random;
    int32 Seed = 0;
#if !UE_BUILD_SHIPPING
    bForced = FParse::Value(FCommandLine::Get(),TEXT("TrackLabWildlifeSeed="),Seed);
#endif
    if (bForced) Random.Initialize(Seed);
    else Random.GenerateNewSeed();
    // Negative seeds replay the natural encounter rate. Non-negative seeds
    // force a known inspection station for comparing flight and stride.
    const bool bInspection = bForced && Seed>=0;
    const double Roll = Random.FRand();
    if (!bInspection && Roll>=.205)
    {
        if (bForced) UE_LOG(LogTemp,Display,TEXT("TrackLabWildlife seed=%d count=0 quiet=1"),Seed);
        return false;
    }
    bBeaver = bInspection && (Seed&1)!=0;
    const int32 Count = bBeaver ? 1 : Random.RandRange(2,5);
    for (int32 Attempt=0; Attempt<8; ++Attempt)
    {
        Group.Reset();
        const double Station = bInspection && !Attempt ? 96. : 120.+Random.FRand()*(Route.LengthM()-310.);
        const double Side = (bInspection && !Attempt) || Random.FRand()<.5f ? -1. : 1.;
        const auto P = Route.Sample(Station);
        const FVector Along(FMath::Cos(P.YawRad),FMath::Sin(P.YawRad),0.);
        const FVector Away = Side*FVector(-Along.Y,Along.X,0.);
        // Position the whole group outside both the lane and the 14.5 m safety rail.
        const FVector Centre = FVector(P.X,P.Y,0.)+Away*(FMath::Max(14.5,P.HalfWidth)+Random.FRandRange(2.2f,4.2f));
        for (int32 I=0; I<Count; ++I)
        {
            FAnimal A;
            A.StartM = Centre+Along*(1.15*(I-.5*(Count-1)))+Away*Random.FRandRange(-.7f,.7f);
            const double Spread = bBeaver ? Random.FRandRange(-.65f,.65f) :
                .265*(I-.5*(Count-1))+Random.FRandRange(-.11f,.11f);
            A.Escape = (Away+Along*Spread).GetSafeNormal();
            if (!TrackLab::Wildlife::ClearVerge(A.StartM,A.Escape)) break;
            A.StartM.Z = Venue->GroundZMetres(A.StartM.X,A.StartM.Y);
            A.Rate = Random.FRandRange(.89f,1.13f);
            A.Phase = Random.FRand()*UE_DOUBLE_TWO_PI;
            A.Delay = I*.055;
            A.Look = Random.FRandRange(-112.f,112.f);
            Group.Add(A);
        }
        if (Group.Num()!=Count) continue;
        for (auto& A : Group)
        {
            if (!CreateAnimal(A))
            {
                ClearGroup();
                if (bForced) UE_LOG(LogTemp,Warning,TEXT("TrackLabWildlife missing mesh"));
                return false;
            }
            Pose(A,-1.);
        }
        if (bForced) UE_LOG(LogTemp,Display,TEXT("TrackLabWildlife seed=%d species=%s count=%d station_m=%.1f side=%.0f"),
            Seed,bBeaver ? TEXT("beaver") : TEXT("jackdaw"),Count,Station,Side);
        return true;
    }
    Group.Reset();
    return false;
}

void ATrackLabWildlife::Pose(FAnimal& A, double Age)
{
    const double T = FMath::Max(0.,Age);
    const double Turn = FMath::SmoothStep(0.,bBeaver ? .42 : .22,T);
    const double Idle = (1.-Turn)*FMath::Sin(Clock*A.Rate*2.7+A.Phase);
    double Yaw = A.Escape.Rotation().Yaw + A.Look*(1.-Turn);
    double Pitch = 0.;
    FVector At = A.StartM;
    if (bBeaver)
    {
        const double Speed = 2.8*A.Rate;
        At += A.Escape*(Speed*(T-.36*(1.-FMath::Exp(-T/.36))));
        const double Stride = T*A.Rate*UE_DOUBLE_TWO_PI*4.25;
        const double Swing = Turn*FMath::Sin(Stride);
        auto Height = [&](double D)
        {
            return Ground->GroundZMetres(At.X+D*A.Escape.X,At.Y+D*A.Escape.Y);
        };
        At.Z = Height(0.)+.014*Swing*Swing;
        Pitch = FMath::RadiansToDegrees(FMath::Atan2(Height(.3)-Height(-.3),.6));
        for (int32 I=0; I<4; ++I)
            A.Legs[I]->SetRelativeRotation(FRotator((I==0 || I==3 ? 32. : -32.)*Swing,0.,0.));
        A.Head->SetRelativeRotation(FRotator(6.*Idle+3.*Turn,-23.*Idle,0.));
        A.Tail->SetRelativeRotation(FRotator(-7.*Turn,8.*Swing+3.*Idle,0.));
    }
    else
    {
        if (Age>=0. && !A.bAirborne)
        {
            A.bAirborne = true;
            A.Folded->SetVisibility(false);
            for (auto* Wing : A.Wings) Wing->SetVisibility(true,true);
        }
        if (A.bAirborne)
        {
            // A quicker first pair of wingbeats gives way to occasional glides.
            // The hand sweeps aft and folds under the wrist on the return
            // stroke. Open it through the downstroke and into a glide.
            const double Open = FMath::SmoothStep(0.,.072,T);
            const double Phase = UE_DOUBLE_TWO_PI*A.Rate*(4.8*T+.67*(1.-FMath::Exp(-2.6*T)));
            const double Cycle = Phase-.19*FMath::Sin(Phase)-1.21*(1.-Open);
            const double Flap = FMath::Cos(Cycle);
            const double Recovery = .5-.5*FMath::Sin(Cycle);
            const double Glide = FMath::SmoothStep(.86,1.43,T)*
                FMath::SmoothStep(.43,.88,FMath::Sin(3.76*T*A.Rate+A.Phase));
            const double Amp = (53.-17.*FMath::SmoothStep(0.,1.5,T))*(1.-.94*Glide);
            const double Roll = 8.+(1.-Open)*24.+Open*Amp*Flap;
            const double Sweep = 35.*(1.-Open)+4.+8.*Recovery*(1.-Glide);
            const double Twist = (7.*Recovery-4.)*(1.-Glide);
            const double Steer = 4.*FMath::Sin(T*2.7+A.Phase)*Open;
            A.Wings[0]->SetRelativeRotation(FRotator(Twist,-Sweep,Roll+Steer));
            A.Wings[1]->SetRelativeRotation(FRotator(Twist,Sweep,-Roll+Steer));
            const double Flex = Recovery*Recovery*(1.-Glide);
            const double Fold = 20.*(1.-Open)+22.*Flex;
            const double Lag = 6.*FMath::Sin(Cycle)*(1.-Glide)-20.*Flex-14.*(1.-Open);
            A.Hands[0]->SetRelativeRotation(FRotator(9.*Flex,-Fold,Lag));
            A.Hands[1]->SetRelativeRotation(FRotator(9.*Flex,Fold,-Lag));
            At += A.Escape*(A.Rate*10.8*(T-.33*(1.-FMath::Exp(-T/.33))));
            At.Z += 3.7*T + .009*Open*(1.-Glide)*(1.-Flap);
            Pitch = -15.+27.*FMath::Exp(-T*2.)+.89*Flap*(1.-Glide);
            A.Head->SetRelativeRotation(FRotator(-.63*Pitch*Turn-17.*FMath::Pow(FMath::Max(0.,Idle),6.),
                26.*Idle+3.*Turn*FMath::Sin(T*3.1+A.Phase),3.*Idle));
        }
        else
        {
            // Scan with the head, keeping the planted toes nearly still.
            const double Peck = FMath::Pow(FMath::Max(0.,Idle),6.);
            A.Head->SetRelativeRotation(FRotator(-17.*Peck,26.*Idle,3.*Idle));
        }
    }
    A.Body->SetWorldLocationAndRotation(At*100.,FRotator(Pitch,Yaw,0.));
}

FVector ATrackLabWildlife::ViewTarget() const
{
    for (const auto& A : Group)
        if (!A.bGone) return A.Body->GetComponentLocation()+FVector(0.,0.,bBeaver ? 17. : 12.);
    return FVector::ZeroVector;
}

void ATrackLabWildlife::Advance(const TrackLab::FRaceDynamics& Car, double DeltaSeconds)
{
    if (Group.IsEmpty() || !Ground.IsValid() || DeltaSeconds<=0.) return;
    const double Previous = Clock;
    Clock += DeltaSeconds;
    const FVector CarM(Car.X,Car.Y,0.);
    const double Noise = FMath::Clamp(Car.EngineRpm/Car.Spec.RedlineRpm,0.,1.);
    const double Alert = FMath::Min(54.,11.+Noise*15.+.72*Car.SpeedMps);
    const double Distance = FVector::Dist2D(CarM,Group[0].StartM);
    if (FleeAt<0.)
    {
        if (Distance<=Alert)
        {
            FleeAt = Clock;
            if (bForced) UE_LOG(LogTemp,Display,TEXT("TrackLabWildlife scatter distance_m=%.2f rpm=%.0f"),Distance,Car.EngineRpm);
        }
        else if (Distance>120. || int32(Clock*20.)==int32(Previous*20.)) return;
    }
    bool bVisible = false;
    for (auto& A : Group)
    {
        if (A.bGone) continue;
        const double Age = FleeAt<0. ? -1. : Clock-FleeAt-A.Delay;
        Pose(A,Age);
        const double Gap = FVector::Dist2D(CarM,A.Body->GetComponentLocation()*.01);
        if (Age>(bBeaver ? 5.7 : 7.) || ((bBeaver || Age<1.5) && Gap<Car.Spec.HalfLength+1.5))
        {
            A.Body->SetVisibility(false,true);
            A.bGone = true;
        }
        else bVisible = true;
    }
    if (!bVisible)
    {
        if (bForced) UE_LOG(LogTemp,Display,TEXT("TrackLabWildlife departed"));
        ClearGroup();
    }
}
