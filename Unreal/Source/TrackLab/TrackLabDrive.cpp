#include "TrackLabDrive.h"
#include "TrackLabCircuit.h"

#include "Camera/CameraActor.h"
#include "Camera/CameraComponent.h"
#include "Components/BoxComponent.h"
#include "Components/DirectionalLightComponent.h"
#include "Components/ExponentialHeightFogComponent.h"
#include "Components/InstancedStaticMeshComponent.h"
#include "Components/SkyAtmosphereComponent.h"
#include "Components/StaticMeshComponent.h"
#include "Engine/DirectionalLight.h"
#include "Engine/ExponentialHeightFog.h"
#include "Engine/StaticMeshActor.h"
#include "Engine/StaticMesh.h"
#include "Engine/World.h"
#include "EngineUtils.h"
#include "GameFramework/Pawn.h"
#include "GameFramework/PlayerController.h"
#include "InputCoreTypes.h"
#include "Misc/CommandLine.h"
#include "Misc/CoreMisc.h"
#include "Misc/FileHelper.h"
#include "Misc/Parse.h"
#include "Misc/Paths.h"
#include "UnrealClient.h"

namespace
{
using namespace TrackLab;
const FName Wheels[] = { TEXT("WheelFL"), TEXT("WheelFR"), TEXT("WheelRL"), TEXT("WheelRR") };
const FName Brakes[] = { TEXT("BrakeFL"), TEXT("BrakeFR"), TEXT("BrakeRL"), TEXT("BrakeRR") };

constexpr const TCHAR* Models[] = {
    TEXT("GT"), TEXT("Ironvale"), TEXT("FunCup"), TEXT("Vela"), TEXT("Ridgeback"),
    TEXT("Clio"), TEXT("M2"), TEXT("Apex")
};
static_assert(UE_ARRAY_COUNT(Models) == int32(ERaceModel::Apex)+1);

FString RacerPath(const FString& Model, const FString& Part)
{
    return FString::Printf(TEXT("/Game/Inspection/Racers/%s/StaticMeshes/%s.%s"), *Model, *Part, *Part);
}

double Degrees(double Radians)
{
    return FMath::RadiansToDegrees(Radians);
}
}

ATrackLabDrive::ATrackLabDrive()
{
    PrimaryActorTick.bCanEverTick = true;
    RootComponent = CreateDefaultSubobject<USceneComponent>(TEXT("RangeOrigin"));
}

UStaticMeshComponent* ATrackLabDrive::MakeMesh(UStaticMesh* Asset)
{
    UStaticMeshComponent* Component = NewObject<UStaticMeshComponent>(this);
    Component->SetMobility(EComponentMobility::Movable);
    Component->SetStaticMesh(Asset);
    Component->SetCollisionEnabled(ECollisionEnabled::NoCollision);
    Component->SetCanEverAffectNavigation(false);
    Component->SetupAttachment(RootComponent);
    Component->RegisterComponent();
    return Component;
}

