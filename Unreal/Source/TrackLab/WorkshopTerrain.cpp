#include "WorkshopTerrain.h"
#include "TrackLabRidges.h"

#include "Components/InstancedStaticMeshComponent.h"
#include "Engine/StaticMesh.h"
#include "Materials/MaterialInterface.h"
#include "ProceduralMeshComponent.h"
#if WITH_DEV_AUTOMATION_TESTS
#include "Misc/AutomationTest.h"
#endif
#include <cmath>

namespace TrackLab
{
double WorkshopHeight(double East, double South)
{
    return 17. + 4.8*std::sin(.011*East + .004*South) + 3.2*std::cos(.016*South - .003*East)
               + 1.4*std::sin(.021*East - .013*South);
}

namespace WorkshopRoad
{
constexpr int32 Grid = 129;
constexpr double Shoulder = 1.5, KerbWidth = 2.25, Runoff = 4.4, Verge = 4.;

struct FBend
{
    FVector2D P, In, Out;
    double Turn = 0., Tan = 0., Wanted = 0., Minimum = 0., Trim = 0.;
    double HalfArc = 0., Span = 0., Rise = 0., Slope = 0.;
    double Bank = 0., EntryBank = 0., ExitBank = 0.;
    double Width = 0., EntryWidth = 0., ExitWidth = 0.;
};

FVector2D XY(const FTrackKnot& P) { return {P.X,P.Y}; }

FVector Edge(const FRacePoint& P, double Across, double Lift = 0.)
{
    return {P.X - std::sin(P.YawRad)*Across, P.Y + std::cos(P.YawRad)*Across,
            P.Z - std::tan(P.BankRad)*Across + Lift};
}
}
}

