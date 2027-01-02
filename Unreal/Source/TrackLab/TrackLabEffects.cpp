#include "TrackLabEffects.h"
#include "TrackLabDamage.h"
#include "Misc/App.h"

#include "Materials/Material.h"
#include "Materials/MaterialInstanceDynamic.h"
#include "ProceduralMeshComponent.h"

ATrackLabEffects::ATrackLabEffects()
{
    PrimaryActorTick.bCanEverTick = false;
    Mesh = CreateDefaultSubobject<UProceduralMeshComponent>(TEXT("AirborneEffects"));
    SetRootComponent(Mesh);
    Mesh->SetCanEverAffectNavigation(false);
    Mesh->SetCollisionEnabled(ECollisionEnabled::NoCollision);
    Mesh->SetGenerateOverlapEvents(false);
    Mesh->SetCastShadow(false);
}

void ATrackLabEffects::FBatch::Init(UProceduralMeshComponent* Component, int32 Section, int32 Count,
                                    const TCHAR* Name, FLinearColor FallbackTint)
{
    Index = Section;
    Particles.Reserve(Count);
    Points.Init(FVector::ZeroVector, Count*4);
    Colors.Init(FColor::Transparent, Count*4);
    TArray<int32> Indices;
    TArray<FVector2D> UV;
    Indices.Reserve(Count*6);
    UV.Reserve(Count*4);
    for (int32 I=0; I<Count*4; I+=4)
    {
        Indices.Append({I,I+1,I+2, I+2,I+1,I+3});
        UV.Append({FVector2D(0.,0.),FVector2D(1.,0.),FVector2D(0.,1.),FVector2D(1.,1.)});
    }
    Component->CreateMeshSection(Index,Points,Indices,{},UV,Colors,{},false);
    Component->SetMeshSectionVisible(Index,false);
    const FString Path = FString::Printf(TEXT("/Game/Inspection/Effects/%s.%s"),Name,Name);
    constexpr uint32 Quiet = LOAD_Quiet | LOAD_NoWarn;
    UMaterialInterface* Material = LoadObject<UMaterialInterface>(nullptr,*Path,nullptr,Quiet);
    bFallback = !Material;
    if (!Material)
    {
        // Standalone builds can run before the optional material graph pass.
        auto* Base = LoadObject<UMaterialInterface>(nullptr,
            TEXT("/Engine/EngineDebugMaterials/M_SimpleUnlitTranslucent.M_SimpleUnlitTranslucent"),nullptr,Quiet);
        if (Base)
        {
            auto* Tint = UMaterialInstanceDynamic::Create(Base,Component);
            Tint->SetVectorParameterValue(TEXT("Color"),FallbackTint);
            Material = Tint;
        }
    }
    if (Material) Component->SetMaterial(Index,Material);
    else Points.Reset();  // Never draw the engine's checkerboard on missing optional content.
}

void ATrackLabEffects::FBatch::Add(const FParticle& Particle)
{
    if (Particles.Num() < Points.Num()/4) Particles.Add(Particle);
}

void ATrackLabEffects::FBatch::Quad(int32 I, FVector P, FVector X, FVector Y, FColor Color)
{
    const int32 V = 4*I;
    Points[V] = (P-X-Y)*100.;
    Points[V+1] = (P+X-Y)*100.;
    Points[V+2] = (P-X+Y)*100.;
    Points[V+3] = (P+X+Y)*100.;
    for (int32 J=0; J<4; ++J) Colors[V+J] = Color;
}

void ATrackLabEffects::FBatch::Submit(UProceduralMeshComponent* Component, int32 ExtraQuads)
{
    const int32 Count = Particles.Num()+ExtraQuads;
    const bool bActive = Count>0;
    if (bActive != bShown)
    {
        Component->SetMeshSectionVisible(Index,bActive);
        bShown = bActive;
    }
    if (!bActive) return;
    // Keep the index buffer and UVs immutable. Unused triangles collapse at the
    // first live point so the section bounds never stretch to the map origin.
    for (int32 I=4*Count; I<Points.Num(); ++I) Points[I] = Points[0];
    Component->UpdateMeshSection(Index,Points,{},{},Colors,{});
}

