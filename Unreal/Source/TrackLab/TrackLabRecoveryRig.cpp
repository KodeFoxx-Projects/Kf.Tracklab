#include "TrackLabRecoveryRig.h"

#include "Camera/CameraTypes.h"
#include "Camera/PlayerCameraManager.h"
#include "Components/StaticMeshComponent.h"
#include "Engine/StaticMesh.h"
#include "Engine/World.h"
#include "EngineUtils.h"
#include "GameFramework/PlayerController.h"
#include "RangeSurface.h"
#include "TrackLabCircuit.h"
#include "TrackLabDrive.h"

namespace TrackLab::Carrier
{
enum EPart : int32
{
    Chassis, Bed, WheelFL, WheelFR, WheelML, WheelMR, WheelRL, WheelRR, BeaconL, BeaconR,
    Boom, Sleeve, Extension, Cylinder, Piston, Cable, Hinge, Tip, Hook,
    Spreader, Sling, Clamp, Ratchet, Count = Spreader+4*4
};

// The pit wall runs from -95 to +57 m. Include a 16 m run-in, 13 m
// departure and the full nose/tail so neither end can cross at a cut.
static double ChooseLane(double StationM, double LengthM, double OffsetM, const FRaceSpec& Spec,
                         bool& bEndOn, double& Side)
{
    const double At=LengthM>0. ? std::remainder(StationM,LengthM) : 0.;
    const bool ByPits=LengthM>0. && At>=-120. && At<=82.;
    bEndOn=ByPits && OffsetM>6.62;
    const double Separation=2.24+std::hypot(Spec.HalfWidth,Spec.HalfLength+.12);
    // Select the infield side if a right-hand pickup encroaches on the
    // wall's inner face. Allow the widened monster tray and a turn margin.
    const bool BlockedRight=ByPits && OffsetM+Separation+2.4>=6.32;
    Side=OffsetM>0. || BlockedRight ? -1. : 1.;
    return bEndOn ? 11. : OffsetM+Side*Separation;
}

static double Ease(double T, double Start, double End)
{
    const double P = FMath::Clamp((T-Start)/(End-Start),0.,1.);
    return P*P*(3.-2.*P);
}
}

ATrackLabRecoveryRig::ATrackLabRecoveryRig()
{
    SetRootComponent(CreateDefaultSubobject<USceneComponent>(TEXT("Carrier")));
    SetActorHiddenInGame(true);
}

bool ATrackLabRecoveryRig::Assemble()
{
    using namespace TrackLab::Carrier;
    if (Parts.Num()) return Parts.Num()==Count;
    const TCHAR* Keys[] = {
        TEXT("Chassis"),TEXT("Bed"),TEXT("WheelFL"),TEXT("WheelFR"),TEXT("WheelML"),TEXT("WheelMR"),
        TEXT("WheelRL"),TEXT("WheelRR"),TEXT("BeaconL"),TEXT("BeaconR"),TEXT("Boom"),
        TEXT("BoomSleeve"),TEXT("Extension"),TEXT("Cylinder"),TEXT("Piston"),TEXT("Hoist"),
        TEXT("Hinge"),TEXT("Tip"),TEXT("Hook"),TEXT("Spreader"),TEXT("Sling"),TEXT("Clamp"),TEXT("RatchetStrap")
    };
    static_assert(UE_ARRAY_COUNT(Keys)==Ratchet+1);
    for (int32 I=0; I<Count; ++I)
    {
        UStaticMesh* Asset;
        if (I>Ratchet) Asset=Parts[I-4]->GetStaticMesh();
        else
        {
            const FString Path=FString::Printf(TEXT("/Game/Inspection/Racers/Flatbed/StaticMeshes/%s.%s"),Keys[I],Keys[I]);
            Asset=LoadObject<UStaticMesh>(nullptr,*Path,nullptr,LOAD_Quiet|LOAD_NoWarn);
            if (!Asset)
            {
                UE_LOG(LogTemp,Warning,TEXT("Flatbed missing %s. Prepare the recovery model."),Keys[I]);
                for (UStaticMeshComponent* Part : Parts) Part->DestroyComponent();
                Parts.Reset();
                return false;
            }
        }
        auto* Part=NewObject<UStaticMeshComponent>(this);
        Part->SetMobility(EComponentMobility::Movable);
        Part->SetCollisionEnabled(ECollisionEnabled::NoCollision);
        Part->SetGenerateOverlapEvents(false);
        Part->SetCanEverAffectNavigation(false);
        Part->SetStaticMesh(Asset);
        Part->SetupAttachment(GetRootComponent());
        Part->RegisterComponent();
        Parts.Add(Part);
    }
    return true;
}