double AWorkshopTerrain::MakePath(const TrackLab::FTrackDesign& Design, TArray<TrackLab::FRacePoint>& Out)
{
    using namespace TrackLab;
    using namespace TrackLab::WorkshopRoad;
    Out.Reset();
    TArray<FTrackKnot> Knots;
    double Width = Design.Width, Length = 0.;
    for (const FTrackKnot& K : Design.Points)
    {
        if (!Knots.IsEmpty() && (XY(K)-XY(Knots.Last())).Size() < .01) continue;
        Knots.Add(K);
        Width = FMath::Max(Width,K.Width);
    }
    if (Design.bClosed && Knots.Num()>1 && (XY(Knots.Last())-XY(Knots[0])).Size()<.01) Knots.Pop();
    const int32 N = Knots.Num(), Spans = Design.bClosed ? N : N-1;
    if (N < (Design.bClosed ? 3 : 2)) return 0.;
    TArray<FBend> Bends;
    Bends.SetNum(N);
    const double MinRadius = .5*Width + .5;
    for (int32 I=0; I<N; ++I)
    {
        auto& B = Bends[I];
        B.P = XY(Knots[I]);
        const auto In = B.P - XY(Knots[(I+N-1)%N]), Next = XY(Knots[(I+1)%N]) - B.P;
        if (I < Spans) Length += Next.Size();
        B.In = In.GetSafeNormal();
        B.Out = Next.GetSafeNormal();
        if (!Design.bClosed && (!I || I==N-1)) continue;
        const double Turn = std::atan2(In.X*Next.Y-In.Y*Next.X,In.X*Next.X+In.Y*Next.Y);
        if (std::abs(Turn)<.001 || std::abs(Turn)>3.14) continue;
        B.Turn = Turn;
        B.Tan = std::tan(.5*std::abs(Turn));
        B.Wanted = B.Trim = FMath::Min(B.Tan*FMath::Max(Knots[I].Radius,MinRadius),.995*FMath::Min(In.Size(),Next.Size()));
        B.Minimum = FMath::Min(B.Trim,MinRadius*B.Tan);
    }
    // Both ends compete for the same straight. Preserve a legal inner radius
    // before distributing any spare length between the requested fillets.
    for (int32 I=0; I<Spans; ++I)
    {
        FBend& A = Bends[I];
        FBend& B = Bends[(I+1)%N];
        const double Room = .995*(A.P-B.P).Size(), Min = A.Minimum+B.Minimum;
        if (A.Wanted+B.Wanted <= Room) continue;
        for (FBend* K : {&A,&B})
        {
            const double Fit = Min>=Room ? K->Minimum*Room/Min :
                K->Minimum+(K->Wanted-K->Minimum)*(Room-Min)/(A.Wanted+B.Wanted-Min);
            K->Trim = FMath::Min(K->Trim,Fit);
        }
    }
    // Core/Geometry.cs limits roll on short fillets and carries common camber
    // and width through two bends separated by only a few metres of tangent.
    for (int32 I=0; I<N; ++I)
    {
        auto& B = Bends[I];
        if (B.Trim) B.HalfArc = .5*std::abs(B.Turn)*B.Trim/B.Tan;
        const double Limit = B.HalfArc ? FMath::Min(31.,.6*B.HalfArc) : 31.;
        B.Bank = FMath::Clamp(Knots[I].Banking,-Limit,Limit);
        B.Width = Knots[I].Width ? Knots[I].Width : Design.Width;
        B.EntryWidth = B.ExitWidth = B.HalfArc ? Design.Width : B.Width;
        if (!B.HalfArc) B.EntryBank = B.ExitBank = B.Bank;
    }
    for (int32 I=0; I<Spans; ++I)
    {
        const int32 J = (I+1)%N;
        auto& A = Bends[I];
        auto& B = Bends[J];
        const double Gap = (B.P-A.P).Size()-A.Trim-B.Trim;
        A.Span = A.HalfArc+Gap+B.HalfArc;
        A.Rise = (Knots[J].Elevation-Knots[I].Elevation)/A.Span;
        if (A.HalfArc && B.HalfArc)
        {
            const double Weight = FMath::Clamp((28.-Gap)/24.,0.,1.);
            A.ExitWidth = B.EntryWidth = FMath::Lerp(Design.Width,.5*(A.Width+B.Width),Weight);
            if (A.Bank*B.Bank>0.)
                A.ExitBank = B.EntryBank = std::copysign(FMath::Min(std::abs(A.Bank),std::abs(B.Bank))*Weight,A.Bank);
        }
    }
    // Shape-preserving Hermite elevation at each apex, matching Core/Geometry.cs.
    for (int32 I=0; I<N; ++I)
    {
        auto& B = Bends[I];
        const auto& A = Bends[(I+N-1)%N];
        if (!Design.bClosed && !I) B.Slope = B.Rise;
        else if (!Design.bClosed && I==N-1) B.Slope = A.Rise;
        else if (A.Rise*B.Rise>0.)
        {
            const double U = 2.*B.Span+A.Span, V = B.Span+2.*A.Span;
            B.Slope = (U+V)/(U/A.Rise+V/B.Rise);
        }
    }
    const double Step = FMath::Max(1.75,Length/3600.);
    double Station = 0.;
    for (int32 I=0; I<Spans; ++I)
    {
        const int32 J = (I+1)%N;
        const auto& A = Bends[I];
        const auto& B = Bends[J];
        const auto& From = Knots[I];
        const auto& To = Knots[J];
        const double Line = A.Span-A.HalfArc-B.HalfArc;
        auto Append = [&](FVector2D XYPoint, double Yaw, double D, double RoadWidth, double Bank, ETrackKerb Kerb)
        {
            const double T = D/A.Span, Mix = T*T*(3.-2.*T);
            const double Rise = FMath::Lerp(From.Elevation,To.Elevation,Mix) +
                A.Span*T*(1.-T)*((1.-T)*A.Slope-T*B.Slope);
            FRacePoint P;
            P.X = XYPoint.X;
            P.Y = XYPoint.Y;
            P.Z = WorkshopHeight(P.X,P.Y)+Rise;
            P.YawRad = Yaw;
            P.HalfWidth = .5*RoadWidth;
            P.BankRad = FMath::DegreesToRadians(Bank);
            P.bLeftKerb = Kerb==ETrackKerb::Left || Kerb==ETrackKerb::Both;
            P.bRightKerb = Kerb==ETrackKerb::Right || Kerb==ETrackKerb::Both;
            P.DistanceM = Station+D;
            Out.Add(P);
        };
        auto Side = [](double Turn){ return Turn<0. ? ETrackKerb::Left : ETrackKerb::Right; };
        auto Arc = [&](const FBend& K, bool bExit)
        {
            if (!K.HalfArc) return;
            const double R = FMath::Sign(K.Turn)*K.Trim/K.Tan;
            const FVector2D Centre = K.P-K.In*K.Trim+FVector2D(-K.In.Y,K.In.X)*R;
            const int32 Steps = FMath::CeilToInt(FMath::Max(K.HalfArc/Step,std::abs(K.Turn)*(N>128 ? 1.5 : 8.)));
            const double EdgeBank = bExit ? K.ExitBank : K.EntryBank;
            const double EdgeWidth = bExit ? K.ExitWidth : K.EntryWidth;
            const double BankRamp = FMath::Min(K.HalfArc,FMath::Max(24.,4.*std::abs(K.Bank-EdgeBank)));
            const double WidthRamp = FMath::Min(K.HalfArc,FMath::Max(24.,6.*std::abs(K.Width-EdgeWidth)));
            for (int32 S=0; S<Steps; ++S)
            {
                const double T = double(S)/Steps;
                const double Fraction = .5*(T+(bExit ? 1. : 0.));
                const double Yaw = std::atan2(K.In.Y,K.In.X)+K.Turn*Fraction;
                const double Along = K.HalfArc*(bExit ? 1.-T : T);
                auto Kerb = bExit ? From.Kerb : To.Kerb;
                if (Kerb==ETrackKerb::Auto && Design.bAutoKerbs && std::abs(K.Turn)>=UE_DOUBLE_PI/24. && Fraction>=.10)
                    Kerb = Fraction<.85 ? Side(K.Turn) : std::abs(K.Turn)>.5 ? Side(-K.Turn) : ETrackKerb::None;
                Append(Centre+FVector2D(std::sin(Yaw),-std::cos(Yaw))*R,Yaw,
                       (bExit ? 0. : A.HalfArc+Line)+K.HalfArc*T,
                       FMath::Lerp(EdgeWidth,K.Width,FMath::SmoothStep(0.,WidthRamp,Along)),
                       FMath::Lerp(EdgeBank,K.Bank,FMath::SmoothStep(0.,BankRamp,Along)),Kerb);
            }
        };
        Arc(A,true);
        const int32 Count = FMath::Max(1,FMath::CeilToInt(Line/Step));
        const double Yaw = std::atan2(A.Out.Y,A.Out.X);
        for (int32 S=0; S<Count; ++S)
        {
            const double D = Line*S/Count;
            const double Mix = FMath::SmoothStep(0.,1.,double(S)/Count);
            // Core/Geometry.cs AddLine. Manual ends win over the automatic exit strip.
            const double Mid = D+.5*Line/Count;
            auto Kerb = ETrackKerb::None;
            if (From.Kerb!=ETrackKerb::Auto && Mid<(A.HalfArc ? 5. : 16.)) Kerb=From.Kerb;
            else if (To.Kerb!=ETrackKerb::Auto && Line-Mid<(B.HalfArc ? 5. : 16.)) Kerb=To.Kerb;
            else if (From.Kerb==ETrackKerb::Auto && Design.bAutoKerbs && std::abs(A.Turn)>.5 && Mid<18.)
                Kerb=Side(-A.Turn);
            Append(A.P+A.Out*(A.Trim+D),Yaw,A.HalfArc+D,FMath::Lerp(A.ExitWidth,B.EntryWidth,Mix),
                   FMath::Lerp(A.ExitBank,B.EntryBank,Mix),Kerb);
        }
        Arc(B,false);
        if (!Design.bClosed && J==N-1) Append(B.P,Yaw,A.Span,B.Width,B.Bank,ETrackKerb::None);
        Station += A.Span;
    }
    if (Design.bClosed)
    {
        FRacePoint End = Out[0];
        End.DistanceM = Station;
        Out.Add(End);
    }
    const int32 Last = Out.Num()-1;
    for (int32 I=0; I<=Last; ++I)
    {
        const auto& A = Out[I ? I-1 : Design.bClosed ? Last-1 : 0];
        const auto& B = Out[I<Last ? I+1 : Design.bClosed ? 1 : Last];
        const double Span = B.DistanceM-A.DistanceM+(Design.bClosed && (!I || I==Last) ? Station : 0.);
        auto& P = Out[I];
        P.Grade = (B.Z-A.Z)/Span;
        P.Curvature = std::remainder(B.YawRad-A.YawRad,UE_DOUBLE_TWO_PI)/Span;
    }
    return Station;
}