void ATrackLabEffects::BeginPlay()
{
    Super::BeginPlay();
    Mist.Init(Mesh,0,170,TEXT("Mist"),FLinearColor(.59f,.61f,.63f,.085f));
    Rain.Init(Mesh,1,SkyDrops+MaxRunoff,TEXT("Rain"),FLinearColor(.61f,.71f,.82f,.24f));
    Sparks.Init(Mesh,2,90,TEXT("Spark"),FLinearColor(12.f,3.8f,.3f,.93f));
    Chips.Init(Mesh,3,64,TEXT("Chip"),FLinearColor(.042f,.037f,.031f,1.f));
    ResetEffects();
    UE_LOG(LogTemp,Display,TEXT("TrackLabEffects materials=%d/4 capacity=596"),
        4-int(Mist.bFallback)-int(Rain.bFallback)-int(Sparks.bFallback)-int(Chips.bFallback));
}

void ATrackLabEffects::ResetEffects()
{
    for (FBatch* Batch : {&Mist,&Rain,&Sparks,&Chips})
    {
        Batch->Particles.Reset();
        Batch->Submit(Mesh);
    }
    Runoff.Reset();
    DropCredit = 0.;
    DripRandom.Initialize(83129);
    Random.Initialize(87531);
    bHasEye = false;
    Time = NextBurst = 0.;
    Wind = FVector::ZeroVector;
    for (double& Amount : Emission) Amount = 0.;
    for (double& Carry : ScrapeJ) Carry = 0.;
}

void ATrackLabEffects::Advance(FBatch& Batch, double Dt, double Drag, double Gravity, double Bounce)
{
    const double Mix = 1.-FMath::Exp(-Drag*Dt);
    for (int32 I=Batch.Particles.Num()-1; I>=0; --I)
    {
        FParticle& P = Batch.Particles[I];
        P.Age += Dt;
        if (P.Age >= P.Lifetime)
        {
            Batch.Particles.RemoveAtSwap(I,1,EAllowShrinking::No);
            continue;
        }
        P.V += (Wind-P.V)*Mix;
        P.V.Z -= Gravity*Dt;
        P.P += P.V*Dt;
        if (P.P.Z < P.Floor)
        {
            P.P.Z = P.Floor;
            P.V *= .63;
            P.V.Z = FMath::Abs(P.V.Z)*Bounce;
        }
        else if (&Batch==&Chips)
        {
            // Light flakes tumble faster. Stop turning at rest, including after a bounce.
            const double Spin = FMath::Min(33.,.66/P.Size);
            P.Angle += Dt*(FMath::Sin(370.*P.Size+P.Lifetime)>0. ? Spin : -Spin);
        }
    }
}