void ATrackLabDrive::BeginPlay()
{
    Super::BeginPlay();
    Driver = GetWorld()->GetFirstPlayerController();
    if (!Driver) return;
    if (APawn* Pawn = Driver->GetPawn())
    {
        Pawn->SetActorHiddenInGame(true);
        Pawn->SetActorEnableCollision(false);
        Pawn->DisableInput(Driver);
    }
    Camera = GetWorld()->SpawnActor<ACameraActor>();
    Driver->bAutoManageActiveCameraTarget = false;
    Driver->SetViewTarget(Camera);
    UCameraComponent* Lens = Camera->GetCameraComponent();
    Lens->bConstrainAspectRatio = false;
    Lens->PostProcessSettings.bOverride_MotionBlurAmount = true;
    Lens->PostProcessSettings.MotionBlurAmount = .055f;
    Lens->PostProcessSettings.bOverride_AutoExposureBias = true;
    Lens->PostProcessSettings.AutoExposureBias = .15f;
    const TCHAR* Args = FCommandLine::Get();
    FString Id;
    FParse::Value(Args, TEXT("TrackLabCar="), Id);
    FParse::Value(Args, TEXT("TrackLabTrial="), Scenario);
    FParse::Value(Args, TEXT("TrackLabCamera="), CameraMode);
    FString Layout;
    FParse::Value(Args, TEXT("TrackLabLayout="), Layout);
    bCircuit = Layout == TEXT("Indy") || Layout == TEXT("GP");
    Route.bGP = Layout == TEXT("GP");
    FParse::Value(Args, TEXT("TrackLabLaps="), RequestedLaps);
    RequestedLaps = FMath::Clamp(RequestedLaps,1,100);
    bDemo = Scenario == TEXT("offset") || Scenario == TEXT("lap");
    bControlTrial = FParse::Param(Args, TEXT("TrackLabRepairControl"));
    bMovie = FParse::Param(Args, TEXT("TrackLabMovie"));
    bCapture = bMovie || FParse::Param(Args, TEXT("TrackLabShots"));
    bTelemetry = FParse::Param(Args, TEXT("TrackLabTrace")) || bCapture;
    bGuide = !FParse::Param(Args, TEXT("TrackLabClean"));
    bBarrier = !bCircuit && Scenario != TEXT("free");
    if (bDemo) StartDelay = 2.;
    if (bTelemetry) EndTime = bCircuit ? 330.*RequestedLaps : 9.;
    FParse::Value(Args, TEXT("TrackLabDuration="), EndTime);
    FParse::Value(Args, TEXT("TrackLabSpeed="), LaunchSpeed);
    if (bCircuit)
    {
        for (TActorIterator<AStaticMeshActor> It(GetWorld()); It; ++It)
        {
            if (!It->ActorHasTag(TEXT("RangeGenerated"))) continue;
            It->SetActorHiddenInGame(true);
            It->SetActorEnableCollision(false);
        }
        for (TActorIterator<ADirectionalLight> It(GetWorld()); It; ++It)
        {
            if (auto* Sun = It->FindComponentByClass<UDirectionalLightComponent>())
                Sun->SetAtmosphereSunLight(true);
        }
        GetWorld()->SpawnActor<ASkyAtmosphere>();
        auto* Fog = GetWorld()->SpawnActor<AExponentialHeightFog>();
        Fog->GetComponent()->SetFogDensity(.008f);
        Fog->GetComponent()->SetStartDistance(4500.f);
        Venue = GetWorld()->SpawnActor<ATrackLabCircuit>();
        PlaceScenery();
    }
    else if (UStaticMesh* Asset = LoadObject<UStaticMesh>(nullptr, *RacerPath(TEXT("GT"), TEXT("Barrier"))))
    {
        Wall = MakeMesh(Asset);
    }
    if (Id.IsEmpty()) Id = Models[0];
    int32 Index = 0;
    while (Index < UE_ARRAY_COUNT(Models) && Id != Models[Index]) ++Index;
    if (Index == UE_ARRAY_COUNT(Models) || !LoadModel(ERaceModel(Index)) || (bCircuit ? !Venue : !Wall))
    {
        UE_LOG(LogTemp, Error, TEXT("TrackLabDrive missing racer assets. Run the vehicle import first."));
        Status = TEXT("Import the vehicle and barrier first");
        bReady = false;
        if (bTelemetry) RequestEngineExit(TEXT("Missing vehicle assets"));
    }
}

void ATrackLabDrive::PlaceScenery()
{
    if (!Venue || !Venue->HasActorBegunPlay()) return;
    FRandomStream Random(914563);
    auto Plant = [this](const TCHAR* Name)
    {
        UStaticMesh* Mesh = LoadObject<UStaticMesh>(nullptr,*RacerPath(TEXT("Brands"),Name),nullptr,LOAD_Quiet|LOAD_NoWarn);
        if (!Mesh) return static_cast<UInstancedStaticMeshComponent*>(nullptr);
        auto* Foliage = NewObject<UInstancedStaticMeshComponent>(Venue);
        Foliage->SetMobility(EComponentMobility::Static);
        Foliage->SetStaticMesh(Mesh);
        Foliage->SetCollisionProfileName(TEXT("NoCollision"));
        Foliage->SetCanEverAffectNavigation(false);
        Foliage->RegisterComponent();
        return Foliage;
    };
    auto* Trees = Plant(TEXT("Tree"));
    if (!Trees) return;
    Trees->SetCullDistances(36000,51000);
    TArray<UInstancedStaticMeshComponent*> Grass;
    for (const TCHAR* Name : {TEXT("GrassLargeA"),TEXT("GrassTallB"),TEXT("GrassMidC"),TEXT("GrassSmallA")})
    {
        if (auto* Patch = Plant(Name))
        {
            Patch->SetCullDistances(4700,7200);
            Patch->SetCastShadow(false);
            Grass.Add(Patch);
        }
    }
    const FRaceRoute Indy{false}, GP{true};
    int32 Blades = 0;
    for (const FRaceRoute Line : {Indy,GP})
    {
        const double End = Line.bGP ? Line.MergeM() : Line.LengthM();
        for (double S=Line.bGP ? Line.SplitM() : 0.; S<End; S+=6.)
        for (int32 Side : {-1,1})
        {
            const double Gap = FMath::Abs(FMath::Fmod(S+Line.LengthM()*.5,Line.LengthM())-Line.LengthM()*.5);
            if (Gap < 150. && Side > 0) continue;
            const auto Origin = Line.Sample(S);
            const FVector Along(FMath::Cos(Origin.YawRad),FMath::Sin(Origin.YawRad),0.);
            const FVector Right = Side*FVector(-Along.Y,Along.X,0.);
            auto At = [&](double Offset, double Forward)
            {
                FVector P = FVector(Origin.X,Origin.Y,0.) + Offset*Right + Forward*Along;
                P.Z = Venue->GroundZMetres(P.X,P.Y);
                return P;
            };
            const FVector Cluster = At(18.,0.);
            if (FMath::Abs(Indy.Project(Cluster.X,Cluster.Y).OffsetM)<11. ||
                FMath::Abs(GP.Project(Cluster.X,Cluster.Y).OffsetM)<11.) continue;
            for (int32 I=0; I<26 && !Grass.IsEmpty(); ++I)
            {
                const FVector P = At(Random.FRandRange(15.,21.),Random.FRandRange(-3.,3.));
                const double Scale = Random.FRandRange(.7f,1.9f);
                const FRotator Yaw(0,Random.FRand()*360.,0);
                Grass[I%Grass.Num()]->AddInstance(FTransform(Yaw,P*100.-FVector(0,0,1.5),FVector(Scale)));
                ++Blades;
            }
            if (Gap < 100.) continue;
            for (int32 Row=0; Row<3; ++Row)
            {
                if (Random.FRand() < .28f) continue;
                const FVector P = At(24.+Row*9.+Random.FRandRange(-3.,4.),Random.FRandRange(-2.,2.));
                if (FMath::Abs(Indy.Project(P.X,P.Y).OffsetM)<18. || FMath::Abs(GP.Project(P.X,P.Y).OffsetM)<18.) continue;
                const double Scale = Random.FRandRange(1.45f,3.55f);
                const FRotator Pose(Random.FRandRange(-5.f,5.f),Random.FRand()*360.,0.);
                Trees->AddInstance(FTransform(Pose,P*100.-FVector(0,0,22.),FVector(Scale,Scale,Scale*Random.FRandRange(.9f,1.22f))));
            }
        }
    }
    UE_LOG(LogTemp, Display, TEXT("TrackLabCircuit trees=%d grass_clumps=%d"),Trees->GetInstanceCount(),Blades);
}

