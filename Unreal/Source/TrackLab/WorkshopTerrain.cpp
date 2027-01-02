#include "WorkshopTerrain.h"
#include "TrackLabRidges.h"

#include "Components/InstancedStaticMeshComponent.h"
#include "Engine/StaticMesh.h"
#include "Engine/DirectionalLight.h"
#include "EngineUtils.h"
#include "Materials/MaterialInterface.h"
#include "Materials/MaterialInstanceDynamic.h"
#include "ProceduralMeshComponent.h"
#if WITH_DEV_AUTOMATION_TESTS
#include "Misc/AutomationTest.h"
#endif
#include <cmath>

namespace TrackLab
{
double FTrackDesign::TerrainBase(double East, double South) const
{
    // Speedway banking and heights are already authored relative to level ground.
    // Adding the default rolling landscape also tilts the pit and return lanes.
    if (bSpeedway) return 17.;
    return 17. + 4.8*std::sin(.011*East + .004*South) + 3.2*std::cos(.016*South - .003*East)
               + 1.4*std::sin(.021*East - .013*South);
}

namespace WorkshopRoad
{
constexpr int32 Grid = 129;
constexpr double Shoulder = 1.5, KerbWidth = 2.25, Runoff = 4.4, Verge = 4.;

struct FRun
{
    double Start, Length, Turn, Radius;
    int32 End;
    bool bPinned;
};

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

// Geometry.ReservePitStraight. Reclaim only as much as the two end turns
// can spare. Do not edit the requested radii or split a collinear straight.
void ReservePitStraight(TArray<FBend>& Bends,int32 Segment)
{
    const int32 N = Bends.Num();
    constexpr double Target = 72.1;
    double Best = Target;
    int32 First = INDEX_NONE, Last = INDEX_NONE;
    for (int32 I=0; I<N; ++I)
    {
        if (!Bends[I].Turn) continue;
        int32 J = (I+1)%N;
        bool Pinned = I==Segment;
        while (!Bends[J].Turn)
        {
            Pinned |= J==Segment;
            J = (J+1)%N;
        }
        if (J==I || (Segment>=0 && !Pinned)) continue;
        const auto& A = Bends[I];
        const auto& B = Bends[J];
        const double Span = (B.P-A.P).Size();
        if (Span-A.Trim-B.Trim>=72.) { First=INDEX_NONE; break; }
        const double Usable = Span-FMath::Min(A.Minimum,A.Trim)-FMath::Min(B.Minimum,B.Trim);
        if (Usable>Best) { Best=Usable; First=I; Last=J; }
    }
    if (First!=INDEX_NONE)
    {
        auto& A = Bends[First];
        auto& B = Bends[Last];
        const double SpareA = FMath::Max(0.,A.Trim-A.Minimum);
        const double SpareB = FMath::Max(0.,B.Trim-B.Minimum);
        const double Take = 1.-(Best-Target)/(SpareA+SpareB);
        A.Trim -= SpareA*Take;
        B.Trim -= SpareB*Take;
    }
}

}
}