void ATrackLabEffects::Wheels(const TrackLab::FRaceDynamics& Car, double GroundM, double Dt, double Wet, int32 First)
{
    using TrackLab::ERaceSurface;
    const FVector Forward(FMath::Cos(Car.YawRad),FMath::Sin(Car.YawRad),0.);
    const FVector Right(-Forward.Y,Forward.X,0.);
    const FVector Travel = Car.ForwardMps*Forward + Car.RightMps*Right;
    const double Speed = Travel.Size();
    if (Speed < 1.) return;
    for (int32 I=0; I<4; ++I)
    {
        const auto& W = Car.Wheels[I];
        if (W.bWheelReleased)
        {
            const auto& G = W.Ground;
            double& Carry = ScrapeJ[First+I];
            if (G.SparkJ<=0. || G.LoadN<=0.) { Carry = 0.; continue; }
            const double Height = GroundM+G.LocalX*W.Grade+G.LocalY*W.CrossGrade+W.KerbHeightM;
            const FVector Patch = FVector(Car.X,Car.Y,Height+.016)+Forward*G.LocalX+Right*G.LocalY;
            const FVector Slide = Travel + Car.YawRate*(Right*G.LocalX-Forward*G.LocalY);
            // Integrate dissipated work, spreading each short fan along the
            // path swept this frame. Cap bursts after hitches or heavy impacts.
            Carry = FMath::Min(Carry+G.SparkJ,12.*220.);
            while (Carry>=220.)
            {
                Carry -= 220.;
                const FVector Start = Patch - Slide*(Dt*Random.FRand());
                const FVector Velocity = Slide*Random.FRandRange(.04f,.47f)
                    + Right*Random.FRandRange(-1.85f,1.85f)
                    + FVector::UpVector*Random.FRandRange(.28f,2.1f);
                Sparks.Add({Start,Velocity,FColor(255,151,64),Random.FRandRange(.002f,.005f),
                            Random.FRandRange(.1f,.42f),Height+.006});
            }
            continue;
        }
        if (W.LoadN < 20.) continue;
        const bool bGrass = W.Surface==ERaceSurface::Grass;
        const bool bLoose = bGrass || W.Surface==ERaceSurface::Gravel || W.Surface==ERaceSurface::Dirt;
        const double Slip = FMath::Max(FMath::Abs(W.SlipRatio),FMath::Abs(W.SlipAngleRad));
        const double Scrub = FMath::Clamp((Slip-.16)*3.4,0.,1.)*FMath::Clamp(W.SlipWorkJ/170.,0.,1.);
        const double Pace = FMath::Clamp((Speed-1.)/18.,0.,1.);
        const double PatchWet = FMath::Clamp(W.Wetness,0.,Wet);
        const double Spray = PatchWet*Pace;
        const double Dust = bLoose ? Pace*(1.-PatchWet*.82) : 0.;
        const double Smoke = bLoose ? 0. : Scrub*(1.-PatchWet)*Pace;
        const double Rate = 64.*Spray + 31.*Dust + 38.*Smoke;
        if (Rate<=0.) continue;
        const double Sign = I%2 ? 1. : -1.;
        const double X = (I<2 ? .5 : -.5)*Car.Spec.Wheelbase;
        const double Y = .5*Sign*Car.Spec.TrackWidth;
        const double Floor = GroundM+X*W.Grade+Y*W.CrossGrade+W.KerbHeightM;
        const FVector Origin = FVector(Car.X,Car.Y,Floor)+Forward*X+Right*Y;
        Emission[First+I] += Rate*Dt;
        while (Emission[First+I] >= 1.)
        {
            Emission[First+I] -= 1.;
            const bool bSpray = Random.FRand()*Rate < 64.*Spray;
            const FVector Patch = Origin-Travel*(.11/Speed+Dt*Random.FRand())+
                Right*Random.FRandRange(-.09f,.09f)+FVector(0,0,.068);
            const FVector Lift = FVector::UpVector*Random.FRandRange(.45f,bSpray ? 1.95f : 1.37f);
            const FVector Jet = Sign*Right*Random.FRandRange(.15f,1.31f)+Lift;
            const FColor Color = bSpray ? FColor(139,160,181,24) :
                (bLoose ? FColor(110,84,53,bGrass ? 32 : 54) : FColor(140,148,160,63));
            const double Size = bSpray ? Random.FRandRange(.14f,.26f) : Random.FRandRange(.19f,.36f);
            Mist.Add({Patch,Jet+Travel*(bSpray ? .25 : .12),Color,Size,
                      bSpray ? .55 : (bLoose ? 1.31 : 1.75),Floor,0.,Random.FRand()*UE_TWO_PI});
            if (bLoose && Random.FRand() < .47f)
            {
                const FColor Grain = bGrass ? FColor(33,57,9) : FColor(51,34,21);
                Chips.Add({Patch,Jet*1.7-Travel*.17,Grain,Random.FRandRange(.007f,.028f),
                           .66,Floor+.006,0.,Random.FRand()*UE_TWO_PI});
            }
        }
    }
}