namespace TrackLab::WorkshopRoad
{
// Measure curvature separately on each side of a tangent join. Averaging at
// the apex overestimates the free space on the first and last arc segments.
struct FEdgeLimit { double L, R; };

TArray<FEdgeLimit> EdgeLimits(const TArray<FRacePoint>& Path, bool bClosed)
{
    const int32 Last = Path.Num()-1;
    TArray<FEdgeLimit> Bounds;
    Bounds.Init({1.e9,1.e9},Path.Num());
    if (Last<1) return Bounds;
    for (int32 I=0; I<Last; ++I)
    {
        const double Turn = std::remainder(Path[I+1].YawRad-Path[I].YawRad,UE_DOUBLE_TWO_PI);
        if (std::abs(Turn)<1.e-9) continue;
        const double Radius = .99*(Path[I+1].DistanceM-Path[I].DistanceM)/std::abs(Turn);
        for (int32 K : {I,I+1})
        {
            auto& Inside = Turn>0. ? Bounds[K].R : Bounds[K].L;
            Inside = FMath::Min(Inside,Radius);
        }
    }
    // Taper gradually on both approaches. A second sweep carries the limit
    // through the duplicated finish vertex without a quadratic radius search.
    auto Fit = [&](int32 I, int32 J, double Grow)
    {
        Bounds[J].L = FMath::Min(Bounds[J].L,Bounds[I].L+Grow);
        Bounds[J].R = FMath::Min(Bounds[J].R,Bounds[I].R+Grow);
    };
    for (int32 Pass=0; Pass<(bClosed ? 2 : 1); ++Pass)
    {
        for (int32 I=1; I<=Last; ++I) Fit(I-1,I,.65*(Path[I].DistanceM-Path[I-1].DistanceM));
        if (bClosed) Fit(0,Last,0.);
        for (int32 I=Last; I>0; --I) Fit(I,I-1,.65*(Path[I].DistanceM-Path[I-1].DistanceM));
        if (bClosed) Fit(Last,0,0.);
    }
    return Bounds;
}

struct FSheet
{
    TArray<FVector> P, N;
    TArray<FVector2D> UV;
    TArray<int32> Indices;
    TArray<FColor> Colors;

    void Reserve(int32 Quads)
    {
        P.Reserve(4*Quads);
        N.Reserve(4*Quads);
        UV.Reserve(4*Quads);
        Indices.Reserve(6*Quads);
    }

    void Quad(FVector A, FVector B, FVector C, FVector D, double U, double V, double S, double T, bool bGrass = false)
    {
        const int32 I = P.Num();
        const FVector Normal = FVector::CrossProduct(C+D-A-B,B+D-A-C).GetSafeNormal();
        P.Append({100.*A,100.*B,100.*C,100.*D});
        N.Append({Normal,Normal,Normal,Normal});
        if (bGrass) UV.Append({{A.X,A.Y},{B.X,B.Y},{C.X,C.Y},{D.X,D.Y}});
        else
        {
            const double Origin = 4.*std::floor(S*.25);
            UV.Append({{U,S-Origin},{V,S-Origin},{U,T-Origin},{V,T-Origin}});
        }
        Indices.Append({I,I+1,I+2,I+2,I+1,I+3});
    }

    void Submit(UProceduralMeshComponent* Mesh, int32 Section) const
    {
        if (P.IsEmpty()) { Mesh->SetMeshSectionVisible(Section,false); return; }
        // Grid and quad topology are immutable at a fixed vertex count.
        const auto* Previous = Mesh->GetProcMeshSection(Section);
        if (Previous && Previous->ProcVertexBuffer.Num()==P.Num())
            Mesh->UpdateMeshSection(Section,P,N,UV,Colors,{});
        else Mesh->CreateMeshSection(Section,P,Indices,N,UV,Colors,{},false);
        Mesh->SetMeshSectionVisible(Section,true);
    }
};

struct FSeat
{
    double D2 = 1.e30, Height = 0., Margin = 1.e15, Ceiling = 1.e15;
};

double Closest(const FRacePoint& A, const FRacePoint& B, double X, double Y, double& T)
{
    const double DX = B.X-A.X, DY = B.Y-A.Y, U = X-A.X, V = Y-A.Y;
    T = FMath::Clamp((DX*U + DY*V)/FMath::Max(1.e-12,DX*DX+DY*DY),0.,1.);
    return (U-DX*T)*(U-DX*T)+(V-DY*T)*(V-DY*T);
}
}

AWorkshopTerrain::AWorkshopTerrain()
{
    Surface = CreateDefaultSubobject<UProceduralMeshComponent>(TEXT("WorkshopSurface"));
    SetRootComponent(Surface);
    Surface->SetMobility(EComponentMobility::Movable);
    Surface->SetCanEverAffectNavigation(false);
    Surface->SetCollisionEnabled(ECollisionEnabled::NoCollision);
    Surface->SetGenerateOverlapEvents(false);
    Trees = CreateDefaultSubobject<UInstancedStaticMeshComponent>(TEXT("Woodland"));
    Trees->SetWorldPositionOffsetDisableDistance(11000);
    Rocks = CreateDefaultSubobject<UInstancedStaticMeshComponent>(TEXT("Outcrops"));
    for (UInstancedStaticMeshComponent* Group : {Trees.Get(), Rocks.Get()})
    {
        Group->SetMobility(EComponentMobility::Movable);
        Group->SetupAttachment(Surface);
        Group->SetCollisionEnabled(ECollisionEnabled::NoCollision);
        Group->SetCanEverAffectNavigation(false);
        Group->SetCastShadow(true);
        Group->SetCullDistances(0,0);
    }
}