static double MakeRoad(const TrackLab::FTrackDesign& Design, TArray<TrackLab::FRacePoint>& Out,
                       TArray<TrackLab::WorkshopRoad::FRun>* Runs,TArray<int32>* Sections=nullptr,
                       TOptional<bool> ReservePit={})
{
    using namespace TrackLab;
    using namespace TrackLab::WorkshopRoad;
    Out.Reset();
    if (Runs) Runs->Reset();
    if (Sections) Sections->Reset();
    TArray<int32> Original;
    TArray<FTrackKnot> Knots;
    double Width = Design.Width, Length = 0.;
    for (const FTrackKnot& K : Design.Points)
    {
        if (!Knots.IsEmpty() && (XY(K)-XY(Knots.Last())).Size() < .01) continue;
        if (Sections) Original.Add(int32(&K-Design.Points.GetData()));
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
    if (Design.bClosed && ReservePit.Get(!Design.Pit.IsSet()))
        ReservePitStraight(Bends,Design.PitSegment);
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
        if (Runs && Design.bClosed)
            Runs->Add({Station+A.HalfArc,Line,B.Turn,B.Tan ? B.Trim/B.Tan : 0.,I,false});
        auto Append = [&](FVector2D XYPoint, double Yaw, double D, double RoadWidth, double Bank, ETrackKerb Kerb)
        {
            const double T = D/A.Span, Mix = T*T*(3.-2.*T);
            const double Rise = FMath::Lerp(From.Elevation,To.Elevation,Mix) +
                A.Span*T*(1.-T)*((1.-T)*A.Slope-T*B.Slope);
            FRacePoint P;
            P.X = XYPoint.X;
            P.Y = XYPoint.Y;
            P.Z = Design.TerrainBase(P.X,P.Y)+Rise;
            P.YawRad = Yaw;
            P.HalfWidth = .5*RoadWidth;
            P.BankRad = FMath::DegreesToRadians(Bank);
            P.bLeftKerb = Kerb==ETrackKerb::Left || Kerb==ETrackKerb::Both;
            P.bRightKerb = Kerb==ETrackKerb::Right || Kerb==ETrackKerb::Both;
            P.DistanceM = Station+D;
            Out.Add(P);
            if (Sections) Sections->Add(Original[I]);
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
        // A coarse road sample can span the whole approach. Preserve the two
        // endpoint transitions from Geometry.AddLine without refining the middle.
        auto Straight = [&](double D,double T,ETrackKerb Kerb)
        {
            const double Mix=FMath::SmoothStep(0.,1.,T);
            Append(A.P+A.Out*(A.Trim+D),Yaw,A.HalfArc+D,FMath::Lerp(A.ExitWidth,B.EntryWidth,Mix),
                   FMath::Lerp(A.ExitBank,B.EntryBank,Mix),Kerb);
        };
        const bool bManual=From.Kerb!=ETrackKerb::Auto;
        const bool bOutside=!bManual && Design.bAutoKerbs && std::abs(A.Turn)>.5;
        const double Head=bManual ? (A.HalfArc ? 5. : 16.) : bOutside ? 18. : 0.;
        const double Tail=To.Kerb!=ETrackKerb::Auto ? (B.HalfArc ? 5. : 16.) : 0.;
        const auto ExitMode=bManual ? From.Kerb : Side(-A.Turn);
        if (Line>5.*Count && (Head>0. || Tail>0.))
        {
            const double Target=FMath::Max(FMath::Min(2.,Design.Width),Length/160000.);
            const double Cell=Line/FMath::CeilToInt(Line/Target);
            auto End=[&](double D){ return FMath::Min(Line,Cell*FMath::CeilToInt(D/Cell-.5)); };
            // A manual start outranks a manual end. Both outrank an automatic exit.
            const double Start=bManual ? End(Head) : FMath::Min(End(Head),Line-End(Tail));
            const double Stop=FMath::Max(Start,Line-End(Tail));
            if (Start>.0001) Straight(0.,0.,ExitMode);
            if (Stop-Start>.0001)
                for (int32 S=0; S<Count; ++S)
                {
                    const double D=Start+(Stop-Start)*S/Count;
                    Straight(D,D/Line,ETrackKerb::None);
                }
            if (Line-Stop>.0001) Straight(Stop,Stop/Line,To.Kerb);
        }
        else for (int32 S=0; S<Count; ++S)
        {
            const double D=Line*S/Count, Mid=D+.5*Line/Count;
            const auto Kerb=bManual && Mid<Head ? From.Kerb : Line-Mid<Tail ? To.Kerb :
                Mid<Head ? ExitMode : ETrackKerb::None;
            Straight(D,double(S)/Count,Kerb);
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
        if (Sections) Sections->Add(Original[0]);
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

double AWorkshopTerrain::MakePath(const TrackLab::FTrackDesign& Design, TArray<TrackLab::FRacePoint>& Out)
{
    return MakeRoad(Design,Out,nullptr);
}

namespace TrackLab::WorkshopRoad
{
FRacePoint SampleRoad(const TArray<FRacePoint>& Path, bool bClosed, double DistanceM, double OffsetM)
{
    if (Path.Num()<2) return {};
    const double Length = Path.Last().DistanceM;
    double D = bClosed ? std::fmod(DistanceM,Length) : FMath::Clamp(DistanceM,0.,Length);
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

// A long road can have coarser rows than the entire merge. Split just
// the two tapers, preserving stations, apex ownership and the fitted loop.
void RefineMerges(TArray<FRacePoint>& Path,TArray<int32>& Sections,const FWorkshopPit& Lane)
{
    if (Lane.Length<=0. || Path.Num()!=Sections.Num()) return;
    TArray<FRacePoint> Refined;
    TArray<int32> Owners;
    int32 From=0;
    for (int32 I=0; I+1<Path.Num(); ++I)
    {
        const double Start=Path[I].DistanceM, Gap=Path[I+1].DistanceM-Start;
        if (Gap<=2.) continue;
        const double D=Lane.FromEntry(Start);
        const bool bEntry=D<Lane.Ramp || D+Gap>=Lane.Lap;
        const bool bExit=D<=Lane.Length && D+Gap>Lane.Length-Lane.Ramp;
        if (!bEntry && !bExit) continue;
        Refined.Append(Path.GetData()+From,I+1-From);
        Owners.Append(Sections.GetData()+From,I+1-From);
        From=I+1;
        const int32 Count=FMath::CeilToInt(Gap/2.);
        for (int32 K=1; K<Count; ++K)
        {
            Refined.Add(SampleRoad(Path,true,Start+Gap*K/Count,0.));
            Owners.Add(Sections[I]);
        }
    }
    if (!From) return;
    Refined.Append(Path.GetData()+From,Path.Num()-From);
    Owners.Append(Sections.GetData()+From,Sections.Num()-From);
    Path=MoveTemp(Refined);
    Sections=MoveTemp(Owners);
}

double Closest(const FRacePoint& A, const FRacePoint& B, double X, double Y, double& T)
{
    const double DX = B.X-A.X, DY = B.Y-A.Y, U = X-A.X, V = Y-A.Y;
    T = FMath::Clamp((DX*U + DY*V)/FMath::Max(1.e-12,DX*DX+DY*DY),0.,1.);
    return (U-DX*T)*(U-DX*T)+(V-DY*T)*(V-DY*T);
}
// Sections starts at each fitted apex. Its final sample closes the loop
// or ends an open road. Runs[I].Turn describes the *next* bend.
void FitHandles(TArray<FHandle>& Handles,int32 Count,const TArray<FRacePoint>& Path,
                const TArray<int32>& Sections,const TArray<FRun>& Runs,double Start)
{
    Handles.Init(FHandle{},Count);
    int32 Span = 0, Bends = 0, Before = 0;
    for (int32 I=0; I+1<Sections.Num(); ++I)
    {
        if (I && Sections[I]==Sections[I-1]) continue;
        auto& H = Handles[Sections[I]];
        H.Sample = I;
        if (!Runs.IsEmpty() && std::abs(Runs[Span ? Span-1 : Runs.Num()-1].Turn)>=UE_DOUBLE_PI/24.)
        {
            H.Turn = ++Bends;
            if (Path[I].DistanceM<Start) ++Before;
        }
        ++Span;
    }
    // Turn 1 is the first qualifying apex on or after the timing line.
    if (Before)
        for (auto& H : Handles)
            if (H.Turn) H.Turn = (H.Turn-1+Bends-Before)%Bends+1;
}

// v0.7 Core/RoadProfile.cs. Work only while the road is being edited.
// Compare nearby lane samples in 16 m cells, never every road/pit pair.
const TCHAR* PitConflict(const TArray<FRacePoint>& Path,const FTrackDesign& Design,const FWorkshopPit& Lane)
{
    if (Design.Pit.IsSet() && !Lane.Ends.Fits(Lane.Lap))
        return TEXT("Leave 72 m between pit entry and exit, and 144 m on the rest of the lap.");
    if (Lane.Length<=0.) return TEXT("Choose a longer straight for the pits.");
    constexpr auto Blocked = TEXT("Keep a clear pit lane, away from hairpins, other roads and water.");
    struct FCentre { FVector2D XY; double Along; };
    TMultiMap<FIntPoint,FCentre> Cells;
    auto Tile = [](double X){ return FMath::FloorToInt(X/16.); };
    auto Near = [&](FVector2D XYPoint,double Radius,double Along)
    {
        for (int32 X=Tile(XYPoint.X-Radius); X<=Tile(XYPoint.X+Radius); ++X)
        for (int32 Y=Tile(XYPoint.Y-Radius); Y<=Tile(XYPoint.Y+Radius); ++Y)
        for (auto It=Cells.CreateConstKeyIterator(FIntPoint(X,Y)); It; ++It)
        {
            if (Along>=0. && Along-It.Value().Along<UE_DOUBLE_PI*Radius*.5) continue;
            if (FVector2D::DistSquared(XYPoint,It.Value().XY)<Radius*Radius) return true;
        }
        return false;
    };
    const int32 Count = FMath::Clamp(FMath::CeilToInt(Lane.Length/1.2),2,16000);
    FVector2D Last(0.,0.);
    double Distance = 0., LastBank = 0.;
    for (int32 I=0; I<=Count; ++I)
    {
        const auto P = SampleRoad(Path,true,Lane.Ends.Entry+Lane.Length*I/Count,0.);
        const double D = Lane.Offset(P.DistanceM,P.HalfWidth);
        const auto World = Edge(P,Lane.Side*D);
        const FVector2D XYPoint(World.X,World.Y);
        const double Flat = FMath::Clamp((D-P.HalfWidth)*.25,0.,1.);
        const double Bank = FMath::RadiansToDegrees(std::atan(std::tan(P.BankRad)*(1.-Flat)));
        if (I)
        {
            const auto Gap = XYPoint-Last;
            const double Step = Gap.Size();
            if (Gap.X*std::cos(P.YawRad)+Gap.Y*std::sin(P.YawRad)<=0.) return Blocked;
            if (std::abs(Bank-LastBank)>.9*Step+.001)
                return TEXT("Move pit entry and exit to flatter sections.");
            Distance += Step;
        }
        if (P.Curvature*Lane.Side*(D+5.)>=.99 || Near(XYPoint,8.,Distance) ||
            WorkshopWater::Occupied(Design.Basins,XYPoint,6.)) return Blocked;
        Cells.Add(FIntPoint(Tile(World.X),Tile(World.Y)),FCentre{XYPoint,Distance});
        Last = XYPoint;
        LastBank = Bank;
    }
    for (const auto& P : Path)
    {
        const double D = Lane.FromEntry(P.DistanceM), R = P.HalfWidth+4.;
        if (D>Lane.Length+2.*R && Lane.Lap-D>2.*R && Near({P.X,P.Y},R,-1.)) return Blocked;
    }
    return nullptr;
}

// Validate a portable speedway copy on its fitted road. Editing may pass
// through a temporary bad shape, but it must not be saved as a new layout.
const TCHAR* ValidateSpeedway(const FTrackDesign& Design)
{
    TArray<FRacePoint> Path;
    const double Lap=MakeRoad(Design,Path,nullptr);
    if (Design.StartDistance.IsSet() && *Design.StartDistance>=Lap)
        return TEXT("Move the timing line inside the lap.");
    if (Design.Pit.IsSet())
    {
        FWorkshopPit Lane;
        Lane.Fit(*Design.Pit,Design.PitSide,Lap);
        if (const auto* Problem=PitConflict(Path,Design,Lane)) return Problem;
    }
    // Core/RoadProfile.cs caps each edge taper at 1:6 and roll at 0.9°/m.
    const bool bTapered=Design.Points.ContainsByPredicate([](const FTrackKnot& K){return K.Width>0.;});
    for (int32 I=1; I<Path.Num(); ++I)
    {
        const auto& A=Path[I-1];
        const auto& B=Path[I];
        const double Span=B.DistanceM-A.DistanceM;
        if (std::abs(FMath::RadiansToDegrees(B.BankRad-A.BankRad))>.9*Span+.001)
            return TEXT("Allow more distance for the banking change.");
        if (2.*std::abs(B.HalfWidth-A.HalfWidth)>Span/3.+.001)
            return TEXT("Allow more distance for the width change.");
        if (bTapered && std::abs(B.Curvature)*(B.HalfWidth+.1)>=1.)
            return TEXT("The selected width leaves too little clearance.");
    }
    if (!bTapered) return nullptr;

    // Check non-adjacent widths only, including across the lap seam.
    double Cell=Design.Width;
    for (const auto& K:Design.Points) Cell=FMath::Max(Cell,K.Width);
    TMultiMap<FIntPoint,int32> Nearby;
    for (int32 I=0; I<Path.Num(); ++I)
    {
        const auto& A=Path[I];
        const int32 X=FMath::FloorToInt(A.X/Cell), Y=FMath::FloorToInt(A.Y/Cell);
        for (int32 U=X-1; U<=X+1; ++U)
        for (int32 V=Y-1; V<=Y+1; ++V)
        for (auto It=Nearby.CreateConstKeyIterator(FIntPoint(U,V)); It; ++It)
        {
            const auto& B=Path[It.Value()];
            double Along=A.DistanceM-B.DistanceM;
            if (Design.bClosed) Along=FMath::Min(Along,Lap-Along);
            const double Width=A.HalfWidth+B.HalfWidth;
            if (Along<=UE_DOUBLE_PI*.5*Width ||
                FVector2D::DistSquared({A.X,A.Y},{B.X,B.Y})>=Width*Width) continue;
            const double Gap=std::abs((A.Z-Design.TerrainBase(A.X,A.Y))-(B.Z-Design.TerrainBase(B.X,B.Y))) -
                (A.HalfWidth+3.)*std::abs(std::tan(A.BankRad))-(B.HalfWidth+3.)*std::abs(std::tan(B.BankRad));
            if (Gap<6. || std::abs(std::cos(A.YawRad-B.YawRad))>.94)
                return TEXT("Move the widened road clear of the return leg.");
        }
        Nearby.Add(FIntPoint(X,Y),I);
    }
    return nullptr;
}

struct FEquipment
{
    FWorkshopPit Pit;
    double Start = 0., Bridge = 0.;
    bool bGrid = false, bBridge = false;
    TArray<FMarker> Boards;
};

// Core/TrackEquipment.cs. Measure from fitted turn-in, not from the knot or
// the apex. A shallow kink is legal, but S-bends accumulate heading change.
FEquipment Plan(const TArray<FRacePoint>& Path, const TArray<FRun>& Spans, int32 Pinned, TOptional<double> Start = {}, int32 PitSide=1)
{
    FEquipment E;
    if (Spans.Num()<3 || Path.Num()<3 || Path.Last().DistanceM<=100.) return E;
    const double Length = Path.Last().DistanceM;
    const auto At = [&](double D){ return SampleRoad(Path,true,D,0.); };
    TArray<FRun> Runs;
    int32 Choice = 0;
    for (int32 I=0; I<Spans.Num(); ++I)
    {
        if (!Spans[(I+Spans.Num()-1)%Spans.Num()].Turn) continue;
        auto Run = Spans[I];
        Run.bPinned = I==Pinned;
        while (!Run.Turn)
        {
            const auto& Next = Spans[(Run.End+1)%Spans.Num()];
            Run.Length += Next.Length;
            Run.End = Next.End;
            Run.Turn = Next.Turn;
            Run.Radius = Next.Radius;
            Run.bPinned |= Run.End==Pinned;
        }
        if (Runs.IsEmpty() || Run.bPinned || (!Runs[Choice].bPinned && Run.Length>Runs[Choice].Length))
            Choice = Runs.Num();
        Runs.Add(Run);
    }
    if (Runs.IsEmpty() || Runs[Choice].Length<6.) return E;
    const auto& GridRun = Runs[Choice];
    // Geometry.Build measures the stripe from point one, never the pit entry.
    if (Start.IsSet() && !(*Start>=0. && *Start<Length)) return E;
    E.Start = Start.IsSet() ? *Start : At(GridRun.Start+.6*GridRun.Length).DistanceM;
    // A generated pit lane in Geometry.BuildPit spans 90 percent of the straight.
    if (GridRun.Length>=72.)
        E.Pit.Fit({At(GridRun.Start+.05*GridRun.Length).DistanceM,At(GridRun.Start+.95*GridRun.Length).DistanceM},
                  PitSide,Length,GridRun.Length);
    const double Offset = GridRun.Length>=72. ? FMath::Min(24.,.08*.9*GridRun.Length) : 0.;
    const auto Bridge = At(E.Start+Offset);
    E.Bridge = Bridge.DistanceM;
    E.bGrid = true;
    // A close return leg may occupy the verge. Never put bridge feet
    // through that ribbon, including across long, sparsely sampled straights.
    E.bBridge = std::abs(std::tan(Bridge.BankRad))*(Bridge.HalfWidth+3.)<.85;
    for (double Side : {-1.,1.})
    {
        const auto Foot = Edge(Bridge,Side*(Bridge.HalfWidth+3.));
        for (int32 I=1; I<Path.Num() && E.bBridge; ++I)
        {
            const auto& A = Path[I-1];
            const auto& B = Path[I];
            double T;
            const double Gap = Closest(A,B,Foot.X,Foot.Y,T);
            const double Required = FMath::Lerp(A.HalfWidth,B.HalfWidth,T)+1.5;
            if (Gap<Required*Required) E.bBridge=false;
        }
    }
    if (Length<150.) return E;

    const auto Visible = [&](const FRacePoint& P, double Entry, int32 Metres)
    {
        double Heading = 0., Last = At(Entry).YawRad;
        for (int32 D=5; D<=Metres+30; D+=5)
        {
            const double Yaw = At(Entry-D).YawRad;
            Heading += 2.*std::abs(std::sin(.5*(Yaw-Last)));
            if (Heading>.41) return false;
            Last = Yaw;
        }
        const auto Eye = At(P.DistanceM-32.);
        for (int32 D=4; D<32; D+=4)
            if (At(Eye.DistanceM+D).Z>FMath::Lerp(Eye.Z+.91,P.Z+.9,D/32.)-.15) return false;
        return true;
    };
    for (const auto& Run : Runs)
    {
        const double Entry = Run.Start+Run.Length;
        if (std::abs(Run.Turn)<.35 || std::abs(At(Entry).BankRad)>FMath::DegreesToRadians(.5)) continue;
        const bool bPit = &Run==&GridRun && Run.Length>=72.;
        for (int32 Metres : {300,200,100,50})
        {
            if (Metres+32>=Length || (Run.Radius>170. && std::abs(Run.Turn)<.8 && Metres>100)) continue;
            const auto P = At(Entry-Metres);
            auto Near = [](const FRacePoint& A,const FRacePoint& B,double R)
            {
                return (A.X-B.X)*(A.X-B.X)+(A.Y-B.Y)*(A.Y-B.Y)<R*R;
            };
            if (std::abs(P.Grade)>.25 || (E.bBridge && Near(P,Bridge,10.)) || !Visible(P,Entry,Metres)) continue;
            for (int32 Side : {-1,1})
            {
                const int32 Facing = bPit ? -PitSide : (Run.Turn>0. ? Side : -Side);
                auto B = SampleRoad(Path,true,P.DistanceM,Facing*(P.HalfWidth+4.25));
                if (!Path.ContainsByPredicate([&](const FRacePoint& Q){return Near(B,Q,Q.HalfWidth+3.9);}))
                {
                    if (!E.Boards.ContainsByPredicate([&](const FMarker& Q){return Near(B,Q.Road,22.);}))
                        E.Boards.Add({B,Metres,Facing});
                    break;
                }
                if (bPit) break;
            }
            // Keep a pathological imported draft bounded during live edits.
            if (E.Boards.Num()>=96) return E;
        }
    }
    return E;
}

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

bool ManualWall(ETrackBarrier Kind)
{
    return Kind==ETrackBarrier::Belted || Kind==ETrackBarrier::Modular;
}

// ClearanceMap.WallGap, measured from the local road edge. Wide traps
// already provide their own two metre stand-off beyond the gravel.
double WallGap(double Strength,bool bStreet)
{
    return Strength>4./21. ? 6.5+21.*Strength : bStreet ? 6. : 8.;
}

// v0.7 ProtectionPlan.Remaining projects braking work onto the barrier normal.
// Compare a missed turn with a countersteer slide on the wet escape surface.
ETrackBarrier BendProtection(double Strength,double Bend,double Curvature,double Approach,double Braking,
    double In,double Out,const FRacePoint& P,int32 Side,bool bAirport,ETrackBarrier Choice)
{
    if (Choice!=ETrackBarrier::Auto) return ManualWall(Choice) ? Choice : ETrackBarrier::Open;
    if (Strength<=4./21.) return ETrackBarrier::Open;
    const double Paved=4.5+3.*Strength, Gravel=18.*Strength, Escape=Paved+Gravel+2.;
    const double Work=Paved*4.6+Gravel*5.4+2.*2.9;
    auto Remaining=[&](double Speed,double Angle)
    {
        const double A=FMath::Min(Angle,1.48), S=std::sin(A);
        const double Slope=P.Grade*std::cos(A)-std::tan(P.BankRad)*Side*S;
        const double Normal=Speed*S;
        return std::sqrt(FMath::Max(0.,Normal*Normal-2.*S*FMath::Max(0.,Work+9.81*Escape*Slope)));
    };
    const bool bSecond=In*Side<-.01 && Out*Side>.01;
    const double Residual=FMath::Max(Remaining(Approach-Braking*(bSecond ? .54 : .18),Bend*.8+.12),
                                     Remaining(Approach-Braking*.68,Curvature*.34+.12));
    if (bAirport) return Residual>16. ? ETrackBarrier::Belted : ETrackBarrier::Open;
    return Residual>30. ? ETrackBarrier::Modular : ETrackBarrier::Belted;
}

// Scenery/ProtectionPlan and ClearanceMap. Each side stores the available
// fraction of an 18 m bed. A missed left turn runs out to the right.
// A negative value denotes just the 3 m paved portal shoulder.
TArray<FVector2D> GravelBeds(const FTrackDesign& D,const TArray<FRacePoint>& Path,
    const TArray<int32>& Sections,const TArray<FHandle>& Handles,const FWorkshopPit& Pit,
    TSet<int32>& RunoffSections,TArray<ETrackBarrier>& Shields,TArray<int8>& Decks)
{
    RunoffSections.Reset();
    Decks.Reset();
    Shields.Init(ETrackBarrier::Open,2*Path.Num());
    TArray<FVector2D> Beds;
    Beds.Init({0.,0.},Path.Num());
    if (Path.Num()<3 || Sections.Num()!=Path.Num()) return Beds;
    int32 Corners=0;
    double Sign=0.;
    for (int32 I=0; I<Handles.Num(); ++I)
    {
        if (!Handles[I].Turn) continue;
        const double Bank=D.Points[I].Banking;
        if (std::abs(Bank)<9. || Sign*Bank<0.) { Corners=0; break; }
        Sign=Bank;
        ++Corners;
    }
    const bool bStreet=D.Venue==2;
    const bool bNoBeds=bStreet || (D.bClosed && Corners>=3);
    const bool bRaised=D.Points.ContainsByPredicate([](const auto& K){ return K.Elevation!=0.; });
    const bool bCheckWalls=!bNoBeds || D.Points.ContainsByPredicate([](const auto& K)
        { return ManualWall(K.LeftBarrier) || ManualWall(K.RightBarrier); });
    if (!bCheckWalls && !bRaised) return Beds;

    const int32 Count=Path.Num()-(D.bClosed ? 1 : 0);
    const double Lap=Path.Last().DistanceM, Reach=FMath::Min(34.,Lap*.16);
    const auto Limits=EdgeLimits(Path,D.bClosed);
    auto Tile=[](double A){ return int32(FMath::FloorToInt(A/32.)); };
    struct FProbe { FVector2D P; double Radius; int32 Index; };
    TMultiMap<FIntPoint,FProbe> Cells;
    double MaxRadius=6.;
    for (int32 I=0; I<Count; ++I)
    {
        const auto& P=Path[I];
        MaxRadius=FMath::Max(MaxRadius,P.HalfWidth+2.);
        Cells.Add({Tile(P.X),Tile(P.Y)},FProbe{{P.X,P.Y},P.HalfWidth+2.,I});
        const double Lane=Pit.Offset(P.DistanceM,P.HalfWidth);
        if (Lane>0.)
        {
            const auto Q=Edge(P,Pit.Side*Lane);
            Cells.Add({Tile(Q.X),Tile(Q.Y)},FProbe{{Q.X,Q.Y},6.,INDEX_NONE});
        }
    }
    // A portal is measured along the lower approach, never across the map.
    TArray<double> Portal;
    TArray<uint8> Bridge;
    Portal.Init(1.e20,Count);
    Bridge.Init(0,Count);
    if (bRaised)
    for (int32 I=0; I<Count; ++I)
    {
        const auto& P=Path[I];
        const double Range=MaxRadius+FMath::Max(1.,P.HalfWidth);
        for (int32 Y=Tile(P.Y-Range); Y<=Tile(P.Y+Range); ++Y)
        for (int32 X=Tile(P.X-Range); X<=Tile(P.X+Range); ++X)
        for (auto It=Cells.CreateConstKeyIterator(FIntPoint(X,Y)); It; ++It)
        {
            const int32 J=It.Value().Index;
            if (J==INDEX_NONE || Path[J].Z<P.Z+6.) continue;
            const auto& Q=Path[J];
            if (std::abs(std::cos(Q.YawRad-P.YawRad))>.94) continue;
            const double D2=FVector2D::DistSquared({P.X,P.Y},{Q.X,Q.Y});
            const double Width=Q.HalfWidth+3.;
            if (D2<FMath::Square(P.HalfWidth+Q.HalfWidth) &&
                Q.Z-P.Z-Width*std::abs(std::tan(Q.BankRad))-(P.HalfWidth+3.)*std::abs(std::tan(P.BankRad))>=6.)
            {
                if (Decks.IsEmpty()) Decks.Init(0,Path.Num());
                Decks[I]=-1;
                Decks[J]=1;
            }
            if (D2>Width*Width) continue;
            Portal[I]=0.;
            Bridge[J]=1;
        }
    }
    // Match Geometry's 15 m extension past each deck footprint. A duplicated
    // finish vertex may sit in either approach to the same crossing.
    if (!Decks.IsEmpty())
    {
        const auto Footprint=Decks;
        for (int32 I=0; I<Count; ++I)
        {
            if (!Footprint[I]) continue;
            for (int32 Dir : {-1,1})
            for (int32 Step=1; Step<Count; ++Step)
            {
                int32 J=I+Dir*Step;
                if (!D.bClosed && (J<0 || J>=Count)) break;
                J=(J+Count)%Count;
                if (Footprint[J]) break;
                const double Delta=std::abs(Path[J].DistanceM-Path[I].DistanceM);
                if ((D.bClosed ? FMath::Min(Delta,Lap-Delta) : Delta)>15.) break;
                Decks[J]=Footprint[I];
            }
        }
        if (D.bClosed) Decks.Last()=Decks[0];
    }
    if (!bCheckWalls) return Beds;
    if (bRaised)
    for (int32 Dir : {-1,1})
    {
        for (int32 K=1; K<Count*(D.bClosed ? 2 : 1); ++K)
        {
            const int32 J=Dir>0 ? K%Count : Count-1-K%Count;
            const int32 I=(J-Dir+Count)%Count;
            double Span=Dir*(Path[J].DistanceM-Path[I].DistanceM);
            if (Span<0.) Span+=Lap;
            if (!Bridge[J]) Portal[J]=FMath::Min(Portal[J],Portal[I]+Span);
        }
    }
    auto Heading=[&](double Station){ return SampleRoad(Path,D.bClosed,Station,0.).YawRad; };
    for (int32 I=0; I<Count; ++I)
    {
        if (Bridge[I] || (!Decks.IsEmpty() && Decks[I]>0)) continue;
        const auto& P=Path[I];
        const double At=P.DistanceM, Before=Heading(At-Reach), After=Heading(At+Reach);
        const double Turn=std::remainder(Before-After,UE_DOUBLE_TWO_PI);
        const double In=std::remainder(Before-P.YawRad,UE_DOUBLE_TWO_PI);
        const double Out=std::remainder(P.YawRad-After,UE_DOUBLE_TWO_PI);
        const double Curvature=FMath::Max(std::abs(Turn),FMath::Max(std::abs(In),std::abs(Out)));
        const auto& Knot=D.Points[Sections[I]];
        if ((bNoBeds || (Curvature<.0005 && Portal[I]>105.)) &&
            !ManualWall(Knot.LeftBarrier) && !ManualWall(Knot.RightBarrier)) continue;
        double Run=0.;
        for (double Back=40.; Back<=FMath::Min(640.,Lap*.49); Back+=40.)
        {
            if ((!D.bClosed && At-Reach-Back<0.) || std::cos(Before-Heading(At-Reach-Back))<.98) break;
            Run=Back;
        }
        const double Approach=FMath::Min(88.,std::sqrt(900.+11.*Run));
        const double Braking=FMath::Max(0.,Approach-std::sqrt(28.*Reach/FMath::Max(.01,Curvature)));
        const double Crest=FMath::Max(0.,Path[FMath::Max(0,I-8)].Grade-Path[FMath::Min(Count-1,I+8)].Grade);
        const double Demand=FMath::Clamp(.68+Braking/67.+Crest-P.Grade,1.,1.35);
        const bool bPortal=Portal[I]<=42.+.65*Approach;
        const double From=Pit.FromEntry(At);
        const bool bPit=Pit.Length>0. && (From<=Pit.Length+20. || Lap-From<=20.);
        for (int32 Side : {-1,1})
        {
            if (bPit && Pit.Side==Side) continue;
            const double Bend=FMath::Max(0.,FMath::Max(Side*Turn,FMath::Max(Side*In,Side*Out)));
            const auto Choice=Side<0 ? Knot.LeftBarrier : Knot.RightBarrier;
            const bool bManual=ManualWall(Choice);
            if (bNoBeds && (!bManual || bPortal)) continue;
            double Wanted=bNoBeds ? 0. : FMath::Min(1.,Bend*1.12*Demand);
            if (bPortal)
            {
                (Side<0 ? Beds[I].X : Beds[I].Y)=-1.;
                const auto Mode=D.Points[Sections[I]].Runoff;
                const double Room=FMath::Clamp((Portal[I]-9.)/55.,0.,1.);
                if (Room>.002) RunoffSections.Add(Sections[I]);
                Wanted=Room*(Mode==ETrackRunoff::Paved ? 0. : Mode==ETrackRunoff::Gravel ? .55 :
                    FMath::Max(Wanted,Bend>0. ? .24 : Approach>55. ? .13 : 0.));
            }
            if (Wanted<=.001 && (!bManual || bPortal)) continue;
            const double Half=P.HalfWidth;
            const double Extent=FMath::Max(7.5+21.*Wanted,bManual ? WallGap(0.,bStreet)+1. : 0.);
            double Far=FMath::Min(Half+Extent,(Side<0 ? Limits[I].L : Limits[I].R)-1.);
            const FVector2D N(-Side*std::sin(P.YawRad),Side*std::cos(P.YawRad)), Origin(P.X,P.Y);
            const auto End=Origin+N*(2.*Far);
            // Bound the offset by the bisector and the nearest edge of a
            // neighbouring road, avoiding a trap across a tight return leg.
            for (int32 Y=Tile(FMath::Min(P.Y,End.Y)-MaxRadius); Y<=Tile(FMath::Max(P.Y,End.Y)+MaxRadius); ++Y)
            for (int32 X=Tile(FMath::Min(P.X,End.X)-MaxRadius); X<=Tile(FMath::Max(P.X,End.X)+MaxRadius); ++X)
            for (auto It=Cells.CreateConstKeyIterator(FIntPoint(X,Y)); It; ++It)
            {
                const auto& Q=It.Value();
                if (bPortal && Q.Index>=0 && Bridge[Q.Index]) continue;
                const auto Delta=Q.P-Origin;
                const double Along=FVector2D::DotProduct(Delta,N);
                if (Along<=Half || Along>2.*Far+1.) continue;
                const double Across=Delta.X*N.Y-Delta.Y*N.X;
                Far=FMath::Min(Far,Delta.SizeSquared()/(2.*Along)-.75);
                const double Disc=Q.Radius*Q.Radius-Across*Across;
                if (Disc>0.) Far=FMath::Min(Far,Along-std::sqrt(Disc));
            }
            // Keep the entire bed and its lip clear of authored banks.
            for (double M=Half+4.; M<Far && !D.Basins.IsEmpty(); M+=2.)
                if (WorkshopWater::Occupied(D.Basins,Origin+N*M,3.)) { Far=M; break; }
            const double Strength=FMath::Min(Wanted,(Far-Half-7.5)/21.);
            if (Strength>.001) (Side<0 ? Beds[I].X : Beds[I].Y)=Strength;
            // The lower bridge approach still needs deck-aware collision.
            if (bPortal) continue;
            const auto Kind=BendProtection(Strength,Bend,Curvature,Approach,Braking,In,Out,P,Side,D.Venue==1,Choice);
            if (Kind==ETrackBarrier::Open) continue;
            const double Offset=Half+WallGap(Strength,bStreet);
            if (Far+.01<Offset+1.) continue;
            // ClearanceMap.Fits uses a 2 by 6 m envelope for an ordinary
            // verge and 2 by 3.5 m on city streets or beyond a gravel bed.
            const auto Face=Origin+N*Offset;
            const double Depth=bStreet || Strength>4./21. ? 1.75 : 3.;
            const double ReachM=MaxRadius+Depth+.35;
            bool bClear=true;
            for (int32 Y=Tile(Face.Y-ReachM); bClear && Y<=Tile(Face.Y+ReachM); ++Y)
            for (int32 X=Tile(Face.X-ReachM); bClear && X<=Tile(Face.X+ReachM); ++X)
            for (auto It=Cells.CreateConstKeyIterator(FIntPoint(X,Y)); It; ++It)
            {
                const auto& Q=It.Value();
                const auto V=Q.P-Face;
                const double U=FMath::Max(0.,std::abs(V.X*N.Y-V.Y*N.X)-1.);
                const double W=FMath::Max(0.,std::abs(FVector2D::DotProduct(V,N))-Depth);
                if (U*U+W*W<Q.Radius*Q.Radius) { bClear=false; break; }
            }
            if (bClear) Shields[2*I+int32(Side>0)]=Kind;
        }
    }
    if (D.bClosed)
    {
        Beds.Last()=Beds[0];
        Shields[Count*2]=Shields[0];
        Shields[Count*2+1]=Shields[1];
    }
    return Beds;
}

double BedEnd(double Strength) { return Strength>0. ? 4.5+21.*Strength : Runoff; }

struct FSheet
{
    TArray<FVector> P, N;
    TArray<FVector2D> UV;
    TArray<int32> Indices;
    TArray<FColor> Colors;
    TArray<FVector2D> SectionUV, RepairUV;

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
            Mesh->UpdateMeshSection(Section,P,N,UV,SectionUV,RepairUV,{},Colors,{});
        else Mesh->CreateMeshSection(Section,P,Indices,N,UV,SectionUV,RepairUV,{},Colors,{},false);
        Mesh->SetMeshSectionVisible(Section,true);
    }
};

// Keep the gantry separate from fixed furniture for camera clearance. Positions stay in
// workshop metres and never enter the contact triangles of the road.
struct FFurniture
{
    FSheet Mesh;
    FVector Base, F, R;
    const FVector Z{0.,0.,1.};

    void Place(const FRacePoint& P)
    {
        Base = {P.X,P.Y,P.Z};
        F = {std::cos(P.YawRad),std::sin(P.YawRad),0.};
        R = {-F.Y,F.X,0.};
    }

    void Face(FVector C, FVector U, FVector V, uint32 RGB)
    {
        const FColor Ink = FLinearColor::FromSRGBColor(FColor(uint8(RGB>>16),uint8(RGB>>8),uint8(RGB))).ToFColor(false);
        Mesh.Quad(C-U-V,C+U-V,C-U+V,C+U+V,0.,1.,0.,1.);
        Mesh.Colors.Append({Ink,Ink,Ink,Ink});
    }

    void Box(double X, double Y, double Depth, double Width, double Low, double High, uint32 RGB)
    {
        const FVector C = Base+F*X+R*Y+Z*(.5*(High+Low));
        const FVector D=F*(.5*Depth), W=R*(.5*Width), H=Z*(.5*(High-Low));
        Face(C-D,W,H,RGB); Face(C+D,-W,H,RGB);
        Face(C-W,-D,H,RGB); Face(C+W,D,H,RGB);
        Face(C-H,-W,D,RGB); Face(C+H,W,D,RGB);
    }

    void Board(const FMarker& Marker)
    {
        Place(Marker.Road);
        for (double Side : {-1.,1.}) Box(0.,Side*.88,.13,.12,-.45,.76,0xe6e5d9);
        Box(0.,0.,.17,2.72,.64,2.10,0x1e272e);
        // Printed on both sides, with the far face readable in reverse view.
        const int32 Count = Marker.Metres==50 ? 2 : 3;
        for (double Side : {-1.,1.})
        {
            const FVector Across=R*Side;
            const FVector C=Base-F*(Side*.088)+Z*1.37;
            Face(C,Across*1.33,Z*.67,0xfffdf1);
            Face(C-F*(Side*.006)-Z*.601,Across*1.33,Z*.055,0xea281b);
            int32 Number=Marker.Metres;
            for (int32 I=0; I<Count; ++I, Number/=10)
            {
                const FVector Centre=C-F*(Side*.009)+Z*.052+Across*((.5*(Count-1)-I)*.82);
                // Straight-stroke stencils for 0, 1, 2, 3 and 5.
                const int32 Mask[]={63,6,91,79,0,109};
                const int32 Segments=Mask[Number%10];
                for (int32 K=0; K<7; ++K)
                {
                    if (!(Segments&(1<<K))) continue;
                    const bool H=K==0 || K==3 || K==6;
                    const double X=H ? 0. : K<3 ? .238 : -.238;
                    const double Y=K==0 ? .426 : K==3 ? -.426 : K==6 ? 0. : K==1 || K==5 ? .213 : -.213;
                    Face(Centre+Across*X+Z*Y,Across*(H ? .231 : .069),Z*(H ? .069 : .211),0x111921);
                }
            }
        }
    }

    void Bridge(const FRacePoint& P)
    {
        Place(P);
        const double Span=P.HalfWidth+3.;
        Box(0.,0.,1.3,2.*Span+1.,5.7,7.1,0x29343b);
        Box(0.,0.,1.5,2.*Span+1.,7.1,7.3,0xd3dbda);
        for (double Sign : {-1.,1.})
        {
            const double Low=-.65-std::tan(P.BankRad)*Sign*Span;
            Box(0.,Sign*Span,1.25,1.1,Low,5.7,0x5e7274);
            Box(0.,Sign*Span,1.65,1.5,Low,Low+1.9,0x244444);
            Box(0.,Sign*Span,1.69,1.54,Low+1.9,Low+2.,0xd3dbda);
            for (double Front : {-1.,1.})
                Face(Base+F*(Front*.66)+R*(Sign*(Span+2.35)*.5)+Z*6.4,
                     R*(-Front*(Span-2.35)*.43),Z*.19,0x218b83);
        }
        // Unlit dual rows. A test drive has no marshal or live start clock.
        for (int32 I=-2; I<=2; ++I)
        {
            Box(-.7,I*.91,.35,.83,5.37,6.97,0x152124);
            for (double Height : {5.84,6.55})
            {
                Box(-.9,I*.91,.30,.82,Height+.32,Height+.39,0x0b141a);
                const FVector Lens=Base-F*.89+R*(I*.91)+Z*Height;
                for (int32 J=0; J<4; ++J)
                {
                    const double Angle=.25*UE_DOUBLE_PI*J;
                    const FVector Axis=R*std::cos(Angle)+Z*std::sin(Angle);
                    const FVector Cross=Z*std::cos(Angle)-R*std::sin(Angle);
                    Face(Lens,Axis*.277,Cross*.116,Height>6. ? 0x501d20 : 0x123530);
                }
            }
        }
    }
};

// A and B are the exact infield face. Keep the collision and the belt on
// that face and fit the instanced crowns behind it, as in BarrierCaps.cs.
void BendFace(FFurniture& Wall,FRaceSafety& Safety,TArray<FTransform>* Tops,int32 Slot,
              FVector A,FVector B,double Station,ETrackBarrier Kind)
{
    const double Span=std::hypot(B.X-A.X,B.Y-A.Y);
    if (Span<.35 || Span>12. || std::abs(B.Z-A.Z)>.5*Span) return;
    const bool bTyres=Kind==ETrackBarrier::Belted;
    const bool bAccent=int32(Station/8.)%2==0;
    const double Height=bTyres ? 1.12 : 1.24, Depth=bTyres ? .96 : 1.12;
    const FVector Centre=.5*(A+B), Axis=(B-A)/Span, Back(-Axis.Y,Axis.X,0.);
    const FVector Hub=Centre+Back*(.5*Depth);
    Safety.Walls.push_back({2+Slot,Hub.X,Hub.Y,.5*Span,.5*Depth,std::atan2(Axis.Y,Axis.X)});

    // Keep the subtle pack-to-pack variation independent of document edits.
    const uint32 Paint=bTyres ? (bAccent ? 0x2b5554 : 0xe6e1d4) : (bAccent ? 0xc93732 : 0xf0f0dd);
    const uint32 Fade=(uint32(Station*17.)%7)*0x010101;
    const FVector Along=.5*(B-A), Across=Back*(.5*Depth), Up(0.,0.,1.);
    const uint32 Rubber=0x303338-Fade;
    auto Band=[&](double Low,double High,uint32 Ink)
    {
        Wall.Face(Centre+Up*(.5*(High+Low)),-Along,Up*(.5*(High-Low)),Ink);
    };
    Band(-.48,bTyres ? .05 : .11,Rubber);
    Band(bTyres ? .05 : .11,bTyres ? .98 : Height,Paint-Fade);
    if (bTyres) Band(.98,Height,Rubber);
    const FVector Top=Hub+Up*Height;
    Wall.Face(Top,Across,Along,bTyres ? 0x191b1d : Paint-Fade);
    const FVector Lift=Up*(.5*(Height+.48));
    const FVector Mid=Hub+Up*(.5*(Height-.48));
    Wall.Face(Mid+Across,Along,Lift,Rubber);
    Wall.Face(Mid-Along,Across,Lift,Rubber);
    Wall.Face(Mid+Along,-Across,Lift,Rubber);
    const int32 Count=FMath::Max(1,int32(std::round(Span/(bTyres ? .94 : 1.55))));
    const FVector Scale(Span/Count,Depth,1.);
    const auto Rotation=Axis.Rotation();
    auto& Batch=Tops[bTyres ? 0 : bAccent ? 1 : 2];
    for (int32 I=0; I<Count; ++I)
    {
        const auto Point=Top+Along*((2.*I+1.)/Count-1.);
        Batch.Add(FTransform(Rotation,100.*Point,Scale));
    }
}

// Same bank and changing widths as the driving surface. Keep steel out of the
// lower right of way. The slab and three girders per side span it unsupported.
// Close the banked deck at each end. The seat extends 57 cm into the
// span, with short retaining wings back into the approach. No centre pier.
void BridgeSeat(FFurniture& Wall,const AWorkshopTerrain& Site,const FRacePoint& P,double Direction)
{
    const FVector In=Direction*FVector(std::cos(P.YawRad),std::sin(P.YawRad),0.);
    const double Reach=P.HalfWidth+3.24;
    auto At=[&](double X,double Y,double Down)
    {
        return Edge(P,Direction*Y,-Down+X*Direction*P.Grade)+X*In;
    };
    double Foot=P.Z-2.;
    for (double X : {-1.65,.57})
    for (int32 N=-4; N<=4; ++N)
    {
        const auto Point=At(X,Reach*N*.25,1.32);
        Foot=FMath::Min(Foot,FMath::Min(Point.Z,Site.GroundZMetres(Point.X,Point.Y))-1.);
    }
    auto Ink=[](uint32 RGB)
    {
        return FLinearColor::FromSRGBColor(FColor(uint8(RGB>>16),uint8(RGB>>8),uint8(RGB))).ToFColor(false);
    };
    auto Band=[&](FVector A,FVector B,FVector L,FVector R,uint32 Top,uint32 Bottom)
    {
        Wall.Mesh.Quad(A,B,L,R,0.,1.,0.,1.);
        const auto Light=Ink(Top), Shade=Ink(Bottom);
        Wall.Mesh.Colors.Append({Light,Light,Shade,Shade});
    };
    const FVector Z(0.,0.,1.);
    auto Panel=[&](FVector A,FVector B,double Depth,uint32 RGB)
    {
        FVector L=A, R=B;
        L.Z=Depth>0. ? L.Z-Depth : Foot;
        R.Z=Depth>0. ? R.Z-Depth : Foot;
        Band(A,B,L,R,RGB,RGB);
    };
    // Shade the bearing recess and follow the local soil line on the exposed faces.
    // The foundation extends at least one metre below both ground and bearing.
    auto Concrete=[&](FVector A,FVector B,uint32 Paint)
    {
        auto Grade=[&](FVector Q)
        {
            Q.Z=FMath::Clamp(Site.GroundZMetres(Q.X,Q.Y)+.22,Foot+.35,Q.Z-.5);
            return Q;
        };
        const auto L=Grade(A), R=Grade(B);
        const auto U=FMath::Lerp(A,L,.36), V=FMath::Lerp(B,R,.36);
        const auto C=FMath::Lerp(U,L,.83), D=FMath::Lerp(V,R,.83);
        Band(A,B,U,V,0x444c4c,Paint);
        Band(U,V,C,D,Paint,0x777a72);
        Band(C,D,L,R,0x777a72,0x555b4b);
        Panel(L,R,0.,0x42483d);
    };
    Panel(At(0.,-Reach,.035),At(0.,Reach,.035),.525,0x737978);
    for (double Side : {-1.,1.})
    {
        const double Y=Side*Reach;
        auto Rim=[&](double Depth,double Drop,uint32 Tint)
        {
            FVector A=At(.57,Y,Depth), B=At(-1.65,Y,Depth);
            if (Side<0.) Swap(A,B);
            if (Drop>0.) Panel(A,B,Drop,Tint);
            else Concrete(A,B,Tint);
        };
        Rim(.56,.67,0x919186);
        Rim(1.23,.09,0x363f40);
        Rim(1.32,0.,0x828781);

        // Capped bearing ends (CircuitWorld) and folded galvanised downpipes.
        const FVector Out=FVector(-In.Y,In.X,0.)*Side;
        const FVector F=In*Side;
        const FVector Drain=At(-.55,Y,.62);
        Wall.Face(At(.18,Y,.82)+Out*.015,F*.28,Z*.215,0xd3a13f);
        const FVector A=Drain+Out*.12;
        const double H=Drain.Z-Foot;
        const FVector M=A-Z*(.5*H);
        Wall.Face(M+Out*.085,F*.055,Z*(.5*H),0x6a7475);
        for (double K : {-1.,1.})
        {
            Wall.Face(M+F*(K*.09)-Out*.035,Out*(-K*.085),Z*(.5*H),0x424d52);
            Wall.Face(M+F*(K*.0725)+Out*.0675,F*.0175-Out*(K*.0175),Z*(.5*H),
                      K>0. ? 0x87938c : 0x536064);
        }
        for (double Down=.18; Down<H && Down<32.; Down+=3.)
            Wall.Face(A+Out*.092-Z*Down,F*.107,Z*.052,0x333e40);
    }
    Panel(At(.57,-Reach,.56),At(.57,Reach,.56),.67,0x95978b);
    Panel(At(.57,-Reach,1.23),At(.57,Reach,1.23),.09,0x303a3e);
    for (int32 I=0; I<8; ++I)
    {
        const double Y=-Reach+Reach*.25*I;
        Panel(At(.57,Y,1.32),At(.57,Y+.045,1.32),0.,0x444c48);
        Concrete(At(.57,Y+.045,1.32),At(.57,Y+Reach*.25,1.32),I%2 ? 0x858883 : 0x7d817e);
    }
    const double Depth=FMath::Min(At(.57,-Reach,0.).Z,At(.57,Reach,0.).Z)-Foot;
    for (double Drop=3.72; Drop<Depth-.05 && Drop<32.; Drop+=2.4)
        Panel(At(.578,-Reach,Drop),At(.578,Reach,Drop),.042,0x515952);
}

void BridgeSpan(FFurniture& Wall,FRaceSafety& Safety,int32 I,double Side,
                const FRacePoint& A,const FRacePoint& B,bool bSuzuka)
{
    auto Point=[&](const FRacePoint& P,double D,double H,double Fraction=1.)
    {
        return Edge(P,Side*((P.HalfWidth+3.)*Fraction+D),H);
    };
    auto Strip=[&](FVector L,FVector R,FVector L1,FVector R1,uint32 Paint)
    {
        if (Side<0.) { Swap(L,R); Swap(L1,R1); }
        const FColor Ink=FLinearColor::FromSRGBColor(FColor(uint8(Paint>>16),uint8(Paint>>8),uint8(Paint))).ToFColor(false);
        Wall.Mesh.Quad(L,R,L1,R1,0.,1.,0.,1.);
        Wall.Mesh.Colors.Append({Ink,Ink,Ink,Ink});
    };
    auto Fold=[&](double D,double H,double End,double To,uint32 Paint,double Fraction=1.)
    {
        Strip(Point(A,D,H,Fraction),Point(A,End,To,Fraction),
              Point(B,D,H,Fraction),Point(B,End,To,Fraction),Paint);
    };
    // Fascia, soffit and I-beams. The deck leaves the central opening clear.
    Fold(0.,-.035,.24,-.035,0x69757b);
    Fold(.24,-.035,.24,-.32,bSuzuka ? 0xf3efe7 : 0xc3c7c7);
    Fold(.24,-.32,.24,-.56,bSuzuka ? 0xbf312b : 0x678083);
    Strip(Point(A,.24,-.56),Point(A,0.,-.56,0.),Point(B,.24,-.56),Point(B,0.,-.56,0.),0x42494e);
    for (double At : {.20,.54,.88})
    {
        Fold(.08,-.56,.08,-1.07,0x344953,At);
        Fold(-.08,-1.07,-.08,-.56,0x405b63,At);
        Fold(.30,-1.07,.30,-1.16,0x96a6a4,At);
        Fold(.30,-1.16,-.30,-1.16,0x738a8d,At);
        Fold(-.30,-1.16,-.30,-1.07,0x96a6a4,At);
    }

    // Three pressed courses with continuous folded edges. The outer crest of
    // each wave and the contact plane coincide at the 3 m shoulder boundary.
    for (int32 Rail=0; Rail<3; ++Rail)
    {
        const double H=Rail*.38;
        Fold(.06,H-.15,0.,H-.09,0x69777d);
        Fold(0.,H-.09,.05,H,0xc0c8cc);
        Fold(.05,H,0.,H+.09,0x8e9ba1);
        Fold(0.,H+.09,.06,H+.15,0xe0e3e3);
        Fold(.08,H+.15,.08,H-.15,0x818b8e);
    }
    const FVector P=Point(A,0.,0.), Q=Point(B,0.,0.);
    const double Span=std::hypot(Q.X-P.X,Q.Y-P.Y);
    if (Span<.01) return;
    const FVector Along=(Q-P)*(Side/Span), Back(-Along.Y,Along.X,0.);
    const FVector Centre=.5*(P+Q)+Back*.12;
    Safety.Walls.push_back({2+2*I+int32(Side>0.),Centre.X,Centre.Y,.5*Span,.12,std::atan2(Along.Y,Along.X)});
    const FVector Post=Centre+Back*.04+FVector(0.,0.,.42);
    const FVector F=Along*.065, R=Back*.065, U(0.,0.,.48);
    Wall.Face(Post-R,-F,U,0x6f7a7c);
    Wall.Face(Post+R,F,U,0x889193);
    Wall.Face(Post-F,R,U,0x727d7f);
    Wall.Face(Post+F,-R,U,0x929d9e);
    Wall.Face(Post+U,R,F,0xc1c7c9);
}

void DrawEquipment(AWorkshopTerrain& Site, const FEquipment& E, UProceduralMeshComponent* Surface)
{
    FFurniture Decor, Gantry;
    if (E.bGrid)
    {
        const auto Start = Site.Sample(E.Start);
        const auto Bridge = Site.Sample(E.Bridge);
        // Keep the crossbeam clear of tall vehicles and steep banked lanes.
        if (E.bBridge)
            Gantry.Bridge(Bridge);
        auto Paint=[&](double D,double Across,double Depth,double Width,uint32 Colour)
        {
            const auto A=Site.Sample(D-.5*Depth), B=Site.Sample(D+.5*Depth);
            const double L=Across-.5*Width, H=Across+.5*Width;
            Decor.Mesh.Quad(Edge(A,L,.012),Edge(A,H,.012),Edge(B,L,.012),Edge(B,H,.012),L,H,D,D+Depth);
            const auto Ink=FLinearColor::FromSRGBColor(FColor(uint8(Colour>>16),uint8(Colour>>8),uint8(Colour))).ToFColor(false);
            Decor.Mesh.Colors.Append({Ink,Ink,Ink,Ink});
        };
        // Scenery/CircuitWorld.DrawGrid uses three rows and staggered bays.
        const int32 Columns=FMath::Max(6,int32(Start.HalfWidth*2.));
        const double Tile=2.*Start.HalfWidth/Columns;
        for (int32 I=0; I<Columns; ++I)
            for (int32 J=-1; J<=1; ++J)
                Paint(E.Start+J*Tile,(I+.5)*Tile-Start.HalfWidth,Tile,Tile,(I+J)%2 ? 0xfaf8eb : 0x1d2123);
        for (int32 I=0; I<20 && 12.+8.*I<=Site.LengthM()*.4; ++I)
        {
            const double D=E.Start-10.-8.*I;
            const auto P=Site.Sample(D);
            if (P.HalfWidth<3. || std::cos(P.YawRad-Start.YawRad)<.99) break;
            const double X=P.HalfWidth*(I%2 ? -.42 : .42);
            Paint(D,X,.38,3.2,0xfaf8eb);
            for (double Side : {-1.,1.}) Paint(D-1.19,X+1.41*Side,2.,.38,0xfaf8eb);
        }
        for (const auto& B : E.Boards) Decor.Board(B);
    }
    if (Site.PitWall.IsSet())
    {
        const auto& W=Site.PitWall.GetValue();
        const FVector Axis(std::cos(W.YawRad),std::sin(W.YawRad),0.);
        Decor.R={-Axis.Y,Axis.X,0.};
        auto At=[&](double X)
        {
            FVector P=FVector(W.X,W.Y,0.)+Axis*X;
            P.Z=Site.Project(P.X,P.Y).Z;
            return P;
        };
        // One unbroken collision face. Segment the concrete only to follow
        // the road grade, with five contrasting blocks on each 3 m end.
        double A=-W.HalfLength;
        FVector L=At(A);
        auto To=[&](double B,double Height,uint32 Ink)
        {
            const FVector R=At(B);
            Decor.Base=(L+R)*.5;
            Decor.F=(R-L)/(B-A);
            // Keep the continuous collision face at wheel and bumper height.
            // Recess the casting joints and bevel the top so it catches the sun.
            const double Width=W.HalfWidth;
            const double Half=.5*(B-A);
            const auto Up=FVector::UpVector;
            const auto Side=Decor.R;
            const auto Along=Decor.F*Half;
            const auto Cap=Decor.Base+Up*Height;
            constexpr double Bevel=.055;
            Decor.Box(0.,0.,B-A,2.*Width,-.5,Height-Bevel,Ink);
            Decor.Face(Cap,Side*(Width-Bevel),Along,Ink);
            for (double Sign : {-1.,1.})
            {
                const auto Out=Side*Sign;
                Decor.Face(Cap+Out*(Width-.5*Bevel)-Up*(.5*Bevel),Along*Sign,
                           (Up-Out)*(.5*Bevel),Ink);
                const auto Joint=Decor.Base+Out*(Width+.002)+Along-Up*.1;
                Decor.Face(Joint+Up*(Height*.5),Decor.F*(Sign*.012),Up*(Height*.5),0x494c49);
                if (Half<.5) continue; // hazard stripes on the end blocks
                const auto Foot=Decor.Base+Out*(Width+.003);
                Decor.Face(Foot+Up*.105,Along*Sign,Up*.105,0x898983);
                for (double End : {-1.,1.})
                    for (double Z : {.42,1.08})
                    {
                        const auto Socket=Foot+Decor.F*(End*(Half-.19))+Up*Z;
                        Decor.Face(Socket,Decor.F*(Sign*.029),Up*.029,0x676863);
                    }
            }
            L=R;
            A=B;
        };
        auto Cushions=[&](double Start)
        {
            for (int32 I=1; I<=5; ++I) To(Start+.6*I,1.18,I%2 ? 0xf9aa21 : 0x31343a);
        };
        const double Body=W.HalfLength-3.;
        Cushions(-W.HalfLength);
        for (double X=-Body; X<Body; X+=4.) To(FMath::Min(Body,X+4.),1.4,0xecede1);
        Cushions(Body);
    }
    Decor.Mesh.Submit(Surface,7);
    Gantry.Mesh.Submit(Surface,11);
}

// v0.7 ProtectionPlan.PitWalls. Measure the curved pit centreline, including
// both merge ramps. A wrapped or hand-picked lane can be longer than its road.
TOptional<FRaceBarrier> FitPitWall(const TArray<FRacePoint>& Path,const FWorkshopPit& Pit)
{
    if (Pit.Length<=0. || Path.Num()<2) return {};
    const int32 Count=FMath::Clamp(int32(std::ceil(Pit.Length/1.2)),2,16000);
    TArray<FVector2D> Lane;
    Lane.Reserve(Count+1);
    double Length=0.;
    for (int32 I=0; I<=Count; ++I)
    {
        const auto P=SampleRoad(Path,true,Pit.Ends.Entry+Pit.Length*I/Count,0.);
        const auto Point=Edge(P,Pit.Side*Pit.Offset(P.DistanceM,P.HalfWidth));
        const FVector2D Q(Point.X,Point.Y);
        if (I) Length+=(Q-Lane.Last()).Size();
        Lane.Add(Q);
    }
    const int32 Bays=FMath::Min(18,int32(Length*.46/12.));
    if (Bays<1) return {};
    double ToMid=.5*Length;
    int32 Mid=1;
    while (Mid<Count)
    {
        const double Step=(Lane[Mid]-Lane[Mid-1]).Size();
        if (Step>=ToMid) break;
        ToMid-=Step;
        ++Mid;
    }
    const auto F=(Lane[Mid]-Lane[Mid-1]).GetSafeNormal();
    if (F.SizeSquared()<.99) return {};
    const FVector2D N(-F.Y,F.X);
    const auto Centre=Lane[Mid-1]+F*ToMid-N*(6.5*Pit.Side);

    // Invert the v0.7 clearance test once per sample. Shorten in complete
    // 12 m bays until both end cushions and the full wall footprint fit.
    constexpr double Half=.35;
    double Limit=Bays*6.+8.;
    auto Reserve=[&](FVector2D Q,double Radius)
    {
        const auto Delta=Q-Centre;
        const double Out=FMath::Max(0.,std::abs(FVector2D::DotProduct(N,Delta))-Half);
        if (Out>=Radius) return;
        const double Along=std::abs(FVector2D::DotProduct(F,Delta));
        Limit=FMath::Min(Limit,Along-std::sqrt(Radius*Radius-Out*Out));
    };
    for (const auto& Q : Lane) Reserve(Q,6.);
    for (const auto& P : Path) Reserve({P.X,P.Y},P.HalfWidth+2.);
    const int32 Fitted=int32(std::floor((Limit-8.)/6.));
    if (Fitted<1) return {};
    return FRaceBarrier{1,Centre.X,Centre.Y,6.*Fitted+8.,Half,std::atan2(F.Y,F.X)};
}

struct FSeat
{
    double D2 = 1.e30, Height = 0., Margin = 1.e15, Ceiling = 1.e15;
};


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
    Crowns[0]=CreateDefaultSubobject<UInstancedStaticMeshComponent>(TEXT("TyreCrowns"));
    Crowns[1]=CreateDefaultSubobject<UInstancedStaticMeshComponent>(TEXT("RedCrowns"));
    Crowns[2]=CreateDefaultSubobject<UInstancedStaticMeshComponent>(TEXT("WhiteCrowns"));
    for (UInstancedStaticMeshComponent* Group : {Trees.Get(), Rocks.Get(), Crowns[0].Get(), Crowns[1].Get(), Crowns[2].Get()})
    {
        Group->SetMobility(EComponentMobility::Movable);
        Group->SetupAttachment(Surface);
        Group->SetCollisionEnabled(ECollisionEnabled::NoCollision);
        Group->SetCanEverAffectNavigation(false);
        Group->SetCastShadow(true);
        Group->SetCullDistances(0,0);
    }
    for (const auto& Group : Crowns)
    {
        Group->SetCullDistances(0,9000);
        Group->SetCastShadow(false); // The continuous wall already casts a shadow.
    }
}

void AWorkshopTerrain::RestoreGantry()
{
    if (bGantryHidden) Surface->SetMeshSectionVisible(11,true);
    bGantryHidden=false;
}

void AWorkshopTerrain::UpdateGantryView(const FVector& Eye,const FVector& Focus)
{
    if (!Gantry) return;
    const auto& P=Gantry.GetValue();
    const FVector Origin=GetActorLocation()+100.*FVector(P.X,P.Y,P.Z);
    const double Span=P.HalfWidth+3.;
    if (FVector::DistSquared2D(Origin,Eye)>FMath::Square(100.*(Span+2.)+FVector::Dist2D(Eye,Focus)))
    {
        RestoreGantry();
        return;
    }

    // Only the gantry can disappear. Keep the start paint, walls and braking
    // boards in the world. Extra clearance on release prevents edge flicker.
    const FRotator Frame(0.,FMath::RadiansToDegrees(P.YawRad),0.);
    const FVector From=Frame.UnrotateVector(Eye-Origin)*.01;
    const FVector To=Frame.UnrotateVector(Focus-Origin)*.01;
    const double Margin=bGantryHidden ? .68 : .43;
    auto Blocks=[&](FVector Low,FVector High)
    {
        const auto Box=FBox(Low,High).ExpandBy(Margin);
        return Box.IsInside(From) || FMath::LineBoxIntersection(Box,From,To,To-From);
    };
    bool bBlocked=Blocks({-1.,-Span-.5,5.37},{.75,Span+.5,7.3});
    for (double Sign : {-1.,1.})
    {
        const double Across=Span*Sign;
        bBlocked |= Blocks({-.845,Across-.77,-.65-std::tan(P.BankRad)*Across},
                           {.845,Across+.77,5.7});
    }
    if (bBlocked!=bGantryHidden) Surface->SetMeshSectionVisible(11,!bBlocked);
    bGantryHidden=bBlocked;
}

TSharedPtr<TrackLab::WorkshopRoad::FPitAlternative> AWorkshopTerrain::AlternatePit() const
{
    using namespace TrackLab::WorkshopRoad;
    // Fit only when the panel opens. No extra work per frame or nudge.
    TArray<FRun> Runs;
    TArray<int32> Owners;
    auto Other = MakeShared<FPitAlternative>();
    const bool bAuto = Cached.Pit.IsSet();
    const double Lap = MakeRoad(Cached,Other->Path,&Runs,&Owners,bAuto);
    if (Lap<=0. || Lap==LengthM()) return {};
    if (bAuto)
        Other->Automatic = Plan(Other->Path,Runs,Cached.PitSegment,Cached.StartDistance,Cached.PitSide).Pit;
    FitHandles(Other->Handles,Cached.Points.Num(),Other->Path,Owners,Runs,0.);
    return Other;
}

const TCHAR* AWorkshopTerrain::PreviewPit(const TrackLab::FTrackDesign& Draft,TrackLab::FWorkshopPit& Preview,
                                          const TrackLab::WorkshopRoad::FPitAlternative* Other) const
{
    if (Cached.Pit.IsSet()==Draft.Pit.IsSet()) Other=nullptr;
    const auto& Road = Other ? Other->Path : Path;
    const double Lap = Other ? Road.Last().DistanceM : LengthM();
    Preview = Other ? Other->Automatic : AutomaticPit;
    Preview.Side = Draft.PitSide;
    if (Draft.Pit.IsSet()) Preview.Fit(*Draft.Pit,Draft.PitSide,Lap);
    else if (!Preview.Length) Preview.Ends={0.,Lap*.4};
    if (Draft.StartDistance.IsSet() && *Draft.StartDistance>=Lap)
        return TEXT("Move the timing line inside the shorter lap first.");
    return TrackLab::WorkshopRoad::PitConflict(Road,Draft,Preview);
}

bool AWorkshopTerrain::Build(const TrackLab::FTrackDesign& Design)
{
    // Only the equipment and turn numbers move when nudging the stripe.
    const bool bLineChanged = Cached.StartDistance!=Design.StartDistance;
    Cached.StartDistance = Design.StartDistance;
    const bool bSameRoad = !Land.IsEmpty() && Cached==Design;
    if (bSameRoad && !bLineChanged) return bPlayable;
    if (Land.IsEmpty())
    {
        const TCHAR* Names[] = {TEXT("TrackVerge"), TEXT("TrackSurface"), TEXT("WarmWhite"),
                                TEXT("SignalRed"), TEXT("TrackVerge"), TEXT("Concrete"), TEXT("TrackVerge")};
        for (int32 I=0; I<UE_ARRAY_COUNT(Names); ++I)
        {
            const FString Key = FString::Printf(TEXT("/Game/Inspection/Range/%s.%s"),Names[I],Names[I]);
            if (auto* Material = LoadObject<UMaterialInterface>(nullptr,*Key)) Surface->SetMaterial(I,Material);
        }
        if (auto* Material=LoadObject<UMaterialInterface>(nullptr,
            TEXT("/Game/Inspection/Range/WorkshopRoad.WorkshopRoad"),nullptr,LOAD_Quiet|LOAD_NoWarn))
        {
#if WITH_EDITOR
            Material->EnsureIsComplete();
#endif
            Surface->SetMaterial(1,Material);
        }
        Surface->CreateDynamicMaterialInstance(1);
        if (auto* Paint = LoadObject<UMaterialInterface>(nullptr,TEXT("/Game/Inspection/Effects/Tread.Tread"),
                                                       nullptr,LOAD_Quiet|LOAD_NoWarn))
            for (int32 I : {2,3,5,7,8,11}) Surface->SetMaterial(I,Paint);
        // Share the grass texture and world UVs across the outer bank seam.
        Surface->SetMaterial(9,Surface->GetMaterial(0));
        if (auto* Water = LoadObject<UMaterialInterface>(nullptr,
            TEXT("/Game/Inspection/Range/WorkshopWater.WorkshopWater"),nullptr,LOAD_Quiet|LOAD_NoWarn))
        {
#if WITH_EDITOR
            Water->EnsureIsComplete();
#endif
            Surface->CreateDynamicMaterialInstance(8,Water);
        }
        Surface->SetMaterial(12,Surface->GetMaterial(5));
        const TCHAR* Parts[]={TEXT("Tyre"),TEXT("Module"),TEXT("Module")};
        const TCHAR* Coats[]={TEXT("WorkshopRubber"),TEXT("WorkshopModuleRed"),TEXT("WorkshopModuleWhite")};
        for (int32 I=0; I<3; ++I)
        {
            const auto Key=FString::Printf(TEXT("/Game/Inspection/Range/Caps/StaticMeshes/%s.%s"),Parts[I],Parts[I]);
            const auto Paint=FString::Printf(TEXT("/Game/Inspection/Range/%s.%s"),Coats[I],Coats[I]);
            auto* Mesh=LoadObject<UStaticMesh>(nullptr,*Key,nullptr,LOAD_Quiet|LOAD_NoWarn);
            auto* Coat=LoadObject<UMaterialInterface>(nullptr,*Paint,nullptr,LOAD_Quiet|LOAD_NoWarn);
            if (!Mesh || !Coat) continue; // Continuous face and backing stay visible without crowns.
            Crowns[I]->SetStaticMesh(Mesh);
            Crowns[I]->SetMaterial(0,Coat);
        }
        Surface->SetMaterial(10,Surface->GetMaterial(5));
        if (auto* Gravel=LoadObject<UMaterialInterface>(nullptr,
            TEXT("/Game/Inspection/Range/WorkshopGravel.WorkshopGravel"),nullptr,LOAD_Quiet|LOAD_NoWarn))
        {
#if WITH_EDITOR
            Gravel->EnsureIsComplete();
#endif
            Surface->CreateDynamicMaterialInstance(10,Gravel);
        }
        if (auto* KerbMaterial = LoadObject<UMaterialInterface>(nullptr,
            TEXT("/Game/Inspection/Range/WorkshopKerbs.WorkshopKerbs"),nullptr,LOAD_Quiet|LOAD_NoWarn))
        {
#if WITH_EDITOR
            KerbMaterial->EnsureIsComplete();
#endif
            Surface->CreateDynamicMaterialInstance(3,KerbMaterial);
        }
        Trees->SetStaticMesh(LoadObject<UStaticMesh>(nullptr,
            TEXT("/Game/Inspection/Racers/Brands/StaticMeshes/Tree.Tree"),nullptr,LOAD_Quiet|LOAD_NoWarn));
        Rocks->SetStaticMesh(LoadObject<UStaticMesh>(nullptr,
            TEXT("/Game/Inspection/Racers/Brands/StaticMeshes/Rock03.Rock03"),nullptr,LOAD_Quiet|LOAD_NoWarn));
    }
    if (Cached.bSpeedway!=Design.bSpeedway) Cell=0.;
    Cached = Design;
    using namespace TrackLab::WorkshopRoad;
    TArray<FRun> Runs;
    bPlayable = MakeRoad(Design,Path,&Runs,&Sections) > 8.;
    for (const auto& P : Path)
        if (std::abs(P.Curvature)*(P.HalfWidth+.1) >= 1.) bPlayable = false;
    auto Equipment = bPlayable ? Plan(Path,Runs,Cached.PitSegment,Cached.StartDistance,Cached.PitSide) : FEquipment{};
    if (Cached.StartDistance.IsSet() && !Equipment.bGrid) bPlayable=false;
    StartDistanceM = Equipment.Start;
    const bool bRebuild = !bSameRoad || (!bGridPlaced && Equipment.bGrid);
    if (bRebuild)
    {
        AutomaticPit = Equipment.Pit;
        Pit = {};
        PitWarning = Design.bClosed && bPlayable ? PreviewPit(Design,Pit) : nullptr;
        if (PitWarning && !Design.Pit.IsSet() && Design.PitSegment==INDEX_NONE && Pit.Length>0.)
        {
            Pit.Side = -Pit.Side;
            PitWarning = PitConflict(Path,Design,Pit);
        }
        if (PitWarning || !bPlayable) Pit.Length = 0.;
    }
    RefineMerges(Path,Sections,Pit);
    FitHandles(Handles,Design.Points.Num(),Path,Sections,Runs,StartDistanceM);
    if (bRebuild)
    {
        DrivingDeck=0;
        const auto Beds=GravelBeds(Cached,Path,Sections,Handles,Pit,RunoffSections,Shields,Decks);
        PitWall = FitPitWall(Path,Pit);
        BuildHills(Beds);
        BuildRibbon(Beds);
    }
    if (Design.Pit.IsSet() && Pit.Length<=0.) bPlayable=false;
    // Keep poles and signs out of the apron even when a manual pit follows
    // a different bend, or the stripe is moved during an equipment-only edit.
    if (Pit.Length>0.)
    {
        const auto Beam = Sample(Equipment.Bridge);
        const double Away = Pit.Offset(Beam.DistanceM,Beam.HalfWidth);
        if (Away>0. && std::abs(Away-Beam.HalfWidth-3.)<6.) Equipment.bBridge=false;
        Equipment.Boards.RemoveAll([&](const FMarker& Board)
        {
            const auto& P = Board.Road;
            const double D = Pit.Offset(P.DistanceM,P.HalfWidth);
            return Board.Side==Pit.Side && D>0. && std::abs(D-P.HalfWidth-4.25)<7.;
        });
    }
    Gantry.Reset();
    if (Equipment.bGrid && Equipment.bBridge) Gantry=Sample(Equipment.Bridge);
    bGantryHidden=false;
    DrawEquipment(*this,Equipment,Surface);
    bGridPlaced = Equipment.bGrid;
    BrakeBoards = MoveTemp(Equipment.Boards);
    return bPlayable;
}

void AWorkshopTerrain::BuildHills(const TArray<FVector2D>& Beds)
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
    const auto Water = WorkshopWater::Fit(Cached.Basins,Path,Low,High);
    if (!Water.IsEmpty() && Cached.Venue==6)
    {
        // Union of the Kestrel GP and Club control polygons. Changing layout
        // must not move the shelf, its bank or the surrounding forest.
        Low.X = FMath::Min(Low.X,-1320.);
        Low.Y = FMath::Min(Low.Y,-515.);
        High.X = FMath::Max(High.X,900.);
        High.Y = FMath::Max(High.Y,425.);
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
        Turf.SetNum(Grid*Grid);
        for (int32 J=0; J<Grid; ++J)
        for (int32 I=0; I<Grid; ++I)
        {
            const double X = X0+I*Cell, Y = Y0+J*Cell;
            Base[J*Grid+I] = Cached.TerrainBase(X,Y);
            // The close grass texture averages away from the plan camera.
            // Break up the long mowing bands at two intermediate scales,
            // anchored in metres and cached across edits of the same patch.
            const float Swale = FMath::PerlinNoise2D(FVector2D(.023*X+.012*Y,.034*Y-.008*X));
            const float Clump = FMath::PerlinNoise2D(FVector2D(.104*X-.02*Y,.097*Y+.037*X));
            const float Light = FMath::Clamp(.80f+.21f*Swale+.32f*Clump,.54f,1.f);
            const float Straw = FMath::Clamp(.5f+.95f*Swale,0.f,1.f);
            Turf[J*Grid+I] = FColor(uint8((188.f+63.f*Straw)*Light),uint8(253.f*Light),
                                    uint8((240.f-53.f*Straw)*Light));
        }
        BuildRidges(Surface.Get(),6,Base,Grid,Grid,Cell,X0,Y0);
    }
    TArray<FSeat> Seats;
    Seats.SetNum(Grid*Grid);
    auto Index = [this](double M) { return FMath::Clamp(FMath::RoundToInt(M/Cell),0,Grid-1); };
    // Visit only cells within the cut/fill corridor of each segment.
    for (int32 K=1; K<Path.Num(); ++K)
    {
        if (!Decks.IsEmpty() && Decks[K-1]>0 && Decks[K]>0) continue;
        const auto& A = Path[K-1];
        const auto& B = Path[K];
        const double LaneA=Pit.Offset(A.DistanceM,A.HalfWidth), LaneB=Pit.Offset(B.DistanceM,B.HalfWidth);
        const auto& BedA=Beds[K-1];
        const auto& BedB=Beds[K];
        const double Extra=BedEnd(FMath::Max(FMath::Max(BedA.X,BedA.Y),FMath::Max(BedB.X,BedB.Y)))-Runoff;
        const double Outside=FMath::Max(FMath::Max(A.HalfWidth,B.HalfWidth)+Extra,FMath::Max(LaneA,LaneB)+1.);
        const double Pad = Outside+38.+2.*Cell;
        const int32 EndI = Index(FMath::Max(A.X,B.X)-X0+Pad), EndJ = Index(FMath::Max(A.Y,B.Y)-Y0+Pad);
        const int32 StartI = Index(FMath::Min(A.X,B.X)-X0-Pad), StartJ = Index(FMath::Min(A.Y,B.Y)-Y0-Pad);
        const double C = std::cos(A.YawRad), S = std::sin(A.YawRad);
        const double RollA = std::tan(A.BankRad), RollB = std::tan(B.BankRad);
        const double DX = B.X-A.X, DY = B.Y-A.Y, Inv = 1./FMath::Max(1.e-12,DX*DX+DY*DY);
        const double Reach = Outside+Runoff+1.5*Cell;
        for (int32 J=StartJ; J<=EndJ; ++J)
        for (int32 I=StartI; I<=EndI; ++I)
        {
            const double X = X0+I*Cell, Y = Y0+J*Cell;
            const double U = X-A.X, V = Y-A.Y;
            const double T = FMath::Clamp((DX*U+DY*V)*Inv,0.,1.);
            const double D2 = (U-DX*T)*(U-DX*T)+(V-DY*T)*(V-DY*T);
            FSeat& Seat = Seats[J*Grid+I];
            if (D2>=Seat.D2 && D2>Reach*Reach) continue;
            const double Offset = C*V-S*U;
            const double Half = FMath::Lerp(A.HalfWidth,B.HalfWidth,T);
            const double Lane = Offset*Pit.Side>0. ? FMath::Lerp(LaneA,LaneB,T) : 0.;
            const double Trap=Offset<0. ? FMath::Lerp(BedEnd(BedA.X),BedEnd(BedB.X),T) :
                                          FMath::Lerp(BedEnd(BedA.Y),BedEnd(BedB.Y),T);
            const double Width = Lane>0. ? FMath::Max(Half+Trap,Lane+5.) : Half+Trap;
            const double Margin = std::sqrt(D2)-Width;
            if (Margin>1.5*Cell && D2>=Seat.D2) continue;
            const double Roll = FMath::Lerp(RollA,RollB,T);
            const double Lever = Lane+5.>Half && Lane>0. ? Pit.Side*Pit.Lever(std::abs(Offset),Half) :
                                                         FMath::Clamp(Offset,-Width,Width);
            const double Z = FMath::Lerp(A.Z,B.Z,T)-Lever*Roll;
            if (Margin < 1.5*Cell)
            {
                // Continue the grade past each short segment so neighbouring
                // uphill tiles do not leave a trench beside the road.
                const double Along = C*(U-DX*T)+S*(V-DY*T);
                // Bank extends laterally beyond the seated edge, never along
                // the segment. A radial margin cuts a trench on long banked roads.
                const double Drop=FMath::Max(0.,Roll*(Offset-Lever));
                Seat.Ceiling = FMath::Min(Seat.Ceiling,Z+A.Grade*Along-.08-Drop);
            }
            if (D2<Seat.D2) Seat = {D2,Z,Margin,Seat.Ceiling};
        }
    }

    FSheet Hills;
    Land = Base;
    const auto Shore = WorkshopWater::Carve(Water,Land,Grid,Cell,X0,Y0);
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
        Land[K] = FMath::Min(G.Ceiling,FMath::Lerp(G.Height-.13,Land[K],
            Shore.IsEmpty() ? Blend : FMath::Max(Blend,double(Shore[K]))));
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
    Hills.Colors = Turf;
    const auto Rivers = WorkshopWater::PaintRivers(Cached.Rivers,*this,Water,{X0,Y0},Grid,Cell);
    if (!Rivers.Depth.IsEmpty() || !Water.IsEmpty())
    for (int32 I=0; I<Path.Num(); ++I)
    for (int32 Side : {-1,1})
    {
        auto& Shield=Shields[2*I+int32(Side>0)];
        if (Shield==ETrackBarrier::Open) continue;
        const double Strength=Side<0 ? Beds[I].X : Beds[I].Y;
        const auto P=Edge(Path[I],Side*(Path[I].HalfWidth+WallGap(Strength,Cached.Venue==2)));
        if (WorkshopWater::Occupied(Water,{P.X,P.Y},3.) || Rivers.Near({P.X,P.Y},3.)) Shield=ETrackBarrier::Open;
    }
    FVector2D ShadeDirection = FVector2D::ZeroVector;
    for (TActorIterator<ADirectionalLight> Sun(GetWorld()); Sun; ++Sun)
    {
        const FVector Beam = Sun->GetActorForwardVector();
        if (Beam.Z<-.05)
        {
            ShadeDirection = FVector2D(Beam.X,Beam.Y)/FMath::Max(.5,-Beam.Z);
            break;
        }
    }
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
            if (WorkshopWater::Occupied(Water,{East,South},Size+5.) || Rivers.Near({East,South},Size+5.)) continue;
            const double Height = GroundZMetres(East,South);
            Keep.Add(Stand*20+I);
            Keep.Add(FMath::RoundToInt(Height*20.));
            Forest.Emplace(FRotator(0.,Yaw,0.),100.*FVector(East,South,Height-.22),FVector(Size,Size,Tall));
            if (!bDistant && !I && Stand%2==0)
            {
                for (int32 K=1; K<=3; ++K)
                {
                    const double RX = East+4.*std::cos(Twist+K*.94), RY = South+4.*std::sin(Twist+K*.94);
                    if (WorkshopWater::Occupied(Water,{RX,RY},3.) || Rivers.Near({RX,RY},3.)) continue;
                    const double RZ = GroundZMetres(RX,RY);
                    Keep.Add(-K); // Different stones can share one rounded elevation.
                    Keep.Add(FMath::RoundToInt(RZ*20.));
                    Stones.Emplace(FRotator(0.,Yaw+K*83.,0.),100.*FVector(RX,RY,RZ-.1),FVector(2.4-K*.45));
                }
            }
            // Canopy occlusion remains legible from the distant plan camera
            // beyond the range of fine dynamic shadow maps.
            if (!Trees->GetStaticMesh()) continue;
            const double Crown = Trees->GetStaticMesh()->GetBoundingBox().GetSize().Z*.004*Tall;
            const FVector2D Drift = ShadeDirection*FMath::Min(1.7*Size,Crown);
            for (int32 J=FMath::Max(0,Row-4); J<=FMath::Min(Grid-1,Row+4); ++J)
            for (int32 L=FMath::Max(0,Col-4); L<=FMath::Min(Grid-1,Col+4); ++L)
            {
                const FVector2D Patch = FVector2D(L-U,J-V)*Cell;
                const double Contact = FMath::SmoothStep(0.,1.,Patch.SizeSquared()/(6.*Size*Size));
                const double Canopy = FMath::SmoothStep(0.,1.,(Patch-Drift).SizeSquared()/(10.*Size*Size));
                const double Shade = FMath::Min(Contact,.21+.79*Canopy);
                const int32 At = J*Grid+L;
                auto& Tint = Hills.Colors[At];
                Tint.R = FMath::Min(Tint.R,uint8(Turf[At].R*(.24+.76*Shade)));
                Tint.G = FMath::Min(Tint.G,uint8(Turf[At].G*(.31+.69*Shade)));
                Tint.B = FMath::Min(Tint.B,uint8(Turf[At].B*(.38+.62*Shade)));
            }
        }
    }
    Hills.Submit(Surface,0);
    WorkshopWater::Draw(Water,Rivers,*this,*Surface,Cell);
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
    if (Land.IsEmpty()) return Cached.TerrainBase(X,Y);
    const double U = FMath::Clamp((X-X0)/Cell,0.,double(Grid-1)), V = FMath::Clamp((Y-Y0)/Cell,0.,double(Grid-1));
    const int32 I = FMath::Min(int32(U),Grid-2), J = FMath::Min(int32(V),Grid-2);
    const int32 K = J*Grid+I;
    const double A = U-I, B = V-J;
    return A+B<=1. ? (1.-A-B)*Land[K]+A*Land[K+1]+B*Land[K+Grid] :
        (A+B-1.)*Land[K+Grid+1]+(1.-A)*Land[K+Grid]+(1.-B)*Land[K+1];
}

// The editor rebuilds sections while dragging. Only cook the finished road on
// entering a drive. Car contact still uses Project and the signed barriers.
void AWorkshopTerrain::SetDebrisCollision(bool bDriving)
{
    if (!bDriving) Surface->SetCollisionEnabled(ECollisionEnabled::NoCollision);
    Surface->bUseAsyncCooking = bDriving;
    Surface->bUseComplexAsSimpleCollision = true;
    // Ground, road, paint, kerbs, verges, apron, gravel and rigid structures.
    for (int32 I : {0,1,2,3,4,5,10,12})
        if (auto* Section = Surface->GetProcMeshSection(I))
            Section->bEnableCollision = bDriving && Section->bSectionVisible;
    // One refresh of the triangle collision, with no convex hulls across
    // underpasses. A synchronous refresh discards late cook results on exit.
    Surface->ClearCollisionConvexMeshes();
    if (bDriving)
    {
        Surface->SetCollisionResponseToAllChannels(ECR_Ignore);
        Surface->SetCollisionResponseToChannel(ECC_PhysicsBody,ECR_Block);
        Surface->SetCollisionEnabled(ECollisionEnabled::PhysicsOnly);
    }
}

// Preview only touches the active material. No terrain rebuild or undo step per colour.
void AWorkshopTerrain::PreviewKerbs(const TrackLab::FKerbPaint& Scheme)
{
    auto RGB = [](uint32 V){ return FLinearColor::FromSRGBColor(FColor(uint8(V>>16),uint8(V>>8),uint8(V))); };
    if (auto* M=Cast<UMaterialInstanceDynamic>(Surface->GetMaterial(3)))
    {
        M->SetVectorParameterValue(TEXT("Stripe"),RGB(Scheme.Stripe));
        M->SetVectorParameterValue(TEXT("Band"),RGB(Scheme.Band));
        M->SetVectorParameterValue(TEXT("Accent"),RGB(Scheme.Accent));
        M->SetScalarParameterValue(TEXT("KerbPattern"),Scheme.VenuePaint() ? 3.f : float(Scheme.Pattern));
        M->SetScalarParameterValue(TEXT("Emblem"),Scheme.bEmblem ? float(Scheme.Mark) : -1.f);
        M->SetScalarParameterValue(TEXT("Airfield"),Cached.Venue==1 ? 1.f : 0.f);
    }
}

// Core/Geometry.cs keeps the full transport envelope under Monza's
// banking. Only the white line and kerb move in on the flat approaches.
double AWorkshopTerrain::PaintedHalf(const TrackLab::FRacePoint& P) const
{
    if (!bBankedMonza) return P.HalfWidth;
    const double Inset=FMath::Min(.6,.05*Cached.Width);
    const double Flare=FMath::SmoothStep(1.,14.,FMath::RadiansToDegrees(P.BankRad));
    // Preserve a positive lane even with a 1 m local width override.
    return P.HalfWidth-FMath::Min(.5*P.HalfWidth,Inset*(1.-Flare));
}

void AWorkshopTerrain::BuildRibbon(const TArray<FVector2D>& Beds)
{
    using namespace TrackLab;
    using namespace TrackLab::WorkshopRoad;
    bBankedMonza=Cached.Venue==5 && Path.ContainsByPredicate(
        [](const FRacePoint& P){return P.BankRad>FMath::DegreesToRadians(10.);});
    FSheet Road, White, Kerbs, Grass, Apron, Gravel;
    FFurniture Wall;
    TArray<FTransform> Tops[3];
    Safety.Walls.clear();
    Supports.Walls.clear();
    Approaches.Init(0,Decks.Num());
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
    const auto& Scheme=Cached.KerbPaint;
    auto RGB = [](uint32 V){ return FLinearColor::FromSRGBColor(FColor(uint8(V>>16),uint8(V>>8),uint8(V))); };
    const FColor Stripe=RGB(Scheme.Stripe).ToFColor(false), Band=RGB(Scheme.Band).ToFColor(false);
    const FColor Accent=RGB(Scheme.Accent).ToFColor(false), Chalk=Tint(250,248,235);
    PreviewKerbs(Scheme);
    const FColor Teal = Tint(33,139,131), Paving = Tint(147,152,138);
    struct FProfile
    {
        double Edge, Paved, Outer, Kerb, Crest, Stop;
    };
    auto Profile = [&](int32 I, double Side)
    {
        const auto& P = Path[I];
        const auto& Previous = Path[I ? I-1 : Cached.bClosed ? Count-2 : 0];
        const bool bIn = Side<0. ? Previous.bLeftKerb : Previous.bRightKerb;
        const bool bOut = Side<0. ? P.bLeftKerb : P.bRightKerb;
        if (!Decks.IsEmpty() && Decks[I]>0)
            return FProfile{P.HalfWidth,3.,3.,KerbWidth,bIn && bOut ? .085 : 0.,3.};
        const double Space = FMath::Max(.01,(Side<0. ? Limits[I].L : Limits[I].R)-P.HalfWidth);
        const double Bed=Side<0. ? Beds[I].X : Beds[I].Y;
        const double Width = bIn || bOut ? Runoff : Bed<0. ? 3. : Shoulder;
        const double Strength=FMath::Max(0.,Bed);
        const double Start=Strength>0. ? 4.5+3.*Strength : Width;
        const double Stop=Start+18.*Strength;
        const double Scale = FMath::Min(1.,Space/(Stop+Verge));
        return FProfile{P.HalfWidth, Start*Scale, (Stop+Verge)*Scale, Width*Scale*(KerbWidth/Runoff),
                        bIn && bOut ? .085*Scale : 0., Stop*Scale};
    };
    for (int32 I=0; I<Count; ++I)
    {
        Rows[I] = {{Road.P.Num(),White.P.Num(),Kerbs.P.Num(),Grass.P.Num(),Apron.P.Num(),Gravel.P.Num()}};
        if (I+1==Count) break;
        const auto& A = Path[I];
        const auto& B = Path[I+1];
        if (!Decks.IsEmpty() && (Decks[I]>0)!=(Decks[I+1]>0))
        {
            const int32 Dir=Decks[I]>0 ? -1 : 1;
            const auto& P=Dir<0 ? A : B;
            BridgeSeat(Wall,*this,P,Dir);
            // The bearing runs from -1.65 to +.57 m along the upper deck.
            Supports.Walls.push_back({100000+I,P.X-.54*Dir*std::cos(P.YawRad),
                P.Y-.54*Dir*std::sin(P.YawRad),1.11,P.HalfWidth+3.24,P.YawRad});
            // When the car leaves the lower road sideways the upper approach
            // can be the nearest centreline in XY before it reaches the wall.
            // Exclude only the continuation behind each support, never the span
            // the driver is following. Stop at another crossing or the road end.
            const int32 End=Dir<0 ? I : I+1;
            for (int32 K=1; K<Count-1; ++K)
            {
                int32 J=End-Dir*K;
                if (!Cached.bClosed && (J<0 || J>=Count)) break;
                if (Cached.bClosed) J=(J+Count-1)%(Count-1);
                if (Decks[J]) break;
                const double Delta=std::abs(Path[J].DistanceM-P.DistanceM);
                if (Delta>45. && (!Cached.bClosed || LengthM()-Delta>45.)) break;
                Approaches[J]=1;
                if (!J && Cached.bClosed) Approaches.Last()=1;
            }
        }
        for (const double Side : {-1.,1.})
        {
            const FProfile U = Profile(I,Side), V = Profile(I+1,Side);
            auto Strip = [&](FSheet& Sheet, FVector L, FVector R, FVector L1, FVector R1,
                             double Start, double End, FColor Color)
            {
                if (Side<0.) { Swap(L,R); Swap(L1,R1); Swap(Start,End); }
                Sheet.Quad(L,R,L1,R1,Side*Start,Side*End,A.DistanceM,B.DistanceM,&Sheet==&Grass);
                if (&Sheet==&Road)
                {
                    const int32 J = Sections[I];
                    const auto& Knot = Cached.Points[J];
                    const auto Base = Cached.Base(J,A.Y,FMath::RadiansToDegrees(A.BankRad));
                    // Linear bytes, constant on each quad. Local station keeps
                    // half-precision UVs accurate far from the document seam.
                    const FColor Code = FMath::Min(Start,End)>=A.HalfWidth ? FColor(uint8(ERoadFinish::Asphalt),4*Cached.Venue,0) :
                        FColor(uint8(Base)+8*uint8(Knot.Paving),uint8(Knot.Strip)+4*Cached.Venue,Cached.PatchSeed);
                    Road.Colors.Append({Code,Code,Code,Code});
                    const int32 Cell = int32(A.DistanceM/36.);
                    const double D0 = A.DistanceM-36.*Cell, D1 = B.DistanceM-36.*Cell;
                    auto U = [](const FRacePoint& P,FVector V)
                    {
                        return ((V.Y-P.Y)*std::cos(P.YawRad)-(V.X-P.X)*std::sin(P.YawRad))/P.HalfWidth;
                    };
                    Road.SectionUV.Append({{D0,U(A,L)},{D0,U(A,R)},{D1,U(B,L1)},{D1,U(B,R1)}});
                    const FVector2D Repair(Cell%251,Cached.Dressing());
                    Road.RepairUV.Append({Repair,Repair,Repair,Repair});
                }
                else if (&Sheet!=&Grass)
                {
                    if (&Sheet==&Gravel)
                    {
                        // Consecutive rows share transverse UVs as the bed tapers.
                        auto Lateral=[&B](const FVector& Q)
                        {
                            return (Q.Y-B.Y)*std::cos(B.YawRad)-(Q.X-B.X)*std::sin(B.YawRad);
                        };
                        Gravel.UV[Gravel.UV.Num()-2].X=Lateral(L1);
                        Gravel.UV[Gravel.UV.Num()-1].X=Lateral(R1);
                    }
                    Sheet.Colors.Append({Color,Color,Color,Color});
                }
            };
            // The painted line is part of the road, flush with the asphalt.
            const double RimA=PaintedHalf(A), RimB=PaintedHalf(B);
            const double LineA = FMath::Max(RimA-.71,.1*RimA);
            const double LineB = FMath::Max(RimB-.71,.1*RimB);
            auto Flat = [&](FSheet& Sheet, double L, double R, double L1, double R1)
            {
                Strip(Sheet,Edge(A,Side*L),Edge(A,Side*R),Edge(B,Side*L1),Edge(B,Side*R1),L,R,Chalk);
            };
            Flat(Road,0.,LineA,0.,LineB);
            const double DA = Side==Pit.Side ? Pit.Offset(A.DistanceM,U.Edge) : 0.;
            const double DB = Side==Pit.Side ? Pit.Offset(B.DistanceM,V.Edge) : 0.;
            const bool bLane = (DA>0. && DA+5.>U.Edge) || (DB>0. && DB+5.>V.Edge);
            const bool bMerge = bLane && (DA<U.Edge+5. || DB<V.Edge+5.);
            Flat(bMerge && I%3 ? Road : White,LineA,RimA-.05,LineB,RimB-.05);
            Flat(Road,RimA-.05,bLane ? U.Edge : RimA,RimB-.05,bLane ? V.Edge : RimB);
            if (bLane)
            {
                // Clip lane strips to the road edge, without coplanar faces
                // through the merges. U and V are the two adjacent road rows.
                auto At = [&](const FRacePoint& P,double D)
                {
                    FVector Q = Edge(P,Side*D);
                    Q.Z = P.Z-Side*std::tan(P.BankRad)*Pit.Lever(D,P.HalfWidth);
                    return Q;
                };
                double LA = U.Edge, LB = V.Edge;
                auto LaneStrip = [&](FSheet& Sheet,double RA,double RB,FColor Ink)
                {
                    RA=FMath::Max(LA,RA);
                    RB=FMath::Max(LB,RB);
                    if (RA==LA && RB==LB) return;
                    Strip(Sheet,At(A,LA),At(A,RA),At(B,LB),At(B,RB),LA,RA,Ink);
                    LA=RA;
                    LB=RB;
                };
                LaneStrip(Apron,FMath::Min(DA-5.,LA+Shoulder),FMath::Min(DB-5.,LB+Shoulder),Paving);
                LaneStrip(Grass,DA-5.,DB-5.,FColor::White);
                LaneStrip(Apron,DA-4.,DB-4.,Paving);
                LaneStrip(Road,DA-3.92,DB-3.92,Chalk);
                LaneStrip(White,DA-3.55,DB-3.55,Chalk);
                LaneStrip(Road,DA-.14,DB-.14,Chalk);
                const bool bDash = !bMerge && int32(Pit.FromEntry(A.DistanceM)/5.)%2==0;
                LaneStrip(bDash ? White : Road,DA+.14,DB+.14,Tint(227,205,115));
                LaneStrip(Road,DA+3.55,DB+3.55,Chalk);
                LaneStrip(White,DA+3.92,DB+3.92,Chalk);
                LaneStrip(Road,DA+4.,DB+4.,Chalk);
                LaneStrip(Apron,FMath::Max(DA+5.,U.Edge+Shoulder),FMath::Max(DB+5.,V.Edge+Shoulder),Paving);
                auto Toe = [&](const FRacePoint& P,double D)
                {
                    auto Q = Edge(P,Side*(D+Verge));
                    Q.Z=GroundZMetres(Q.X,Q.Y)-.08;
                    return Q;
                };
                Strip(Grass,At(A,LA),Toe(A,LA),At(B,LB),Toe(B,LB),LA,LA+Verge,FColor::White);
                continue;
            }
            const bool bKerb = Side<0. ? A.bLeftKerb : A.bRightKerb;
            const FVector OuterA = Edge(A,Side*(U.Edge+U.Paved),-.035);
            const FVector OuterB = Edge(B,Side*(V.Edge+V.Paved),-.035);
            const double InnerA = RimA+U.Kerb, InnerB = RimB+V.Kerb;
            Strip(Apron,Edge(A,Side*InnerA),OuterA,Edge(B,Side*InnerB),OuterB,
                  InnerA,U.Edge+U.Paved,bKerb ? Teal : Paving);
            // Continue the same cross-section through the apron taper so end
            // faces meet exactly where a raised strip runs out.
            if (!bKerb)
                Strip(Apron,Edge(A,Side*RimA),Edge(A,Side*InnerA),Edge(B,Side*RimB),Edge(B,Side*InnerB),
                      RimA,InnerA,Paving);
            else
            {
                // Three continuous faces ramp up to and down from an 85 mm crown.
                // Clip paint at four-metre stations, independent of sample density.
                auto Ridge = [&](double D, double T, double H)
                {
                    return FMath::Lerp(Edge(A,Side*(RimA+T*U.Kerb),H*U.Crest),
                                       Edge(B,Side*(RimB+T*V.Kerb),H*V.Crest),D);
                };
                const double Span = B.DistanceM-A.DistanceM;
                double T0 = 0.;
                for (int32 Block=FMath::FloorToInt(A.DistanceM*.25); T0<1.; ++Block)
                {
                    const double T1 = FMath::Clamp((4.*(Block+1)-A.DistanceM)/Span,T0,1.);
                    // Preserve the same triangles for suspension contact. The
                    // vertex tint is also a fallback if the shader is absent.
                    FColor Paint=Block%2 ? Stripe : Band;
                    if (Scheme.VenuePaint())
                    {
                        const double X=.5*(A.X+B.X), Y=.5*(A.Y+B.Y);
                        const bool bBack=Scheme.Stripe==0x1363ba && Y< -320. && X> -405. && X< -80.;
                        Paint=bBack && Block%2 ? Stripe : Tint(255,206,34);
                    }
                    else if (Scheme.Pattern!=EKerbPattern::Classic)
                        Paint=Block%3==0 ? Stripe : Block%3==1 ? Band : Accent;
                    // Reset at the common repeat to keep half UV precision
                    // even on long circuits. UV.y follows the actual clip.
                    const double Origin=24.*(Block/6);
                    const double S=A.DistanceM+Span*T0-Origin, T=A.DistanceM+Span*T1-Origin;
                    auto Face = [&](double L, double R, double H, double K)
                    {
                        if (Side<0.) { Swap(L,R); Swap(H,K); }
                        const int32 At=Kerbs.UV.Num();
                        Kerbs.Quad(Ridge(T0,L,H),Ridge(T0,R,K),Ridge(T1,L,H),Ridge(T1,R,K),
                                   (L-.5)*KerbWidth,(R-.5)*KerbWidth,0.,0.);
                        Kerbs.UV[At].Y=Kerbs.UV[At+1].Y=S;
                        Kerbs.UV[At+2].Y=Kerbs.UV[At+3].Y=T;
                        Kerbs.Colors.Append({Paint,Paint,Paint,Paint});
                    };
                    Face(0.,.34,0.,1.);
                    Face(.34,.72,1.,1.);
                    Face(.72,1.,1.,0.);
                    T0 = T1;
                }
            }
            if (!Decks.IsEmpty() && Decks[I]>0 && Decks[I+1]>0)
            {
                BridgeSpan(Wall,Safety,I,Side,A,B,Cached.Venue==8);
                continue;
            }
            auto Outside = [&](const FRacePoint& P, const FProfile& F)
            {
                if (F.Outer==F.Stop) return Edge(P,Side*(F.Edge+F.Outer),-.035);
                FVector Q = Edge(P,Side*(F.Edge+F.Outer));
                Q.Z = GroundZMetres(Q.X,Q.Y)-.08;
                return Q;
            };
            FVector ToeA=OuterA, ToeB=OuterB;
            if (U.Stop>U.Paved || V.Stop>V.Paved)
            {
                auto Lip=[](const FProfile& F,double D)
                {
                    return FMath::Min((F.Stop-F.Paved)*.28,.42+.16*std::sin(D*.51));
                };
                const double Start=U.Edge+U.Paved, End=U.Edge+U.Stop;
                const double LA=Lip(U,A.DistanceM), LB=Lip(V,B.DistanceM);
                const auto LipA=Edge(A,Side*(Start+LA),-.035);
                const auto LipB=Edge(B,Side*(V.Edge+V.Paved+LB),-.035);
                ToeA=Edge(A,Side*End,-.035);
                ToeB=Edge(B,Side*(V.Edge+V.Stop),-.035);
                Strip(Gravel,OuterA,LipA,OuterB,LipB,Start,Start+LA,Tint(156,133,101));
                Strip(Gravel,LipA,ToeA,LipB,ToeB,Start+LA,End,Tint(196,174,136));
            }
            const auto OutsideA=Outside(A,U), OutsideB=Outside(B,V);
            Strip(Grass,ToeA,OutsideA,ToeB,OutsideB,0.,0.,FColor::White);
            const int32 Slot=2*I+int32(Side>0.);
            // A clipped verge or a pit transition must stay open. Only emit
            // faces when both rows fit the full four metre strip behind the trap.
            if (Shields[Slot]!=ETrackBarrier::Open && Shields[Slot+2]!=ETrackBarrier::Open &&
                U.Outer-U.Stop>=Verge-.001 && V.Outer-V.Stop>=Verge-.001)
            {
                auto Front=[&](const FRacePoint& P,const FProfile& F,double Strength,FVector Toe,FVector Rim)
                {
                    if (Strength>4./21.) return .5*(Toe+Rim);
                    const double Gap=WallGap(Strength,Cached.Venue==2);
                    if (Gap>=F.Stop && Gap<F.Outer) return FMath::Lerp(Toe,Rim,(Gap-F.Stop)/Verge);
                    FVector Q=Edge(P,Side*(F.Edge+Gap),-.035);
                    if (Gap>=F.Outer) Q.Z=GroundZMetres(Q.X,Q.Y);
                    return Q;
                };
                auto FrontA=Front(A,U,Side<0. ? Beds[I].X : Beds[I].Y,ToeA,OutsideA);
                auto FrontB=Front(B,V,Side<0. ? Beds[I+1].X : Beds[I+1].Y,ToeB,OutsideB);
                if (Side<0.) Swap(FrontA,FrontB);
                BendFace(Wall,Safety,Tops,Slot,FrontA,FrontB,A.DistanceM,Shields[Slot]);
            }
        }
    }
    if (!Cached.bClosed && LengthM()>1.)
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
    Gravel.Submit(Surface,10);
    Wall.Mesh.Submit(Surface,12);
    // Internal joints must not give a parallel slide a second, end-on impulse.
    // Gaps at either end of a run retain a physical end cap.
    TArray<uint8> Built;
    const int32 Slots=2*(Count-1);
    Built.Init(0,FMath::Max(0,Slots));
    for (const auto& Box : Safety.Walls) Built[Box.Id-2]=1;
    for (auto& Box : Safety.Walls)
    {
        const int32 J=Box.Id-2;
        Box.bJoined=(Cached.bClosed || (J>=2 && J+2<Slots)) &&
                    Built[(J+Slots-2)%Slots] && Built[(J+2)%Slots];
    }
    for (int32 I=0; I<3; ++I)
    {
        Crowns[I]->ClearInstances();
        if (Crowns[I]->GetStaticMesh() && !Tops[I].IsEmpty())
            Crowns[I]->AddInstances(Tops[I],false,false,false);
    }
}

TrackLab::FRaceWalls AWorkshopTerrain::NearbyBarriers(const TrackLab::FRaceDynamics& Car)
{
    Candidates.Reset();
    if (PitWall.IsSet()) Candidates.Add(PitWall.GetValue());
    if (DrivingDeck<0) Supports.Nearby(Car,[&](const auto& Barrier){Candidates.Add(Barrier);});
    Safety.Nearby(Car,[&](const auto& Barrier)
    {
        // The same XY faces must not be solid on the road underneath.
        if (DrivingDeck && Decks[(Barrier.Id-2)/2]==-DrivingDeck) return;
        Candidates.Add(Barrier);
    });
    return {Candidates.GetData(),Candidates.Num()};
}

TrackLab::FRacePoint AWorkshopTerrain::Sample(double DistanceM, double OffsetM) const
{
    return TrackLab::WorkshopRoad::SampleRoad(Path,Cached.bClosed,DistanceM,OffsetM);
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
        // The centre, hubs, skids and suspension queries share the approach
        // deck. An axle can cross the other centreline before the car does.
        if (DrivingDeck && (Decks[I-1]==-DrivingDeck || Decks[I]==-DrivingDeck)) continue;
        if (DrivingDeck<0 && (Approaches[I-1] || Approaches[I])) continue;
        Best = D2;
        Segment = I-1;
        Station = FMath::Lerp(Path[I-1].DistanceM,Path[I].DistanceM,T);
    }
    auto P = Sample(Station);
    // A circular bend's tangent differs from its nearest sampled chord.
    // Correct station before resolving crossfall at the edges of the asphalt.
    const double Reach=FMath::Max(P.HalfWidth+25.5,Pit.Separation+5.);
    for (int32 I=0; I<2 && Best<Reach*Reach; ++I)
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
    if (Count>0 && std::abs(Across)<=Reach+Verge+1.)
    for (int32 Shift : {0,-1,1})
    {
        int32 Index = Segment+Shift;
        if (Cached.bClosed) Index = (Index+Count)%Count;
        if (Index<0 || Index>=Count) continue;
        for (int32 Sheet=0; Sheet<6; ++Sheet)
        {
            const int32 End = Rows[Index+1].First[Sheet];
            const int32 Start = Rows[Index].First[Sheet];
            if (Start==End) continue;
            const auto& Vertices = Surface->GetProcMeshSection(Sheet==5 ? 10 : Sheet+1)->ProcVertexBuffer;
            for (int32 I=Start; I<End; I+=4)
            {
                const auto* Q = &Vertices[I];
                if (!Height(Q[0].Position,Q[1].Position,Q[2].Position,P.Z) &&
                    !Height(Q[2].Position,Q[1].Position,Q[3].Position,P.Z)) continue;
                if (Wheel && Sheet!=3)
                {
                    Wheel->Surface = Sheet==2 ? TrackLab::ERaceSurface::Kerb :
                        Sheet==5 ? TrackLab::ERaceSurface::Gravel : TrackLab::ERaceSurface::Asphalt;
                    if (Sheet==2) Wheel->KerbHeightM = FMath::Clamp(P.Z-Plane,0.,.085);
                }
                if (Sheet!=3 && !Pit.Contains(P.DistanceM,P.HalfWidth,Across)) return P;
                if (Sheet==3) P.Z = FMath::Max(P.Z,Ground);
                const FVector Normal = Q[0].Normal;
                if ((Sheet!=3 || P.Z>Ground) && Normal.Z>.05)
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

int32 AWorkshopTerrain::SpanAt(double Station) const
{
    if (Sections.Num()<2) return INDEX_NONE;
    int32 Lo=0, Hi=Sections.Num()-1;
    while (Hi-Lo>1)
    {
        const int32 Mid=(Lo+Hi)/2;
        if (Path[Mid].DistanceM<=Station) Lo=Mid;
        else Hi=Mid;
    }
    return Lo;
}

int32 AWorkshopTerrain::SectionAt(double Station) const
{
    const int32 I=SpanAt(Station);
    return I==INDEX_NONE ? INDEX_NONE : Sections[I];
}

void AWorkshopTerrain::FollowDeck(double Station)
{
    const int32 Span=Station<0. || Decks.IsEmpty() ? INDEX_NONE : SpanAt(Station);
    DrivingDeck=Decks.IsValidIndex(Span) ? Decks[Span] : 0;
}

void AWorkshopTerrain::SetTestRain(bool bRain)
{
    if (auto* Water = Cast<UMaterialInstanceDynamic>(Surface->GetMaterial(8)))
        Water->SetScalarParameterValue(TEXT("Rain"),bRain ? 1.f : 0.f);
}

void AWorkshopTerrain::SetTestWater(bool bWet)
{
    TestWater = bWet ? .75f : 0.f;
    if (auto* Material=Cast<UMaterialInstanceDynamic>(Surface->GetMaterial(1)))
        Material->SetScalarParameterValue(TEXT("Wetness"),TestWater);
    if (auto* Material=Cast<UMaterialInstanceDynamic>(Surface->GetMaterial(3)))
        Material->SetScalarParameterValue(TEXT("Wetness"),TestWater);
    if (auto* Material=Cast<UMaterialInstanceDynamic>(Surface->GetMaterial(10)))
        Material->SetScalarParameterValue(TEXT("Wetness"),TestWater);
    TestClock.Begin(bGridPlaced,LengthM(),StartDistanceM);
}

TrackLab::FRacePoint AWorkshopTerrain::ApplySurface(TrackLab::FRaceDynamics& Car,double Dt)
{
    using namespace TrackLab;
    const auto Centre=Project(Car.X,Car.Y);
    FollowDeck(Centre.DistanceM);
    double Joints = 0.;
    const double C = std::cos(Car.YawRad), S = std::sin(Car.YawRad);
    for (int32 I=0; I<4; ++I)
    {
        auto& Wheel = Car.Wheels[I];
        const double Forward = Wheel.bWheelReleased ? Wheel.Ground.LocalX : (I<2 ? .5 : -.5)*Car.Spec.Wheelbase;
        const double Right = Wheel.bWheelReleased ? Wheel.Ground.LocalY : (I%2 ? .5 : -.5)*Car.Spec.TrackWidth;
        const auto P = Project(Car.X+C*Forward-S*Right,Car.Y+S*Forward+C*Right,&Wheel);
        // Workshop contact stays separate from the parked circuit's water film.
        const int32 Section = SectionAt(P.DistanceM);
        const bool bPaved = Section!=INDEX_NONE && Wheel.Surface==ERaceSurface::Asphalt &&
            std::abs(P.OffsetM)<=PaintedHalf(P) && !Wheel.bWheelReleased;
        const double South = P.Y-P.OffsetM*std::cos(P.YawRad);
        const auto Finish = bPaved ? Cached.Finish(Section,South,FMath::RadiansToDegrees(P.BankRad),
            P.DistanceM,P.OffsetM/P.HalfWidth) : ERoadFinish::Auto;
        Finishes[I] = Finish;
        Wheel.Wetness = TestWater*Paving::Retention(Finish);
        const double Joint = bPaved && Wheel.GapM<=0. && Wheel.LoadN>0. ?
            Paving::Joint(Finish,P.DistanceM,Car.SpeedMps) : 0.;
        // v0.7 TyreState.WheelGrip unloads each contact temporarily at
        // the slab joint. Recompute from unity so leaving concrete restores it.
        // SurfaceMap.At checks the main carriageway before the pit lane.
        const bool bPitPatch = Wheel.Surface==ERaceSurface::Asphalt && Pit.Contains(P.DistanceM,P.HalfWidth,P.OffsetM);
        Wheel.SurfaceGrip = bPitPatch ? .88 : 1.-.035*Joint;
        Joints += (I<2 ? .5 : -.5)*Joint;
        const double Angle = Car.YawRad-P.YawRad, Roll = std::tan(P.BankRad);
        Wheel.Grade = P.Grade*std::cos(Angle)-Roll*std::sin(Angle);
        Wheel.CrossGrade = -P.Grade*std::sin(Angle)-Roll*std::cos(Angle);
    }
    // v0.7 Racing/Vehicle.UpdateJoints and Scenery/Wreckage.SuspensionPitchFor.
    // Slab joints move the suspended shell, never boost tyre force.
    const double Travel = Car.Chassis==ERaceModel::Ironvale ? .11 : Car.Chassis==ERaceModel::Vela ? .025 :
        Car.Chassis==ERaceModel::Ridgeback ? .32 : Car.Chassis==ERaceModel::Apex ? .29 : .065;
    JointPitchRad = Dt>0. ? FMath::Lerp(JointPitchRad,Joints*.03*Travel,FMath::Min(1.,Dt*34.)) : 0.;
    return Centre;
}

#if WITH_DEV_AUTOMATION_TESTS
IMPLEMENT_SIMPLE_AUTOMATION_TEST(FTrackLabEquipment, "TrackLab.Workshop.Equipment",
    EAutomationTestFlags_ApplicationContextMask | EAutomationTestFlags::ProductFilter)

bool FTrackLabEquipment::RunTest(const FString&)
{
    using namespace TrackLab;
    using namespace TrackLab::WorkshopRoad;
    // The collinear midpoint must not shorten the measured braking approach.
    FTrackDesign D;
    D.Points={{0.,0.,40.},{250.,0.,40.},{500.,0.,40.},{500.,300.,40.},{0.,300.,40.}};
    TArray<FRacePoint> Path;
    TArray<FRun> Runs;
    MakeRoad(D,Path,&Runs);
    const auto E=Plan(Path,Runs,1);
    const auto Start=SampleRoad(Path,true,E.Start,0.);
    const auto Bridge=SampleRoad(Path,true,E.Bridge,0.);
    TestTrue(TEXT("Sixty percent of 420 m, then aligned 24 m bridge"),E.bGrid && E.bBridge &&
        std::abs(Start.X-292.)<.001 && std::abs(Bridge.X-316.)<.001 &&
        std::abs(Start.Y)+std::abs(Bridge.Y)+std::abs(Bridge.YawRad)<.001);
    int32 Found=0;
    for (const auto& B : E.Boards)
    {
        if (std::abs(B.Road.Y+10.25)<.001 && std::abs(B.Road.X+B.Metres-460.)<.001 && B.Side==-1) ++Found;
        for (const auto& C : E.Boards)
        {
            if (&B==&C) continue;
            const double X=B.Road.X-C.Road.X,Y=B.Road.Y-C.Road.Y;
            if (X*X+Y*Y<22.*22.) return false;
        }
    }
    TestTrue(TEXT("Real turn-in gives 300, 200, 100 and 50 m boards"),Found==4);
    const auto Pinned=Plan(Path,Runs,2);
    TestTrue(TEXT("Shorter pinned straight moves the start"),
        std::abs(SampleRoad(Path,true,Pinned.Start,0.).Y-172.)<.001);
    const auto Moved=Plan(Path,Runs,2,E.Start+11.);
    TestTrue(TEXT("A manual timing beam moves independently from a pinned pit straight"),
        Moved.bGrid && std::abs(SampleRoad(Path,true,Moved.Start,0.).X-303.)<.001);
    TestTrue(TEXT("Pit lane stays on the straight when moving the stripe"),
        Moved.Pit.Ends==Pinned.Pit.Ends && std::abs(E.Pit.Length-378.)<.001 &&
        E.Pit.Contains(E.Start,6.,28.) && !E.Pit.Contains(E.Start,6.,-28.));
    FWorkshopPit Wrapped;
    const double Lap=Path.Last().DistanceM;
    D.Pit=FPitAnchors{Lap-70.,170.};
    Wrapped.Fit(*D.Pit,-1,Lap);
    TestTrue(TEXT("Left lane wraps through point one and stays outside the timed surface"),
        !PitConflict(Path,D,Wrapped) && Wrapped.Contains(0.,6.,-28.) &&
        !Wrapped.Contains(0.,6.,-6.) && !Wrapped.Contains(0.,6.,-33.));
    Wrapped.Fit({10.,81.},-1,Lap);
    TestTrue(TEXT("Reject a 71 metre manual lane"),PitConflict(Path,D,Wrapped)!=nullptr);
    const auto Zero=Plan(Path,Runs,1,0.);
    TestTrue(TEXT("Point one at zero is explicit, never auto"),Zero.bGrid && Zero.Start==0.);
    TestFalse(TEXT("Do not time a station beyond a shortened loop"),Plan(Path,Runs,1,Path.Last().DistanceM).bGrid);
    // Shift one non-adjacent segment across the support footprint.
    Path[0].X=316.;
    Path[0].Y=9.;
    TestFalse(TEXT("Blocked support suppresses the bridge"),Plan(Path,Runs,1).bBridge);
    D.bClosed=false;
    MakeRoad(D,Path,&Runs);
    TestFalse(TEXT("Open drafts clear all equipment"),Plan(Path,Runs,2).bGrid);
    AWorkshopTerrain::FTestLaunch Launch;
    const auto GT = FRaceSpec::For(ERaceModel::GT);
    const double At = Launch.Begin(false,0.,Path.Last().DistanceM,GT.HalfLength);
    TestTrue(TEXT("Open launch keeps both axles on asphalt and holds on a grade"),
        At>GT.HalfLength && At+GT.HalfLength<Path.Last().DistanceM && !Launch.Released({}));
    TestTrue(TEXT("First throttle releases once, including reverse after restart"),
        Launch.Released({1.}) && Launch.Released({}) && Launch.Begin(false,0.,Path.Last().DistanceM,GT.HalfLength)==At &&
        !Launch.Released({}) && Launch.Released(FRaceInput::Driver(0.,0.,true,0.,0.,false)));
    TestTrue(TEXT("Closed starts stay on the timing stripe with no hold"),
        Launch.Begin(true,E.Start,500.,GT.HalfLength)==E.Start && Launch.Released({}));
    return !HasAnyErrors();
}

IMPLEMENT_SIMPLE_AUTOMATION_TEST(FTrackLabWorkshopClock, "TrackLab.Workshop.FlyingLap",
    EAutomationTestFlags_ApplicationContextMask | EAutomationTestFlags::ProductFilter)

bool FTrackLabWorkshopClock::RunTest(const FString&)
{
    TrackLab::FWorkshopClock Clock;
    // The path seam lies 37 m after the actual stripe. Both splits lie between frames.
    auto Drive = [&](int From,int To)
    {
        for (int I=From; I<=To; ++I) Clock.Step(std::fmod(264.+I*2.,301.),20.,.1,true);
    };
    Clock.Begin(false,301.,264.);
    Drive(1,302);
    TestFalse(TEXT("Open or unmarked roads are untimed"),Clock.Enabled());
    Clock.Begin(true,301.,264.);
    Drive(1,151);
    TestTrue(TEXT("Warm-up ends at stripe with frame remainder"),
        Clock.bFlying && !Clock.Laps && std::abs(Clock.Live-.05)<1.e-8);
    Drive(152,302);
    TestTrue(TEXT("One flying lap and three interpolated sectors"),
        Clock.Laps==1 && std::abs(Clock.Last-15.05)<1.e-8 && Clock.Best==Clock.Last &&
        std::all_of(Clock.LastSplits.begin(),Clock.LastSplits.end(),[](double S){return std::abs(S-15.05/3.)<1.e-8;}));
    Clock.Step(263.,20.,.1,true);
    Clock.Step(265.,20.,.1,true);
    TestTrue(TEXT("Reversing over the stripe cannot arm or score"),Clock.Laps==1 && !Clock.bFlying);
    Drive(303,453);
    Clock.Step(100.,20.,.1,true);
    TestTrue(TEXT("Projection shortcut invalidates the run"),Clock.bInvalid && Clock.Laps==1);
    Clock.Begin(true,301.,264.);
    Drive(1,300);
    Clock.Step(263.,20.,.1,false);
    Clock.Step(265.,20.,.1,true);
    TestTrue(TEXT("Restart clears history and a cut cannot score"),!Clock.Laps && !Clock.Best && !Clock.bFlying);
    return !HasAnyErrors();
}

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
    // A long open road would otherwise sample its first straight 22 m after the turn.
    D.Points={{-80000.,0.,0.},{0.,0.,44.},{0.,80000.,0.}};
    D.bAutoKerbs=true;
    AWorkshopTerrain::MakePath(D,Path);
    auto Exit=[&](double M){return WorkshopRoad::SampleRoad(Path,false,Path.Last().DistanceM-79956.+M,0.);};
    TestTrue(TEXT("Right turn carries a left exit onto the straight"),Exit(14.).bLeftKerb &&
        !Exit(14.).bRightKerb && !Exit(21.).bLeftKerb);
    D.Points[1].Kerb=ETrackKerb::Both;
    AWorkshopTerrain::MakePath(D,Path);
    TestTrue(TEXT("Manual end replaces the automatic exit"),Exit(2.).bLeftKerb && Exit(2.).bRightKerb &&
        !Exit(7.).bLeftKerb && !Exit(7.).bRightKerb);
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