void ATrackLabEffects::Strike(const TrackLab::FRaceImpact& Hit, double GroundM, double Wet)
{
    if (Time < NextBurst || Hit.ClosingMps < 2. || Hit.ImpulseNs < 400.) return;
    NextBurst = Time+.115;
    const double Strength = FMath::Clamp(Hit.AbsorbedJ/18500.+Hit.ClosingMps/48.,.08,1.);
    const FVector Point(Hit.X,Hit.Y,GroundM+.30);
    const FVector Normal(Hit.NormalX,Hit.NormalY,0.);
    const FVector Tangent(-Normal.Y,Normal.X,0.);
    const FVector Carry(Hit.VelocityX*.38,Hit.VelocityY*.38,0.);
    // Keep the slide along a fixed wall, but don't launch fragments through it.
    // The other car in a moving pair isn't a stationary contact plane.
    const FVector Throw = Hit.bVehicle ? Carry : Carry - Normal*FMath::Min(0.,FVector::DotProduct(Carry,Normal));
    const int32 Streaks = FMath::RoundToInt(72.*Strength*(1.-.64*Wet));
    const int32 Fragments = FMath::RoundToInt((Hit.bPanelReleased || Hit.bLampReleased ? 34. : 17.)*Strength);
    for (int32 I=0; I<Streaks+Fragments; ++I)
    {
        const bool bHot = I<Streaks;
        const FVector Drift = Normal*Random.FRandRange(.8f,6.f)+Tangent*Random.FRandRange(-7.f,7.f);
        const FVector V = Throw + Drift*(bHot ? 1. : .63) + FVector::UpVector*Random.FRandRange(.2f,4.3f);
        const FVector Pos = Point+Drift*.018+FVector::UpVector*Random.FRandRange(-.14f,.12f);
        if (bHot)
        {
            Sparks.Add({Pos,V,FColor(255,137,37),Random.FRandRange(.002f,.006f),
                        Random.FRandRange(.16f,.66f),GroundM+.012});
        }
        else
        {
            const FColor Color = Hit.bLampReleased && I%3==0 ? FColor(168,189,207) : FColor(15,18,24);
            Chips.Add({Pos,V,Color,Random.FRandRange(.014f,.073f),Random.FRandRange(1.1f,2.4f),
                       GroundM+.013,0.,Random.FRand()*UE_TWO_PI});
        }
    }
    for (int32 I=0; I<FMath::RoundToInt(14.*Strength); ++I)
    {
        const FVector V = Carry*.32 + Tangent*Random.FRandRange(-2.f,2.f)+FVector::UpVector*Random.FRandRange(.31f,2.f);
        Mist.Add({Point,V,FColor(112,109,108,56),Random.FRandRange(.12f,.39f),
                  Random.FRandRange(.47f,1.26f),GroundM,0.,Random.FRand()*UE_TWO_PI});
    }
    UE_LOG(LogTemp,Display,TEXT("TrackLabEffects impact t=%.3f work_j=%.1f active_sparks=%d active_chips=%d wet=%.2f"),
        Time,Hit.AbsorbedJ,Sparks.Particles.Num(),Chips.Particles.Num(),Wet);
}

void ATrackLabEffects::Shower(const FTransform& CameraPose, double GroundM, double Dt, bool bShowRain)
{
    const FVector Eye = CameraPose.GetLocation()*.01;
    const FVector Forward = CameraPose.GetUnitAxis(EAxis::X);
    const FVector Right = CameraPose.GetUnitAxis(EAxis::Y);
    const FVector Up = CameraPose.GetUnitAxis(EAxis::Z);
    const bool bCut = !bHasEye || FVector::Dist(Eye,LastEye) > 125.*Dt;
    const FVector Motion = bCut ? FVector::ZeroVector : (Eye-LastEye)/Dt;
    LastEye = Eye;
    bHasEye = true;
    const int32 Count = bShowRain && !Rain.Points.IsEmpty() ? SkyDrops : 0;
    if (bCut) Rain.Particles.Reset();
    if (Count<Rain.Particles.Num()) Rain.Particles.SetNum(Count,EAllowShrinking::No);
    while (Rain.Particles.Num()<Count)
        Rain.Add({Eye,FVector::ZeroVector,FColor::Transparent,0.,0.,GroundM});
    for (int32 I=0; I<Count; ++I)
    {
        FParticle& Drop = Rain.Particles[I];
        Drop.P += Drop.V*Dt;
        const FVector Delta = Drop.P-Eye;
        double Depth = Delta.Dot(Forward);
        if (Depth<1.6 || Depth>16. || Drop.P.Z<=GroundM ||
            FMath::Abs(Delta.Dot(Right))>.77*Depth || FMath::Abs(Delta.Dot(Up))>.47*Depth)
        {
            Depth = Random.FRandRange(1.75f,15.95f);
            Drop.P = Eye + Depth*(Forward+Right*Random.FRandRange(-.75f,.75f)+Up*Random.FRandRange(-.39f,.46f));
            Drop.P.Z = FMath::Max(Drop.P.Z,GroundM+Random.FRandRange(.05f,1.3f));
            Drop.V = Wind*.72-FVector::UpVector*Random.FRandRange(6.7f,9.7f);
            Drop.Tint = FColor(154,194,228,Random.RandRange(35,91));
        }
        const FVector Streak = ((Drop.V-Motion)*.006).GetClampedToMaxSize(.18);
        const FVector Across = FVector::CrossProduct(Streak,Forward).GetSafeNormal();
        Rain.Quad(I,Drop.P,Across*(.0011+Depth*.00051),Streak,Drop.Tint);
    }
}

