#include "TrackLabPitCrew.h"

#include "RaceDynamics.h"
#include "Components/StaticMeshComponent.h"
#include "Engine/StaticMesh.h"

namespace TrackLab::Service
{
enum EJoint : int32
{
    Pelvis, Chest, Head, ArmL, ForearmL, HandL, ThighL, ShinL, BootL,
    ArmR, ForearmR, HandR, ThighR, ShinR, BootR, Gun, Rag, Count
};
constexpr const TCHAR* JointNames[] = {
    TEXT("Pelvis"), TEXT("Chest"), TEXT("Head"), TEXT("ArmL"), TEXT("ForearmL"),
    TEXT("HandL"), TEXT("ThighL"), TEXT("ShinL"), TEXT("BootL"), TEXT("ArmR"),
    TEXT("ForearmR"), TEXT("HandR"), TEXT("ThighR"), TEXT("ShinR"),
    TEXT("BootR"), TEXT("Gun"), TEXT("Rag")
};
static_assert(UE_ARRAY_COUNT(JointNames) == Count);
constexpr int32 Workers = 6;

// Measured on the authored silhouettes, in metres. The gun bears on the
// centre nut. Cloth follows the sidewall or body panel.
struct FTargets
{
    double Nut, Sidewall, Panel, Height;

    static FTargets For(const FRaceSpec& Spec, const FString& Id, bool bFront)
    {
        switch (FMath::RoundToInt(1000.*Spec.WheelRadius))
        {
            case 288: return {.088,.101,.667,.74};
            case 309: return {.092,.106,.864,.60};
            case 325: return {.109,.126,.880,.61};
            case 360:
                if (Id == TEXT("Montier")) return {.161,bFront ? .150 : .158,.402,.43};
                if (Id == TEXT("Aster")) return {.161,bFront ? .150 : .158,.844,.46};
                return {bFront ? .174 : .182,bFront ? .150 : .158,.806,.44};
            case 445: return {.15,.15,1.031,1.02};
            case 500: return {.185,.182,Id==TEXT("Ironvale") ? 1.155 : Id==TEXT("Boreal") ? 1.172 : 1.185,.49};
            case 840: return {.36,.497,Id==TEXT("Ridgeback") ? 1.114 : 1.128,1.89};
            default:
                if (Id == TEXT("Mirage")) return {.131,.151,.976,.29};
                if (Id == TEXT("Volante")) return {.131,.151,.918,.59};
                return {.124,.153,.896,.565};
        }
    }
};

static double Ease(double X, double Start, double End)
{
    const double T = FMath::Clamp((X-Start)/(End-Start),0.,1.);
    return T*T*(3.-2.*T);
}

// All offsets up to Place() are worker-local metres. Each static mesh has
// its pivot at the joint and its neutral long axis along negative Z.
struct FWorker
{
    UStaticMeshComponent* Joints[Count];
    FVector Origin;
    FQuat Facing;

    void Place(int32 Joint, const FVector& Position, const FQuat& Rotation = FQuat::Identity) const
    {
        Joints[Joint]->SetWorldLocationAndRotation(Origin + Facing.RotateVector(100.*Position),
                                                  Facing * Rotation);
    }

    void Limb(int32 First, FVector Base, FVector Goal, FVector Pole, double A, double B,
              const FQuat* EndRotation = nullptr) const
    {
        const FVector Axis = (Goal-Base).GetSafeNormal();
        const double D = FMath::Clamp((Goal-Base).Size(), FMath::Abs(A-B)+.001, A+B-.0001);
        const double Along = (D*D+A*A-B*B)/(2.*D);
        const FVector Out = (Pole-Axis*FVector::DotProduct(Axis,Pole)).GetSafeNormal();
        const FVector Hinge = Base + Along*Axis + FMath::Sqrt(FMath::Max(0.,A*A-Along*Along))*Out;
        const FVector End = Base + D*Axis;
        const FQuat Upper = FQuat::FindBetweenNormals(FVector::DownVector,(Hinge-Base).GetSafeNormal());
        const FQuat Lower = FQuat::FindBetweenNormals(FVector::DownVector,(End-Hinge).GetSafeNormal());
        Place(First,Base,Upper);
        Place(First+1,Hinge,Lower);
        Place(First+2,End,EndRotation ? *EndRotation : Lower);
    }