bool AWorkshopTerrain::Build(const TrackLab::FTrackDesign& Design)
{
    if (!Land.IsEmpty() && Cached==Design) return bPlayable;
    if (Land.IsEmpty())
    {
        const TCHAR* Names[] = {TEXT("TrackVerge"), TEXT("TrackSurface"), TEXT("WarmWhite"),
                                TEXT("SignalRed"), TEXT("TrackVerge"), TEXT("Concrete"), TEXT("TrackVerge")};
        for (int32 I=0; I<UE_ARRAY_COUNT(Names); ++I)
        {
            const FString Key = FString::Printf(TEXT("/Game/Inspection/Range/%s.%s"),Names[I],Names[I]);
            if (auto* Material = LoadObject<UMaterialInterface>(nullptr,*Key)) Surface->SetMaterial(I,Material);
        }
        if (auto* Paint = LoadObject<UMaterialInterface>(nullptr,TEXT("/Game/Inspection/Effects/Tread.Tread"),
                                                       nullptr,LOAD_Quiet|LOAD_NoWarn))
            for (int32 I : {2,3,5}) Surface->SetMaterial(I,Paint);
        Trees->SetStaticMesh(LoadObject<UStaticMesh>(nullptr,
            TEXT("/Game/Inspection/Racers/Brands/StaticMeshes/Tree.Tree"),nullptr,LOAD_Quiet|LOAD_NoWarn));
        Rocks->SetStaticMesh(LoadObject<UStaticMesh>(nullptr,
            TEXT("/Game/Inspection/Racers/Brands/StaticMeshes/Rock03.Rock03"),nullptr,LOAD_Quiet|LOAD_NoWarn));
    }
    Cached = Design;
    bPlayable = MakePath(Design,Path) > 8.;
    for (const auto& P : Path)
        if (std::abs(P.Curvature)*(P.HalfWidth+.1) >= 1.) bPlayable = false;
    BuildHills();
    BuildRibbon();
    return bPlayable;
}