bool ATrackLabDrive::LoadModel(ERaceModel NewModel)
{
    const FString Name = Models[int32(NewModel)];
    const FString File = FPaths::ProjectContentDir() / TEXT("Inspection/Racers") / Name / TEXT("pivots.csv");
    TArray<FString> Rows;
    if (!FFileHelper::LoadFileToStringArray(Rows, *File)) return false;
    TMap<FName,TPair<UStaticMesh*,FVector>> Assets;
    for (const FString& Row : Rows)
    {
        TArray<FString> Columns;
        if (Row.ParseIntoArray(Columns, TEXT(","), false) != 4) return false;
        const FString& Part = Columns[0];
        if (Part == TEXT("Barrier")) continue;
        UStaticMesh* Mesh = LoadObject<UStaticMesh>(nullptr, *RacerPath(Name,Part));
        if (!Mesh) return false;
        const FVector Centre(FCString::Atod(*Columns[1]), FCString::Atod(*Columns[2]), FCString::Atod(*Columns[3]));
        Assets.Emplace(FName(*Part), TPair<UStaticMesh*,FVector>(Mesh,Centre));
    }
    for (FName Required : { FName("Body"), FName("HurtBody"), FName("WreckBody"), Wheels[0], Wheels[1], Wheels[2], Wheels[3] })
    {
        if (!Assets.Contains(Required)) return false;
    }
    for (auto& Pair : Visuals) Pair.Value.Mesh->DestroyComponent();
    Visuals.Reset();
    for (const auto& Pair : Assets)
    {
        Visuals.Add(Pair.Key, FVisual{MakeMesh(Pair.Value.Key),Pair.Value.Value});
    }
    CarId = Name;
    Model = NewModel;
    bReady = true;
    ResetRun();
    return true;
}

void ATrackLabDrive::ClearDebris()
{
    for (AActor* Actor : Debris)
    {
        if (IsValid(Actor)) Actor->Destroy();
    }
    Debris.Reset();
    Released.Reset();
    PartsReleased = 0;
}

void ATrackLabDrive::EndPlay(const EEndPlayReason::Type Reason)
{
    ClearDebris();
    if (IsValid(Camera)) Camera->Destroy();
    if (IsValid(Venue)) Venue->Destroy();
    Super::EndPlay(Reason);
}

void ATrackLabDrive::RestartBenchmark()
{
    if (!bReady) return;
    bDemo = true;
    StartDelay = 0.;
    ResetRun();
}