void ATrackLabRecoveryRig::Stop()
{
    if (Shot==INDEX_NONE) return;
    if (auto* PC=GetWorld()->GetFirstPlayerController())
    {
        if (PC->GetViewTarget()==this && PreviousView.IsValid()) PC->SetViewTarget(PreviousView.Get());
    }
    SetActorHiddenInGame(true);
    PreviousView.Reset();
    Venue.Reset();
    Shot=INDEX_NONE;
}

void ATrackLabRecoveryRig::EndPlay(const EEndPlayReason::Type Reason)
{
    Stop();
    Super::EndPlay(Reason);
}

void ATrackLabRecoveryRig::CalcCamera(float DeltaTime, FMinimalViewInfo& OutResult)
{
    OutResult.Location=Eye;
    OutResult.Rotation=(Aim-Eye).Rotation();
    OutResult.FOV=65.f;
    OutResult.bConstrainAspectRatio=false;
}

// Fit the truck to the actual wheel contact plane, including a pickup on the verge.
// The approach and departure use the selected layout. The pit apron is shared.
FTransform ATrackLabRecoveryRig::RoadFrame(const ATrackLabDrive& Drive, double Along, bool bPit) const
{
    const FTransform& Origin=bPit ? Pit : Pickup;
    const double Offset=bPit ? 11. : LaneOffset;
    FVector At(Origin.GetLocation().X+Along*100.,Offset*100.,Origin.GetLocation().Z);
    double Yaw=0., Grade=0., Bank=0.;
    if (Drive.bCircuit)
    {
        const auto Point=Drive.Route.Sample((bPit ? 5. : Station)+Along,Offset);
        At=FVector(Point.X,Point.Y,Point.Z)*100.;
        Yaw=Point.YawRad;
        Grade=Point.Grade;
        Bank=Point.BankRad;
    }
    if (Venue.IsValid() || !Drive.bCircuit)
    {
        const FVector X(FMath::Cos(Yaw),FMath::Sin(Yaw),0.), Y(-X.Y,X.X,0.);
        auto Height=[&](double Fore, double Side)
        {
            const FVector P=At*.01+X*Fore+Y*Side;
            return Venue.IsValid() ? Venue->SurfaceZMetres(P.X,P.Y) : TrackLab::RangeSurface::SeatM(P.X,P.Y);
        };
        const double FL=Height(4.012,-1.153), FR=Height(4.012,1.153);
        const double RL=Height(-3.1065,-1.153), RR=Height(-3.1065,1.153);
        Grade=(FL+FR-RL-RR)/(2.*7.1185);
        Bank=FMath::Atan((FL+RL-FR-RR)/(4.*1.153));
        At.Z=100.*(.5*(FL+FR)-4.012*Grade);
    }
    return FTransform(FRotator(FMath::RadiansToDegrees(FMath::Atan(Grade)),FMath::RadiansToDegrees(Yaw),
                               FMath::RadiansToDegrees(Bank)),At);
}