void AWorkshopTerrain::BuildHills()
{
    using namespace TrackLab;
    using namespace TrackLab::WorkshopRoad;
    FVector2D Low(0.,0.), High(0.,0.);
    if (!Cached.Points.IsEmpty()) Low = High = XY(Cached.Points[0]);
    for (const auto& K : Cached.Points)
    {
        Low.X = FMath::Min(Low.X,K.X);
        Low.Y = FMath::Min(Low.Y,K.Y);
        High.X = FMath::Max(High.X,K.X);
        High.Y = FMath::Max(High.Y,K.Y);
    }
    const double Pitch = FMath::Max(6.5,std::ceil((FMath::Max(High.X-Low.X,High.Y-Low.Y)+320.)/(Grid-1)));
    const double Left = std::round((Low.X+High.X)/100.)*50. - .5*(Grid-1)*Pitch;
    const double Top = std::round((Low.Y+High.Y)/100.)*50. - .5*(Grid-1)*Pitch;
    if (Pitch!=Cell || Left!=X0 || Top!=Y0)
    {
        TreeIds.Reset();
        Cell = Pitch;
        X0 = Left;
        Y0 = Top;
        Base.SetNum(Grid*Grid);
        for (int32 J=0; J<Grid; ++J)
        for (int32 I=0; I<Grid; ++I)
            Base[J*Grid+I] = WorkshopHeight(X0+I*Cell,Y0+J*Cell);
        BuildRidges(Surface.Get(),6,Base,Grid,Grid,Cell,X0,Y0);
    }
    TArray<FSeat> Seats;
    Seats.SetNum(Grid*Grid);
    auto Index = [this](double M) { return FMath::Clamp(FMath::RoundToInt(M/Cell),0,Grid-1); };
    // Visit only cells within the cut/fill corridor of each segment.
    for (int32 K=1; K<Path.Num(); ++K)
    {
        const auto& A = Path[K-1];
        const auto& B = Path[K];
        const double Pad = FMath::Max(A.HalfWidth,B.HalfWidth)+38.+2.*Cell;
        const int32 EndI = Index(FMath::Max(A.X,B.X)-X0+Pad), EndJ = Index(FMath::Max(A.Y,B.Y)-Y0+Pad);
        const int32 StartI = Index(FMath::Min(A.X,B.X)-X0-Pad), StartJ = Index(FMath::Min(A.Y,B.Y)-Y0-Pad);
        const double C = std::cos(A.YawRad), S = std::sin(A.YawRad);
        const double RollA = std::tan(A.BankRad), RollB = std::tan(B.BankRad);
        const double DX = B.X-A.X, DY = B.Y-A.Y, Inv = 1./FMath::Max(1.e-12,DX*DX+DY*DY);
        const double Reach = FMath::Max(A.HalfWidth,B.HalfWidth)+Runoff+1.5*Cell;
        for (int32 J=StartJ; J<=EndJ; ++J)
        for (int32 I=StartI; I<=EndI; ++I)
        {
            const double X = X0+I*Cell, Y = Y0+J*Cell;
            const double U = X-A.X, V = Y-A.Y;
            const double T = FMath::Clamp((DX*U+DY*V)*Inv,0.,1.);
            const double D2 = (U-DX*T)*(U-DX*T)+(V-DY*T)*(V-DY*T);
            FSeat& Seat = Seats[J*Grid+I];
            if (D2>=Seat.D2 && D2>Reach*Reach) continue;
            const double Width = FMath::Lerp(A.HalfWidth,B.HalfWidth,T)+Runoff;
            const double Margin = std::sqrt(D2)-Width;
            if (Margin>1.5*Cell && D2>=Seat.D2) continue;
            const double Offset = C*V-S*U;
            const double Roll = FMath::Lerp(RollA,RollB,T);
            const double Z = FMath::Lerp(A.Z,B.Z,T)-FMath::Clamp(Offset,-Width,Width)*Roll;
            if (Margin < 1.5*Cell)
            {
                // Continue the grade past each short segment so neighbouring
                // uphill tiles do not leave a trench beside the road.
                const double Along = C*(U-DX*T)+S*(V-DY*T);
                Seat.Ceiling = FMath::Min(Seat.Ceiling,Z+A.Grade*Along-.08-std::abs(Roll)*FMath::Max(0.,Margin));
            }
            if (D2<Seat.D2) Seat = {D2,Z,Margin,Seat.Ceiling};
        }
    }

    FSheet Hills;
    Land.SetNum(Grid*Grid);
    Hills.P.Reserve(Land.Num());
    Hills.N.Reserve(Land.Num());
    Hills.UV.Reserve(Land.Num());
    const bool bNewGrid = !Surface->GetProcMeshSection(0) || Surface->GetProcMeshSection(0)->ProcVertexBuffer.Num()!=Land.Num();
    if (bNewGrid) Hills.Indices.Reserve(6*Land.Num());
    for (int32 J=0; J<Grid; ++J)
    for (int32 I=0; I<Grid; ++I)
    {
        const int32 K = J*Grid+I;
        const auto& G = Seats[K];
        const double X = X0+I*Cell, Y = Y0+J*Cell;
        const double Blend = FMath::SmoothStep(0.,38.,G.Margin);
        Land[K] = FMath::Min(G.Ceiling,FMath::Lerp(G.Height-.13,Base[K],Blend));
        Hills.P.Add(FVector(X,Y,Land[K])*100.);
        Hills.UV.Add(FVector2D(X,Y));
        if (bNewGrid && I && J) Hills.Indices.Append({K-Grid-1,K-1,K-Grid,K-Grid,K-1,K});
    }
    for (int32 J=0; J<Grid; ++J)
    for (int32 I=0; I<Grid; ++I)
    {
        const int32 K = J*Grid+I;
        const double DX = Land[K+(I<Grid-1)]-Land[K-(I>0)];
        const double DY = Land[K+Grid*(J<Grid-1)]-Land[K-Grid*(J>0)];
        Hills.N.Add(FVector(-DX,-DY,2.*Cell).GetSafeNormal());
    }
    Hills.Colors.Init(FColor::White,Land.Num());
    FRandomStream Random(54213);
    TArray<FTransform> Forest, Stones;
    TArray<int32> Keep;
    Forest.Reserve(1100);
    Keep.Reserve(2300);
    // Irregular groves with the tallest trees in the middle. Stable candidates
    // let the road carve a clearing without reshuffling the whole landscape.
    for (int32 Stand=0; Stand<88; ++Stand)
    {
        const bool bDistant = Stand>=68;
        double X = 14.+100.*std::fmod(Stand*.618033989+.071,1.);
        double Y = 21.+86.*std::fmod(Stand*.41421356+.127,1.);
        if (bDistant)
        {
            const double Along = 18.+22.*((Stand-68)/4)+Random.FRandRange(-6.f,6.f);
            const double Across = Random.FRandRange(10.f,18.f);
            X = Stand%2 ? Along : Stand%4 ? 128.-Across : Across;
            Y = Stand%2 ? (Stand%4==1 ? Across : 128.-Across) : Along;
        }
        const double Twist = Random.FRand()*UE_DOUBLE_TWO_PI;
        const int32 Count = bDistant ? Random.RandRange(5,10) : Random.RandRange(8,19);
        for (int32 I=0; I<Count; ++I)
        {
            const double Angle = Twist+I*2.39996323;
            const double D = std::sqrt(double(I))*Random.FRandRange(.88f,1.26f);
            const double U = X+D*std::cos(Angle)*1.34, V = Y+D*std::sin(Angle);
            const double Size = Random.FRandRange(3.1f,5.1f)-D*.32+(bDistant ? .65 : 0.);
            const double Tall = Size*Random.FRandRange(.78f,1.24f);
            const double Yaw = Random.FRand()*360.;
            const int32 Col = FMath::RoundToInt(U), Row = FMath::RoundToInt(V);
            if (Seats[Row*Grid+Col].Margin < 2.94*Size+Cell*.72+3.) continue;
            const double East = X0+U*Cell, South = Y0+V*Cell;
            const double Height = GroundZMetres(East,South);
            Keep.Add(Stand*20+I);
            Keep.Add(FMath::RoundToInt(Height*20.));
            Forest.Emplace(FRotator(0.,Yaw,0.),100.*FVector(East,South,Height-.22),FVector(Size,Size,Tall));
            if (!bDistant && !I && Stand%2==0)
            {
                for (int32 K=1; K<=3; ++K)
                {
                    const double RX = East+4.*std::cos(Twist+K*.94), RY = South+4.*std::sin(Twist+K*.94);
                    const double RZ = GroundZMetres(RX,RY);
                    Keep.Add(FMath::RoundToInt(RZ*20.));
                    Stones.Emplace(FRotator(0.,Yaw+K*83.,0.),100.*FVector(RX,RY,RZ-.1),FVector(2.4-K*.45));
                }
            }
            // Canopy occlusion remains legible from the distant plan camera
            // beyond the range of fine dynamic shadow maps.
            if (!Trees->GetStaticMesh()) continue;
            for (int32 J=Row-3; J<=Row+3; ++J)
            for (int32 L=Col-3; L<=Col+3; ++L)
            {
                const double Dist2 = ((L-U)*(L-U)+(J-V)*(J-V))*Cell*Cell;
                const double Shade = FMath::SmoothStep(0.,1.,Dist2/(12.*Size*Size));
                auto& Tint = Hills.Colors[J*Grid+L];
                Tint.R = FMath::Min(Tint.R,uint8(60.+195.*Shade));
                Tint.G = FMath::Min(Tint.G,uint8(87.+168.*Shade));
                Tint.B = FMath::Min(Tint.B,uint8(74.+181.*Shade));
            }
        }
    }
    Hills.Submit(Surface,0);
    if (Keep==TreeIds && Trees->GetInstanceCount()==Forest.Num()) return;
    TreeIds = MoveTemp(Keep);
    Trees->ClearInstances();
    Rocks->ClearInstances();
    if (Trees->GetStaticMesh() && !Forest.IsEmpty()) Trees->AddInstances(Forest,false,false,false);
    if (Rocks->GetStaticMesh() && !Stones.IsEmpty()) Rocks->AddInstances(Stones,false,false,false);
}

double AWorkshopTerrain::GroundZMetres(double X, double Y) const
{
    using namespace TrackLab::WorkshopRoad;
    if (Land.IsEmpty()) return TrackLab::WorkshopHeight(X,Y);
    const double U = FMath::Clamp((X-X0)/Cell,0.,double(Grid-1)), V = FMath::Clamp((Y-Y0)/Cell,0.,double(Grid-1));
    const int32 I = FMath::Min(int32(U),Grid-2), J = FMath::Min(int32(V),Grid-2);
    const int32 K = J*Grid+I;
    const double A = U-I, B = V-J;
    return A+B<=1. ? (1.-A-B)*Land[K]+A*Land[K+1]+B*Land[K+Grid] :
        (A+B-1.)*Land[K+Grid+1]+(1.-A)*Land[K+Grid]+(1.-B)*Land[K+1];
}