void ATrackLabDrive::ResetRun()
{
    ClearDebris();
    FirstHit = -1.;
    Elapsed = LastTrace = 0.;
    ShotIndex = 0;
    if (bCircuit)
    {
        Road = Route.Sample(-12.);
        Car.Reset(Model,Road.X,Road.Y,Road.YawRad);
        Route.ApplySurface(Car);
        NextSector = CompletedLaps = 0;
        MaxOffset = LastLap = 0.;
        LapStart = -1.;
        Status = Route.bGP ? TEXT("Brands Hatch GP") : TEXT("Brands Hatch Indy");
    }
    else
    {
        Car.Reset(Model, bDemo ? -30. : -62.);
        if (bDemo) Car.SetSpeed(LaunchSpeed > 0. ? LaunchSpeed : 17.);
        Status = bBarrier ? TEXT("Offset strike") : TEXT("Free run");
    }
    Barriers.Reset();
    if (Wall)
    {
        Wall->SetVisibility(bBarrier);
        if (bBarrier)
        {
            const double Y = -1.92;
            const double StackYaw = Model == ERaceModel::Ridgeback ? -.85 : -.75;
            Barriers.Add({1, 0., Y, .4115, 1.5, StackYaw});
            Wall->SetWorldLocationAndRotation(FVector(0,100.*Y,0), FRotator(0,Degrees(StackYaw),0));
        }
    }
    if (!bCircuit) for (int Sign : {-1,1})
    {
        Barriers.Add({2,0.,Sign*30.,177.5,.18,0.});
        Barriers.Add({3,Sign*180.,0.,.20,30.,0.});
    }
    PositionVehicle();
    PositionCamera();
    if (bTelemetry && !bCircuit)
    {
        FHitResult Ground;
        const FVector Centre(Car.X*100.,Car.Y*100.,0.);
        if (GetWorld()->LineTraceSingleByChannel(Ground,Centre+FVector(0,0,180),Centre-FVector(0,0,180),ECC_WorldStatic))
        {
            const auto& Wheel = Visuals.FindChecked(Wheels[0]);
            UE_LOG(LogTemp, Display, TEXT("TrackLabDrive ground_cm=%.3f tyre_base_cm=%.3f"),
                Ground.ImpactPoint.Z,Wheel.Mesh->Bounds.GetBox().Min.Z);
        }
    }
    UE_LOG(LogTemp, Display, TEXT("TrackLabDrive reset car=%s parts=%d barriers=%d speed_mps=%.3f"), *CarId, Visuals.Num(), Barriers.Num(), Car.SpeedMps);
}

FRaceInput ATrackLabDrive::Controls()
{
    if (bDemo)
    {
        if (bCircuit) return Route.Guide(Car);
        if (FirstHit < 0.) return {.10,0.,0.};
        const double Since = Elapsed - FirstHit;
        if (Since < 3.) return {.55,0.,0.};
        return {0.,.7,0.};
    }
    auto Held = [this](const FKey& A, const FKey& B) { return Driver->IsInputKeyDown(A) || Driver->IsInputKeyDown(B); };
    const bool bReverse = Held(EKeys::S,EKeys::Down) || Driver->IsInputKeyDown(EKeys::Gamepad_FaceButton_Right);
    const bool bForward = Held(EKeys::W,EKeys::Up);
    const bool bBraking = (bReverse && Car.ForwardMps > .4) || (bForward && Car.ForwardMps < -.4);
    double Steer = Driver->GetInputAnalogKeyState(EKeys::Gamepad_LeftX);
    Steer = FMath::Abs(Steer) < .12 ? 0. : FMath::Sign(Steer)*(FMath::Abs(Steer)-.12)/.88;
    Steer += int(Held(EKeys::D,EKeys::Right))-int(Held(EKeys::A,EKeys::Left));
    const double Gas = bReverse || bForward ? 1. : Driver->GetInputAnalogKeyState(EKeys::Gamepad_RightTriggerAxis);
    return {bBraking ? 0. : Gas, bBraking ? 1. : Driver->GetInputAnalogKeyState(EKeys::Gamepad_LeftTriggerAxis),
            FMath::Clamp(Steer,-1.,1.), Held(EKeys::SpaceBar,EKeys::Gamepad_FaceButton_Bottom), bReverse};
}

