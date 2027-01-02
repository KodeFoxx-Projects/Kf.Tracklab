#include "TrackLabDrive.h"
#include "DriverHeadPose.h"
#include "DriverSteeringPose.h"
#include "FleetWipers.inl"
#include "LocalProfile.h"
#include "TrackLabDamage.h"
#include "TrackLabFragments.h"
#include "TrackLabCircuit.h"
#include "WorkshopTerrain.h"
#include "TrackLabWildlife.h"
#include "TrackLabRecoveryRig.h"
#include "RubTrial.h"
#include "RangeSurface.h"
#include "TrackLabPitCrew.h"
#include "TrackLabEffects.h"
#include "TrackLabSkids.h"
#include "GenericPlatform/GenericPlatformInputDeviceMapper.h"
#include "TrackLabAudio.h"
#include "Kismet/GameplayStatics.h"
#include "GameFramework/GameModeBase.h"
#include "Materials/MaterialInstanceDynamic.h"
#include "ProceduralMeshComponent.h"

#include "Camera/CameraActor.h"
#include "Camera/CameraComponent.h"
#include "Camera/PlayerCameraManager.h"
#include "Components/BoxComponent.h"
#include "Components/DecalComponent.h"
#include "Components/DirectionalLightComponent.h"
#include "Components/ExponentialHeightFogComponent.h"
#include "Components/InstancedStaticMeshComponent.h"
#include "Components/SkyAtmosphereComponent.h"
#include "Components/StaticMeshComponent.h"
#include "Engine/DirectionalLight.h"
#include "Components/SkyLightComponent.h"
#include "Engine/SkyLight.h"
#include "Engine/TextureCube.h"
#include "Engine/ExponentialHeightFog.h"
#include "Engine/StaticMeshActor.h"
#include "Engine/StaticMesh.h"
#include "Engine/World.h"
#include "EngineUtils.h"
#include "GameFramework/Pawn.h"
#include "GameFramework/PlayerController.h"
#include "InputCoreTypes.h"
#include "Misc/App.h"
#include "Misc/CommandLine.h"
#include "Misc/ConfigCacheIni.h"
#include "Misc/CoreMisc.h"
#include "Misc/FileHelper.h"
#include "Misc/Parse.h"
#include "Misc/Paths.h"
#include "UnrealClient.h"
#include <cmath>

namespace
{
using namespace TrackLab;
const FName Wheels[] = { TEXT("WheelFL"), TEXT("WheelFR"), TEXT("WheelRL"), TEXT("WheelRR") };
constexpr const TCHAR* PadSections[] = {TEXT("TrackLab.Steering"),TEXT("TrackLab.Brake"),TEXT("TrackLab.Throttle")};
const FName Remnants[] = { TEXT("RemnantFL"), TEXT("RemnantFR"), TEXT("RemnantRL"), TEXT("RemnantRR") };
const FName Brakes[] = { TEXT("BrakeFL"), TEXT("BrakeFR"), TEXT("BrakeRL"), TEXT("BrakeRR") };
const FName BodySlots[][3] = {
    {TEXT("BodyFL"), TEXT("HurtBodyFL"), TEXT("WreckBodyFL")},
    {TEXT("BodyFR"), TEXT("HurtBodyFR"), TEXT("WreckBodyFR")},
    {TEXT("BodyRL"), TEXT("HurtBodyRL"), TEXT("WreckBodyRL")},
    {TEXT("BodyRR"), TEXT("HurtBodyRR"), TEXT("WreckBodyRR")}
};

constexpr const TCHAR* Models[] = {
    TEXT("GT"), TEXT("Ironvale"), TEXT("FunCup"), TEXT("Vela"), TEXT("Ridgeback"),
    TEXT("Clio"), TEXT("M2"), TEXT("Apex"), TEXT("Kessel"), TEXT("Boreal"), TEXT("Montier"), TEXT("Aster"),
    TEXT("Volante"), TEXT("Mirage"), TEXT("Nightjar"), TEXT("Breakwater"), TEXT("Firewatch"), TEXT("Copperhead"),
    TEXT("Icebreaker"), TEXT("Sandcat"), TEXT("Thunderhead"), TEXT("Sawtooth"), TEXT("WildComet")
};
ERaceModel Chassis(int32 Index)
{
    if (Index <= int32(ERaceModel::Apex)) return ERaceModel(Index);
    if (Index <= 9) return ERaceModel::Ironvale;
    if (Index <= 11) return ERaceModel::Vela;
    return Index <= 13 ? ERaceModel::GT : ERaceModel::Ridgeback;
}

ERaceBody BodyVariant(const FString& Id)
{
    if (Id==TEXT("Kessel")) return ERaceBody::Kessel;
    if (Id==TEXT("Boreal")) return ERaceBody::Boreal;
    if (Id==TEXT("Montier")) return ERaceBody::Montier;
    if (Id==TEXT("Aster")) return ERaceBody::Aster;
    if (Id==TEXT("Volante")) return ERaceBody::Volante;
    if (Id==TEXT("Mirage")) return ERaceBody::Mirage;
    return ERaceBody::Default;
}

// Centimetres in the intact shell's local frame (+X forward, -Y left).
// Each eye clears its helmet/seat and looks below the windscreen banner.
// Open cars without a separate driver retain the high centre mount.
FVector CockpitEye(ERaceModel Model, ERaceBody Body, const FString& Id, bool bSeparateHelmet)
{
    switch (Model)
    {
    case ERaceModel::GT:
        if (Body==ERaceBody::Volante) return {14.,-33.,111.7};
        if (Body==ERaceBody::Mirage) return {15.5,0.,95.5};
        return {-15.5,-34.3,98.8};
    case ERaceModel::Ironvale:
        if (Body==ERaceBody::Kessel) return {159.,-47.9,193.};
        if (Body==ERaceBody::Boreal) return {126.,-47.9,192.5};
        return {24.5,-47.7,218.5};
    case ERaceModel::Vela:
        if (Body==ERaceBody::Aster) return {11.8,0.,80.1};
        // Older cars carry the helmet in the body mesh. Keep their lens
        // clear of its visor until the separate articulated driver is present.
        if (bSeparateHelmet)
        {
            if (Body==ERaceBody::Montier) return {-8.4,0.,86.1};
            return {-8.4,-3.4,81.1}; // Left eye keeps the halo post off the sight line.
        }
        if (Body==ERaceBody::Montier) return {7.,0.,100.};
        return {7.5,0.,110.4};
    case ERaceModel::FunCup: return {1.5,-26.8,113.4};
    case ERaceModel::Clio: return {20.,-29.5,115.};
    case ERaceModel::M2: return {14.5,-29.5,110.7};
    case ERaceModel::Apex: return {8.,-35.8,181.5};
    case ERaceModel::Ridgeback:
        if (bSeparateHelmet) return {6.6,0.,284.1};
        // The lower roofs need a forward mount clear of the steering rim.
        if (Id==TEXT("Ridgeback")) return {9.5,0.,298.5};
        if (Id==TEXT("Copperhead")) return {27.,0.,290.3};
        if (Id==TEXT("Breakwater") || Id==TEXT("Thunderhead") || Id==TEXT("WildComet"))
            return {35.,0.,280.};
        if (Id==TEXT("Nightjar") || Id==TEXT("Sandcat")) return {7.5,0.,291.2};
        return {8.5,0.,293.2};
    }
    return FVector::ZeroVector;
}

UMaterialInterface* LoadWeatherSky()
{
    auto* Sky = LoadObject<UMaterialInterface>(nullptr,
        TEXT("/Game/Inspection/Range/WeatherSky.WeatherSky"));
#if WITH_EDITOR
    // A cold shader map leaves the dome black until compilation finishes.
    if (Sky && FApp::CanEverRender()) Sky->EnsureIsComplete();
#endif
    return Sky;
}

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
    Component->SetReceivesDecals(false);
    Component->SetupAttachment(RootComponent);
    Component->RegisterComponent();
    return Component;
}

void ATrackLabDrive::ReloadDriver()
{
    ArmControls();
    LoadControls();
    if (Audio) Audio->LoadPreferences();
    if (bReady)
    {
        LoadPaint();
        BindDriverBests();
    }
}

void ATrackLabDrive::LoadControls()
{
    int32 Era = 0, Tape = 1;
    bReduceMotion = false;
    bLensDrops = true;
    GConfig->GetBool(TEXT("TrackLab.Display"),TEXT("LensDrops"),bLensDrops,TrackLab::ProfileSettings());
    GConfig->GetInt(TEXT("TrackLab.Display"),TEXT("Broadcast"),Era,TrackLab::ProfileSettings());
    GConfig->GetInt(TEXT("TrackLab.Display"),TEXT("TapeStrength"),Tape,TrackLab::ProfileSettings());
    GConfig->GetBool(TEXT("TrackLab.Display"),TEXT("ReduceMotion"),bReduceMotion,TrackLab::ProfileSettings());
    SetBroadcast(Era,Tape);
    Pad = {};
    RumbleLevel = 0;
    GConfig->GetInt(TEXT("TrackLab.Input"),TEXT("Rumble"),RumbleLevel,TrackLab::ProfileSettings());
    RumbleLevel = FMath::Clamp(RumbleLevel,0,100);
    for (int32 I=0; I<3; ++I)
    {
        auto& Axis = Pad.Axes[I];
        GConfig->GetInt(PadSections[I],TEXT("Dead"),Axis.Dead,TrackLab::ProfileSettings());
        GConfig->GetInt(PadSections[I],TEXT("Full"),Axis.Full,TrackLab::ProfileSettings());
        GConfig->GetInt(PadSections[I],TEXT("Curve"),Axis.Curve,TrackLab::ProfileSettings());
        Axis.Clamp();
    }
}

void ATrackLabDrive::BeginPlay()
{
    Super::BeginPlay();
    if (bIsRival)
    {
        // Only the primary actor owns input, cameras, audio, scenery and time.
        SetActorTickEnabled(false);
        CreateFootprints();
        return;
    }
    Driver = GetWorld()->GetFirstPlayerController();
    IPlatformInputDeviceMapper::Get().GetOnInputDeviceConnectionChange().AddWeakLambda(this,
        [this](EInputDeviceConnectionState State, FPlatformUserId, FInputDeviceId)
        {
            PadConnectionChanged(State == EInputDeviceConnectionState::Connected);
        });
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
    // Hold highlights in the spray and deepen painted shadows. Apply before
    // broadcast saves the base response so replay and clean chase agree.
    Lens->PostProcessSettings.AutoExposureBias = -.12f;
    Lens->PostProcessSettings.bOverride_ColorContrast = true;
    Lens->PostProcessSettings.ColorContrast = FVector4(1.,1.,1.,1.08);
    Lens->PostProcessSettings.bOverride_ColorGainHighlights = true;
    Lens->PostProcessSettings.ColorGainHighlights = FVector4(.99,1.,1.015,.96);
    const TCHAR* Args = FCommandLine::Get();
    bCanRumble = !FApp::IsUnattended() && !FParse::Param(Args,TEXT("RenderOffScreen")) &&
                 !FParse::Param(Args,TEXT("TrackLabUITest"));
    LoadControls();
#if !UE_BUILD_SHIPPING
    bWatchWildlife = FParse::Param(Args,TEXT("TrackLabWildlifeView"));
    bGroundCheck = FParse::Param(Args,TEXT("TrackLabGroundCheck"));
#endif
    FString Id;
    FParse::Value(Args, TEXT("TrackLabCar="), Id);
    FParse::Value(Args, TEXT("TrackLabTrial="), Scenario);
    FParse::Value(Args, TEXT("TrackLabCamera="), CameraMode);
    FString Layout;
    FParse::Value(Args, TEXT("TrackLabLayout="), Layout);
    const FString Options = GetWorld()->GetAuthGameMode()->OptionsString;
    const FString Destination = UGameplayStatics::ParseOption(Options,TEXT("Venue"));
    if (!Destination.IsEmpty())
    {
        Layout = Destination;
        Id = UGameplayStatics::ParseOption(Options,TEXT("Car"));
        Scenario.Reset();
    }
    bCrestTrial = Scenario == TEXT("crest");
    if (bCrestTrial)
    {
        Layout = TEXT("GP");
        if (Id.IsEmpty()) Id = TEXT("GT");
        LaunchSpeed = 46.;
    }
    if (Layout.IsEmpty() && Scenario.IsEmpty() && !FParse::Param(Args,TEXT("TrackLabRange")))
    {
        Layout = TEXT("Indy");
        if (Id.IsEmpty()) Id = TEXT("FunCup");
    }
    bRaining = Destination.IsEmpty() ? FParse::Param(Args,TEXT("TrackLabRain")) :
        UGameplayStatics::HasOption(Options,TEXT("Wet"));
    Runoff = FLinearColor::Transparent;
    BodyWater = Wetness = bRaining ? 1.f : 0.f;
    bCircuit = Layout == TEXT("Indy") || Layout == TEXT("GP");
    bRivalEnabled = bCircuit && !bCrestTrial && FParse::Param(Args,TEXT("TrackLabRival"));
    Route.bGP = Layout == TEXT("GP");
    FParse::Value(Args, TEXT("TrackLabLaps="), RequestedLaps);
    RequestedLaps = FMath::Clamp(RequestedLaps,1,100);
    const bool bRub = !bCircuit && Scenario == TEXT("rub");
    // A command-line benchmark owns the controls from warmup through every quality attempt.
    bScriptedBenchmark = FParse::Param(Args,TEXT("TrackLabBenchmark"));
    bDemo = bScriptedBenchmark || Scenario == TEXT("offset") || Scenario == TEXT("lap") || bRub || bCrestTrial;
    if (!bCircuit && bDemo)
    {
        FString Strike;
        FParse::Value(Args,TEXT("TrackLabStrike="),Strike);
        bRearTrial = !bRub && (Strike == TEXT("rear-left") || Strike == TEXT("rear-right"));
        bLockBeforeImpact = bRearTrial && Scenario == TEXT("offset") && FParse::Param(Args,TEXT("TrackLabLockBeforeImpact"));
        if (bLockBeforeImpact) LaunchSpeed = 43.;
        // Positive world Y hits the right front, or the left rear if reversing.
        StrikeSide = !bRub && Strike == TEXT("centre") ? 0 :
            Strike == TEXT("right") || Strike == TEXT("rear-left") ? 1 : -1;
    }
    bControlTrial = FParse::Param(Args, TEXT("TrackLabRepairControl"));
    bMovie = FParse::Param(Args, TEXT("TrackLabMovie"));
    bCapture = bMovie || FParse::Param(Args, TEXT("TrackLabShots"));
    bTelemetry = FParse::Param(Args, TEXT("TrackLabTrace")) || bCapture;
    bGuide = !FParse::Param(Args, TEXT("TrackLabClean"));
    bBarrier = !bCircuit && Scenario != TEXT("free");
    if (bDemo) StartDelay = 2.;
    if (bTelemetry) EndTime = bCrestTrial ? 1.1 : bCircuit ? 330.*RequestedLaps : 15.;
    FParse::Value(Args, TEXT("TrackLabDuration="), EndTime);
    FParse::Value(Args, TEXT("TrackLabSpeed="), LaunchSpeed);
    if (bCircuit)
    {
        for (TActorIterator<AStaticMeshActor> It(GetWorld()); It; ++It)
        {
            if (!It->ActorHasTag(TEXT("RangeGenerated"))) continue;
            It->SetActorHiddenInGame(true);
            It->SetActorEnableCollision(false);
            UStaticMeshComponent* Mesh = It->GetStaticMeshComponent();
            if (Mesh && Mesh->GetMaterial(0) && Mesh->GetMaterial(0)->GetFName()==TEXT("AfternoonSky"))
            {
                // Dry circuits use the engine sky behind this hidden dome.
                if (auto* Sky = LoadWeatherSky())
                {
                    CloudMaterial = Mesh->CreateDynamicMaterialInstance(0,Sky);
                    SkyDome = *It;
                }
            }
        }
        PrepareWeatherLights();
        if (auto* Sky = GetWorld()->SpawnActor<ASkyAtmosphere>())
        {
            Atmosphere = Sky->GetComponent();
            DryScattering = Atmosphere->MieScatteringScale;
            DryAnisotropy = Atmosphere->MieAnisotropy;
        }
        auto* Fog = GetWorld()->SpawnActor<AExponentialHeightFog>();
        Fog->GetComponent()->SetFogDensity(.008f);
        Fog->GetComponent()->SetStartDistance(4500.f);
        // Keep the near field clear for the driver. UE shadow scalability
        // controls the volumetric grid, with exponential fog as the fallback.
        CircuitFog=Fog->GetComponent();
        CircuitFog->SetVolumetricFog(true);
        CircuitFog->SetVolumetricFogDistance(22000.f);
        CircuitFog->SetVolumetricFogStartDistance(1400.f);
        CircuitFog->SetVolumetricFogNearFadeInDistance(2800.f);
        CircuitFog->SetVolumetricFogScatteringDistribution(.38f);
        Venue = GetWorld()->SpawnActor<ATrackLabCircuit>();
        if (Venue)
        {
            if (auto* Mesh = Venue->FindComponentByClass<UProceduralMeshComponent>())
                Surface = Mesh->CreateDynamicMaterialInstance(4);
        }
        PlaceScenery();
        Wildlife = GetWorld()->SpawnActor<ATrackLabWildlife>();
        if (Wildlife) Wildlife->Start(Route,Venue);
        Crew = GetWorld()->SpawnActor<ATrackLabPitCrew>();
    }
    else if (UStaticMesh* Asset = LoadObject<UStaticMesh>(nullptr, *RacerPath(TEXT("GT"), TEXT("Barrier"))))
    {
        Wall = MakeMesh(Asset);
        for (TActorIterator<AStaticMeshActor> It(GetWorld()); It; ++It)
        {
            auto* Tile = It->GetStaticMeshComponent();
            if (!Tile || !Tile->GetMaterial(0)) continue;
            const FName Name = Tile->GetMaterial(0)->GetFName();
            if (!Surface && Name==TEXT("TrackSurface")) Surface = Tile->CreateDynamicMaterialInstance(0);
            if (Name==TEXT("AfternoonSky") && It->ActorHasTag(TEXT("RangeGenerated"))) SkyDome = *It;
            if (Surface && SkyDome.IsValid()) break;
        }
    }
    // The starting countdown renders before the first physics step.
    if (Wetness > 0.f) RefreshWeather();
    Effects = GetWorld()->SpawnActor<ATrackLabEffects>();
    CreateFootprints();
    Audio = GetWorld()->SpawnActor<ATrackLabAudio>();
    if (Audio) Audio->Follow(this);
    if (Id.IsEmpty()) Id = Models[0];
    int32 Index = 0;
    while (Index < UE_ARRAY_COUNT(Models) && Id != Models[Index]) ++Index;
    if (Index == UE_ARRAY_COUNT(Models) || !LoadModel(Index) || (bCircuit ? !Venue : !Wall))
    {
        UE_LOG(LogTemp, Error, TEXT("TrackLabDrive missing racer assets. Run the vehicle import first."));
        Status = TEXT("Import the vehicle and barrier first");
        bReady = false;
        if (bTelemetry) RequestEngineExit(TEXT("Missing vehicle assets"));
    }
}