void AWorkshopTerrain::BuildRibbon()
{
    using namespace TrackLab;
    using namespace TrackLab::WorkshopRoad;
    FSheet Road, White, Kerbs, Grass, Apron;
    const int32 Count = Path.Num();
    Rows.SetNum(Count);
    const auto Limits = EdgeLimits(Path,Cached.bClosed);
    Road.Reserve(4*Count);
    White.Reserve(2*Count);
    Kerbs.Reserve(3*Count);
    Grass.Reserve(2*Count);
    Apron.Reserve(2*Count);
    // Core/Circuit.cs classic palette and Scenery/CircuitWorld.cs apron.
    auto Tint = [](uint8 R, uint8 G, uint8 B)
    {
        return FLinearColor::FromSRGBColor(FColor(R,G,B)).ToFColor(false);
    };
    const FColor Stripe = Tint(240,48,41), Band = Tint(252,247,235), Chalk = Tint(250,248,235);
    const FColor Teal = Tint(33,139,131), Paving = Tint(147,152,138);
    struct FProfile
    {
        double Edge, Paved, Outer, Kerb, Crest;
    };
    auto Profile = [&](int32 I, double Side)
    {
        const auto& P = Path[I];
        const auto& Previous = Path[I ? I-1 : Cached.bClosed ? Count-2 : 0];
        const bool bIn = Side<0. ? Previous.bLeftKerb : Previous.bRightKerb;
        const bool bOut = Side<0. ? P.bLeftKerb : P.bRightKerb;
        const double Space = FMath::Max(.01,(Side<0. ? Limits[I].L : Limits[I].R)-P.HalfWidth);
        const double Width = bIn || bOut ? Runoff : Shoulder;
        const double Scale = FMath::Min(1.,Space/(Width+Verge));
        return FProfile{P.HalfWidth, Width*Scale, (Width+Verge)*Scale, Width*Scale*(KerbWidth/Runoff),
                        bIn && bOut ? .085*Scale : 0.};
    };
    for (int32 I=0; I<Count; ++I)
    {
        Rows[I] = {{Road.P.Num(),White.P.Num(),Kerbs.P.Num(),Grass.P.Num(),Apron.P.Num()}};
        if (I+1==Count) break;
        const auto& A = Path[I];
        const auto& B = Path[I+1];
        for (const double Side : {-1.,1.})
        {
            const FProfile U = Profile(I,Side), V = Profile(I+1,Side);
            auto Strip = [&](FSheet& Sheet, FVector L, FVector R, FVector L1, FVector R1,
                             double Start, double End, FColor Color)
            {
                if (Side<0.) { Swap(L,R); Swap(L1,R1); Swap(Start,End); }
                Sheet.Quad(L,R,L1,R1,Side*Start,Side*End,A.DistanceM,B.DistanceM,&Sheet==&Grass);
                if (&Sheet!=&Road && &Sheet!=&Grass) Sheet.Colors.Append({Color,Color,Color,Color});
            };
            // The painted line is part of the road, flush with the asphalt.
            const double LineA = FMath::Max(U.Edge-.71,.1*U.Edge);
            const double LineB = FMath::Max(V.Edge-.71,.1*V.Edge);
            auto Flat = [&](FSheet& Sheet, double L, double R, double L1, double R1)
            {
                Strip(Sheet,Edge(A,Side*L),Edge(A,Side*R),Edge(B,Side*L1),Edge(B,Side*R1),L,R,Chalk);
            };
            Flat(Road,0.,LineA,0.,LineB);
            Flat(White,LineA,U.Edge-.05,LineB,V.Edge-.05);
            Flat(Road,U.Edge-.05,U.Edge,V.Edge-.05,V.Edge);
            const bool bKerb = Side<0. ? A.bLeftKerb : A.bRightKerb;
            const FVector OuterA = Edge(A,Side*(U.Edge+U.Paved),-.035);
            const FVector OuterB = Edge(B,Side*(V.Edge+V.Paved),-.035);
            const double InnerA = U.Edge+U.Kerb, InnerB = V.Edge+V.Kerb;
            Strip(Apron,Edge(A,Side*InnerA),OuterA,Edge(B,Side*InnerB),OuterB,
                  InnerA,U.Edge+U.Paved,bKerb ? Teal : Paving);
            // Continue the same cross-section through the apron taper so end
            // faces meet exactly where a raised strip runs out.
            if (!bKerb)
                Strip(Apron,Edge(A,Side*U.Edge),Edge(A,Side*InnerA),Edge(B,Side*V.Edge),Edge(B,Side*InnerB),
                      U.Edge,InnerA,Paving);
            else
            {
                // Three continuous faces ramp up to and down from an 85 mm crown.
                // Clip paint at four-metre stations, independent of sample density.
                auto Ridge = [&](double D, double T, double H)
                {
                    return FMath::Lerp(Edge(A,Side*(U.Edge+T*U.Kerb),H*U.Crest),
                                       Edge(B,Side*(V.Edge+T*V.Kerb),H*V.Crest),D);
                };
                const double Span = B.DistanceM-A.DistanceM;
                double T0 = 0.;
                for (int32 Block=FMath::FloorToInt(A.DistanceM*.25); T0<1.; ++Block)
                {
                    const double T1 = FMath::Clamp((4.*(Block+1)-A.DistanceM)/Span,T0,1.);
                    const FColor Paint = Block%2 ? Stripe : Band;
                    auto Face = [&](double L, double R, double H, double K)
                    {
                        Strip(Kerbs,Ridge(T0,L,H),Ridge(T0,R,K),Ridge(T1,L,H),Ridge(T1,R,K),
                              U.Edge+L*U.Kerb,U.Edge+R*U.Kerb,Paint);
                    };
                    Face(0.,.34,0.,1.);
                    Face(.34,.72,1.,1.);
                    Face(.72,1.,1.,0.);
                    T0 = T1;
                }
            }
            auto Outside = [&](const FRacePoint& P, const FProfile& F)
            {
                FVector Q = Edge(P,Side*(F.Edge+F.Outer));
                Q.Z = GroundZMetres(Q.X,Q.Y)-.08;
                return Q;
            };
            Strip(Grass,OuterA,Outside(A,U),OuterB,Outside(B,V),0.,0.,FColor::White);
        }
    }
    if (LengthM()>1.)
    {
        const auto& A = Path[0];
        const auto B = Sample(.38);
        White.Quad(Edge(A,-A.HalfWidth,.005),Edge(A,A.HalfWidth,.005),Edge(B,-B.HalfWidth,.005),
                   Edge(B,B.HalfWidth,.005),-A.HalfWidth,A.HalfWidth,0.,.38);
        White.Colors.Append({Chalk,Chalk,Chalk,Chalk});
    }
    Road.Submit(Surface,1);
    White.Submit(Surface,2);
    Kerbs.Submit(Surface,3);
    Grass.Submit(Surface,4);
    Apron.Submit(Surface,5);
}