void ATrackLabDrive::PositionVehicle()
{
    if (bCircuit)
    {
        double Grade = 0., Cross = 0.;
        for (const auto& W : Car.Wheels)
        {
            Grade += W.Grade;
            Cross += W.CrossGrade;
        }
        RoadPitch = Degrees(FMath::Atan(.25*Grade));
        RoadRoll = -Degrees(FMath::Atan(.25*Cross));
    }
    const FVector Origin(100.*Car.X,100.*Car.Y,100.*Road.Z);
    const FRotator Heading(RoadPitch,Degrees(Car.YawRad),RoadRoll);
    const FRotator Attitude(RoadPitch+Degrees(Car.PitchRad),Heading.Yaw,RoadRoll+Degrees(Car.RollRad));
    const FVector Chassis = Origin + FVector(0,0,100.*Car.HeaveM);
    const FRaceWheel& L = Car.Wheels[0];
    const FRaceWheel& R = Car.Wheels[1];
    const bool bRight = R.Zone.CrushM > L.Zone.CrushM || (R.Parts.Panel == EPanelStage::Detached && L.Parts.Panel != EPanelStage::Detached);
    const FRaceWheel& Hit = bRight ? R : L;
    const bool bLost = Hit.Parts.Panel == EPanelStage::Detached;
    const bool bDented = Hit.Zone.CrushM > .025 || Hit.Parts.Panel == EPanelStage::Hanging;
    auto Pose = [&](FName Part, bool bShow, bool bFlip = false)
    {
        if (const FVisual* V = Visuals.Find(Part))
        {
            V->Mesh->SetVisibility(bShow);
            const FVector Mirror(1,bFlip ? -1 : 1,1);
            V->Mesh->SetWorldTransform(FTransform(Attitude,Chassis + Attitude.RotateVector(V->Centre * Mirror), Mirror));
        }
    };
    Pose(TEXT("Body"), !bDented && !bLost);
    Pose(TEXT("HurtBody"), bDented && !bLost,bRight);
    Pose(TEXT("WreckBody"), bLost,bRight);
    Pose(TEXT("Glass"), !bLost || !Visuals.Contains(TEXT("WreckGlass")));
    Pose(TEXT("WreckGlass"), bLost,bRight);
    Pose(TEXT("LampL"), L.Parts.Lamp == ELampStage::Lit);
    Pose(TEXT("LampR"), R.Parts.Lamp == ELampStage::Lit);
    Pose(TEXT("LooseLampL"), false);
    Pose(TEXT("LooseLampR"), false);
    Pose(TEXT("HurtLampL"), Hit.Parts.Lamp == ELampStage::Failed && !bLost,bRight);
    Pose(TEXT("CornerL"), L.Parts.Panel != EPanelStage::Detached && (bRight || !bDented));
    Pose(TEXT("CornerR"), R.Parts.Panel != EPanelStage::Detached && (!bRight || !bDented));
    Pose(TEXT("HurtCornerL"), bDented && !bLost, bRight);
    const bool bLipLost = Released.Contains(TEXT("Lip"));
    const bool bBentLip = bDented && Visuals.Contains(TEXT("HurtLip"));
    Pose(TEXT("Lip"), !bLipLost && !bBentLip);
    Pose(TEXT("HurtLip"), !bLipLost && bBentLip, bRight);
    for (int32 I=0; I<4; ++I)
    {
        const FRaceWheel& Wheel = Car.Wheels[I];
        const FVisual& V = Visuals.FindChecked(Wheels[I]);
        V.Mesh->SetVisibility(!Wheel.bWheelReleased);
        const double Setback = FMath::Abs(Wheel.ToeRad)*25.;
        const FVector Centre = V.Centre + FVector((I < 2 ? -1 : 1)*Setback, (I%2 ? 1 : -1)*.5*Setback,0);
        const FQuat Angle = Heading.Quaternion()*FRotator(0,Degrees(Wheel.SteerRad),Degrees(Wheel.CamberRad)).Quaternion();
        const FQuat Spin(FVector::RightVector,Wheel.SpinRad);
        const FVector Point = Origin + Heading.RotateVector(Centre) + FVector(0.,0.,100.*Wheel.KerbHeightM);
        V.Mesh->SetWorldLocationAndRotation(Point,Angle*Spin);
        if (const FVisual* Brake = Visuals.Find(Brakes[I]))
        {
            Brake->Mesh->SetVisibility(!Wheel.bWheelReleased);
            Brake->Mesh->SetWorldLocationAndRotation(Point,Angle);
        }
    }
}