// Clean BodyRR panel edges from the assembled Blender meshes, in metres.
// Mirror the source about the chassis centreline for BodyRL.
static FVector DrainEdge(const TrackLab::FRaceDynamics& Car)
{
    using namespace TrackLab;
    switch (Car.BodyVariant)
    {
    case ERaceBody::Volante: return {-2.248,.878,.900};
    case ERaceBody::Mirage:  return {-2.321,.976,1.102};
    case ERaceBody::Kessel:  return {-3.033,1.129,.218};
    case ERaceBody::Boreal:  return {-2.800,1.111,1.554};
    case ERaceBody::Montier: return {-2.218,.555,.779};
    case ERaceBody::Aster:   return {-2.598,.781,.867};
    default: break;
    }
    switch (Car.Chassis)
    {
    case ERaceModel::GT:        return {-2.275,.949,1.054};
    case ERaceModel::Ironvale:  return {-3.082,1.153,.238};
    case ERaceModel::FunCup:    return {-1.921,.764,1.183};
    case ERaceModel::Vela:      return {-2.518,.549,.812};
    case ERaceModel::Clio:      return {-1.886,.749,.589};
    case ERaceModel::M2:        return {-2.210,.824,1.143};
    case ERaceModel::Apex:      return {-2.236,1.020,1.359};
    case ERaceModel::Ridgeback: return {-2.8061,1.0546,1.8918}; // common tail rail
    }
    return FVector::ZeroVector;
}

void ATrackLabEffects::Shed(const TrackLab::FRaceDynamics& Car, const FTransform& Lens,
                             const FQuat& BodyRotation, double GroundM, double Dt, float PanelFilm)
{
    if (PanelFilm<=0.f && Runoff.IsEmpty() && DropCredit==0.) return;
    const FVector Origin(Car.X,Car.Y,GroundM+Car.HeaveM);
    const FVector Eye = Lens.GetLocation()*.01-Origin;
    const FVector Edge = DrainEdge(Car);
    if ((!FApp::HasFocus() && !FApp::IsUnattended()) || Rain.Points.IsEmpty() || Edge.X>=0. || Car.ForwardMps<-.1 ||
        Eye.SizeSquared()>24.*24. || BodyRotation.UnrotateVector(Eye).X>Edge.X-.25)
    {
        DropCredit = 0.;
        Runoff.Reset();
        return;
    }
    const FVector Forward(FMath::Cos(Car.YawRad),FMath::Sin(Car.YawRad),0.);
    const FVector Right(-Forward.Y,Forward.X,0.);
    const FVector Travel = Forward*Car.ForwardMps+Right*Car.RightMps+FVector::UpVector*Car.VerticalMps;
    const double Pace = FMath::Clamp(Car.ForwardMps/48.,0.,1.);
    const double Drag = 1.-FMath::Exp(-1.85*Dt);
    for (int32 I=Runoff.Num()-1; I>=0; --I)
    {
        auto& P = Runoff[I];
        P.Age += Dt;
        P.V += (Wind-P.V)*Drag;
        P.V.Z -= 9.81*Dt;
        P.P += P.V*Dt;
        if (P.Age>=P.Lifetime || P.P.Z<=P.Floor) Runoff.RemoveAtSwap(I,1,EAllowShrinking::No);
    }
    // A residual coat can still shed beads while the sky is clear.
    if (!(PanelFilm>.2f)) DropCredit = 0.;
    else DropCredit += Dt*(5.+11.*Pace)*PanelFilm*PanelFilm;
    while (DropCredit>=1.)
    {
        DropCredit -= 1.;
        const int32 I = DripRandom.RandRange(2,3);
        if (Runoff.Num()>=MaxRunoff || TrackLab::FDamagePose(Car).Body[I]!=TrackLab::EBodySkin::Clean) continue;
        const double Side = I==3 ? 1. : -1.;
        const FVector Arm = BodyRotation.RotateVector(FVector(Edge.X,Side*Edge.Y,Edge.Z));
        const auto& Wheel = Car.Wheels[I];
        const double Floor = GroundM+Edge.X*Wheel.Grade+Side*Edge.Y*Wheel.CrossGrade+Wheel.KerbHeightM;
        const FVector Slip = -Forward*(.12+Pace*1.8)+Side*Right*DripRandom.FRandRange(.13f,.34f);
        const FVector Tangent(-Arm.Y,Arm.X,0.);
        const FVector V = Travel+Tangent*Car.YawRate+Slip-FVector::UpVector*.19;
        Runoff.Add({{Origin+Arm,V,FColor(173,209,231,173),DripRandom.FRandRange(.004f,.007f),.65,Floor},++DropSequence});
    }
    DropTravel = Travel;
    const FVector Sight = Lens.GetUnitAxis(EAxis::X);
    for (int32 I=0; I<Runoff.Num(); ++I)
    {
        const auto& P = Runoff[I];
        DrawDrop(I,Sight,P.P,P.V-Travel,P.Size,uint8(P.Tint.A*FMath::Min(1.,(P.Lifetime-P.Age)*7.)));
    }
}