void ATrackLabRecoveryRig::Stretch(int32 Index, const FVector& A, const FVector& B)
{
    const FVector Axis=B-A;
    const double Span=Axis.Size();
    auto* Part=Parts[Index].Get();
    Part->SetVisibility(Span>.1);
    if (Span>.1) Part->SetRelativeTransform(FTransform(Axis.Rotation(),A,FVector(Span*.01,1.,1.)));
}

void ATrackLabRecoveryRig::Hoist(const FTransform& LocalCar, const ATrackLabDrive& Drive,
                                double Reach, bool bAttached, bool bTied)
{
    using namespace TrackLab::Carrier;
    const auto& Spec=Drive.Car.Spec;
    const bool bMonster=Drive.Car.Chassis==TrackLab::ERaceModel::Ridgeback;
    const double Height=bMonster ? 420. : Drive.Car.Chassis==TrackLab::ERaceModel::Ironvale ? 389. : 271.;
    const FVector Mast(267.8,0.,228.4), Up=FVector::UpVector;
    const FVector Over=LocalCar.GetLocation()+Up*Height;
    const FVector High=Over+Up*FMath::Max(79.,445.-Over.Z);
    const FVector Bend=FMath::Lerp(Mast,High,.26);
    // Raise the folded assembly clear of the cab before slewing out.
    const FVector Arch=Up*(360.*Reach*(1.-Reach));
    const FVector Block=FMath::Lerp(FVector(268.,105.,241.),Over,Reach)+Arch;
    const FVector Head=FMath::Lerp(FVector(268.1,105.4,316.2),High,Reach)+Arch;
    const FVector Joint=FMath::Lerp(FVector(268.1,-86.1,374.8),FVector(Bend.X,Bend.Y,High.Z+63.1),Reach)+Arch;
    const FVector Forward=(Head-Mast).GetSafeNormal2D();
    const FVector Pin=Mast+Forward*36.2-Up*44.3;
    const FVector End=FMath::Lerp(Mast,Joint,.683)+Forward*16.8;
    Stretch(Boom,Mast,Joint);
    Stretch(Sleeve,Joint,FMath::Lerp(Joint,Head,.603));
    Stretch(Extension,FMath::Lerp(Joint,Head,.563),Head);
    Stretch(Cylinder,Pin,FMath::Lerp(Pin,End,.612));
    Stretch(Piston,FMath::Lerp(Pin,End,.596),End);
    Stretch(Cable,Head,Block+Up*12.6);
    Parts[Hinge]->SetRelativeLocationAndRotation(Joint,Forward.Rotation());
    Parts[Tip]->SetRelativeLocationAndRotation(Head,Forward.Rotation());
    Parts[Hook]->SetRelativeLocationAndRotation(Block,Forward.Rotation());

    for (int32 I=0; I<4; ++I)
    {
        const double Side=I%2 ? 1. : -1., Fore=I<2 ? 1. : -1.;
        const double Axle=Fore*Spec.Wheelbase*50., Edge=Side*(Spec.HalfWidth*100.+7.);
        const FVector Mount=LocalCar.TransformPosition(FVector(Axle,Edge,Height-21.9));
        const FVector Foot=LocalCar.TransformPosition(FVector(Axle,Edge,Spec.WheelRadius*100.));
        const double Hub=Drive.Car.Wheels[I].bWheelReleased ? .63*Spec.HalfWidth : Spec.TrackWidth*.5;
        const FVector Eyelet=LocalCar.TransformPosition(FVector(Axle,Side*Hub*100.,Spec.WheelRadius*100.));
        if (bAttached)
        {
            Stretch(Spreader+4*I,Block-Up*18.6,Mount);
            Stretch(Sling+4*I,Mount,Foot);
        }
        else
        {
            Parts[Spreader+4*I]->SetVisibility(false);
            Parts[Sling+4*I]->SetVisibility(false);
        }
        // The hub clamp stays on the outboard face for transport. A direct
        // tie to the axle centre would pass through the sidewall and rim.
        const bool bWheel = !Drive.Car.Wheels[I].bWheelReleased;
        if (bAttached || (bTied && bWheel)) Stretch(Clamp+4*I,Foot,Eyelet);
        else Parts[Clamp+4*I]->SetVisibility(false);
        if (bTied)
        {
            // Twelve socket pins in race_flatbed.py, relative to the deck's
            // load centre. Only the monster deck stretches across the truck.
            const double Wanted = Fore*(Spec.HalfLength*100.+19.);
            const int32 PinIndex = FMath::Clamp(FMath::RoundToInt((Wanted+353.1)/59.),0,11);
            const double RailY = Side*139.5*(bMonster ? 1.38 : 1.);
            const FVector Rail=LocalCar.TransformPosition(FVector(-353.1+59.*PinIndex,RailY,.2));
            Stretch(Ratchet+4*I,Rail,bWheel ? Foot : Eyelet);
        }
        else Parts[Ratchet+4*I]->SetVisibility(false);
    }
}