TrackLab::FRacePoint AWorkshopTerrain::Sample(double DistanceM, double OffsetM) const
{
    if (Path.Num()<2) return {};
    const double Length = LengthM();
    double D = Cached.bClosed ? std::fmod(DistanceM,Length) : FMath::Clamp(DistanceM,0.,Length);
    if (D<0.) D+=Length;
    int32 Lo = 0, Hi = Path.Num()-1;
    while (Hi-Lo>1)
    {
        const int32 Mid = (Hi+Lo)/2;
        if (Path[Mid].DistanceM<=D) Lo=Mid;
        else Hi=Mid;
    }
    auto P = Path[Lo];
    const auto& B = Path[Hi];
    const double T = (D-P.DistanceM)/(B.DistanceM-P.DistanceM);
    P.DistanceM = D;
    P.OffsetM = OffsetM;
    P.YawRad += T*std::remainder(B.YawRad-P.YawRad,UE_DOUBLE_TWO_PI);
    P.BankRad = FMath::Lerp(P.BankRad,B.BankRad,T);
    P.Grade = FMath::Lerp(P.Grade,B.Grade,T);
    P.HalfWidth = FMath::Lerp(P.HalfWidth,B.HalfWidth,T);
    P.Curvature = FMath::Lerp(P.Curvature,B.Curvature,T);
    P.X = FMath::Lerp(P.X,B.X,T)-OffsetM*std::sin(P.YawRad);
    P.Y = FMath::Lerp(P.Y,B.Y,T)+OffsetM*std::cos(P.YawRad);
    P.Z = FMath::Lerp(P.Z,B.Z,T)-OffsetM*std::tan(P.BankRad);
    return P;
}

TrackLab::FRacePoint AWorkshopTerrain::Project(double X, double Y, TrackLab::FRaceWheel* Wheel) const
{
    using namespace TrackLab::WorkshopRoad;
    int32 Segment = 0;
    double Best = 1.e30, Station = 0.;
    for (int32 I=1; I<Path.Num(); ++I)
    {
        double T;
        const double D2 = Closest(Path[I-1],Path[I],X,Y,T);
        if (D2>=Best) continue;
        Best = D2;
        Segment = I-1;
        Station = FMath::Lerp(Path[I-1].DistanceM,Path[I].DistanceM,T);
    }
    auto P = Sample(Station);
    // A circular bend's tangent differs from its nearest sampled chord.
    // Correct station before resolving crossfall at the edges of the asphalt.
    for (int32 I=0; I<2 && Best<(P.HalfWidth+Runoff)*(P.HalfWidth+Runoff); ++I)
    {
        const double C = std::cos(P.YawRad), S = std::sin(P.YawRad);
        const double Error = (X-P.X)*C+(Y-P.Y)*S;
        if (std::abs(Error)<1.e-6) break;
        const double Offset = (Y-P.Y)*C-(X-P.X)*S;
        P = Sample(P.DistanceM+Error/FMath::Max(.2,1.-Offset*P.Curvature));
    }
    const double S = std::sin(P.YawRad), C = std::cos(P.YawRad);
    const double Along = (X-P.X)*C+(Y-P.Y)*S;
    double Across = (Y-P.Y)*C-(X-P.X)*S;
    if (!Cached.bClosed && ((P.DistanceM<=0. && Along<-.001) || (P.DistanceM>=LengthM() && Along>.001)))
        Across = (Across>=0. ? 1. : -1.)*(P.HalfWidth+Runoff+Verge+std::sqrt(Best));
    P.X = X;
    P.Y = Y;
    P.OffsetM = Across;
    const double Plane = P.Z-Across*std::tan(P.BankRad);
    const double Ground = GroundZMetres(X,Y);
    if (Wheel)
    {
        Wheel->Surface = TrackLab::ERaceSurface::Grass;
        Wheel->KerbHeightM = 0.;
    }
    // Query the exact rendered triangles in local centimetres. The neighbouring
    // spans cover cases where a curved offset straddles the nearest chord.
    auto Height = [X,Y](const FVector& A, const FVector& B, const FVector& D, double& Z)
    {
        const double U = 100.*X-A.X, V = 100.*Y-A.Y;
        const double BX = B.X-A.X, BY = B.Y-A.Y, DX = D.X-A.X, DY = D.Y-A.Y;
        const double Det = BX*DY-BY*DX;
        if (std::abs(Det)<1.e-10) return false;
        const double I = (U*DY-V*DX)/Det, J = (BX*V-BY*U)/Det;
        if (I< -1.e-7 || J< -1.e-7 || I+J>1.0000001) return false;
        Z = .01*(A.Z+I*(B.Z-A.Z)+J*(D.Z-A.Z));
        return true;
    };
    const int32 Count = Rows.Num()-1;
    if (Count>0 && std::abs(Across)<=P.HalfWidth+Runoff+Verge+1.)
    for (int32 Shift : {0,-1,1})
    {
        int32 Index = Segment+Shift;
        if (Cached.bClosed) Index = (Index+Count)%Count;
        if (Index<0 || Index>=Count) continue;
        for (int32 Sheet=0; Sheet<5; ++Sheet)
        {
            const int32 End = Rows[Index+1].First[Sheet];
            const int32 Start = Rows[Index].First[Sheet];
            if (Start==End) continue;
            const auto& Vertices = Surface->GetProcMeshSection(Sheet+1)->ProcVertexBuffer;
            for (int32 I=Start; I<End; I+=4)
            {
                const auto* Q = &Vertices[I];
                if (!Height(Q[0].Position,Q[1].Position,Q[2].Position,P.Z) &&
                    !Height(Q[2].Position,Q[1].Position,Q[3].Position,P.Z)) continue;
                if (Wheel && Sheet!=3)
                {
                    Wheel->Surface = Sheet==2 ? TrackLab::ERaceSurface::Kerb : TrackLab::ERaceSurface::Asphalt;
                    if (Sheet==2) Wheel->KerbHeightM = FMath::Clamp(P.Z-Plane,0.,.085);
                }
                if (Sheet!=3) return P;
                P.Z = FMath::Max(P.Z,Ground);
                const FVector Normal = Q[0].Normal;
                if (P.Z>Ground && Normal.Z>.05)
                {
                    P.Grade = -(Normal.X*C+Normal.Y*S)/Normal.Z;
                    P.BankRad = std::atan((Normal.Y*C-Normal.X*S)/Normal.Z);
                    return P;
                }
            }
        }
    }
    P.Z = Ground;
    const double DX = GroundZMetres(X+.5,Y)-GroundZMetres(X-.5,Y);
    const double DY = GroundZMetres(X,Y+.5)-GroundZMetres(X,Y-.5);
    P.Grade = DX*C+DY*S;
    P.BankRad = std::atan(DX*S-DY*C);
    return P;
}