void ATrackLabEffects::DrawDrop(int32 I, FVector Sight, FVector P, FVector Relative, double Radius, uint8 Alpha)
{
    const FVector Axis = FVector::VectorPlaneProject(Relative,Sight);
    const FVector Y = Axis.GetSafeNormal(SMALL_NUMBER,FVector::DownVector)*
        (Radius+FMath::Min(.036,Axis.Size()*.004));
    const FVector X = FVector::CrossProduct(Y,Sight).GetSafeNormal()*Radius;
    Rain.Quad(Rain.Particles.Num()+I,P,X,Y,FColor(173,209,231,Alpha));
}

void ATrackLabEffects::CaptureDrops(FReviewDrops& Dest) const
{
    Dest.Count = uint8(Runoff.Num());
    for (int32 I=0; I<Dest.Count; ++I)
    {
        const auto& P = Runoff[I];
        Dest.Values[I] = {FVector3f(P.P),FVector3f(P.V-DropTravel),float(P.Size),P.Id,
                          uint8(P.Tint.A*FMath::Min(1.,(P.Lifetime-P.Age)*7.))};
    }
}

void ATrackLabEffects::Step(const TrackLab::FRaceDynamics& Car, const FTransform& CameraPose,
                            const FQuat& BodyRotation, double GroundM, double Dt, float Wetness, float PanelFilm, bool bShowRain,
                            const TrackLab::FRaceDynamics* Rival, double RivalGroundM, bool bInService)
{
    if (Dt<=0. || !FMath::IsFinite(Dt) || !FMath::IsFinite(Wetness) || CameraPose.ContainsNaN()) return;
    Dt = FMath::Min(Dt,.1);
    Time += Dt;
    const double Wet = FMath::Clamp(double(Wetness),0.,1.);
    Wind = FVector(1.31+.64*FMath::Sin(.73*Time),2.12+.78*FMath::Sin(1.14*Time),0.)*(1.+.64*Wet);
    Advance(Mist,Dt,1.36,-.45,0.);
    Advance(Sparks,Dt,1.13,9.81,.61);
    Advance(Chips,Dt,.38,9.81,.49);
    if (!bInService)
    {
        for (const TrackLab::FRaceImpact& Hit : Car.Impacts) Strike(Hit,GroundM,Wet);
        Wheels(Car,GroundM,Dt,Wet,0);
    }
    // Both sets of tyres share one bounded batch. Debris for a vehicle pair
    // uses the primary strike only, irrespective of how many corners failed.
    if (Rival && FVector::DistSquared(CameraPose.GetLocation()*.01,FVector(Rival->X,Rival->Y,RivalGroundM))<14400.)
    {
        for (const auto& Hit : Rival->Impacts) if (!Hit.bVehicle) Strike(Hit,RivalGroundM,Wet);
        Wheels(*Rival,RivalGroundM,Dt,Wet,4);
    }
    // Air clears immediately. The wet contact patches still throw spray.
    Shower(CameraPose,GroundM,Dt,bShowRain);
    Shed(Car,CameraPose,BodyRotation,GroundM,Dt,PanelFilm);
    const FVector Right = CameraPose.GetUnitAxis(EAxis::Y);
    const FVector Up = CameraPose.GetUnitAxis(EAxis::Z);
    const FVector Forward = CameraPose.GetUnitAxis(EAxis::X);
    DrawMist(Right,Up);
    for (int32 I=0; I<Sparks.Particles.Num(); ++I)
    {
        const FParticle& P = Sparks.Particles[I];
        const double Glow = 1.-P.Age/P.Lifetime;
        const FVector X = FVector::CrossProduct(P.V,Forward).GetSafeNormal()*P.Size*(.4+.6*Glow);
        const FVector Y = P.V*.008*Glow;
        Sparks.Quad(I,P.P-Y,X,Y,FColor(255,uint8(47+118*Glow),uint8(62*Glow*Glow),uint8(255*Glow)));
    }
    for (int32 I=0; I<Chips.Particles.Num(); ++I)
    {
        const FParticle& P = Chips.Particles[I];
        // Derive a stable outline from existing random samples. No additional
        // draws from the weather stream or extra vertices per fragment.
        const double Shape = 179.*P.Size+11.*P.Lifetime;
        const double Size = P.Size*FMath::Min(1.,(P.Lifetime-P.Age)*7.);
        const double Width = Size*(.52+.25*FMath::Cos(Shape));
        const double Rise = .97*FMath::Sin(1.41*P.Angle)*FMath::Min(Width,FMath::Max(0.,P.P.Z-P.Floor));
        const FVector Axis(FMath::Cos(P.Angle),FMath::Sin(P.Angle),0.);
        const FVector X = Axis*Size;
        const FVector Y = FVector(-Axis.Y,Axis.X,0.)*FMath::Sqrt(Width*Width-Rise*Rise) + FVector::UpVector*Rise;
        Chips.Quad(I,P.P,X,Y,P.Tint);
        // Trim opposite corners in centimetres, retaining both triangle windings.
        Chips.Points[I*4+3] -= X*(99.+53.*FMath::Sin(1.7*Shape));
        Chips.Points[I*4] += Y*(23.+17.*FMath::Sin(2.3*Shape));
    }
    Rain.Submit(Mesh,Runoff.Num());
    for (FBatch* Batch : {&Mist,&Sparks,&Chips}) Batch->Submit(Mesh);
}