void ATrackLabDrive::ReleasePart(FName Name, const FRaceImpact& Hit, float MassKg)
{
    const FVisual* V = Visuals.Find(Name);
    if (!V || Released.Contains(Name)) return;
    Released.Add(Name);
    // Launch from the actual attachment. The local bounds centre may differ from its pivot.
    const FTransform Pose = V->Mesh->GetComponentTransform();
    UStaticMesh* Asset = V->Mesh->GetStaticMesh();
    const FBox Bounds = Asset->GetBoundingBox();
    AActor* Loose = GetWorld()->SpawnActor<AActor>();
    UBoxComponent* Solid = NewObject<UBoxComponent>(Loose);
    Loose->SetRootComponent(Solid);
    Solid->SetMobility(EComponentMobility::Movable);
    Solid->SetBoxExtent((Bounds.GetExtent()*.86).ComponentMax(FVector(1.5)));
    Solid->SetCollisionProfileName(TEXT("PhysicsActor"));
    Solid->SetCollisionResponseToChannel(ECC_Pawn,ECR_Ignore);
    Solid->SetWorldLocationAndRotation(Pose.TransformPosition(Bounds.GetCenter()),Pose.GetRotation());
    Solid->RegisterComponent();
    UStaticMeshComponent* Skin = NewObject<UStaticMeshComponent>(Loose);
    Skin->SetMobility(EComponentMobility::Movable);
    Skin->SetStaticMesh(Asset);
    Skin->SetCollisionEnabled(ECollisionEnabled::NoCollision);
    Skin->SetupAttachment(Solid);
    Skin->SetRelativeLocation(-Bounds.GetCenter());
    Skin->RegisterComponent();
    Solid->SetMassOverrideInKg(NAME_None,MassKg);
    Solid->SetSimulatePhysics(true);
    Solid->SetUseCCD(true);
    const FVector Arm = Solid->GetComponentLocation() - FVector(Hit.X*100.,Hit.Y*100.,0.);
    const FVector Attachment = FVector(-Arm.Y,Arm.X,0.) * Hit.AttachmentYawRate;
    Solid->SetPhysicsLinearVelocity(FVector(Hit.VelocityX,Hit.VelocityY,Hit.VelocityZ)*100. + Attachment);
    FVector Rotation(Hit.AngularX,Hit.AngularY,Hit.AngularZ);
    if (Name == Wheels[Hit.Corner])
    {
        Rotation += Pose.GetUnitAxis(EAxis::Y) * (Car.Wheels[Hit.Corner].RimMps / Car.Spec.WheelRadius);
    }
    Solid->SetPhysicsAngularVelocityInRadians(Rotation);
    Debris.Add(Loose);
    ++PartsReleased;
    UE_LOG(LogTemp, Display, TEXT("TrackLabPart name=%s mass_kg=%.2f sim=%d start_cm=%s velocity_cmps=%s"),
        *Name.ToString(),MassKg,int32(Solid->IsSimulatingPhysics()),*Solid->GetComponentLocation().ToCompactString(),
        *Solid->GetPhysicsLinearVelocity().ToCompactString());
}

void ATrackLabDrive::Contact(const FRaceImpact& Hit)
{
    const FRaceWheel& Wheel = Car.Wheels[Hit.Corner];
    UE_LOG(LogTemp, Display, TEXT("TrackLabImpact t=%.4f barrier=%d corner=%d speed_mps=%.4f impulse_ns=%.2f work_j=%.2f crush_mm=%.2f toe_deg=%.3f panel=%d lamp=%d grille=%d wheel=%d"),
        Elapsed,Hit.BarrierId,Hit.Corner,Hit.ClosingMps,Hit.ImpulseNs,Hit.AbsorbedJ,Hit.CrushM*1000.,Degrees(Wheel.ToeRad),
        int32(Hit.bPanelReleased),int32(Hit.bLampReleased),int32(Hit.bGrilleReleased),int32(Hit.bWheelReleased));
    if (FirstHit < 0.) FirstHit = Elapsed;
    if (Hit.Corner < 2)
    {
        if (Hit.bPanelReleased) ReleasePart(Hit.Corner ? TEXT("CornerR") : TEXT("CornerL"),Hit,5.6f);
        const FName LooseLamp(Hit.Corner ? TEXT("LooseLampR") : TEXT("LooseLampL"));
        if (Hit.bLampReleased)
        {
            ReleasePart(Visuals.Contains(LooseLamp) ? LooseLamp :
                        FName(Hit.Corner ? TEXT("LampR") : TEXT("LampL")),Hit,1.4f);
        }
        if (Hit.bGrilleReleased) ReleasePart(TEXT("Lip"),Hit,3.8f);
    }
    if (Hit.bWheelReleased) ReleasePart(Wheels[Hit.Corner],Hit,24.f);
    Status = Hit.bWheelReleased ? TEXT("Wheel lost") : Hit.bPanelReleased ? TEXT("Panel released") :
             Hit.CrushM > .001 ? TEXT("Body damage") : TEXT("Contact");
}