void ATrackLabDrive::CreateFootprints()
{
    Skids = GetWorld()->SpawnActor<ATrackLabSkids>();
    if (auto* Ink = LoadObject<UMaterialInterface>(nullptr,TEXT("/Game/Inspection/Range/Underside.Underside")))
    {
        for (int32 I=0; I<5; ++I)
        {
            auto* Patch = NewObject<UDecalComponent>(this);
            Patch->SetMobility(EComponentMobility::Movable);
            Patch->SetDecalMaterial(Ink);
            if (I==4) Patch->CreateDynamicMaterialInstance();
            Patch->SetFadeScreenSize(.001f);
            Patch->RegisterComponent();
            AmbientShadows.Add(Patch);
        }
    }
}

void ATrackLabDrive::PlaceScenery()
{
    if (!Venue || !Venue->HasActorBegunPlay()) return;
    FRandomStream Random(914563);
    auto Plant = [this](const TCHAR* Name, const TCHAR* Collection = TEXT("Brands"))
    {
        UStaticMesh* Mesh = LoadObject<UStaticMesh>(nullptr,*RacerPath(Collection,Name),nullptr,LOAD_Quiet|LOAD_NoWarn);
        if (!Mesh) return static_cast<UInstancedStaticMeshComponent*>(nullptr);
        auto* Foliage = NewObject<UInstancedStaticMeshComponent>(Venue);
        Foliage->SetMobility(EComponentMobility::Static);
        Foliage->SetStaticMesh(Mesh);
        Foliage->SetCollisionProfileName(TEXT("NoCollision"));
        Foliage->SetCanEverAffectNavigation(false);
        Foliage->RegisterComponent();
        return Foliage;
    };
    const FRaceRoute Indy{false}, GP{true};
    auto* Open = Plant(TEXT("GarageOpen"),TEXT("Pits"));
    auto* Closed = Plant(TEXT("GarageClosed"),TEXT("Pits"));
    auto* WallSection = Plant(TEXT("PitWall"),TEXT("Pits"));
    auto* Stand = Plant(TEXT("PitStand"),TEXT("Pits"));
    auto Place = [&](UInstancedStaticMeshComponent* Piece,double S,double Offset,double Lift)
    {
        if (!Piece) return;
        const auto P = Indy.Sample(S,Offset);
        const FRotator Angle(Degrees(FMath::Atan(P.Grade)),Degrees(P.YawRad),Degrees(P.BankRad));
        Piece->AddInstance(FTransform(Angle,FVector(P.X,P.Y,P.Z+Lift)*100.));
    };
    for (int32 Bay=0; Bay<19; ++Bay)
    {
        const double S = -91.+Bay*8.;
        Place(Bay%4==0 || Bay%4==1 ? Open : Closed,S,15.95,-.06);
        Place(Bay%3==0 ? Stand : WallSection,S-2.,6.62,-.04);
        Place(WallSection,S+2.,6.62,-.04);
    }
    auto* Trees = Plant(TEXT("Tree"));
    if (!Trees) return;
    Trees->SetCullDistances(36000,51000);
    Trees->SetWorldPositionOffsetDisableDistance(11000);
    if (Venue) Venue->AddWoodland(Trees);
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

void ATrackLabDrive::CycleModel(int32 Direction)
{
    for (int32 I=1; I<UE_ARRAY_COUNT(Models); ++I)
    {
        const int32 Count = UE_ARRAY_COUNT(Models);
        if (LoadModel((ModelIndex+Count+I*Direction)%Count)) return;
    }
    Status = TEXT("No other vehicles imported");
}

void ATrackLabDrive::SelectLayout(int32 Direction)
{
    const int32 Current = !bCircuit ? 2 : Route.bGP ? 1 : 0;
    const int32 Next = (Current+3+Direction)%3;
    if (bCircuit && Next != 2)
    {
        Route.bGP = Next == 1;
        if (Wildlife) Wildlife->Start(Route,Venue);
        ResetRun();
        return;
    }
    const TCHAR* Keys[] = {TEXT("Indy"),TEXT("GP"),TEXT("Range")};
    const FString Options = FString::Printf(TEXT("Venue=%s?Car=%s%s?Menu"),Keys[Next],*CarId,bRaining ? TEXT("?Wet") : TEXT(""));
    UGameplayStatics::OpenLevel(this,TEXT("/Game/Inspection/Range/DrivingRange"),true,Options);
}

void ATrackLabDrive::StartTrial(bool bGuided)
{
    // A new run starts in the chosen weather. Resume keeps the existing film.
    if (bSelecting) BodyWater = Wetness = bRaining ? 1.f : 0.f;
    bDemo = bGuided;
    if (bGuided && !bCircuit) bBarrier = true;
    CameraMode = bGuided && !bCircuit ? 2 : 0;
    ResetRun();
}

void ATrackLabDrive::ShowSelection(bool bVisible)
{
    if (bVisible) HideLensDrops();
    EndReview();
    if (bVisible)
    {
        StopRumble();
        DriverBests.Flush();
    }
    bSelecting = bVisible;
    if (bReady) PositionWiper();
    if (Effects) Effects->SetActorHiddenInGame(bVisible);
    RefreshWeather();
    if (Rival) Rival->SetActorHiddenInGame(bVisible);
    if (bReady) PositionCamera();
}

bool ATrackLabDrive::LoadModel(int32 Index)
{
    const FString Name = Models[Index];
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
    for (FName Wheel : Wheels) if (!Assets.Contains(Wheel)) return false;
    int32 Sections = 0;
    for (const auto& Row : BodySlots)
        for (const auto& Part : Row) Sections += int32(Assets.Contains(Part));
    if (Sections && Sections!=12) return false;
    if (!Sections && (!Assets.Contains(TEXT("Body")) || !Assets.Contains(TEXT("HurtBody")) ||
                      !Assets.Contains(TEXT("WreckBody")))) return false;
    // Older GLBs supply only one damaged front mount of each kind. Give
    // the opposite side its own component so two strikes can coexist.
    auto MirrorMount = [&](FName Left, FName Right, FName Alias)
    {
        if (Assets.Contains(Right) || !Assets.Contains(Left)) return;
        const auto Copy = Assets.FindChecked(Left);
        Assets.Add(Alias,Copy);
    };
    MirrorMount(TEXT("HurtLampL"),TEXT("HurtLampR"),TEXT("MirrorLampR"));
    MirrorMount(TEXT("HurtCornerL"),TEXT("HurtCornerR"),TEXT("MirrorCornerR"));
    EndReview();
    Tread.Reset();
    for (auto& Pair : Visuals) Pair.Value.Mesh->DestroyComponent();
    Visuals.Reset();
    for (const auto& Pair : Assets)
    {
        Visuals.Add(Pair.Key, FVisual{MakeMesh(Pair.Value.Key),Pair.Value.Value});
    }
    CarId = Name;
    Paint.Load(this,FPaths::GetPath(File));
    ModelIndex = Index;
    Model = Chassis(Index);
    // Keep the soft fringe tight to the low GT floors. Only the body patch
    // changes when swapping cars. The four tyre decals share the default.
    if (AmbientShadows.Num()==5)
    {
        if (auto* Floor = Cast<UMaterialInstanceDynamic>(AmbientShadows[4]->GetDecalMaterial()))
            Floor->SetScalarParameterValue(TEXT("ContactCore"), Model==ERaceModel::GT ? .53f : .06f);
    }
    bReady = true;
    ResetRun();
    LoadPaint();
    return true;
}

void ATrackLabDrive::ClearDebris()
{
    for (AActor* Actor : Debris)
    {
        if (IsValid(Actor)) Actor->Destroy();
    }
    Debris.Reset();
    if (IsValid(Audio)) Audio->ClearImpacts();
    Released.Reset();
    PartsReleased = 0;
}

void ATrackLabDrive::EndPlay(const EEndPlayReason::Type Reason)
{
    ResetReview();
    DriverBests.Flush();
    StopRumble();
    if (IsValid(RecoveryRig))
    {
        RecoveryRig->Stop();
        RecoveryRig->Destroy();
    }
    if (IsValid(Rival)) Rival->Destroy();
    ClearDebris();
    for (AActor* Loose : ParkedDebris)
        if (IsValid(Loose)) Loose->Destroy();
    ParkedDebris.Reset();
    if (IsValid(Camera)) Camera->Destroy();
    if (IsValid(Wildlife)) Wildlife->Destroy();
    if (IsValid(Crew)) Crew->Destroy();
    if (!bIsRival)
    {
        if (IsValid(Venue)) Venue->Destroy();
        IPlatformInputDeviceMapper::Get().GetOnInputDeviceConnectionChange().RemoveAll(this);
    }
    if (IsValid(Skids)) Skids->Destroy();
    if (IsValid(TestEffects)) TestEffects->Destroy();
    if (IsValid(Effects)) Effects->Destroy();
    if (IsValid(Audio)) Audio->Destroy();
    Super::EndPlay(Reason);
}

void ATrackLabDrive::RestartBenchmark()
{
    if (!bReady) return;
    bDemo = true;
    StartDelay = 0.;
    ResetRun();
}

void ATrackLabDrive::ResetRival()
{
    if (!bRivalEnabled || !bCircuit || !Venue)
    {
        if (IsValid(Rival)) Rival->Destroy();
        Rival = nullptr;
        return;
    }
    if (!IsValid(Rival))
    {
        Rival = GetWorld()->SpawnActorDeferred<ATrackLabDrive>(ATrackLabDrive::StaticClass(),
            FTransform::Identity,this,nullptr,ESpawnActorCollisionHandlingMethod::AlwaysSpawn);
        if (Rival)
        {
            Rival->bIsRival = true;
            Rival->bCircuit = true;
            Rival->Venue = Venue;
            Rival->FinishSpawning(FTransform::Identity);
        }
    }
    if (IsValid(Rival))
    {
        Rival->Route = Route;
        Rival->bScriptedBenchmark = bScriptedBenchmark;
        Rival->bRaining = bRaining;
        Rival->Wetness = Wetness;
        Rival->BodyWater = BodyWater;
        Rival->SetActorHiddenInGame(bSelecting);
        // Reuse loaded geometry on ordinary restarts. LoadModel includes a reset.
        if (Rival->bReady && Rival->ModelIndex==ModelIndex) Rival->ResetRun();
        else if (!Rival->LoadModel(ModelIndex))
        {
            Rival->Destroy();
            Rival = nullptr;
        }
    }
    if (!IsValid(Rival))
    {
        Rival = nullptr;
        Status = TEXT("Rival unavailable");
        UE_LOG(LogTemp,Error,TEXT("TrackLabRival failed to initialise car=%s"),*CarId);
        if (bTelemetry) RequestEngineExit(TEXT("Missing rival"));
        return;
    }
    UE_LOG(LogTemp,Display,TEXT("TrackLabRivalGrid car=%s gp=%d gap_m=%.3f player_s=%.4f rival_s=%.4f"),
        *CarId,int32(Route.bGP),std::remainder(Rival->Road.DistanceM-Road.DistanceM,Route.LengthM()),Elapsed,Rival->Elapsed);
}

void ATrackLabDrive::BindDriverBests()
{
    if (bIsRival || bTelemetry || bScriptedBenchmark || bControlTrial || bGroundCheck || !bCircuit || !Scenario.IsEmpty() ||
        GIsEditor || FApp::UseFixedTimeStep() || FApp::IsUnattended() ||
        FParse::Param(FCommandLine::Get(),TEXT("RenderOffScreen")) ||
        FParse::Param(FCommandLine::Get(),TEXT("TrackLabUITest"))) return;
    DriverBests.Bind(TrackLab::ProfileDir(),CarId,Route.bGP,Route.TimingFingerprint(),bRivalEnabled);
}

void ATrackLabDrive::ResetRun()
{
    HideLensDrops(true);
    ResetReview();
    BindDriverBests();
    ClearRecovery();
    StopRumble();
    Paint.Reset();
    Brain = {};
    TrackWater = {};
    Signals = {};
    SweptM = 0.;
    ServiceTime = -1.;
    PitTyre = ERaceTyre::Baseline;
    bTyreOnRelease = false;
    if (Crew) Crew->Hide();
    WildlifeEye = FVector::ZeroVector;
    AerialTime = -1.;
    ClearDebris();
    if (Skids) Skids->ResetMarks();
    if (Effects) Effects->ResetEffects();
    FirstHit = -1.;
    LastImpact = {};
    Elapsed = LastTrace = 0.;
    ShotIndex = 0;
    if (bCircuit)
    {
        // Turn in before the 1,320 m GP crest. Guide runs through the same
        // controls as a normal demo. No lift or landing forces are scripted.
        const bool bCrest = bCrestTrial && bDemo && Route.bGP;
        Road = bCrest ? Route.Sample(1305.,-3.) : Route.Sample(bIsRival ? -4. : -12.);
        LastInput = {};
        Car.Reset(Model,Road.X,Road.Y,Road.YawRad-(bCrest ? .12 : 0.),BodyVariant(CarId));
        if (bCrest) Car.SetSpeed(LaunchSpeed);
        Route.ApplySurface(Car);
        Timing = {};
        CompletedLaps = 0;
        // The two grid centres are 12 m and 4 m before the first timed lap.
        if (bIsRival || bRivalEnabled) LapProgress.Anchor(Route,Road,-1);
        MaxOffset = LastLap = BestLap = 0.;
        LapStart = -1.;
        Status = Route.bGP ? TEXT("Brands Hatch GP") : TEXT("Brands Hatch Indy");
#if !UE_BUILD_SHIPPING
        if (Scenario == TEXT("service"))
        {
            LapProgress = {};
            Road = Route.Sample(5.,11.);
            LastInput = {};
            Car.Reset(Model,Road.X,Road.Y,Road.YawRad,BodyVariant(CarId));
            Route.ApplySurface(Car);
            for (auto& W : Car.Wheels)
            {
                W.Pickup.Step(EPickupSurface::Grass,5.f,0.f,true);
                W.Pickup.Step(EPickupSurface::Gravel,4.f,0.f,true);
                W.Wear = .68;
                W.LockDamage = .54;
            }
            StartService();
        }
#endif
    }
    else
    {
        const bool bRub = bDemo && Scenario==TEXT("rub");
        LastInput = {};
        Car.Reset(Model, bRub ? RubTrial::StartX : bDemo ? -30. : -62.,0.,bDemo && bRearTrial ? UE_DOUBLE_PI : 0.,BodyVariant(CarId));
        RangeSurface::Contacts()(Car);
        const double Speed = LaunchSpeed>0. ? LaunchSpeed : bRub ? RubTrial::Speed : 17.;
        if (bDemo) Car.SetSpeed((bRearTrial ? -1. : 1.)*Speed);
        Status = bRub ? TEXT("Side scrape") : bBarrier ? TEXT("Offset strike") : TEXT("Free run");
    }
    // Measure both authored skins once. A mirrored legacy right quarter
    // keeps the left mesh, so reflect its centre across the car as well.
    for (int32 I=0; I<2; ++I)
    {
        const FVisual* Quarter = Visuals.Find(I ? TEXT("HurtCornerR") : TEXT("HurtCornerL"));
        const bool bMirror = I && !Quarter;
        if (bMirror) Quarter = Visuals.Find(TEXT("MirrorCornerR"));
        if (!Quarter) continue;
        const FBox Bounds = Quarter->Mesh->GetStaticMesh()->GetBoundingBox();
        auto& Hinge = Car.FrontPanels[I];
        Hinge.HalfX = .01*Bounds.GetExtent().X;
        Hinge.HalfY = .01*Bounds.GetExtent().Y;
        Hinge.CentreX = .01*Bounds.GetCenter().X;
        Hinge.CentreY = (bMirror ? -.01 : .01)*Bounds.GetCenter().Y;
    }
    Barriers.Reset();
    if (Wall)
    {
        Wall->SetVisibility(bBarrier);
        if (bBarrier)
        {
            const double Y = StrikeSide*1.92;
            const double StackYaw = StrikeSide*(Model == ERaceModel::Ridgeback ? .85 : .75);
            const FRaceBarrier Stack = bDemo && Scenario==TEXT("rub") ? RubTrial::Stack(Car.Spec,StrikeSide) :
                FRaceBarrier{1, 0., Y, .4115, 1.5, StackYaw};
            Barriers.Add(Stack);
            Wall->SetWorldLocationAndRotation(FVector(100.*Stack.X,100.*Stack.Y,0), FRotator(0,Degrees(Stack.YawRad),0));
        }
    }
    if (!bCircuit) for (int Sign : {-1,1})
    {
        Barriers.Add({2,0.,Sign*30.,177.5,.18,0.});
        Barriers.Add({3,Sign*180.,0.,.20,30.,0.});
    }
    PositionVehicle();
    if (bIsRival) return;
    ResetRival();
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

void ATrackLabDrive::SavePadAxis()
{
    auto& Axis = Pad.Axes[Pad.Axis];
    Axis.Clamp();
    const TCHAR* Section = PadSections[Pad.Axis];
    GConfig->SetInt(Section,TEXT("Dead"),Axis.Dead,TrackLab::ProfileSettings());
    GConfig->SetInt(Section,TEXT("Full"),Axis.Full,TrackLab::ProfileSettings());
    GConfig->SetInt(Section,TEXT("Curve"),Axis.Curve,TrackLab::ProfileSettings());
    GConfig->Flush(false,TrackLab::ProfileSettings());
    ArmControls();
}

void ATrackLabDrive::AdjustRumble(int32 Direction)
{
    RumbleLevel = FMath::Clamp(RumbleLevel + 25 * Direction,0,100);
    GConfig->SetInt(TEXT("TrackLab.Input"),TEXT("Rumble"),RumbleLevel,TrackLab::ProfileSettings());
    GConfig->Flush(false,TrackLab::ProfileSettings());
    StopRumble();
}

void ATrackLabDrive::StopRumble()
{
    bPadFeedback = false;
    Rumble = {};
    for (uint64* Handle : {&LargeMotor, &SmallMotor})
    {
        if (*Handle && IsValid(Driver))
            Driver->PlayDynamicForceFeedback(0.f,0.f,false,false,false,false,EDynamicForceFeedbackAction::Stop,*Handle);
        *Handle = 0;
    }
}

void ATrackLabDrive::UpdateRumble(double Dt)
{
    if (!bCanRumble || !RumbleLevel || !bPadFeedback || bAwaitPadNeutral ||
        !FApp::HasFocus() || bControlsBlocked || bPadLost || bTelemetry || (bDemo && !Workshop))
    {
        StopRumble();
        return;
    }
    const auto Output = Rumble.Step(Car,Dt,RumbleLevel);
    // Refresh our own finite handles, never the controller's global state.
    auto Send = [this](uint64& Handle, float Level, bool bLarge)
    {
        if (Level <= 0.f && !Handle) return;
        const auto Action = Level > 0.f ? EDynamicForceFeedbackAction::Start : EDynamicForceFeedbackAction::Stop;
        Handle = Driver->PlayDynamicForceFeedback(Level,.12f,bLarge,!bLarge,bLarge,!bLarge,Action,Handle);
    };
    Send(LargeMotor,Output.Large,true);
    Send(SmallMotor,Output.Small,false);
}

void ATrackLabDrive::PadConnectionChanged(bool bConnected)
{
    Pad.Drift = FRacePad::EDrift::Idle;
    // The desktop preview has a single local driver. Pause only if
    // the pad was used to drive. Keyboard users can always take over.
    if (!bConnected && bPadDriving)
    {
        bPadLost = Recovery.Stage==ERecoveryStage::Confirm || (!bControlsBlocked && (!bDemo || Workshop));
        bPadDriving = false;
        if (Driver) Driver->FlushPressedKeys();
    }
    ArmControls();
}

FRaceInput ATrackLabDrive::Controls()
{
    if (Recovery.Committed()) return FRaceRecovery::Brake();
    if (bDemo && !Workshop)
    {
        if (bCrestTrial && Route.bGP && Elapsed<1.1) return Route.Guide(Car,LaunchSpeed);
        if (bCircuit) return Route.Guide(Car);
        if (Scenario==TEXT("rub")) return RubTrial::Controls(Car,StrikeSide,FirstHit<0. ? -1. : Elapsed-FirstHit);
        // Apply the ordinary handbrake, then let the tyres spin back up before the stack.
        if (bLockBeforeImpact && FirstHit < 0.)
            return FRaceInput::Driver(Car.ForwardMps,0.,false,0.,0.,Car.X < -10.);
        if (FirstHit < 0.) return {bRearTrial ? 0. : .10,0.,0.};
        const double Since = Elapsed - FirstHit;
        if (Since < 3.) return {.55,0.,0.};
        return {0.,.7,0.};
    }
    auto Held = [this](const FKey& A, const FKey& B) { return Driver->IsInputKeyDown(A) || Driver->IsInputKeyDown(B); };
    const double Stick = Pad.Axes[0].Shape(Driver->GetInputAnalogKeyState(EKeys::Gamepad_LeftX));
    const double Brake = Pad.Axes[1].Shape(FMath::Max(0.,double(Driver->GetInputAnalogKeyState(EKeys::Gamepad_LeftTriggerAxis))));
    const double Throttle = Pad.Axes[2].Shape(FMath::Max(0.,double(Driver->GetInputAnalogKeyState(EKeys::Gamepad_RightTriggerAxis))));
    const bool bBack = Driver->IsInputKeyDown(EKeys::Gamepad_FaceButton_Right);
    const bool bHandbrake = Driver->IsInputKeyDown(EKeys::Gamepad_FaceButton_Bottom);
    // Shape is zero only inside the physical dead zone, independent of
    // response or full travel. A held soft pedal still blocks rearming.
    const bool bActive = bBack || bHandbrake || Stick!=0. || Throttle>0. || Brake>0.;
    if (!bActive) bAwaitPadNeutral = false;
    const bool bPad = bActive && !bAwaitPadNeutral;
    const bool bKeyBack = Held(EKeys::S,EKeys::Down);
    const bool bReverse = bKeyBack || (bPad && bBack);
    const bool bForward = Held(EKeys::W,EKeys::Up);
    const bool bKeyRight = Held(EKeys::D,EKeys::Right), bKeyLeft = Held(EKeys::A,EKeys::Left);
    const bool bSpace = Driver->IsInputKeyDown(EKeys::SpaceBar);
    if (bAwaitRecoveryRelease)
    {
        if (bForward || bKeyBack || bSpace || bActive) return FRaceRecovery::Brake();
        bAwaitRecoveryRelease = false;
    }
    const int Keyboard = int(bKeyRight)-int(bKeyLeft);
    // Keep the disconnect guard independent. Mixed input stops vibration
    // until the player drives on the pad again.
    if (bKeyLeft || bKeyRight || bKeyBack || bForward || bSpace) bPadFeedback = false;
    else if (bPad) bPadFeedback = true;
    if (bPad) bPadDriving = true;
    else if (Keyboard || bReverse || bForward || bSpace) bPadDriving = false;
    const double Steer = bPad ? Stick : 0.;
    const double Forward = bForward ? 1. : bPad ? Throttle : 0.;
    const double Pedal = bPad ? Brake : 0.;
    return FRaceInput::Driver(Car.ForwardMps,Forward,bReverse,Pedal,FMath::Clamp(Steer+Keyboard,-1.,1.),
                              bSpace || (bPad && bHandbrake));
}

FQuat ATrackLabDrive::BladeRotation(double Sweep)
{
    // GT spindle normal and spring angle fitted to gt_body.py's bowed pane.
    // The full stroke is 45 degrees. The pressure arm leans in by 4.61 degrees.
    const double Lean = -Sweep*(1.42+Sweep*(1.53+1.66*Sweep));
    return FQuat(FVector(.5,0.,.866025403784439),FMath::DegreesToRadians(45.*Sweep))*
           FQuat(FVector::RightVector,FMath::DegreesToRadians(Lean));
}

void ATrackLabDrive::PositionWiper()
{
    if (const auto* Primary=Visuals.Find(TEXT("Wiper")))
    {
        const double Sweep=FMath::Clamp(double(WiperSweep()),0.,1.);
        if (CarId==TEXT("GT"))
        {
            Primary->Mesh->SetWorldLocationAndRotation(ChassisFrame.TransformPosition(Primary->Centre),
                ChassisFrame.GetRotation()*BladeRotation(Sweep));
            return;
        }
        // Keep the rubber edge on the curved pane as the arm pivots.
        const double Key=Sweep*16.;
        const int32 I=FMath::Min(15,int32(Key));
        for (const auto& Blade : TrackLab::FleetWipers::Blades)
        {
            if (CarId!=Blade.Car) continue;
            const auto* Part=Visuals.Find(FName(Blade.Part));
            if (!Part) continue;
            const auto& A=Blade.Keys[I];
            const auto& B=Blade.Keys[I+1];
            Part->Mesh->SetWorldLocationAndRotation(
                ChassisFrame.TransformPosition(FMath::Lerp(A.Position,B.Position,Key-I)),
                ChassisFrame.GetRotation()*FQuat::Slerp(A.Rotation,B.Rotation,Key-I));
        }
    }
}

void ATrackLabDrive::PositionVehicle()
{
    if (bCircuit || Workshop)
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
    const FVector Origin = FVector(100.*Car.X,100.*Car.Y,100.*Road.Z) + (Workshop ? Workshop->GetActorLocation() : FVector::ZeroVector);
    const FRotator Heading(RoadPitch,Degrees(Car.YawRad),RoadRoll);
    const double Pitch = Car.PitchRad+(Workshop ? Workshop->JointPitchRad : 0.);
    struct FWheelSeat
    {
        FVector Centre, Point;
        double ContactM, Radius, Height;
    };
    FWheelSeat Seats[4];
    double FloorDelta[4];
    bool bFitRoad = bCircuit && Venue && !Workshop && !bSelecting && !Recovery.Parked() && ServiceTime<0.;
    for (int32 I=0; I<4; ++I)
    {
        const FRaceWheel& Wheel = Car.Wheels[I];
        const FVisual& V = Visuals.FindChecked(Wheels[I]);
        const double Setback = FMath::Abs(Wheel.ToeRad)*25.;
        const FVector Centre = V.Centre + FVector((I < 2 ? -1 : 1)*Setback, (I%2 ? 1 : -1)*.5*Setback,0);
        const FVector Point = Origin + Heading.RotateVector(Centre);
        const FVector Hub = Point - (Workshop ? Workshop->GetActorLocation() : FVector::ZeroVector);
        const double ContactM = Workshop ? Workshop->Project(Hub.X*.01,Hub.Y*.01).Z :
            bCircuit ? (Venue ? Venue->SurfaceZMetres(Hub.X*.01,Hub.Y*.01) : 0.) :
                       RangeSurface::SeatM(Hub.X*.01,Hub.Y*.01);
        const double Radius = FRaceTyreVisuals::SupportRadiusCm(*V.Mesh->GetStaticMesh(),I,Wheel.CamberRad);
        const double Seat = (ContactM+Wheel.GapM)*100.+
            Radius*FMath::Sqrt(1.+Wheel.Grade*Wheel.Grade+Wheel.CrossGrade*Wheel.CrossGrade);
        Seats[I] = {Centre,Point+FVector(0,0,Seat-Hub.Z),ContactM,Radius,Seat};
        if (Wheel.bWheelReleased) bFitRoad = false;
        // The spring already accounts for kerb height and any free travel.
        FloorDelta[I] = Seat-Hub.Z-100.*(Wheel.GapM+Wheel.KerbHeightM);
        if (bGroundCheck && !Wheel.bWheelReleased)
            UE_LOG(LogTemp,Display,TEXT("TrackLabGround wheel=%d hub_cm=%.3f wanted_cm=%.3f correction_cm=%.3f radius_cm=%.3f"),
                I,Hub.Z,Seat,Seat-Hub.Z,Radius);
    }
    FRotator Attitude(RoadPitch+Degrees(Pitch),Heading.Yaw,RoadRoll+Degrees(Car.RollRad));
    FVector Chassis = Origin + FVector(0,0,100.*Car.HeaveM);
    if (bFitRoad)
    {
        // Fit the loaded body to the four tyre seats. The fitted road plane
        // can extend above the verge or miss steep changes of grade.
        const double Blend = 1.-FMath::SmoothStep(0.,.20,Car.LiftM);
        const double FL=FloorDelta[0], FR=FloorDelta[1], RL=FloorDelta[2], RR=FloorDelta[3];
        Chassis.Z += .25*Blend*(FL+FR+RL+RR);
        Attitude.Pitch += Degrees(.005*Blend*(FL+FR-RL-RR)/Car.Spec.Wheelbase);
        Attitude.Roll += Degrees(.005*Blend*(FL+RL-FR-RR)/Car.Spec.TrackWidth);
    }
    ChassisFrame = FTransform(Attitude,Chassis);
    Paint.Position(ChassisFrame,Workshop!=nullptr);
    PositionGraphics(ChassisFrame);
    const FQuat Down(FVector::RightVector,UE_DOUBLE_HALF_PI);
    if (AmbientShadows.Num()==5)
    {
        UDecalComponent* Foot = AmbientShadows[4];
        Foot->SetVisibility(Car.LiftM<.35);
        Foot->DecalSize = FVector(32.,Car.Spec.HalfWidth*119.,Car.Spec.HalfLength*115.);
        Foot->SetWorldLocationAndRotation(Origin,Heading.Quaternion()*Down);
    }
    const FDamagePose Damage(Car);
    const bool bRight = Damage.PrimaryFront==1;
    const EBodySkin Front = Damage.Body[Damage.PrimaryFront];
    const bool bSplit = Visuals.Contains(BodySlots[0][0]);
    auto Pose = [&](FName Part, bool bShow, bool bFlip = false, bool bMount = false, int32 Panel = INDEX_NONE)
    {
        if (const FVisual* V = Visuals.Find(Part))
        {
            // Hide attached number films with their parent endplate or wing.
            V->Mesh->SetVisibility(bShow,V->Mesh->IsVisible()!=bShow && V->Mesh->GetNumChildrenComponents()>0);
            // ReleasePart takes its launch pose from the original mount even
            // when the damaged replacement is the mesh currently on screen.
            if (!bShow && !bMount) return;
            const FVector Mirror(1,bFlip ? -1 : 1,1);
            if (Panel!=INDEX_NONE && Car.FrontPanels[Panel].Angle!=0.)
            {
                const auto& Hinge = Car.FrontPanels[Panel];
                const FVector Pin = 100.*FVector(Hinge.CentreX+Hinge.PivotX,Hinge.CentreY+Hinge.PivotY,0.);
                const FQuat Swing(FVector::UpVector,Hinge.Angle);
                const FVector Mount = V->Centre*Mirror+Pin-Swing.RotateVector(Pin);
                V->Mesh->SetWorldTransform(FTransform(Attitude.Quaternion()*Swing,
                    Chassis+Attitude.RotateVector(Mount),Mirror));
                return;
            }
            V->Mesh->SetWorldTransform(FTransform(Attitude,Chassis + Attitude.RotateVector(V->Centre * Mirror), Mirror));
        }
    };
    if (bSplit)
    {
        for (int32 I=0; I<4; ++I)
            for (int32 Skin=0; Skin<3; ++Skin)
                Pose(BodySlots[I][Skin],int32(Damage.Body[I])==Skin);
    }
    Pose(TEXT("Body"),!bSplit && Front==EBodySkin::Clean);
    Pose(TEXT("HurtBody"),!bSplit && Front==EBodySkin::Dented,bRight);
    Pose(TEXT("WreckBody"),!bSplit && Front==EBodySkin::Torn,bRight);
    const bool bScreen = Front==EBodySkin::Torn && Visuals.Contains(TEXT("WreckGlass"));
    PositionWiper();
    Pose(TEXT("Driver"),true);
    if (const auto* Head = Visuals.Find(TEXT("DriverHead")))
    {
        Head->Mesh->SetVisibility(true);
        const bool bNeutral = bReduceMotion || (!Workshop && (bSelecting || ServiceTime>=0. || Recovery.Parked()));
        Head->Mesh->SetWorldTransform(TrackLab::DriverHeadPose(Car,ChassisFrame,bNeutral));
    }
    if (const auto* Rim = Visuals.Find(TEXT("Steering")))
    {
        const TrackLab::FDriverSteeringPose Hands(Car,!Workshop && (bSelecting || ServiceTime>=0. || Recovery.Parked()));
        auto Attach = [&](const FVisual& Part, const FTransform& Local)
        {
            Part.Mesh->SetVisibility(true);
            Part.Mesh->SetWorldTransform(Local*ChassisFrame);
        };
        Attach(*Rim,FTransform(Hands.Twist,Rim->Centre));
        for (int32 I=0; I<2; ++I)
        {
            const auto* Upper = Visuals.Find(I ? TEXT("UpperR") : TEXT("UpperL"));
            const auto* Fore = Visuals.Find(I ? TEXT("ForeR") : TEXT("ForeL"));
            if (!Upper || !Fore) continue;
            FTransform A,B;
            Hands.Arm(I ? 1. : -1.,Rim->Centre,Upper->Centre,Fore->Centre,A,B);
            Attach(*Upper,A);
            Attach(*Fore,B);
        }
    }
    Pose(TEXT("Glass"),!bScreen);
    Pose(TEXT("WreckGlass"),bScreen,bRight);
    const auto LampL = Car.Wheels[0].Parts.Lamp, LampR = Car.Wheels[1].Parts.Lamp;
    Pose(TEXT("LampL"),LampL==ELampStage::Lit,false,true);
    Pose(TEXT("LampR"),LampR==ELampStage::Lit,false,true);
    Pose(TEXT("HurtLampL"),LampL==ELampStage::Failed);
    Pose(TEXT("HurtLampR"),LampR==ELampStage::Failed);
    Pose(TEXT("MirrorLampR"),LampR==ELampStage::Failed,true);
    Pose(TEXT("CornerL"),Damage.Body[0]==EBodySkin::Clean,false,true,0);
    Pose(TEXT("CornerR"),Damage.Body[1]==EBodySkin::Clean,false,true,1);
    Pose(TEXT("HurtCornerL"),Damage.Body[0]==EBodySkin::Dented,false,false,0);
    Pose(TEXT("HurtCornerR"),Damage.Body[1]==EBodySkin::Dented,false,false,1);
    Pose(TEXT("MirrorCornerR"),Damage.Body[1]==EBodySkin::Dented,true,false,1);
    Pose(TEXT("LooseLampL"), false);
    Pose(TEXT("LooseLampR"), false);
    Pose(TEXT("LooseCornerL"), false);
    Pose(TEXT("LooseCornerR"), false);
    Pose(TEXT("LooseLip"), false);
    const bool bLipLost = Damage.Lip==EGrilleStage::Detached || (!Workshop && Released.Contains(TEXT("Lip")));
    const bool bBentLip = Damage.Lip==EGrilleStage::Buckled && Visuals.Contains(TEXT("HurtLip"));
    const bool bUseRight = Damage.LipSide==1 && Visuals.Contains(TEXT("HurtLipR"));
    Pose(TEXT("Lip"),!bLipLost && !bBentLip,false,true);
    Pose(TEXT("HurtLip"),!bLipLost && bBentLip && !bUseRight,Damage.LipSide==1);
    Pose(TEXT("HurtLipR"),!bLipLost && bBentLip && bUseRight);
    for (int32 I=0; I<4; ++I)
    {
        const FRaceWheel& Wheel = Car.Wheels[I];
        const FVisual& V = Visuals.FindChecked(Wheels[I]);
        Pose(Remnants[I],Wheel.bWheelReleased);
        V.Mesh->SetVisibility(!Wheel.bWheelReleased);
        const FWheelSeat& Placement = Seats[I];
        FVector Point = Placement.Point;
        const double ContactM = Placement.ContactM, Radius = Placement.Radius, Seat = Placement.Height;
        const FQuat Angle = (Car.LiftM>0. ? Attitude : Heading).Quaternion()*
            FRotator(0,Degrees(Wheel.SteerRad),Degrees(Wheel.CamberRad)).Quaternion();
        const FQuat Spin(FVector::RightVector,Wheel.SpinRad);
        if (Car.LiftM>0.)
        {
            Point = Chassis+Attitude.RotateVector(Placement.Centre+FVector(0,0,100.*Wheel.TravelM));
            // The touchdown limit uses the same slope-adjusted radius as the grounded tyre.
            const double Floor = bFitRoad ? Placement.Point.Z-100.*Wheel.GapM :
                Origin.Z+(ContactM-Road.Z)*100.+Radius;
            Point.Z = FMath::Max(Point.Z,Floor);
        }
        if (AmbientShadows.Num()==5)
        {
            UDecalComponent* Patch = AmbientShadows[I];
            Patch->SetVisibility(!Wheel.bWheelReleased && Wheel.GapM<.05);
            Patch->DecalSize = FVector(17.,V.Mesh->GetStaticMesh()->GetBoundingBox().GetExtent().Y*1.7,Radius*1.04);
            Patch->SetWorldLocationAndRotation(Point-Heading.RotateVector(FVector(0,0,Radius)),Angle*Down);
        }
        V.Mesh->SetWorldLocationAndRotation(Point,Angle*Spin);
        Tread.Update(I,V.Mesh,Wheel);
        if (const FVisual* Brake = Visuals.Find(Brakes[I]))
        {
            Brake->Mesh->SetVisibility(!Wheel.bWheelReleased);
            Brake->Mesh->SetWorldLocationAndRotation(Point,Angle);
        }
        if (I<2 || Model!=ERaceModel::Ironvale) continue;
        const FVisual* Flap = Visuals.Find(I==2 ? TEXT("FlapL") : TEXT("FlapR"));
        if (!Flap) continue; // Older exports include the rubber in the body.
        const bool bClean = Damage.Body[I]==EBodySkin::Clean;
        Flap->Mesh->SetVisibility(bClean);
        if (!bClean) continue; // The damaged quarter includes its own curled flap.
        const FVector Pin = Chassis+Attitude.RotateVector(Flap->Centre);
        const FBox Bounds = Flap->Mesh->GetStaticMesh()->GetBoundingBox();
        const FVector SurfacePoint = Point-FVector(0,0,Seat-100.*ContactM);
        const FVector Normal = Heading.RotateVector(FVector::UpVector);
        const double Height = FVector::DotProduct(Normal,Pin-SurfacePoint);
        const FVector LocalUp = Attitude.UnrotateVector(Normal);
        const auto Clearance = [&](double Turn)
        {
            const FVector N = FQuat(FVector::RightVector,Turn).UnrotateVector(LocalUp);
            return Height+FVector::DotProduct(N,Bounds.GetCenter())-FVector::DotProduct(N.GetAbs(),Bounds.GetExtent());
        };
        // Rubber sweeps rearwards around its top pin. Never jack the cabin
        // up or apply another force just to clear the opposite mud flap.
        double Low=0., High=0.;
        if (Clearance(0.)<.1)
        {
            High=UE_DOUBLE_HALF_PI;
            for (int Pass=0; Pass<10; ++Pass)
            {
                const double Mid=.5*(Low+High);
                if (Clearance(Mid)<.1) Low=Mid;
                else High=Mid;
            }
        }
        Flap->Mesh->SetWorldLocationAndRotation(Pin,Attitude.Quaternion()*FQuat(FVector::RightVector,High));
    }
}

void ATrackLabDrive::ReleasePart(FName Name, const FRaceImpact& Hit, float MassKg)
{
    const FVisual* V = Visuals.Find(Name);
    if (!V || Released.Contains(Name)) return;
    Released.Add(Name);
    // Launch from the actual attachment. The local bounds centre may differ from its pivot.
    const FTransform Pose = V->Mesh->GetComponentTransform();
    const FVisual* Broken = Visuals.Find(FName(*(TEXT("Loose")+Name.ToString())));
    UStaticMesh* Asset = (Broken ? Broken : V)->Mesh->GetStaticMesh();
    const FBox Bounds = Asset->GetBoundingBox();
    AActor* Loose = GetWorld()->SpawnActor<AActor>();
    UBoxComponent* Solid = NewObject<UBoxComponent>(Loose);
    Loose->SetRootComponent(Solid);
    if (Name == Wheels[Hit.Corner]) Solid->ComponentTags.Add(TEXT("Wheel"));
    else if (Model == ERaceModel::Vela || Name == TEXT("Lip")) Solid->ComponentTags.Add(TEXT("Composite"));
    else if (Name == TEXT("LampL") || Name == TEXT("LampR")) Solid->ComponentTags.Add(TEXT("Lens"));
    Solid->SetMobility(EComponentMobility::Movable);
    Solid->SetBoxExtent((Bounds.GetExtent()*.86).ComponentMax(FVector(1.5)));
    Solid->SetCollisionProfileName(TEXT("PhysicsActor"));
    Solid->SetCollisionResponseToChannel(ECC_Pawn,ECR_Ignore);
    Solid->SetWorldLocationAndRotation(Pose.TransformPosition(Bounds.GetCenter()),Pose.GetRotation());
    Solid->RegisterComponent();
    UStaticMeshComponent* Skin = NewObject<UStaticMeshComponent>(Loose);
    Skin->SetMobility(EComponentMobility::Movable);
    Skin->SetStaticMesh(Asset);
    const auto* Painted = (Broken ? Broken : V)->Mesh;
    for (int32 I=0; I<Painted->GetNumMaterials(); ++I)
        if (auto* M=Painted->GetMaterial(I); M && M!=Asset->GetMaterial(I)) Skin->SetMaterial(I,M);
    Skin->SetCollisionEnabled(ECollisionEnabled::NoCollision);
    Skin->SetupAttachment(Solid);
    Skin->SetRelativeLocation(-Bounds.GetCenter());
    Skin->RegisterComponent();
    TransferRacePlate(V->Mesh,Skin);
    if (Name == Wheels[Hit.Corner])
        FRaceTyreVisuals::AttachReleased(Hit.Corner,Skin,Car.Wheels[Hit.Corner]);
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
    else if (Hit.Corner<2 && Name==(Hit.Corner ? TEXT("CornerR") : TEXT("CornerL")))
    {
        const auto& Hinge = Car.FrontPanels[Hit.Corner];
        const FVector Axis = Pose.GetUnitAxis(EAxis::Z);
        const FVector SizeM = .01*Solid->GetUnscaledBoxExtent();
        const double LooseI = MassKg*(SizeM.X*SizeM.X+SizeM.Y*SizeM.Y)/3.;
        const double Spin = FVector::DotProduct(Rotation,Axis);
        Rotation += Axis*(Hinge.ReleaseRate(Spin,LooseI)-Spin);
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
    if (Audio) Audio->Contact(Hit);
    const FRaceWheel& Wheel = Car.Wheels[Hit.Corner];
    UE_LOG(LogTemp, Display, TEXT("TrackLabImpact t=%.4f barrier=%d corner=%d speed_mps=%.4f impulse_ns=%.2f work_j=%.2f crush_mm=%.2f toe_deg=%.3f panel=%d lamp=%d grille=%d wheel=%d role=%s vehicle=%d loss_j=%.2f normal_j=%.2f slide_j=%.2f hinge_j=%.2f residual_j=%.2f"),
        Workshop ? TestElapsed : Elapsed,Hit.BarrierId,Hit.Corner,Hit.ClosingMps,Hit.ImpulseNs,Hit.AbsorbedJ,Hit.CrushM*1000.,Degrees(Wheel.ToeRad),
        int32(Hit.bPanelReleased),int32(Hit.bLampReleased),int32(Hit.bGrilleReleased),int32(Hit.bWheelReleased),
        bIsRival ? TEXT("rival") : TEXT("player"),int32(Hit.bVehicle),Hit.LostJ,Hit.NormalJ,
        Hit.LostJ-Hit.NormalJ,Hit.HingeJ,Hit.NormalJ-Hit.AbsorbedJ-Hit.HingeJ);
    if (!Workshop && FirstHit < 0.) FirstHit = Elapsed;
    const int32 FirstPiece = Debris.Num();
    if (Hit.Corner < 2)
    {
        const auto& Hinge = Car.FrontPanels[Hit.Corner];
        if (Hinge.Limit!=0.)
            UE_LOG(LogTemp,Display,TEXT("TrackLabHinge corner=%d angle_deg=%.3f rate_rad_s=%.4f hinge_j=%.4f released=%d"),
                Hit.Corner,Degrees(Hinge.Angle),Hinge.Rate,Hit.HingeJ,int32(Hit.bPanelReleased));
        if (Hit.bPanelReleased) ReleasePart(Hit.Corner ? TEXT("CornerR") : TEXT("CornerL"),Hit,float(FPanelHinge::MassKg));
        if (Hit.bLampReleased) ReleasePart(Hit.Corner ? TEXT("LampR") : TEXT("LampL"),Hit,1.4f);
        if (Hit.bGrilleReleased) ReleasePart(TEXT("Lip"),Hit,3.8f);
    }
    else if (Hit.bPanelReleased || Hit.bLampReleased)
    {
        const auto* Rear = Visuals.Find(BodySlots[Hit.Corner][Wheel.Parts.Panel==EPanelStage::Detached ? 2 : 1]);
        if (Rear) PartsReleased += TrackLab::ReleaseRearFragments(*Rear->Mesh, Model, Hit, Debris, Released);
    }
    if (Hit.bWheelReleased) ReleasePart(Wheels[Hit.Corner],Hit,24.f);
    if (Audio)
        for (int32 I=FirstPiece; I<Debris.Num(); ++I) Audio->WatchDebris(Debris[I],Hit);
    if (Workshop) return; // Leave parked race status and replay untouched.
    // A centred impact can generate two events in the same step. Summarise
    // the persistent damage instead of reporting only the last event.
    const FDamagePose Damage(Car);
    const TCHAR* Corners[] = {TEXT("FL"),TEXT("FR"),TEXT("RL"),TEXT("RR")};
    FString Affected;
    FString LostWheels;
    for (int32 I=0; I<4; ++I)
    {
        if (Damage.Affected[I]) { Affected += TEXT(" "); Affected += Corners[I]; }
        if (Car.Wheels[I].bWheelReleased) { LostWheels += TEXT(" "); LostWheels += Corners[I]; }
    }
    if (!LostWheels.IsEmpty()) Status = TEXT("Wheel loss")+LostWheels;
    else Status = Affected.IsEmpty() ? FString(TEXT("Contact")) : TEXT("Damage")+Affected;
}

void ATrackLabDrive::SetBroadcast(int32 Era, int32 Tape)
{
    BroadcastEra = Era>=0 && Era<=3 ? Era : 0;
    TapeStrength = FMath::Clamp(Tape,0,2);
    RefreshBroadcast();
}

void ATrackLabDrive::RefreshBroadcast()
{
    if (!Camera) return;
    const bool bTV = CameraMode==2 && !bSelecting && !Workshop && ServiceTime<0. &&
        !Recovery.Parked() && !bWatchWildlife;
    const int32 Era = bTV && BroadcastEra>=1 && BroadcastEra<=3 ? BroadcastEra : 0;
    const int32 Tape = Era==1 ? FMath::Clamp(TapeStrength,0,2) : 0;
    const int32 Key = Era*8 + Tape*2 + int32(bReduceMotion);
    auto& Post=Camera->GetCameraComponent()->PostProcessSettings;
    const bool bRoad = Workshop || (!bSelecting && ServiceTime<0. && !bWatchWildlife && !Recovery.Parked());
    const float Speed = bRoad ? float(Car.SpeedMps) : 0.f;
    if (Key==AppliedBroadcast)
    {
        SpeedBlur(Post,Speed,CameraMode,Era);
        return;
    }

    // The camera is shared with the garage, workshop and pit stop. Capture its
    // complete prior overrides once on entry, including exposure and base blur.
    FPostProcessSettings& P = Camera->GetCameraComponent()->PostProcessSettings;
    if (!CleanPost) CleanPost = MakeShared<FPostProcessSettings>(P);
    else P = *CleanPost;
    AppliedBroadcast = Key;
    if (Era) GradeCamera(P,Era,Tape);
    else if (!bReduceMotion) CleanPost.Reset();
    SpeedBlur(P,Speed,CameraMode,Era);
}

void ATrackLabDrive::SpeedBlur(FPostProcessSettings& Post,float Speed,int32 Mode,int32 Era) const
{
    // Use scene velocities so the tracked vehicle stays sharp and the
    // foreground flows past it. Cap the shutter on driver-mounted views.
    const float Pace=FMath::SmoothStep(4.f,49.f,Speed);
    const bool bMounted=Mode==CockpitMode || Mode==3;
    // The front three-quarter rig sees the body sweep vertically over crests.
    // Keep fine paint detail while retaining some movement in the wheels.
    const bool bFront = Mode==1;
    const float Peak=bFront ? .11f : bMounted ? .24f : Mode==2 ? .36f : .32f;
    const float Base=Era==1 ? .21f : Era==2 ? .17f : Era==3 ? .125f : .055f;
    Post.bOverride_MotionBlurAmount=Post.bOverride_MotionBlurMax=true;
    Post.MotionBlurAmount=bReduceMotion || Mode==4 ? 0.f : FMath::Lerp(Base,Peak,Pace);
    Post.MotionBlurMax=bFront ? .30f : bMounted ? .85f : 1.2f;
}

void ATrackLabDrive::GradeCamera(FPostProcessSettings& P,int32 Era,int32 Tape) const
{
    // Only the scene passes through the native lens. The HUD stays sharp.
    // Approximate the three colour responses from Editor/Broadcast.cs without
    // an extra screen copy. PAL lines, delayed chroma and torn fields are omitted.
    const bool bTape = Era==1;
    const bool bNineties = Era==2;
    const float Wear = Tape==0 ? .33f : Tape==1 ? 1.f : 1.65f;
    P.bOverride_ColorSaturation = P.bOverride_ColorContrast = true;
    P.bOverride_ColorGain = P.bOverride_ColorOffsetShadows = P.bOverride_ColorGainHighlights = true;
    P.ColorSaturation = FVector4(1.,1.,1.,bTape ? .91 : bNineties ? 1.14 : 1.055);
    P.ColorContrast = FVector4(1.,1.,1.,bTape ? .94 : bNineties ? 1.095 : 1.04);
    P.ColorGain = bTape ? FVector4(1.088,1.015,.923,1.) :
        bNineties ? FVector4(.974,1.,1.029,1.) : FVector4(.928,1.028,1.072,1.);
    P.ColorOffsetShadows = bTape ? FVector4(.009,.005,.006,0.) :
        bNineties ? FVector4(.0005,.002,.006,0.) : FVector4(0.,.001,.002,0.);
    P.ColorGainHighlights = bTape ? FVector4(.986,.97,.945,1.) :
        bNineties ? FVector4(1.066,1.002,.931,1.) : FVector4(.985,1.,1.01,1.);

    P.bOverride_VignetteIntensity = P.bOverride_SceneFringeIntensity = true;
    P.bOverride_ChromaticAberrationStartOffset = P.bOverride_FilmGrainIntensity = true;
    P.VignetteIntensity = bTape ? .17f : bNineties ? .26f : .115f;
    P.ChromaticAberrationStartOffset = .34f;
    P.SceneFringeIntensity = bTape ? .82f*Wear : bNineties ? .42f : .12f;
    P.FilmGrainIntensity = bReduceMotion ? 0.f : bTape ? .047f*Wear : bNineties ? .022f : .009f;
}

// Keep the helmet in the recorded pose even when the driver's eye is inside
// it. A chase replay of a cockpit run must show the complete driver.
// Review moves the recorded mesh independently of the live chassis.
bool ATrackLabDrive::InstrumentFrame(FTransform& Out) const
{
    if (!(Review.bActive ? Review.bCockpitView : bCockpit)) return false;
    const auto* Pack = Visuals.Find(TEXT("Driver"));
    if (!Pack || !IsValid(Pack->Mesh) || !Pack->Mesh->IsVisible()) return false;
    Out = Pack->Mesh->GetComponentTransform();
    Out.SetLocation(Out.TransformPosition(-Pack->Centre));
    return true;
}

void ATrackLabDrive::HideHelmet(bool bHide)
{
    if (const auto* Head = Visuals.Find(TEXT("DriverHead")))
        Head->Mesh->SetHiddenInGame(bHide);
}

void ATrackLabDrive::PositionCamera()
{
    const FVector Origin = FVector(Car.X*100.,Car.Y*100.,Road.Z*100.) + (Workshop ? Workshop->GetActorLocation() : FVector::ZeroVector);
    UCameraComponent* Lens = Camera->GetCameraComponent();
    const bool bAerial = CameraMode==4 && !Workshop && !bSelecting && ServiceTime<0. && !bWatchWildlife && !Recovery.Parked();
    const bool bWasAerial = Lens->ProjectionMode==ECameraProjectionMode::Orthographic;
    const bool bPreviousCockpit = bCockpit;
    // Testing a design can leave Quick drive or Pause open behind the Workshop.
    bCockpit = CameraMode==CockpitMode && (Workshop ||
        (!bSelecting && ServiceTime<0. && !bWatchWildlife && !Recovery.Parked()));
    HideHelmet(bCockpit);
    if ((bAerial!=bWasAerial || bCockpit!=bPreviousCockpit) && Driver && Driver->PlayerCameraManager)
        Driver->PlayerCameraManager->SetGameCameraCutThisFrame();
    if (bAerial!=bWasAerial)
    {
        Lens->SetProjectionMode(bAerial ? ECameraProjectionMode::Orthographic : ECameraProjectionMode::Perspective);
        Lens->bOverrideAspectRatioAxisConstraint = bAerial;
    }
    if (bCockpit)
    {
        if (Workshop) Workshop->RestoreGantry();
        RefreshBroadcast();
        const FVector Eye = ChassisFrame.TransformPosition(CockpitEye(Model,Car.BodyVariant,CarId,Visuals.Contains(TEXT("DriverHead"))));
        const FQuat Look = ChassisFrame.GetRotation()*FRotator(-3.,0.,0.).Quaternion();
        Camera->SetActorLocationAndRotation(Eye,Look);
        Lens->SetFieldOfView(90.f);
        return;
    }
    if (bAerial)
    {
        RefreshBroadcast();
        // Keep the vertical span from Editor/Driving.cs irrespective of monitor
        // width. Screen up follows yaw alone so banking cannot tilt the map.
        if (!bWasAerial)
        {
            Lens->SetAspectRatioAxisConstraint(AspectRatio_MaintainYFOV);
            Lens->SetAutoCalculateOrthoPlanes(false);
            Lens->SetUpdateOrthoPlanes(false);
            Lens->SetOrthoNearClipPlane(80.f);
            Lens->SetOrthoFarClipPlane(180000.f);
        }
        const FVector Forward(FMath::Cos(Car.YawRad),FMath::Sin(Car.YawRad),0.);
        const double Speed = FMath::SmoothStep(4.,.89*Car.Spec.TopMps,Car.SpeedMps);
        const double Dt = Elapsed-AerialTime;
        const bool bSnap = !bWasAerial || AerialTime<0. || Dt<0. || Dt>.25;
        AerialTime = Elapsed;
        AerialFacing = bSnap ? Forward :
            FMath::Lerp(AerialFacing,Forward,1.-FMath::Exp(-10.*Dt)).GetSafeNormal(1.e-8,Forward);
        AerialSpeed = bReduceMotion ? 0. : bSnap ? Speed : FMath::Lerp(AerialSpeed,Speed,1.-FMath::Exp(-5.*Dt));
        Lens->SetOrthoWidth(float(7200.+2600.*AerialSpeed));
        const FVector Focus = Origin+AerialFacing*(800.+700.*AerialSpeed);
        Camera->SetActorLocationAndRotation(Focus+FVector(0,0,16000.),FRotator(-90.,AerialFacing.Rotation().Yaw,0.));
        return;
    }
    const FRotator Heading(RoadPitch,Degrees(Car.YawRad),RoadRoll);
    const FVector BonnetAim(1800.,0.,-94.);
    const double Ratio = Car.Spec.HalfLength/2.42;
    const double Height = Model == ERaceModel::Ironvale || Model == ERaceModel::Ridgeback ? 153. :
                          Model == ERaceModel::Apex ? 107. :
                          Model == ERaceModel::FunCup ? 79. : Model == ERaceModel::Vela ? 47. : 59.;
    FVector Eye, Target;
    float Fov = 58.f;
    // Leave room for both the cab and the contact patches. Range collision
    // shots adjust the rig again, so apply this there after those adjustments.
    const auto FitTallBody = [&]()
    {
        if (Model!=ERaceModel::Ironvale && Model!=ERaceModel::Ridgeback) return;
        Target.Z -= 30.;
        Fov = FMath::Max(Fov,Model==ERaceModel::Ridgeback ? 58.f : 54.f);
    };
    if (bSelecting && !Workshop)
    {
        const double Rig = FMath::Max(.98,Ratio);
        Eye = Origin+Heading.RotateVector(FVector(758*Rig,-622*Rig,Height+112*Rig));
        Target = Origin+Heading.RotateVector(FVector(110*Rig,126*Rig,Height*.85));
        Fov = 53.f;
    }
    else if (CameraMode == 1)
    {
        Eye = Origin + Heading.RotateVector(FVector(565*Ratio,-440*Ratio,Height + 89*Ratio));
        Target = Origin + Heading.RotateVector(FVector(34*Ratio,0,Height));
        Fov = 45.f;
        if (bCircuit || Workshop) FitTallBody();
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
        // External mounts in chassis centimetres. The chase camera's aim
        // height lies inside the taller hoods and behind the cab-over glass.
        FVector Mount(80*Ratio,-26.,Height*1.52);
        if (Model==ERaceModel::Ridgeback)
            Mount = FVector(108.,-26.,CarId==TEXT("Copperhead") ? 302. : 282.);
        else if (Model==ERaceModel::Vela) Mount = FVector(92.,-26.,93.);
        else if (Car.BodyVariant==ERaceBody::Kessel) Mount = FVector(268.,-26.,226.);
        else if (Car.BodyVariant==ERaceBody::Boreal) Mount = FVector(202.,-26.,213.);
        else if (Car.BodyVariant==ERaceBody::Volante) Mount = FVector(92.,-26.,110.);
        else if (Car.BodyVariant==ERaceBody::Mirage) Mount = FVector(82.,-26.,101.);
        else if (Model==ERaceModel::FunCup) Mount = FVector(86.,-26.,98.);
        else if (Model==ERaceModel::Apex) Mount = FVector(90.,-26.,174.);
        else if (Model==ERaceModel::Clio) Mount = FVector(100.,-26.,101.);
        else if (Model==ERaceModel::M2) Mount = FVector(80.,-26.,103.);
        Eye = ChassisFrame.TransformPosition(Mount);
        Target = Eye + Heading.RotateVector(BonnetAim);
        Fov = 82.f;
    }
    else
    {
        const double Rig = FMath::Max(.97,Ratio);
        Eye = Origin + Heading.RotateVector(FVector(-780*Rig,0,Height+200*Rig));
        Target = Origin + Heading.RotateVector(FVector(138*Rig,0,Height*.9));
        Fov = 66.f;
    }
    if (!Workshop && !bSelecting && ServiceTime>=0.)
    {
        Eye = Origin + Heading.RotateVector(FVector(635*Ratio,-440*Ratio,Height+199));
        Target = Origin + Heading.RotateVector(FVector(25,0,Height));
        Fov = 54.f;
    }
    if (bWatchWildlife && Wildlife && !Workshop && !bSelecting && !Wildlife->ViewTarget().IsZero())
    {
        Target = Wildlife->ViewTarget();
        if (WildlifeEye.IsZero())
        {
            const auto Place = Route.Project(Target.X*.01,Target.Y*.01);
            // The test camera sits beyond the safety rail and follows the take-off.
            const double Side = Place.OffsetM < 0. ? -1. : 1.;
            WildlifeEye = Target+FRotator(0,Degrees(Place.YawRad),0).RotateVector(FVector(405,Side*115,142));
        }
        Eye = WildlifeEye;
        Fov = 41.f;
    }
    if (bDemo && !bCircuit && !bSelecting && CameraMode==1)
    {
        const double Side = StrikeSide == 0 ? -.8 : StrikeSide*(bRearTrial ? -1. : 1.);
        const double Direction = bRearTrial ? -1. : 1.;
        Eye = Origin + Heading.RotateVector(FVector(Direction*565*Ratio,Side*440*Ratio,Height+89*Ratio));
        Target = Origin + Heading.RotateVector(FVector(Direction*34*Ratio,0,Height));
        if (StrikeSide==0)
        {
            Eye = Origin + Heading.RotateVector(FVector(365*Ratio,-375*Ratio,Height+365*Ratio));
            Target = Origin + Heading.RotateVector(FVector(166*Ratio,0,Height*.9));
            Fov = 43.f;
        }
    }
    if (bCrestTrial && bDemo && Route.bGP && !Workshop && !bSelecting && CameraMode==1)
    {
        // Keep the horizon and tyre clearance visible in one low tracking shot.
        Eye = Origin + Heading.RotateVector(FVector(110.*Ratio,620.*Ratio,Height+14.));
        Target = Origin + FVector(0.,0.,Height+40.*Car.LiftM);
        Fov = 54.f;
    }
    if (bDemo && !bCircuit && !Workshop && !bSelecting && Scenario==TEXT("rub"))
    {
        if (CameraMode==1)
        {
            // Same close side framing on approach and after the stack clears.
            Eye = Origin + Heading.RotateVector(FVector(115.*Ratio,StrikeSide*466.*Ratio,Height+52.));
            Target = Origin + Heading.RotateVector(FVector(12.*Ratio,StrikeSide*89.*Ratio,Height*.74));
            Fov = 43.f;
        }
        else if (CameraMode==2)
        {
            Eye = FVector(1030.,StrikeSide*690.,224.);
            Target = Origin + FVector(0.,0.,Height*.90);
            Fov = FMath::Clamp(float(FMath::RadiansToDegrees(2.*FMath::Atan(340.*Ratio/FVector::Dist(Eye,Target)))),14.f,75.f);
        }
    }
    if (bGroundCheck && !bSelecting && CameraMode==1)
    {
        Eye = Origin + Heading.RotateVector(FVector(-180*Ratio,-599*Ratio,31.));
        Target = Origin + Heading.RotateVector(FVector(-41*Ratio,0,45.));
        Fov = 52.f;
    }
    if (!bCircuit && !Workshop && !bSelecting && CameraMode!=3 && !bGroundCheck)
    {
        if (CameraMode==1) FitTallBody();
        // The range has a fixed perimeter. Ease the boom up on the inside
        // of the fence, keeping the distance to the subject as it slides.
        const auto Inside = [](double P, double Limit)
        {
            const double Gap = FMath::Abs(P)-Limit;
            if (Gap<=-120.) return P;
            const double T = FMath::Clamp((120.-Gap)/240.,0.,1.);
            return FMath::Sign(P)*(Limit-120.*T*T);
        };
        const double RadiusSq = FVector::DistSquared(Eye,Target);
        Eye.X = Inside(Eye.X,17935.);
        Eye.Y = Inside(Eye.Y,2935.);
        const double RiseSq = RadiusSq-FVector::DistSquared2D(Eye,Target);
        const double Lift = FMath::Max(0.,Target.Z+FMath::Sqrt(FMath::Max(0.,RiseSq))-Eye.Z);
        Eye.Z += Lift;
        // In the near-vertical view the long axis can fill the short
        // dimension of a widescreen image. Open the lens and centre the car.
        const double Above = FMath::SmoothStep(0.,420.*Ratio,Lift);
        Fov = FMath::Lerp(Fov,FMath::Max(69.f,Fov),float(Above));
        Target = FMath::Lerp(Target,Origin+FVector(0,0,Height),Above);
    }
    RefreshBroadcast();
    if (Workshop)
    {
        if (CameraMode==0 || CameraMode==1) Workshop->UpdateGantryView(Eye,Origin+FVector(0,0,Height));
        else Workshop->RestoreGantry();
    }
    // Discard the previous tripod's velocity history on a broadcast cut.
    if (CameraMode==2 && !bSelecting && bCircuit && FVector::DistSquared(Eye,Camera->GetActorLocation())>1. &&
        Driver && Driver->PlayerCameraManager)
        Driver->PlayerCameraManager->SetGameCameraCutThisFrame();
    // A rigid mount shares the chassis roll and pitch. Reduced motion keeps the stabilized horizon.
    if (!bReduceMotion && CameraMode==3 && (Workshop ||
        (!bSelecting && ServiceTime<0. && !bWatchWildlife && !Recovery.Parked())))
        Camera->SetActorLocationAndRotation(Eye,ChassisFrame.GetRotation()*BonnetAim.Rotation().Quaternion());
    else Camera->SetActorLocationAndRotation(Eye,(Target-Eye).Rotation());
    Camera->GetCameraComponent()->SetFieldOfView(Fov);
}

TrackLab::FRaceNotice ATrackLabDrive::RaceSignal() const
{
    if (!bCircuit || bScriptedBenchmark || Workshop || Review.bActive || bSelecting ||
        Recovery.Committed() || ServiceTime>=0.) return {};
    return Signals.Notice(IsValid(Rival) ? &Rival->Signals : nullptr,Timing.bFinished);
}

void ATrackLabDrive::InterruptLap()
{
    Timing.Invalidate();
    DriverBests.Interrupt();
    LapProgress = {};
    LapStart = -1.;
}

void ATrackLabDrive::UpdateLap(double PreviousM, double Dt)
{
    using EGate = TrackLab::FRaceLapClock::EGate;
    const double Length = Route.LengthM();
    MaxOffset = FMath::Max(MaxOffset,FMath::Abs(Road.OffsetM));
    const double Delta = std::remainder(Road.DistanceM-PreviousM,Length);
    const auto LapDriver = bIsRival || bDemo ? ELapOwner::AI : ELapOwner::You;
    const auto Event = Timing.Step(Route,Road,Car,PreviousM,Delta,Elapsed,Dt,LapDriver);
    if (Event==EGate::Invalid)
    {
        InterruptLap();
        return;
    }
    // The timing clock owns track limits, invalid crossings, barrier and wheel safety.
    const bool bManual = !bIsRival && !bDemo && !bAwaitRecoveryRelease && (!bRivalEnabled || IsValid(Rival));
    DriverBests.Observe(bManual && Car.Impacts.empty() && Car.RubCount==0,bRaining,Wetness,
        Event!=EGate::None,Event==EGate::Complete ? FRaceLapClock::Milliseconds(Timing.GateTime-LapStart) : 0);
    LapProgress.Advance(Delta);
    if (Event==EGate::None) return;
    if (Event==EGate::Complete)
    {
        ++CompletedLaps;
        LastLap = Timing.GateTime - LapStart;
        if (BestLap<=0. || LastLap<BestLap) BestLap=LastLap;
        UE_LOG(LogTemp, Display, TEXT("%s car=%s layout=%s lap=%d length_m=%.3f seconds=%.4f max_offset_m=%.3f"),
            bIsRival ? TEXT("TrackLabRivalLap") : TEXT("TrackLabLap"),*CarId,
            Route.bGP ? TEXT("GP") : TEXT("Indy"),CompletedLaps,Length,LastLap,MaxOffset);
    }
    LapStart = Timing.GateTime;
    if (bIsRival || bRivalEnabled) LapProgress.Anchor(Route,Road,CompletedLaps);
    MaxOffset = 0.;
}

void ATrackLabDrive::Evidence()
{
    if (!bTelemetry) return;
    const double Age = FirstHit < 0. ? -1. : Elapsed-FirstHit;
    if (bCrestTrial)
    {
        double Load = 0.;
        for (const auto& W : Car.Wheels) Load += W.LoadN;
        UE_LOG(LogTemp,Display,TEXT("TrackLabCrest t=%.4f station_m=%.3f offset_m=%.3f lift_m=%.5f gap_fl_m=%.5f vz_mps=%.4f load_n=%.2f landing_mps=%.4f"),
            Elapsed,Road.DistanceM,Road.OffsetM,Car.LiftM,Car.Wheels[0].GapM,Car.VerticalMps,Load,Car.LandingMps);
    }
    if (Elapsed-LastTrace >= .099 || !Car.Impacts.empty() || (Rival && !Rival->Car.Impacts.empty()))
    {
        LastTrace = Elapsed;
        const FRaceWheel& W = Car.Wheels[0];
        UE_LOG(LogTemp, Display, TEXT("TrackLabRun car=%s t=%.4f age=%.4f x=%.4f y=%.4f yaw=%.4f speed=%.4f toe=%.4f steer=%.4f load=%.2f wear=%.6f parts=%d"),
            *CarId,Elapsed,Age,Car.X,Car.Y,Degrees(Car.YawRad),Car.SpeedMps,Degrees(W.ToeRad),Degrees(Car.SteeringRad),W.LoadN,W.Wear,Debris.Num());
        if (Rival)
        {
            const double Gap = std::remainder(Rival->Road.DistanceM-Road.DistanceM,Route.LengthM());
            UE_LOG(LogTemp,Display,TEXT("TrackLabRival t=%.4f gap_m=%.3f offset_m=%.3f speed_mps=%.3f pass_side=%d following=%d laps=%d parts=%d"),
                Rival->Elapsed,Gap,Rival->Road.OffsetM,Rival->Car.SpeedMps,Rival->Brain.PassSide,
                int32(Rival->Brain.bFollowing),Rival->CompletedLaps,Rival->PartsReleased);
        }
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
    if (bCrestTrial)
    {
        // Matched dry 46 and 36 m/s shots, including a no-lift control.
        constexpr int Frames[] = {1,12,18,27,36,45,51,52,63};
        if (ShotIndex<UE_ARRAY_COUNT(Frames) && Elapsed*60.+.001>=Frames[ShotIndex])
        {
            const FString Frame = FString::Printf(TEXT("Range-%s-%02d.png"),*CarId,ShotIndex++);
            FScreenshotRequest::RequestScreenshot(Frame,true,false);
        }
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

// A shower coats the panels quickly. Airflow clears the beads independently
// of the tyre contact film. The Workshop and race keep separate amounts.
static float PanelWater(float Film,bool bRain,float Speed,float Dt)
{
    const float Drain = .24f+.23f*FMath::SmoothStep(4.f,74.f,Speed);
    return FMath::FInterpConstantTo(Film,bRain ? 1.f : 0.f,Dt,bRain ? .87f : Drain);
}

// Park the session in place until the player returns from testing a working copy.
void ATrackLabDrive::WorkshopDrive(AWorkshopTerrain* Site)
{
    StopRumble();
    if (Skids) Skids->ResetMarks();
    if (!bReady) return;
    if (!Site)
    {
        if (!Workshop) return;
        HideLensDrops(true);
        Swap(LensState,TestLens);
        if (IsValid(TestEffects)) TestEffects->Destroy();
        TestEffects = nullptr;
        TestBodyWater = 0.f;
        TestRunoff = FLinearColor::Transparent;
        bTestRain = false;
        Workshop->SetTestRain(false);
        Workshop->SetTestWater(false);
        Workshop->TestClock = {};
        Workshop->RestoreGantry();
        Workshop->FollowDeck(-1.);
        Workshop->SetDebrisCollision(false);
        ClearDebris();
        Debris = MoveTemp(ParkedDebris);
        Released = MoveTemp(ParkedReleased);
        PartsReleased = ParkedPartCount;
        Workshop = nullptr;
        UpdateRainFinish(DisplayBodyWater());
        Car = MoveTemp(Parked);
        Road = ParkedRoad;
        CameraMode = ParkedView;
        ApplyRunoff(Runoff,CameraMode==3 && !bSelecting);
        if (!bCircuit) RoadPitch = RoadRoll = 0.;
        PositionVehicle();
        PositionCamera();
        return;
    }
    if (!Workshop)
    {
        DriverBests.Interrupt();
        DriverBests.Flush();
        Parked = MoveTemp(Car);
        ParkedRoad = Road;
        ParkedView = CameraMode;
        ParkedDebris = MoveTemp(Debris);
        ParkedReleased = MoveTemp(Released);
        ParkedPartCount = PartsReleased;
        Site->SetDebrisCollision(true);
        // Freeze the race motor and its film. The test uses its own mesh
        // on the same camera and its own emitter in the venue's local frame.
        HideLensDrops();
        Swap(LensState,TestLens);
        if (FApp::CanEverRender())
        {
            TestEffects = GetWorld()->SpawnActor<ATrackLabEffects>(Site->GetActorLocation(),FRotator::ZeroRotator);
        }
    }
    ClearDebris();
    Workshop = Site;
    UpdateRainFinish(TestBodyWater);
    if (TestEffects) TestEffects->ResetEffects();
    CameraMode = 0;
    Road = Workshop->LaunchPoint(FRaceSpec::For(Model).HalfLength);
    TestElapsed = 0.;
    Workshop->TestClock.Begin(Workshop->bGridPlaced,Workshop->LengthM(),Workshop->StartDistanceM);
    LastInput = {};
    Car.Reset(Model,Road.X,Road.Y,Road.YawRad,BodyVariant(CarId));
    Road = Workshop->ApplySurface(Car);
    PositionVehicle();
    PositionCamera();
}

void ATrackLabDrive::DrivePrototype(float DeltaSeconds)
{
    if (Driver->WasInputKeyJustPressed(EKeys::R) || Driver->WasInputKeyJustPressed(EKeys::Gamepad_FaceButton_Top))
        WorkshopDrive(Workshop);
    if (Driver->WasInputKeyJustPressed(EKeys::C) || Driver->WasInputKeyJustPressed(EKeys::Gamepad_RightShoulder))
        CameraMode = CameraMode == 0 ? 1 : CameraMode == 1 ? 3 : CameraMode == 3 ? CockpitMode : 0;
    if (Driver->WasInputKeyJustPressed(EKeys::V) || Driver->WasInputKeyJustPressed(EKeys::Gamepad_DPad_Up))
        Workshop->SetTestWater(Workshop->TestWater==0.f);
    if (Driver->WasInputKeyJustPressed(EKeys::N) || Driver->WasInputKeyJustPressed(EKeys::Gamepad_DPad_Down))
    {
        bTestRain = !bTestRain;
        Workshop->SetTestRain(bTestRain);
    }
    Workshop->ApplySurface(Car,FMath::Min(double(DeltaSeconds),.1));
    const FRaceContacts Contacts{Workshop.Get(),nullptr,[](const void* Site, double X, double Y)
    {
        return static_cast<const AWorkshopTerrain*>(Site)->Project(X,Y).Z;
    }};
    const double Dt = FMath::Min(double(DeltaSeconds),.1);
    const FRaceInput Input = Controls();
    if (Workshop->Launch.Released(Input))
    {
        const auto Nearby=Workshop->NearbyBarriers(Car);
        Car.Advance(Dt,Input,Nearby.Data,Nearby.Count,Contacts);
    }
    UpdateRumble(Dt);
    Road = Workshop->Project(Car.X,Car.Y);
    TestElapsed += Dt;
    Workshop->TestClock.Step(Road.DistanceM,Car.SpeedMps,Dt,
        std::abs(Road.OffsetM)<=Workshop->PaintedHalf(Road)-.05 && Car.ForwardMps>=-.1);
    if (Skids) Skids->Step(Car,nullptr,Workshop,Dt);
    if (FMath::Abs(Road.OffsetM) > 85.) WorkshopDrive(Workshop);
    PositionVehicle();
    // Attachment poses are now current. The solver works in local metres,
    // but detached parts compute their lever arms in world space.
    const FVector Offset = Workshop->GetActorLocation()*.01;
    for (auto Hit : Car.Impacts)
    {
        Hit.X += Offset.X;
        Hit.Y += Offset.Y;
        Contact(Hit);
    }
    PositionCamera();
    // Independent of the launch hold and the road's fixed grip comparison.
    const float Water=PanelWater(TestBodyWater,bTestRain,float(Car.SpeedMps),float(Dt));
    if (Water!=TestBodyWater)
    {
        TestBodyWater=Water;
        UpdateRainFinish(Water);
    }
    StepRunoff(float(Dt),Water);
    UpdateLensDrops(float(Dt));
    if (TestEffects)
    {
        FTransform LocalView=Camera->GetActorTransform();
        LocalView.AddToTranslation(-Workshop->GetActorLocation());
        TestEffects->Step(Car,LocalView,ChassisFrame.GetRotation(),Road.Z,Dt,
                          Workshop->TestWater,TestBodyWater,bTestRain);
    }
}

bool ATrackLabDrive::CanRequestRecovery() const
{
    // Permit a missing wheel in the service lane: ordinary service cannot refit it.
    return bReady && bCircuit && !bIsRival && (!bDemo || Signals.bPitRequested) && !bTelemetry && !bScriptedBenchmark &&
        !Workshop && !bPadLost && ServiceTime<0. && !Recovery.Committed() && !CanService();
}

bool ATrackLabDrive::RequestRecovery()
{
    if (!Recovery.Ask(CanRequestRecovery())) return false;
    StopRumble();
    return true;
}

bool ATrackLabDrive::DecideRecovery(bool bAccept)
{
    if (Recovery.Stage!=ERecoveryStage::Confirm) return false;
    ArmControls();
    if (!Recovery.Decide(bAccept,CanRequestRecovery(),Car.SpeedMps)) return false;
    // A guide can request a tow. Only confirmation transfers control, so
    // both solo and paired driving now use the same recovery brake input.
    bDemo = false;
    // End only the current lap. A finish-line crossing under braking never counts.
    InterruptLap();
    StartDelay = 0.;
    RecoveryCue = ERecoveryCue::Silent;
    RecoveryCueSeconds = 0.;
    if (Audio) Audio->Announce(ERecoveryCue::Cancel);
    Status = TEXT("Flatbed requested");
    return true;
}

FTransform ATrackLabDrive::RecoveryPickupPose() const
{
    return FTransform(FRotator(RoadPitch,Degrees(Car.YawRad),RoadRoll),FVector(Car.X,Car.Y,Road.Z)*100.);
}

FTransform ATrackLabDrive::RecoveryPitPose() const
{
    const auto P = Route.Sample(5.,11.);
    return FTransform(FRotator(Degrees(FMath::Atan(P.Grade)),Degrees(P.YawRad),Degrees(P.BankRad)),
                      FVector(P.X,P.Y,P.Z)*100.);
}

void ATrackLabDrive::SetRecoveryPose(const FTransform& Pose)
{
    if (!Recovery.Parked()) return;
    // PositionVehicle has already solved the stationary wheel heights, damaged
    // hinges and livery on the identity root. Transport that assembly as a unit.
    const FTransform Target(Pose.GetRotation(),Pose.GetLocation());
    SetActorTransform(RecoveryPickupPose().Inverse()*Target);
    for (auto& Shadow : AmbientShadows) Shadow->SetVisibility(false);
}

void ATrackLabDrive::ClearRecovery()
{
    if (IsValid(RecoveryRig)) RecoveryRig->Stop();
    if (Recovery.Parked())
    {
        SetActorHiddenInGame(false);
        SetActorTransform(FTransform::Identity);
    }
    if (Audio && (Recovery.Committed() || RecoveryCueSeconds>0.)) Audio->Announce(ERecoveryCue::Cancel);
    Recovery = {};
    RecoveryCue = ERecoveryCue::Silent;
    RecoveryCueSeconds = 0.;
    bAwaitRecoveryRelease = bHoldPitBox = false;
}

void ATrackLabDrive::ReturnToPit()
{
    CutReview();
    Signals = {};
    ClearRecovery();
    ClearDebris();
    Paint.Reset();
    if (Effects) Effects->ResetEffects();
    if (Skids) Skids->ResetMarks();
    // Keep elapsed time, completed laps, the rival and the water film. Reuse
    // measured panel dimensions after resetting all four mechanical corners.
    const auto Mounts = Car.FrontPanels;
    Road = Route.Sample(5.,11.);
    LastInput = {};
    const auto ReturnTyre = Car.RecommendedTyre(Wetness);
    Car.Reset(Model,Road.X,Road.Y,Road.YawRad,BodyVariant(CarId));
    // A flatbed also replaces missing wheels. Choose for standing water
    // before reset so a drying track can retain the fitted treaded set.
    if (ReturnTyre != ERaceTyre::Baseline) Car.ServiceTyres(ReturnTyre);
    PitTyre = Car.Wheels[0].Compound;
    bTyreOnRelease = false;
    Car.FrontPanels = Mounts;
    for (auto& Panel : Car.FrontPanels) Panel.Reset();
    Route.ApplySurface(Car,&TrackWater);
    SweptM = MaxOffset = 0.;
    FirstHit = -1.;
    LastImpact = {};
    Brain = {};
    bAwaitRecoveryRelease = bHoldPitBox = true;
    ArmControls();
    Status = TEXT("Repaired in pits");
    PositionVehicle();
    PositionCamera();
}

void ATrackLabDrive::StepRecovery(double Dt)
{
    RecoveryCueSeconds = FMath::Max(0.,RecoveryCueSeconds-Dt);
    if (RecoveryCueSeconds<=0.) RecoveryCue = ERecoveryCue::Silent;
    const auto Event = Recovery.Step(Car,Dt,CanRequestRecovery());
    if (Recovery.Stage==ERecoveryStage::Garage)
    {
        ReturnToPit();
        return;
    }
    if (Event==ERecoveryCue::Flatbed)
    {
        // The rig takes over after the last driving camera update. End the
        // cabin filter, show the helmet, and park the blade on the cut.
        HideLensDrops(true);
        PositionWiper();
        PositionCamera();
        if (Effects) Effects->ResetEffects();
    }
    if (Recovery.Parked())
    {
        if (!IsValid(RecoveryRig)) RecoveryRig = GetWorld()->SpawnActor<ATrackLabRecoveryRig>();
        if (!RecoveryRig || !RecoveryRig->Update(*this))
        {
            // Missing scenery should not strand a player after confirmation.
            UE_LOG(LogTemp,Warning,TEXT("Flatbed unavailable, returning to pit"));
            Recovery.Skip();
        }
    }
    const auto Cue = Recovery.Radio(Event,RecoveryCueSeconds);
    if (Cue==ERecoveryCue::Silent) return;
    // Mirror the original dialogue lengths even with muted or unavailable audio.
    RecoveryCue = Cue;
    RecoveryCueSeconds = Cue==ERecoveryCue::Park ? 2.125 : Cue==ERecoveryCue::Flatbed ? 2.195 : 2.345;
    if (Audio) Audio->Announce(Cue);
}

bool ATrackLabDrive::CanService() const
{
    if (!bCircuit || Car.SpeedMps>.3 || Road.OffsetM<10. || Road.OffsetM>12.) return false;
    const double At = std::remainder(Road.DistanceM,Route.LengthM());
    if (At < -88. || At > 48. || FMath::Abs(FMath::UnwindRadians(Car.YawRad-Road.YawRad))>.18) return false;
    if (Car.HasUnsafeWheel()) return false;
    return true;
}

void ATrackLabDrive::StartService()
{
    if (!Crew || !CanService() || !Crew->Start()) return;
    InterruptLap();
    CutReview();
    Signals = {};
    ServiceTime = 0.;
    Car.SetSpeed(0.);
    // The drivetrain is suspended until pit exit. Release the incoming torque
    // and throttle blip so the tachometer and engine mix settle at idle.
    Car.EngineRpm = Car.Spec.IdleRpm;
    for (auto& Wheel : Car.Wheels) Wheel.DriveN = 0.;
    bDemo = false;
    LastInput = {};
    Status = TEXT("Pit stop");
}

void ATrackLabDrive::Service(float DeltaSeconds)
{
    constexpr double Duration = 7.;
    const double Previous = ServiceTime;
    ServiceTime += FMath::Min(double(DeltaSeconds),.1);
    Elapsed += ServiceTime-Previous;
    const FRotator Rotation(RoadPitch,Degrees(Car.YawRad),RoadRoll);
    const FTransform Pose(Rotation,FVector(Car.X,Car.Y,Road.Z)*100.);
    Crew->Sample(Pose,Car,FMath::Min(1.,ServiceTime/Duration),CarId);
    if (Previous < .65*Duration && ServiceTime >= .65*Duration)
    {
        Car.ServiceTyres(PitTyre);
        UE_LOG(LogTemp,Display,TEXT("TrackLabService fitted=4 wear=%.3f pickup=%.3f"),Car.Wheels[0].Wear,Car.Wheels[0].Pickup.Total());
        PositionVehicle();
    }
    if (ServiceTime>=Duration)
    {
        ServiceTime = -1.;
        bHoldPitBox = true;
        Status = TEXT("Pit exit");
        Crew->Hide();
    }
    PositionCamera();
}

void ATrackLabDrive::Tick(float DeltaSeconds)
{
    Super::Tick(DeltaSeconds);
    if (LensState && (bControlsBlocked || !bReady || !Driver || bPadLost ||
        Review.bActive || (!Workshop && (Recovery.Committed() || ServiceTime>=0.))))
        HideLensDrops();
    if (Review.bActive) return AdvanceReview(DeltaSeconds);
    if (!bReady || !Driver || bControlsBlocked || bPadLost)
    {
        StopRumble();
        return;
    }
    if (Workshop)
    {
        DrivePrototype(DeltaSeconds);
        return;
    }
    if (Recovery.Stage==ERecoveryStage::Confirm) return;
    const bool bTow = Recovery.Committed();
    if (bTow)
    {
        if (Driver->WasInputKeyJustPressed(EKeys::SpaceBar) ||
            Driver->WasInputKeyJustPressed(EKeys::Gamepad_FaceButton_Bottom)) Recovery.Skip();
        if (Recovery.Parked())
        {
            StepRecovery(FMath::Min(double(DeltaSeconds),.1));
            return;
        }
    }
    else if (!bSelecting && (FApp::HasFocus() || FApp::IsUnattended()) &&
             Driver->WasInputKeyJustPressed(EKeys::G) && RequestRecovery()) return;
    if (!bTow && !bScriptedBenchmark && ServiceTime<0. && !bSelecting && CanService())
    {
        // Wait for a solitary L3 release. Either press order of L3+R3
        // belongs to diagnostics. P still starts service in one action.
        const auto& Left = EKeys::Gamepad_LeftThumbstick;
        const auto& Right = EKeys::Gamepad_RightThumbstick;
        if (Driver->WasInputKeyJustPressed(Left)) bTyreOnRelease = true;
        if (Driver->IsInputKeyDown(Right) || Driver->WasInputKeyJustPressed(Right)) bTyreOnRelease = false;
        if (Driver->WasInputKeyJustPressed(EKeys::U) || Driver->WasInputKeyJustPressed(EKeys::MouseScrollUp) ||
            Driver->WasInputKeyJustPressed(EKeys::MouseScrollDown) ||
            (bTyreOnRelease && Driver->WasInputKeyJustReleased(Left))) PitTyre = Car.NextTyre(PitTyre);
        if (!Driver->IsInputKeyDown(Left)) bTyreOnRelease = false;
        if (Driver->WasInputKeyJustPressed(EKeys::P) ||
            Driver->WasInputKeyJustPressed(EKeys::Gamepad_DPad_Right)) StartService();
    }
    else if (ServiceTime<0.)
    {
        bTyreOnRelease = false;
        PitTyre = Car.Wheels[0].Compound;
    }
    if (ServiceTime>=0.)
    {
        StopRumble();
        // A service stop freezes the player chassis, not the rain or road.
        AdvanceSession(FMath::Min(double(DeltaSeconds),.1),true);
        Service(DeltaSeconds);
        if (Effects) Effects->Step(Car,Camera->GetActorTransform(),ChassisFrame.GetRotation(),
            Road.Z,DeltaSeconds,Wetness,BodyWater,bRaining,Rival ? &Rival->Car : nullptr,Rival ? Rival->Road.Z : 0.,true);
        UpdateLensDrops(FMath::Min(DeltaSeconds,.1f));
        return;
    }
    if (!bTow && !bScriptedBenchmark && (Driver->WasInputKeyJustPressed(EKeys::C) ||
        Driver->WasInputKeyJustPressed(EKeys::Gamepad_RightShoulder)))
    {
        CameraMode = (CameraMode+1)%(CockpitMode+1);
        PositionCamera();
    }
    if (!bTow && !bScriptedBenchmark && Driver->WasInputKeyJustPressed(EKeys::H)) bGuide = !bGuide;
    if (!bTow && !bScriptedBenchmark && !bTelemetry)
    {
        if (Driver->WasInputKeyJustPressed(EKeys::V) || Driver->WasInputKeyJustPressed(EKeys::Gamepad_DPad_Up))
            bRaining = !bRaining;
        if (Driver->WasInputKeyJustPressed(EKeys::Tab) || Driver->WasInputKeyJustPressed(EKeys::Gamepad_LeftShoulder))
        {
            CycleModel(1);
        }
        if (Driver->WasInputKeyJustPressed(EKeys::R) || Driver->WasInputKeyJustPressed(EKeys::Gamepad_FaceButton_Top))
        {
            bDemo = false;
            ResetRun();
        }
        if (bCircuit && (Driver->WasInputKeyJustPressed(EKeys::L) || Driver->WasInputKeyJustPressed(EKeys::Gamepad_DPad_Down)))
        {
            Route.bGP = !Route.bGP;
            if (Wildlife) Wildlife->Start(Route,Venue);
            ResetRun();
        }
        if (!bCircuit && Driver->WasInputKeyJustPressed(EKeys::B))
        {
            bDemo = false;
            bBarrier = !bBarrier;
            ResetRun();
        }
        const bool bPadTrial = Driver->WasInputKeyJustPressed(EKeys::Gamepad_FaceButton_Left);
        if (Driver->WasInputKeyJustPressed(EKeys::T) || bPadTrial)
        {
            if (bCircuit)
            {
                // Exchange drivers in place. Only an explicit restart moves the car to the grid.
                bDemo = !bDemo;
                StartDelay = 0.;
                bPadDriving = !bDemo && bPadTrial;
                ArmControls();
            }
            else StartTrial(true);
        }
    }
    if (StartDelay > 0.)
    {
        StartDelay -= DeltaSeconds;
        UpdateLensDrops(DeltaSeconds);
        return;
    }
    const double Dt = FMath::Min(double(DeltaSeconds),.1);
    AdvanceSession(Dt,false);
    if (!bTow) UpdateRumble(Dt);
    if (Wildlife) Wildlife->Advance(Car,Dt);
    if (bHoldPitBox) Elapsed += Dt;
    else FinishStep(Dt);
    PositionCamera();
    UpdateLensDrops(float(Dt));
    if (Effects) Effects->Step(Car,Camera->GetActorTransform(),ChassisFrame.GetRotation(),Road.Z,Dt,Wetness,BodyWater,
        bRaining && Camera->GetCameraComponent()->ProjectionMode==ECameraProjectionMode::Perspective,
        Rival ? &Rival->Car : nullptr,Rival ? Rival->Road.Z : 0.);
    RecordReview(Dt);
    if (bCircuit && !bScriptedBenchmark && !bTelemetry) StepRecovery(Dt);
    Evidence();
    if (bTelemetry && (Elapsed >= EndTime || (FirstHit >= 0. && Elapsed-FirstHit >= 3.3) ||
        (bCircuit && CompletedLaps >= RequestedLaps && Elapsed - LapStart > .2)))
    {
        UE_LOG(LogTemp, Display, TEXT("TrackLabEnd t=%.4f impact=%.4f shots=%d parts=%d"),Elapsed,FirstHit,ShotIndex,PartsReleased);
        RequestEngineExit(TEXT("TrackLab trial complete"));
    }
    const bool bMissedRub = Scenario==TEXT("rub") && FirstHit<0. && Car.X>5.;
    if (!bScriptedBenchmark && !bCircuit && bDemo && !bTelemetry && ((FirstHit >= 0. && Elapsed-FirstHit > 3.0) || bMissedRub))
    {
        bDemo = false;
        CameraMode = 0;
    }
}

void ATrackLabDrive::ToggleMenuWeather()
{
    bRaining = !bRaining;
    RefreshWeather();
}

float ATrackLabDrive::DisplayWetness() const
{
    // Workshop film is local to the test road. The garage previews the target without
    // advancing the rain transition, water displacement or vehicle physics.
    if (Workshop) return 0.f;
    if (bSelecting) return bRaining ? 1.f : 0.f;
    return Wetness;
}

float ATrackLabDrive::DisplayBodyWater() const
{
    if (Workshop) return TestBodyWater;
    return bSelecting ? DisplayWetness() : BodyWater;
}

void ATrackLabDrive::RefreshWeather(float OverrideFilm, float OverrideBody)
{
    const float Film = OverrideFilm>=0.f ? OverrideFilm : DisplayWetness();
    if (Surface) Surface->SetScalarParameterValue(TEXT("Wetness"),Film);
    // A dry Range uses its original dome and light probe. Warm the shared
    // overcast probe once, on the first shower, including garage previews.
    if (!bCircuit && Film>0.f && !RangeClearSky && SkyDome.IsValid())
    {
        auto* Dome = SkyDome->GetStaticMeshComponent();
        RangeClearSky = Dome->GetMaterial(0);
        auto* Sky = LoadWeatherSky();
        float RangeView;
        if (Sky && Sky->GetScalarParameterValue(FName(TEXT("RangeView")),RangeView))
        {
            CloudMaterial = UMaterialInstanceDynamic::Create(Sky,this);
            if (CloudMaterial) CloudMaterial->SetScalarParameterValue(TEXT("RangeView"),1.f);
        }
        PrepareWeatherLights();
    }
    if (bCircuit || RangeClearSky) UpdateCircuitSun(Film);
    const float Water=OverrideBody>=0.f ? OverrideBody : DisplayBodyWater();
    UpdateRainFinish(Water);
    if (Rival) Rival->UpdateRainFinish(Water);
}

void ATrackLabDrive::PrepareWeatherLights()
{
    for (TActorIterator<ADirectionalLight> It(GetWorld()); It; ++It)
    {
        if (auto* Sun = It->FindComponentByClass<UDirectionalLightComponent>())
        {
            if (bCircuit) Sun->SetAtmosphereSunLight(true);
            CircuitSun = Sun;
            DryIntensity = Sun->Intensity;
            DrySpecular = Sun->SpecularScale;
            DrySoftAngle = Sun->LightSourceSoftAngle;
        }
    }
    // The dry light probe contains a photographed sun. Blend it out as
    // cloud builds, including when a session begins in full rain.
    for (TActorIterator<ASkyLight> It(GetWorld()); It; ++It)
    {
        auto* Light = It->FindComponentByClass<USkyLightComponent>();
        if (!Light || !Light->Cubemap || Light->SourceType != SLS_SpecifiedCubemap) continue;
        CircuitSky = Light;
        RainSky = LoadObject<UTextureCube>(nullptr, TEXT("/Game/Inspection/Range/farmland_overcast_2k.farmland_overcast_2k"));
        if (RainSky) Light->SetCubemapBlend(Light->Cubemap, RainSky, 0.f);
        break;
    }
}

void ATrackLabDrive::UpdateCircuitSun(float Film)
{
    const float Cloud = FMath::SmoothStep(0.f,1.f,Film);
    if (CloudMaterial && SkyDome.IsValid())
    {
        const bool bHideDome = Cloud <= 0.f;
        if (!bHideDome) CloudMaterial->SetScalarParameterValue(TEXT("CloudCover"),Cloud);
        if (RangeClearSky)
        {
            auto* Dome = SkyDome->GetStaticMeshComponent();
            UMaterialInterface* Sky = bHideDome ? RangeClearSky.Get() : CloudMaterial.Get();
            if (Dome->GetMaterial(0)!=Sky) Dome->SetMaterial(0,Sky);
        }
        else if (SkyDome->IsHidden()!=bHideDome) SkyDome->SetActorHiddenInGame(bHideDome);
    }
    if (auto* Fog=CircuitFog.Get())
    {
        Fog->SetFogDensity(FMath::Lerp(.008f,.013f,Cloud));
        Fog->SetVolumetricFogExtinctionScale(FMath::Lerp(.24f,.46f,Cloud));
    }
    if (auto* Sky = CircuitSky.Get(); Sky && RainSky)
        Sky->SetCubemapBlend(Sky->Cubemap, RainSky, Cloud);
    if (auto* Air = Atmosphere.Get())
    {
        Air->SetMieScatteringScale(FMath::Lerp(DryScattering, .055f, Cloud));
        Air->SetMieAnisotropy(FMath::Lerp(DryAnisotropy, .52f, Cloud));
    }
    if (auto* Sun = CircuitSun.Get())
    {
        Sun->SetIntensity(DryIntensity * (1.f - .74f*Cloud));
        // Let the overcast sky dominate reflections when the sun is obscured.
        Sun->SetSpecularScale(DrySpecular * (1.f - .82f*Cloud));
        Sun->SetLightSourceSoftAngle(FMath::Lerp(DrySoftAngle,FMath::Max(DrySoftAngle,5.f),Cloud));
    }
}

void ATrackLabDrive::AdvanceSession(double Dt, bool bInService)
{
    const FRaceContacts Contacts = !bCircuit ? RangeSurface::Contacts() :
        Venue ? Venue->Contacts() : FRaceContacts{};
    const float PreviousWetness = Wetness;
    Wetness = FMath::FInterpConstantTo(Wetness,bRaining ? 1.f : 0.f,float(Dt),.28f);
    const float PreviousBody = BodyWater;
    BodyWater = PanelWater(BodyWater,bRaining,float(Car.SpeedMps),float(Dt));
    if (Wetness != PreviousWetness) RefreshWeather();
    else if (BodyWater!=PreviousBody)
    {
        UpdateRainFinish(BodyWater);
        if (Rival) Rival->UpdateRainFinish(BodyWater);
    }
    if (bCircuit)
    {
        TrackWater.Advance(Route.LengthM(),Wetness,bRaining,Dt);
        Route.ApplySurface(Car,&TrackWater,bInService ? 0. : Car.DistanceM-SweptM);
        SweptM = Car.DistanceM;
    }
    else for (auto& W : Car.Wheels) W.Wetness = Wetness;
    StepRunoff(float(Dt),BodyWater);
    if (Rival) Rival->StepRunoff(float(Dt),BodyWater);
    // Sample the player once, including the first throttle or reverse
    // request out of the box. A paired guide uses its own controls below.
    if (!bInService && (!Rival || !bDemo)) LastInput = Controls();
    if (bHoldPitBox && !bInService)
    {
        bHoldPitBox = !bDemo && !Recovery.Committed() && LastInput.Throttle<=0.;
        bInService = bHoldPitBox;
        if (bInService) LastInput = {};
    }
    if (bInService && !Rival) return;
    if (bCircuit && Venue) Venue->NearbyBarriers(Car,Barriers);
    if (!Rival)
    {
        Car.Advance(Dt,LastInput,Barriers.GetData(),Barriers.Num(),Contacts);
        return;
    }
    Route.ApplySurface(Rival->Car,&TrackWater,Rival->Car.DistanceM-Rival->SweptM);
    Rival->SweptM = Rival->Car.DistanceM;
    Rival->Wetness = Wetness;
    Rival->BodyWater = BodyWater;
    Rival->bRaining = bRaining;
    Venue->NearbyBarriers(Rival->Car,Rival->Barriers);
    const FRaceInput Other = Rival->Brain.Controls(Route,Rival->Car,Rival->Road,Car,Road,Dt);
    if (bInService)
    {
        LastInput = {};
        // The player is stationary inside the protected service box. The
        // rival's lap continues while the crew owns the parked vehicle.
        Rival->Car.Advance(Dt,Other,Rival->Barriers.GetData(),Rival->Barriers.Num(),Contacts);
    }
    else
    {
        if (bDemo) LastInput = Brain.Controls(Route,Car,Road,Rival->Car,Rival->Road,Dt,false);
        FRaceDynamics::AdvancePair(Dt,Car,LastInput,Rival->Car,Other,{Barriers.GetData(),Barriers.Num()},
            {Rival->Barriers.GetData(),Rival->Barriers.Num()},Contacts);
    }
    Rival->FinishStep(Dt);
}

void ATrackLabDrive::FinishStep(double Dt)
{
    Paint.Accumulate(Car,Model,Dt);
    Elapsed += Dt;
    if (bDemo && !bCircuit && Scenario==TEXT("rub") && Car.RubCount>0)
    {
        if (FirstHit<0.) FirstHit=Elapsed;
        if (bTelemetry) for (int I=0; I<Car.RubCount; ++I)
        {
            const auto& R=Car.Rubs[I];
            UE_LOG(LogTemp,Display,TEXT("TrackLabRubTrial t=%.4f x=%.4f y=%.4f work_j=%.2f closing_mps=%.4f slip_mps=%.4f"),
                Elapsed,R.LocalX,R.LocalY,R.WorkJ,R.ClosingMps,R.SlipMps);
        }
    }
    if (bCircuit)
    {
        const double PreviousM = Road.DistanceM;
        Road = Route.Project(Car.X,Car.Y);
        if (Venue && FMath::Abs(Road.OffsetM)>Road.HalfWidth+2.25) Road.Z = Venue->SurfaceZMetres(Car.X,Car.Y);
        if (!Recovery.Committed())
        {
            if (!bScriptedBenchmark) Signals.Step(Route,Road,Car,Dt);
            if (Signals.BlockTiming()) InterruptLap();
            else UpdateLap(PreviousM,Dt);
        }
    }
    PositionVehicle();
    if (!Car.Impacts.empty())
    {
        // A centred hit is split across corners. Keep the sum for this
        // simulation frame so the panel can be opened after the collision.
        LastImpact = {};
        LastImpact.Time = Elapsed;
        for (const FRaceImpact& Hit : Car.Impacts)
        {
            LastImpact.NormalNs += Hit.ImpulseNs;
            LastImpact.FrictionNs += Hit.FrictionNs;
            LastImpact.NormalJ += Hit.NormalJ;
            LastImpact.FrictionJ += Hit.LostJ - Hit.NormalJ;
            Contact(Hit);
        }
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
    if (Skids) Skids->Step(Car,bCircuit ? &Route : nullptr,nullptr,Dt,Venue);
    if (Skids && Rival) Skids->Step(Rival->Car,&Route,nullptr,Dt,Venue,true);
}