void ATrackLabEffects::DrawMist(const FVector& Right, const FVector& Up)
{
    for (int32 I=0; I<Mist.Particles.Num(); ++I)
    {
        const FParticle& P = Mist.Particles[I];
        const double Phase = P.Age/P.Lifetime;
        const double Fade = (1.-Phase)*(1.-Phase);
        const double Angle = P.Angle+.65*P.Age;
        const double Size = P.Size*(1.+Phase*3.1)*(Mist.bFallback ? .46*Fade : 1.);
        const FVector X = Right*FMath::Cos(Angle)+Up*FMath::Sin(Angle);
        const FVector Y = Up*FMath::Cos(Angle)-Right*FMath::Sin(Angle);
        FColor Color = P.Tint;
        Color.A = uint8(Color.A*Fade);
        Mist.Quad(I,P.P,X*Size,Y*(.88*Size),Color);
    }
}

// Only the review's own actor uses this path. Reconstruct from the cursor
// instead of stepping simulation, so pausing or seeking gives the same quads.
void ATrackLabEffects::DrawReviewWeather(const FTransform& Lens, FVector Motion, FVector Breeze, double GroundM,
                                         double Seconds, float RainAmount, float Backlight, TConstArrayView<FReviewSpray> Spray,
                                         const FReviewDrops& From, const FReviewDrops& To, float Blend)
{
    const FVector Eye = Lens.GetLocation()*.01;
    const FVector Right = Lens.GetUnitAxis(EAxis::Y);
    const FVector Up = Lens.GetUnitAxis(EAxis::Z);
    const FVector Forward = Lens.GetUnitAxis(EAxis::X);
    Mist.Particles.Reset();
    for (const auto& S : Spray)
    {
        if (FVector::DistSquared(Eye,S.Contact)>14400.) continue;
        FRandomStream Seed(S.Seed);
        const FVector Side = FVector::CrossProduct(FVector::UpVector,S.Velocity).GetSafeNormal();
        const double Out = (S.Seed%2 ? 1. : -1.)*Seed.FRandRange(.15f,1.31f);
        const FVector Jet = S.Velocity*.25+Side*Out+FVector::UpVector*Seed.FRandRange(.45f,1.95f);
        // Same drag constant and fade as live spray. Keep each birth fixed
        // in world space even if the viewer changes camera during its life.
        const double Drift = (1.-FMath::Exp(-1.36*S.Age))/1.36;
        const FVector P = S.Contact-S.Velocity*(Seed.FRand()/30.)+Jet*Drift+Breeze*(S.Age-Drift);
        const FColor Color(139,160,181,uint8(S.Strength*(32./255.)*(1.+.2*Backlight)));
        Mist.Add({P,FVector::ZeroVector,Color,Seed.FRandRange(.14f,.26f),.55,P.Z,S.Age,Seed.FRand()*UE_TWO_PI});
    }
    DrawMist(Right,Up);
    Mist.Submit(Mesh);

    FRandomStream Sample(87531);
    const int32 Count = Rain.Points.IsEmpty() ? 0 : FMath::RoundToInt(RainAmount*SkyDrops);
    Rain.Particles.SetNum(Count,EAllowShrinking::No);
    for (int32 I=0; I<Count; ++I)
    {
        const double Depth = Sample.FRandRange(1.75f,15.95f);
        const double X = Sample.FRandRange(-.75f,.75f);
        const double Fall = Sample.FRandRange(6.7f,9.7f);
        const double Phase = FMath::Frac(Sample.FRand()+Seconds*Fall/(Depth*.85));
        const FVector P = Eye+Depth*(Forward+Right*X+Up*(.46-.85*Phase))+Breeze*(.72*.85*Phase*Depth/Fall);
        const FVector Streak = ((Breeze*.72-FVector::UpVector*Fall-Motion)*.006).GetClampedToMaxSize(.18);
        const FVector Across = FVector::CrossProduct(Streak,Forward).GetSafeNormal();
        const uint8 Alpha = uint8(Sample.RandRange(35,91)*(1.f+.25f*Backlight));
        Rain.Quad(I,P,Across*(.0011+Depth*.00051),Streak,FColor(154,194,228,P.Z>GroundM ? Alpha : 0));
    }
    // Live particles use swap removal. Match births, never slot numbers.
    // A cut holds the previous frame. Do not invent drops from a later view.
    const int32 Drops = Rain.Points.IsEmpty() ? 0 : From.Count;
    for (int32 I=0; I<Drops; ++I)
    {
        auto SampleDrop = From.Values[I];
        for (int32 J=0; Blend>0.f && J<To.Count; ++J)
        {
            const auto& Next = To.Values[J];
            if (Next.Id!=SampleDrop.Id) continue;
            SampleDrop.P = FMath::Lerp(SampleDrop.P,Next.P,Blend);
            SampleDrop.Relative = FMath::Lerp(SampleDrop.Relative,Next.Relative,Blend);
            SampleDrop.Alpha = uint8(FMath::Lerp(float(SampleDrop.Alpha),float(Next.Alpha),Blend));
            break;
        }
        DrawDrop(I,Forward,FVector(SampleDrop.P),FVector(SampleDrop.Relative),SampleDrop.Radius,SampleDrop.Alpha);
    }
    Rain.Submit(Mesh,Drops);
}