void ATrackLabDrive::PositionCamera()
{
    const FVector Origin(Car.X*100.,Car.Y*100.,Road.Z*100.);
    const FRotator Heading(RoadPitch,Degrees(Car.YawRad),RoadRoll);
    const double Ratio = Car.Spec.HalfLength/2.42;
    const double Height = Model == ERaceModel::Ironvale || Model == ERaceModel::Ridgeback ? 153. :
                          Model == ERaceModel::Apex ? 107. :
                          Model == ERaceModel::FunCup ? 79. : Model == ERaceModel::Vela ? 47. : 59.;
    FVector Eye, Target;
    float Fov = 58.f;
    if (CameraMode == 1)
    {
        Eye = Origin + Heading.RotateVector(FVector(565*Ratio,-440*Ratio,Height + 89*Ratio));
        Target = Origin + Heading.RotateVector(FVector(34*Ratio,0,Height));
        Fov = 45.f;
    }
    else if (CameraMode == 2)
    {
        Eye = FVector(820,-820,335+Height);
        Target = Origin + FVector(125.*Ratio,0,Height*.85);
        if (bCircuit)
        {
            const double Station = FMath::FloorToDouble(Road.DistanceM/65.)*65.+48.;
            const auto Tripod = Route.Sample(Station,-12.);
            Eye = FVector(Tripod.X*100.,Tripod.Y*100.,Tripod.Z*100.+490.);
            Target = Origin + Heading.RotateVector(FVector(80.,0.,Height));
        }
        Fov = FMath::Clamp(float(FMath::RadiansToDegrees(2.*FMath::Atan(515.*Ratio/FVector::Dist(Eye,Target)))),14.f,68.f);
    }
    else if (CameraMode == 3)
    {
        Eye = Origin + Heading.RotateVector(FVector(80*Ratio,-26,Height*1.52));
        Target = Eye + Heading.RotateVector(FVector(1800,0,-94));
        Fov = 82.f;
    }
    else
    {
        const double Rig = FMath::Max(.97,Ratio);
        Eye = Origin + Heading.RotateVector(FVector(-780*Rig,0,Height+200*Rig));
        Target = Origin + Heading.RotateVector(FVector(138*Rig,0,Height*.9));
        Fov = 66.f;
    }
    Camera->SetActorLocationAndRotation(Eye,(Target-Eye).Rotation());
    Camera->GetCameraComponent()->SetFieldOfView(Fov);
}

void ATrackLabDrive::UpdateLap(double PreviousM)
{
    const double Length = Route.LengthM();
    MaxOffset = FMath::Max(MaxOffset,FMath::Abs(Road.OffsetM));
    const double Delta = FMath::UnwindDegrees((Road.DistanceM-PreviousM)*360./Length)*Length/360.;
    const double Extension = Road.OffsetM > 0. ? Route.PitExtensionM(Road.DistanceM) : 0.;
    if (FMath::Abs(Delta) > 15. || FMath::Abs(Road.OffsetM) > Road.HalfWidth+Extension+3.)
    {
        NextSector = 0;
        LapStart = -1.;
        return;
    }
    if (Delta <= 0.) return;
    const bool bCrossing = PreviousM > .9*Length && Road.DistanceM < .1*Length;
    if (bCrossing)
    {
        if (NextSector == 4 && LapStart >= 0.)
        {
            ++CompletedLaps;
            LastLap = Elapsed - LapStart;
            UE_LOG(LogTemp, Display, TEXT("TrackLabLap car=%s layout=%s lap=%d length_m=%.3f seconds=%.4f max_offset_m=%.3f"),
                *CarId,Route.bGP ? TEXT("GP") : TEXT("Indy"),CompletedLaps,Length,LastLap,MaxOffset);
        }
        NextSector = 1;
        LapStart = Elapsed;
        MaxOffset = 0.;
    }
    else if (NextSector > 0 && NextSector < 4)
    {
        const double Gate = NextSector*Length*.25;
        if (PreviousM < Gate && Road.DistanceM >= Gate) ++NextSector;
    }
}

void ATrackLabDrive::Evidence()
{
    if (!bTelemetry) return;
    const double Age = FirstHit < 0. ? -1. : Elapsed-FirstHit;
    if (Elapsed-LastTrace >= .099 || !Car.Impacts.empty())
    {
        LastTrace = Elapsed;
        const FRaceWheel& W = Car.Wheels[0];
        UE_LOG(LogTemp, Display, TEXT("TrackLabRun car=%s t=%.4f age=%.4f x=%.4f y=%.4f yaw=%.4f speed=%.4f toe=%.4f steer=%.4f load=%.2f wear=%.6f parts=%d"),
            *CarId,Elapsed,Age,Car.X,Car.Y,Degrees(Car.YawRad),Car.SpeedMps,Degrees(W.ToeRad),Degrees(Car.SteeringRad),W.LoadN,W.Wear,Debris.Num());
        for (int32 I=0; I<Debris.Num(); ++I)
        {
            if (!IsValid(Debris[I])) continue;
            const FVector P = Debris[I]->GetActorLocation()*.01;
            UE_LOG(LogTemp, Display, TEXT("TrackLabFlight id=%d age=%.4f x=%.4f y=%.4f z=%.4f"),I,Age,P.X,P.Y,P.Z);
        }
    }
    if (!bCapture || FScreenshotRequest::IsScreenshotRequested()) return;
    if (bMovie)
    {
        const FString Frame = FString::Printf(TEXT("Range-%s-%04d.png"),*CarId,ShotIndex++);
        FScreenshotRequest::RequestScreenshot(Frame,true,false);
        return;
    }
    if (bCircuit)
    {
        if (ShotIndex >= 9) return;
        if (ShotIndex == 0 || CompletedLaps > 0 ||
            (LapStart >= 0. && Road.DistanceM/Route.LengthM() >= (ShotIndex-1)/7.))
        {
            const FString Frame = FString::Printf(TEXT("Range-%s-%02d.png"),*CarId,ShotIndex++);
            FScreenshotRequest::RequestScreenshot(Frame,true,false);
        }
        return;
    }
    const double Times[] = {-1.,0.,.083,.183,.35,.68,1.15,2.4,3.0};
    if (ShotIndex >= UE_ARRAY_COUNT(Times)) return;
    if (ShotIndex == 0 ? (Car.X >= -8.) : (Age >= Times[ShotIndex]))
    {
        const FString Name = FString::Printf(TEXT("Range-%s-%02d.png"),*CarId,ShotIndex);
        FScreenshotRequest::RequestScreenshot(Name,true,false);
        UE_LOG(LogTemp, Display, TEXT("TrackLabShot index=%d t=%.4f age=%.4f"),ShotIndex,Elapsed,Age);
        ++ShotIndex;
    }
}