    void Pose(int32 Index, const FRaceSpec& Spec, const FTargets& Target, double Progress,
              ATrackLabPitCrew::FToolActivity& Tools) const
    {
        const bool bWipe = Index >= 4;
        const double Height = bWipe ? Target.Height : Spec.WheelRadius;
        const bool bKneel = Height < .77;
        const double Beat = Index * 1.79;
        // Front to back offsets break synchrony without missing the stop.
        const double Offset = .003*(Index%3);
        const double T = FMath::Clamp(Progress-Offset,0.,1.);
        const double Step = Ease(T,.0,.19)*(1.-Ease(T,.71,.99));
        const double Crouch = Ease(T,.062,.197)*(1.-Ease(T,.702,.914));
        const double Reach = Ease(T,.125,.208)*(1.-Ease(T,.675,.768));
        const double Scrub = Ease(T,.45,.507)*(1.-Ease(T,.633,.67));
        const double Wave = (T-.2)*47.+Beat;
        // High truck panels demand a shorter standing reach. The other
        // workers plant outside the wheel or crouch below the door belt.
        const double WorkX = bWipe ? (Height>1.5 ? -.47 : Height<.4 ? -.796 : -.84) : -.885;
        const double StandZ = Height>1.5 ? .946 : .766;
        const double StrideDip = Height>1.5 ? .084*FMath::Square(FMath::Square(FMath::Sin(PI*Step))) : 0.;
        const double HipZ = FMath::Lerp(.923,bKneel ? .526 : StandZ,Crouch)-StrideDip;
        const FVector Hip(FMath::Lerp(-1.59,WorkX,Step),.016*FMath::Sin(Beat+Step*PI),
                          HipZ-.018*FMath::Abs(FMath::Sin(2.*PI*Step)));
        const double Bend = FMath::Clamp(67.-41.*Height,3.,56.);
        const double Pitch = FMath::Lerp(6.,Bend,Crouch);
        const FQuat ChestRotation = FRotator(-Pitch,0.,0.).Quaternion();
        const double Look = FMath::Clamp(48.-56.*Height,-32.,35.);
        const FQuat HeadRotation = FRotator(FMath::Lerp(-4.,-Look,Reach),
                                            FMath::Lerp(16.*FMath::Sin(Beat),3.*FMath::Sin(Wave),Reach),0.).Quaternion();
        Place(Pelvis,Hip);
        Place(Chest,Hip,ChestRotation);
        Place(Head,Hip+ChestRotation.RotateVector(FVector(.026,0.,.562)),HeadRotation);

        // A short axial pulse during the trigger burst. The cloth hand
        // changes over after the gun clears the nut and traces the sidewall.
        const double Trigger = Ease(T,.214,.24)*(1.-Ease(T,.415,.445));
        const double PullBack = .17*Scrub;
        const double Shake = Trigger*FMath::Sin(T*316.+Beat);
        // Two wheel technicians and one body cleaner on each side.
        // Wait until the cloth reaches the surface. Stroke speed drops
        // at each end of the actual wiping arc.
        const int32 Channel = Index%2;
        if (bWipe) Tools.Cloth[Channel] += .66*Ease(Reach,.90,.99)*FMath::Abs(FMath::Cos(Wave));
        else
        {
            Tools.Wrench[Channel] += .38*Trigger+.12*FMath::Abs(Shake);
            Tools.Cloth[Channel] += .17*Ease(Scrub,.90,.99)*FMath::Abs(FMath::Cos(1.43*Wave));
        }
        const FVector WorkSocket(-PullBack-.004*FMath::Abs(Shake),.102*Scrub,
                                 Height+.003*Shake-.07*Scrub);
        const FVector Socket = FMath::Lerp(Hip+FVector(.48,.012,.09),WorkSocket,Reach);
        const FQuat WrenchRotation = FRotator(0.,0.,3.2*Shake).Quaternion();
        Joints[Gun]->SetVisibility(!bWipe);
        Joints[Rag]->SetVisibility(bWipe || Scrub>.01);
        if (!bWipe) Place(Gun,Socket,WrenchRotation);

        // The cloth backs onto the curled fingers. Keep the glove clear of
        // the panel even as the wrist turns to follow the polishing stroke.
        const FVector PalmToPad(.084,0.,0.);
        const FVector LeftGrip = Socket + WrenchRotation.RotateVector(FVector(-.10,-.08,-.045));
        FVector Pad;
        if (bWipe)
        {
            const FVector Stroke(.002,.063+.137*FMath::Sin(Wave),Height+.048*FMath::Sin(2.*Wave));
            Pad = FMath::Lerp(Hip+FVector(.31,.28,.044),Stroke,Reach);
        }
        else
        {
            const double Arc = -.52+.324*FMath::Sin(1.43*Wave);
            const double Radius = .847*Spec.WheelRadius;
            const FVector Sweep(Target.Nut-Target.Sidewall, Radius*FMath::Sin(Arc),
                                Height+Radius*FMath::Cos(Arc));
            Pad = FMath::Lerp(LeftGrip+PalmToPad,Sweep,Scrub);
        }
        const FQuat ClothRotation = FRotator(0.,0.,12.*FMath::Sin(Wave)).Quaternion();
        if (bWipe || Scrub>.01) Place(Rag,Pad,ClothRotation);

        for (int32 Side=0; Side<2; ++Side)
        {
            const bool bRight = Side!=0;
            const double S = bRight ? 1. : -1.;
            const FVector Shoulder = Hip+ChestRotation.RotateVector(FVector(0.,S*.207,.472));
            FVector Hand;
            if (bWipe)
            {
                Hand = bRight ? Pad-PalmToPad :
                    Hip+FVector(.28+.131*Reach,-.345,.031+.053*Reach);
            }
            else
            {
                Hand = bRight ? Socket+WrenchRotation.RotateVector(FVector(-.205,0.,-.1)) :
                                Pad-PalmToPad;
            }
            Limb(bRight ? ArmR : ArmL, Shoulder, Hand, FVector(-.38,S*.75,-1.),.326,.390);

            // End one stride before lifting the other boot. Roll the rear
            // ankle over a fixed toe, following the four sole contact edges.
            const double Move = bRight ? Ease(Step,.025,.464) : Ease(Step,.485,.99);
            const double Angle = bKneel && bRight ? Ease(Crouch,.254,1.)*PI*.5 : 0.;
            const double C = FMath::Cos(Angle), D = FMath::Sin(Angle);
            const double Sole = FMath::Max(FMath::Max(.105*C+.1755*D,.101*C+.193*D),
                                            FMath::Max(.094*C+.199*D,.084*C+.202*D));
            double Plant = WorkX+(bRight ? (bKneel ? -.279 : -.18) : (bKneel ? .42 : .22));
            if (bKneel && bRight) Plant += -.084-.202*C+.084*D;
            const FVector Ankle(FMath::Lerp(-1.59-S*.119,Plant,Move),
                                S*(.167+(!bRight && bKneel ? .068*Move : 0.)),
                                Sole+.074*FMath::Sin(Move*PI));
            const FQuat Boot(FVector::RightVector,Angle);
            Limb(bRight ? ThighR : ThighL,Hip+FVector(0.,S*.112,0.),Ankle,
                 FVector(1.,S*(bKneel ? (bRight ? -.028 : .72) : .195),0.),.452,.433,&Boot);
        }
    }
};
}