TrackLab::FRacePoint AWorkshopTerrain::ApplySurface(TrackLab::FRaceDynamics& Car) const
{
    using namespace TrackLab;
    const double C = std::cos(Car.YawRad), S = std::sin(Car.YawRad);
    for (int32 I=0; I<4; ++I)
    {
        auto& Wheel = Car.Wheels[I];
        const double Forward = Wheel.bWheelReleased ? Wheel.Ground.LocalX : (I<2 ? .5 : -.5)*Car.Spec.Wheelbase;
        const double Right = Wheel.bWheelReleased ? Wheel.Ground.LocalY : (I%2 ? .5 : -.5)*Car.Spec.TrackWidth;
        const auto P = Project(Car.X+C*Forward-S*Right,Car.Y+S*Forward+C*Right,&Wheel);
        const double Angle = Car.YawRad-P.YawRad, Roll = std::tan(P.BankRad);
        Wheel.Grade = P.Grade*std::cos(Angle)-Roll*std::sin(Angle);
        Wheel.CrossGrade = -P.Grade*std::sin(Angle)-Roll*std::cos(Angle);
    }
    return Project(Car.X,Car.Y);
}

#if WITH_DEV_AUTOMATION_TESTS
IMPLEMENT_SIMPLE_AUTOMATION_TEST(FTrackLabManualKerbs, "TrackLab.Workshop.ManualKerbs",
    EAutomationTestFlags_ApplicationContextMask | EAutomationTestFlags::ProductFilter)

bool FTrackLabManualKerbs::RunTest(const FString&)
{
    using namespace TrackLab;
    // Southern apron from Core/Heathrow.cs. Both sides cover a 45 degree
    // bend at 65 m radius, extending 5 m onto each approach.
    FTrackDesign D;
    D.Width = 17.;
    D.bClosed = D.bAutoKerbs = false;
    D.Points = {{-1130.,430.,92.},{-125.,430.,65.},{-16.,321.,65.}};
    D.Points[1].Kerb = ETrackKerb::Both;
    TArray<FRacePoint> Path;
    const double Length = AWorkshopTerrain::MakePath(D,Path);
    double Both = 0.;
    for (int32 I=1; I<Path.Num(); ++I)
        if (Path[I-1].bLeftKerb && Path[I-1].bRightKerb) Both += Path[I].DistanceM-Path[I-1].DistanceM;
    TestTrue(TEXT("Manual strips span the full arc and both approaches"),std::abs(Both-65.*UE_DOUBLE_PI/4.-10.)<1.75);
    D.Points[1].Kerb = ETrackKerb::Auto;
    TestTrue(TEXT("Kerbs do not change road length"),Length==AWorkshopTerrain::MakePath(D,Path));
    TestFalse(TEXT("Auto off leaves both sides clear"),Path.ContainsByPredicate(
        [](const FRacePoint& P){ return P.bLeftKerb || P.bRightKerb; }));
    // Meadow Club from Core/Examples.cs crosses the start line mid-corner.
    D.bClosed = D.bAutoKerbs = true;
    D.Width = 15.;
    D.Points = {{-249.,126.,56.},{249.,126.,48.},{249.,-95.,64.},{78.,-133.,65.},{-58.,-42.,54.},{-249.,-92.,71.}};
    D.Points[0].Kerb = ETrackKerb::Right;
    AWorkshopTerrain::MakePath(D,Path);
    TestTrue(TEXT("A manual side continues around the closed loop seam"),
             Path.Num()>2 && Path[0].bRightKerb && !Path[0].bLeftKerb && Path[Path.Num()-2].bRightKerb);
    return !HasAnyErrors();
}

IMPLEMENT_SIMPLE_AUTOMATION_TEST(FTrackLabHairpinVerge, "TrackLab.Workshop.HairpinVerge",
    EAutomationTestFlags_ApplicationContextMask | EAutomationTestFlags::ProductFilter)

bool FTrackLabHairpinVerge::RunTest(const FString&)
{
    using namespace TrackLab;
    using namespace TrackLab::WorkshopRoad;
    FTrackDesign Design;
    Design.bClosed = false;
    Design.Width = 12.;
    Design.Points = {{-60.,0.,7.},{0.,0.,7.},{0.,60.,7.}};
    TArray<FRacePoint> Path;
    AWorkshopTerrain::MakePath(Design,Path);
    const auto Bounds = EdgeLimits(Path,false);
    bool bForward = Path.Num()>2;
    for (int32 I=1; I<Path.Num(); ++I)
    {
        const auto& A = Path[I-1];
        const auto& B = Path[I];
        const FVector Delta = Edge(B,0.)-Edge(A,0.);
        const FVector Strip = Edge(B,FMath::Min(14.4,Bounds[I].R))-Edge(A,FMath::Min(14.4,Bounds[I-1].R));
        bForward &= (Strip.X*Delta.X+Strip.Y*Delta.Y>0.);
    }
    TestTrue(TEXT("Inside verge keeps forward winding at both tangent joins"),bForward);
    return !HasAnyErrors();
}
#endif