void ATrackLabDrive::Tick(float DeltaSeconds)
{
    Super::Tick(DeltaSeconds);
    if (!bReady || !Driver || bControlsBlocked) return;
    if (Driver->WasInputKeyJustPressed(EKeys::C) || Driver->WasInputKeyJustPressed(EKeys::Gamepad_RightShoulder))
    {
        CameraMode = (CameraMode+1)%4;
        PositionCamera();
    }
    if (Driver->WasInputKeyJustPressed(EKeys::H)) bGuide = !bGuide;
    if (!bTelemetry)
    {
        if (Driver->WasInputKeyJustPressed(EKeys::Tab) || Driver->WasInputKeyJustPressed(EKeys::Gamepad_LeftShoulder))
        {
            for (int32 I=1; I<UE_ARRAY_COUNT(Models); ++I)
            {
                if (LoadModel(ERaceModel((int32(Model)+I)%UE_ARRAY_COUNT(Models)))) break;
                Status = TEXT("No other vehicles imported");
            }
        }
        if (Driver->WasInputKeyJustPressed(EKeys::R) || Driver->WasInputKeyJustPressed(EKeys::Gamepad_FaceButton_Top))
        {
            bDemo = false;
            ResetRun();
        }
        if (bCircuit && (Driver->WasInputKeyJustPressed(EKeys::L) || Driver->WasInputKeyJustPressed(EKeys::Gamepad_DPad_Down)))
        {
            Route.bGP = !Route.bGP;
            ResetRun();
        }
        if (!bCircuit && Driver->WasInputKeyJustPressed(EKeys::B))
        {
            bDemo = false;
            bBarrier = !bBarrier;
            ResetRun();
        }
        if (Driver->WasInputKeyJustPressed(EKeys::T) || Driver->WasInputKeyJustPressed(EKeys::Gamepad_FaceButton_Left))
        {
            bDemo = true;
            bBarrier = !bCircuit;
            CameraMode = bCircuit ? 0 : 2;
            ResetRun();
        }
    }
    if (StartDelay > 0.)
    {
        StartDelay -= DeltaSeconds;
        return;
    }
    const double Dt = FMath::Min(double(DeltaSeconds),.1);
    if (bCircuit) Route.ApplySurface(Car);
    const FRaceInput Input = Controls();
    Car.Advance(Dt,Input,Barriers.GetData(),Barriers.Num());
    Elapsed += Dt;
    if (bCircuit)
    {
        const double PreviousM = Road.DistanceM;
        Road = Route.Project(Car.X,Car.Y);
        UpdateLap(PreviousM);
    }
    PositionVehicle();
    if (!Car.Impacts.empty())
    {
        for (const FRaceImpact& Hit : Car.Impacts) Contact(Hit);
        if (bControlTrial)
        {
            // Cancel alignment, camber and drive loss alone. Keep the impact
            // impulse, wheel speeds, detached bodies and cosmetic damage.
            for (auto& W : Car.Wheels)
            {
                if (W.bWheelReleased) continue;
                W.SteerRad -= W.ToeRad;
                W.ToeRad = W.CamberRad = 0.;
                W.DriveScale = 1.;
                W.Parts.Suspension = ESuspensionStage::Intact;
            }
            Status = TEXT("Alignment control");
        }
        PositionVehicle();
    }
    PositionCamera();
    Evidence();
    if (bTelemetry && (Elapsed >= EndTime || (FirstHit >= 0. && Elapsed-FirstHit >= 3.3) ||
        (bCircuit && CompletedLaps >= RequestedLaps && Elapsed - LapStart > .2)))
    {
        UE_LOG(LogTemp, Display, TEXT("TrackLabEnd t=%.4f impact=%.4f shots=%d parts=%d"),Elapsed,FirstHit,ShotIndex,PartsReleased);
        RequestEngineExit(TEXT("TrackLab trial complete"));
    }
    if (bDemo && !bTelemetry && FirstHit >= 0. && Elapsed-FirstHit > 3.0)
    {
        bDemo = false;
        CameraMode = 0;
    }
}