bool ATrackLabRecoveryRig::Update(ATrackLabDrive& Drive)
{
    using namespace TrackLab::Carrier;
    using EStage=TrackLab::ERecoveryStage;
    const auto& Clock=Drive.Recovery;
    if (!Clock.Parked() || Clock.Stage==EStage::Garage)
    {
        Stop();
        return true;
    }
    auto* PC=GetWorld()->GetFirstPlayerController();
    if (!PC || !Assemble()) return false;
    if (Shot==INDEX_NONE)
    {
        Pickup=Drive.RecoveryPickupPose();
        Pit=Drive.RecoveryPitPose();
        PreviousView=PC->GetViewTarget();
        if (Drive.bCircuit)
        {
            for (TActorIterator<ATrackLabCircuit> It(GetWorld()); It; ++It) { Venue=*It; break; }
            const auto Road=Drive.Route.Project(Pickup.GetLocation().X*.01,Pickup.GetLocation().Y*.01);
            Station=Road.DistanceM;
            WreckOffset=Road.OffsetM;
        }
        else WreckOffset=Pickup.GetLocation().Y*.01;
        LaneOffset=ChooseLane(Station,Drive.bCircuit ? Drive.Route.LengthM() : 0.,
                              WreckOffset,Drive.Car.Spec,bNarrow,SwingSide);
        SetActorHiddenInGame(false);
    }

    const bool bArrival=Clock.Stage==EStage::Return && Clock.Seconds>=2.1;
    const bool bUnload=Clock.Stage==EStage::Unload;
    const bool bPit=bArrival || bUnload;
    const bool bLift=Clock.Stage==EStage::Lift;
    const bool bApproach=Clock.Stage==EStage::Approach;
    const double T=Clock.Progress();
    const double Sec=Clock.Seconds;
    const double Park=bNarrow ? 9.45 : 1.25;
    double Along=Park, Travel=0., Seconds=Sec;
    if (bApproach)
    {
        Travel=(bNarrow ? -1. : 1.)*16.*(1.-FMath::Square(1.-T));
        Along=Park+Travel-(bNarrow ? -16. : 16.);
    }
    else if (bLift) Seconds+=2.7;
    else if (bPit)
    {
        const double Q=bUnload ? 1. : (Sec-2.1)/2.5;
        Travel=20.*(1.-FMath::Square(1.-Q));
        Along=9.45+Travel-20.;
        Seconds+=bUnload ? 11.5 : 6.9;
    }
    else
    {
        Travel=13.*FMath::Square(Sec/2.1);
        Along+=Travel;
        Seconds+=6.9;
    }
    const FTransform Truck=RoadFrame(Drive,Along,bPit);
    SetActorTransform(Truck);
    const double Angle=-FMath::RadiansToDegrees((Travel+(bApproach || bPit ? 0. : bNarrow ? -16. : 16.))/.527);
    const double Axles[]={401.2,-235.1,-386.2};
    for (int32 I=0; I<6; ++I)
    {
        Parts[WheelFL+I]->SetRelativeLocationAndRotation(FVector(Axles[I/2],I%2 ? 115.3 : -115.3,52.7),
                                                         FRotator(Angle,0.,0.));
    }
    for (int32 I=0; I<2; ++I)
        Parts[BeaconL+I]->SetRelativeLocationAndRotation(FVector(449.1,I ? 91.1 : -91.1,358.8),
                                                          FRotator(0.,Seconds*702.+I*180.,0.));

    const double U=bLift ? T : bUnload ? 1.-T : bApproach ? 0. : 1.;
    const double Deploy=Ease(U,.025,.225)*(1.-Ease(U,.73,.96));
    const double Reach=Ease(U,0.,.20)*(1.-Ease(U,.8,1.));
    const double Across=Ease(U,.34,.67);
    const double Up=Ease(U,.2,.39);
    const double Down=Ease(U,.655,.8);
    const bool bOversize=Drive.Car.Chassis==TrackLab::ERaceModel::Ridgeback;
    const FTransform Tray(FRotator(FMath::RadiansToDegrees(.038*Deploy),0.,0.),FVector(-517.-22.*Deploy,0.,122.));
    Parts[Bed]->SetRelativeTransform(FTransform(Tray.GetRotation(),Tray.GetLocation(),FVector(1.,bOversize ? 1.38 : 1.,1.)));
    const FTransform Ground=(bPit ? Pit : Pickup).GetRelativeTransform(Truck);
    const FVector Deck=Tray.TransformPosition(FVector(392.,0.,0.));
    FVector P=FMath::Lerp(Ground.GetLocation(),Deck,Across);
    // Lift before moving sideways. Never drag a released corner through the deck.
    const double High=FMath::Max(Deck.Z,Ground.GetLocation().Z)+92.;
    P.Z=FMath::Lerp(FMath::Lerp(Ground.GetLocation().Z,High,Up),Deck.Z,Down);
    const FTransform LocalCar(FQuat::Slerp(Ground.GetRotation(),Tray.GetRotation(),Across),P);
    Drive.SetRecoveryPose(LocalCar*Truck);
    Hoist(LocalCar,Drive,Reach,U>=.2 && U<=.8,U>.8);

    // Cut across the long circuit transfer. Both shots retain real metre
    // distances, without driving a straight line through the infield.
    const int32 NextShot=bUnload ? 4 : bArrival ? 3 : bLift ? 1 : bApproach ? 0 : 2;
    FVector View(1100.,-960.,490.), Target(-55.,0.,180.);
    if (bApproach)
    {
        Target=FMath::Lerp(Target,P+FVector(0.,0.,115.),.39);
        View=Target+(bNarrow ? FVector(-1550.,-235.,600.) : FVector(1160.-T*370.,-SwingSide*1230.,375.));
    }
    else if (bLift)
    {
        Target=FVector(-72.,0.,224.)+P*.34;
        View=Target+FVector(-930.+540.*T,-SwingSide*1260.,445.+130.*T);
        if (bNarrow) View=Target+FVector(-1550.,-250.,625.);
    }
    else if (bUnload)
    {
        Target=FVector(-346.,0.,241.)+P*.25;
        View=Target+FVector(-1520.,-285.,670.-140.*T);
    }
    else if (bArrival) View=FVector(1290.,365.,445.);
    else View=FVector(-1090.,SwingSide*808.,470.);
    Eye=Truck.TransformPosition(View);
    Aim=Truck.TransformPosition(Target);
    if (Shot==INDEX_NONE) PC->SetViewTarget(this);
    if (Shot!=NextShot && PC->PlayerCameraManager) PC->PlayerCameraManager->SetGameCameraCutThisFrame();
    Shot=NextShot;
    return true;
}