ATrackLabPitCrew::ATrackLabPitCrew()
{
    SetRootComponent(CreateDefaultSubobject<USceneComponent>(TEXT("ServiceBay")));
    SetActorHiddenInGame(true);
}

bool ATrackLabPitCrew::Start()
{
    using namespace TrackLab::Service;
    if (!Pieces.IsEmpty()) return true;
    UStaticMesh* Meshes[Count];
    for (int32 I=0; I<Count; ++I)
    {
        const TCHAR* Name = JointNames[I];
        const FString Path = FString::Printf(TEXT("/Game/Inspection/Racers/Crew/StaticMeshes/%s.%s"),Name,Name);
        Meshes[I] = LoadObject<UStaticMesh>(nullptr,*Path,nullptr,LOAD_Quiet|LOAD_NoWarn);
        if (!Meshes[I])
        {
            UE_LOG(LogTemp, Warning, TEXT("TrackLabPitCrew missing %s"),Name);
            return false;
        }
    }
    Pieces.Reserve(Workers*Count);
    for (int32 I=0; I<Workers*Count; ++I)
    {
        auto* Piece = NewObject<UStaticMeshComponent>(this);
        Piece->SetMobility(EComponentMobility::Movable);
        Piece->SetStaticMesh(Meshes[I%Count]);
        Piece->SetCollisionEnabled(ECollisionEnabled::NoCollision);
        Piece->SetGenerateOverlapEvents(false);
        Piece->SetCanEverAffectNavigation(false);
        Piece->SetupAttachment(GetRootComponent());
        Piece->RegisterComponent();
        Pieces.Add(Piece);
    }
    return true;
}

void ATrackLabPitCrew::Sample(const FTransform& CarToWorld, const TrackLab::FRaceDynamics& Car,
                              double Progress, const FString& CarId)
{
    using namespace TrackLab::Service;
    Tools = {};
    if (Pieces.IsEmpty()) return;
    SetActorHiddenInGame(false);
    for (int32 I=0; I<Workers; ++I)
    {
        FWorker Worker;
        for (int32 J=0; J<Count; ++J) Worker.Joints[J]=Pieces[I*Count+J].Get();
        const double Sign = I%2 ? 1. : -1.;
        const FTargets Target = FTargets::For(Car.Spec,CarId,I<2);
        const double X = I>=4 ? 0. : (I<2 ? .5 : -.5)*Car.Spec.Wheelbase;
        const double Y = I>=4 ? Target.Panel : Car.Spec.TrackWidth*.5+Target.Nut;
        Worker.Origin = CarToWorld.TransformPosition(FVector(100.*X,100.*Sign*Y,0.));
        Worker.Facing = CarToWorld.GetRotation()*FQuat(FVector::UpVector,-Sign*PI*.5);
        Worker.Pose(I,Car.Spec,Target,Progress,Tools);
    }
}

void ATrackLabPitCrew::Hide()
{
    Tools = {};
    SetActorHiddenInGame(true);
}
