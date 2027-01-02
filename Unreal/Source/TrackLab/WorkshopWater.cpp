#include "WorkshopWater.h"
#include "WorkshopTerrain.h"

#include "Dom/JsonObject.h"
#include "ProceduralMeshComponent.h"
#include <cmath>

namespace TrackLab::WorkshopWater
{
namespace
{
// Keep the original local metre datum while fitting the Workshop's raised ground.
constexpr double Datum = 17.;

// Core/PropFootprint.Shore. In map coordinates positive Y points south.
double Radius(EShape Shape, bool bLake, double A)
{
    const double C = std::cos(A), S = std::sin(A);
    auto Lobe = [A](double At, double Spread)
    {
        const double D = std::remainder(A-At,UE_DOUBLE_TWO_PI);
        return std::exp(-D*D/Spread);
    };
    double R;
    switch (Shape)
    {
    case EShape::Round: R = .90+.03*std::sin(2*A+.55)+.02*std::sin(3*A-.75); break;
    case EShape::Crescent:
        R = .54-.31*std::pow(FMath::Max(0.,-S),1.15)+.38*std::pow(std::abs(C),1.35)
            +.24*FMath::Max(0.,S)+.03*std::sin(3*A+.3); break;
    case EShape::Bay: R = .62+.26*std::sin(3*A+.85)+.11*std::cos(5*A-.35)+.04*std::sin(6*A+.2); break;
    case EShape::Long: R = .66+.28*std::cos(2*A)+.045*std::sin(3*A+.5)-.045*std::cos(4*A); break;
    case EShape::Twin: R = .27+.66*C*C+.04*std::sin(3*A+.4)+.03*std::cos(4*A); break;
    case EShape::Elbow: R = .36+.59*Lobe(.18,.44)+.56*Lobe(2.02,.42)+.16*Lobe(1.1,.6)+.03*std::sin(4*A); break;
    default:
        const double Phase = bLake ? 1.65 : -.62;
        R = .86+.09*std::sin(3*A+Phase)+.043*std::sin(5*A-Phase);
    }
    return FMath::Clamp(R,.24,.97);
}

// Sample the original seed and ordered sculpt strokes only at the rim and
// centre during import. The stored water footprints must never be regenerated.
struct FSoil
{
    uint32 Seed = 0;
    int32 Hills = 0;
    bool bRidge = false;
    struct FBrush { FVector2D P; double Radius, Strength, Target; int32 Direction; };
    TArray<FBrush> Brushes;

    explicit FSoil(const FJsonObject& Document)
    {
        const TSharedPtr<FJsonObject>* Land = nullptr;
        if (Document.TryGetObjectField(TEXT("land"),Land) && Land && *Land)
        {
            Seed = uint32(int64((*Land)->GetNumberField(TEXT("seed"))));
            Hills = int32((*Land)->GetNumberField(TEXT("hills")));
            bRidge = (*Land)->GetStringField(TEXT("preset")).Equals(TEXT("ridge"),ESearchCase::IgnoreCase);
        }
        const TArray<TSharedPtr<FJsonValue>>* Items = nullptr;
        if (Document.TryGetArrayField(TEXT("sculpt"),Items))
            for (const auto& Item : *Items)
            {
                const auto& B = *Item->AsObject();
                const FString Tool = B.GetStringField(TEXT("tool")).ToLower();
                Brushes.Add({{B.GetNumberField(TEXT("x")),B.GetNumberField(TEXT("y"))},
                    B.GetNumberField(TEXT("radius")),B.GetNumberField(TEXT("strength")),B.GetNumberField(TEXT("target")),
                    Tool==TEXT("raise") ? 1 : Tool==TEXT("lower") ? -1 : 0});
            }
    }

    double Field(double X,double Y,int32 Salt) const
    {
        auto Noise = [this](int32 I,int32 J)
        {
            uint32 A = Seed ^ uint32(I)*0x9e3779b9u ^ uint32(J)*0x85ebca6bu;
            A = (A^(A>>16))*0x7feb352du;
            A = (A^(A>>15))*0x846ca68bu;
            return double((A^(A>>16))&65535u);
        };
        const int32 I = FMath::FloorToInt(X), J = FMath::FloorToInt(Y);
        const double U = FMath::SmoothStep(0.,1.,X-I), V = FMath::SmoothStep(0.,1.,Y-J);
        auto Row = [&](int32 N) { return FMath::Lerp(Noise(I+Salt,N),Noise(I+Salt+1,N),U)/32767.5-1.; };
        return FMath::Lerp(Row(J),Row(J+1),V);
    }

    double Height(FVector2D P) const
    {
        double Z = 0.;
        if (Hills)
        {
            const double H = bRidge ? Field(P.X/290.,P.Y/720.,13) : Field(P.X/430.,P.Y/430.,13);
            Z = std::round((H+.20*Field(P.X/155.,P.Y/155.,97)+.08*Field(P.X/84.,P.Y/84.,211))*Hills*800.)/100.;
        }
        for (const auto& B : Brushes)
        {
            const double T = 1.-(P-B.P).SizeSquared()/(B.Radius*B.Radius);
            if (T<=0.) continue;
            const double Delta = B.Direction ? B.Strength*B.Direction : FMath::Clamp(B.Target-Z,-B.Strength,B.Strength);
            Z = FMath::Clamp(Z+T*T*Delta,-50.,150.);
        }
        return Z;
    }
};
}

FVector2D FBasin::Rim(double A) const
{
    return (Right*(Half.X*std::cos(A))+Along*(Half.Y*std::sin(A)))*Radius(Shape,bLake,A);
}

double FBasin::Ratio(FVector2D Point) const
{
    const FVector2D D = Point-Centre;
    const double X = FVector2D::DotProduct(D,Right)/Half.X, Y = FVector2D::DotProduct(D,Along)/Half.Y;
    return std::sqrt(X*X+Y*Y)/Radius(Shape,bLake,std::atan2(Y,X));
}

void Decode(const FJsonObject& Document, FTrackDesign& Design, FStringView StockId)
{
    auto& Out = Design.Basins;
    Out.Reset();
    const TArray<TSharedPtr<FJsonValue>>* Items = nullptr;
    Design.Rivers.Reset();
    if (Document.TryGetArrayField(TEXT("rivers"),Items))
        for (const auto& River:*Items)
        {
            bool bFirst=true;
            for (const auto& Value:River->AsArray())
            {
                const auto& O=*Value->AsObject();
                Design.Rivers.Add({{O.GetNumberField(TEXT("x")),O.GetNumberField(TEXT("y"))},
                    O.GetNumberField(TEXT("width"))*.5,bFirst});
                bFirst=false;
            }
        }
    bool bClear = true;
    if (Document.TryGetArrayField(TEXT("props"),Items))
    {
        const FSoil Soil(Document);
        for (const auto& Item : *Items)
        {
            const auto& O = *Item->AsObject();
            const auto Kind = O.GetStringField(TEXT("kind")).ToLower();
            const bool bLake = Kind==TEXT("lake");
            const FVector2D P(O.GetNumberField(TEXT("x")),O.GetNumberField(TEXT("y")));
            const bool bWater = bLake || Kind==TEXT("pond");
            double W = bWater ? (bLake ? 152. : 46.) : 136.;
            double H = bWater ? (bLake ? 94. : 32.) : 76.;
            // Optional dimensions may be explicit JSON null in portable files.
            if (O.HasTypedField<EJson::Number>(TEXT("width"))) W = O.GetNumberField(TEXT("width"));
            if (O.HasTypedField<EJson::Number>(TEXT("length"))) H = O.GetNumberField(TEXT("length"));
            if ((P-FVector2D(34.,8.)).Size()<94.+.5*std::hypot(W,H)) bClear = false;
            if (!bWater) continue;
            FBasin B;
            B.Centre = P;
            B.Half = {.5*W,.5*H};
            B.bLake = bLake;
            const double Angle = FMath::DegreesToRadians(O.GetNumberField(TEXT("angle")));
            B.Right = {std::cos(Angle),-std::sin(Angle)};
            B.Along = {B.Right.Y,-B.Right.X};
            FString Shape;
            if (O.TryGetStringField(TEXT("shape"),Shape))
            {
                const TCHAR* Names[] = {TEXT("classic"),TEXT("round"),TEXT("crescent"),TEXT("bay"),TEXT("long"),TEXT("twin"),TEXT("elbow")};
                for (int32 I=0; I<UE_ARRAY_COUNT(Names); ++I)
                    if (Shape.Equals(Names[I],ESearchCase::IgnoreCase)) B.Shape = EShape(I);
            }
            const double Centre = Soil.Height(P);
            double Lowest = Centre, Sum = 0.;
            for (int32 I=0; I<24; ++I)
            {
                const double Z = Soil.Height(P+B.Rim(I*UE_DOUBLE_TWO_PI/24.));
                Lowest = FMath::Min(Lowest,Z);
                Sum += Z;
            }
            B.Surface = Datum+std::round(100.*FMath::Min3(Centre,Lowest+.6,Sum/24.))/100.-.5;
            Out.Add(B);
        }
    }
    // Factory Silver has no prop or venue ID in a portable copy. A display
    // name cannot identify it. Match three distinct original map stations
    // so a renamed copy retains the lake through local edits and reloads.
    if (!bClear || Document.HasTypedField<EJson::Object>(TEXT("land")) ||
        (Document.TryGetArrayField(TEXT("sculpt"),Items) && !Items->IsEmpty()) ||
        (Document.TryGetArrayField(TEXT("rivers"),Items) && !Items->IsEmpty())) return;
    if (StockId.IsEmpty())
    {
        if (Document.HasTypedField<EJson::String>(TEXT("venueId"))) return;
        const FVector2D Stations[] = {{-408.,222.},{365.,222.},{461.,-107.},{16.,-259.},{-473.,-112.}};
        int32 Matches = 0;
        for (const auto& Station : Stations)
            if (Design.Points.ContainsByPredicate([&](const FTrackKnot& K)
                { return (FVector2D(K.X,K.Y)-Station).SizeSquared()<=1.; })) ++Matches;
        if (Matches<3) return;
    }
    else if (StockId!=TEXT("SilverBasin")) return;
    Out.Add({{34.,8.},{76.,47.},{1.,0.},{0.,-1.},EShape::Classic,true,true,Datum-.26});
}

TArray<FBasin> Fit(const TArray<FBasin>& Source, const TArray<FRacePoint>& Road,
                   FVector2D& Low, FVector2D& High)
{
    TArray<FBasin> Active;
    const FVector2D Min = Low, Max = High;
    for (const FBasin& B : Source)
    {
        if (B.bDecorative && (Road.IsEmpty() || Road.Last().DistanceM<=100.)) continue;
        // A remote prop must not shrink a circuit to a few grid cells.
        const double Reach = B.Half.Size()+96.;
        if (B.Centre.X<Min.X-Reach-600. || B.Centre.X>Max.X+Reach+600. ||
            B.Centre.Y<Min.Y-Reach-600. || B.Centre.Y>Max.Y+Reach+600.) continue;
        // Give edited roads and pits precedence. Keep the source prop so
        // undoing the conflicting edit immediately restores its whole basin.
        // Test the actual shoreline segments so a road can skirt a cove
        // inside the footprint rectangle. Keep 4.4 m of runoff, 4 m of
        // verge and another 2.6 m for interpolation and a narrow bank.
        FVector2D Edge[128];
        for (int32 I=0; I<128; ++I) Edge[I] = B.Rim(I*UE_DOUBLE_TWO_PI/128.);
        double BankReach = B.BankReach;
        bool bBlocked = false;
        for (const auto& P : Road)
        {
            const FVector2D D = FVector2D(P.X,P.Y)-B.Centre;
            const double RadiusM = B.Half.GetMax()+P.HalfWidth+9.+BankReach;
            if (D.SizeSquared()>RadiusM*RadiusM) continue;
            if (B.Ratio({P.X,P.Y})<=1.) { bBlocked = true; break; }
            double Best = RadiusM*RadiusM;
            for (int32 I=0; I<128; ++I)
            {
                const auto Delta = Edge[(I+1)%128]-Edge[I];
                const auto V = D-Edge[I];
                const double T = FMath::Clamp(FVector2D::DotProduct(V,Delta)/Delta.SizeSquared(),0.,1.);
                Best = FMath::Min(Best,(V-Delta*T).SizeSquared());
            }
            const double Clear = std::sqrt(Best)-P.HalfWidth;
            if (Clear<11.) { bBlocked = true; break; }
            BankReach = FMath::Min(BankReach,Clear-9.);
        }
        // Preserve all source records, including overlapping custom ponds,
        // but never draw two coincident planes. The first valid site wins.
        if (bBlocked || Active.ContainsByPredicate([&](const FBasin& Other)
        {
            if ((Other.Centre-B.Centre).Size()>Other.Half.GetMax()+B.Half.GetMax()) return false;
            if (Other.Ratio(B.Centre)<=1. || B.Ratio(Other.Centre)<=1.) return true;
            for (int32 I=0; I<128; ++I)
                if (Other.Ratio(B.Centre+Edge[I])<=1. ||
                    B.Ratio(Other.Centre+Other.Rim(I*UE_DOUBLE_TWO_PI/128.))<=1.) return true;
            return false;
        })) continue;
        Active.Add_GetRef(B).BankReach = BankReach;
        Low.X = FMath::Min(Low.X,B.Centre.X-Reach);
        Low.Y = FMath::Min(Low.Y,B.Centre.Y-Reach);
        High.X = FMath::Max(High.X,B.Centre.X+Reach);
        High.Y = FMath::Max(High.Y,B.Centre.Y+Reach);
    }
    return Active;
}

bool Occupied(const TArray<FBasin>& Water, FVector2D P, double Margin)
{
    for (const auto& B : Water)
    {
        const double Limit = B.Half.GetMax()+Margin;
        if ((P-B.Centre).SizeSquared()>Limit*Limit) continue;
        if (B.Ratio(P)<=1.+Margin/B.Half.GetMin()) return true;
    }
    return false;
}

bool FRiverField::Near(FVector2D P, double Margin) const
{
    if (Depth.IsEmpty()) return false;
    const int32 X=FMath::RoundToInt((P.X-Origin.X)/Step), Y=FMath::RoundToInt((P.Y-Origin.Y)/Step);
    return X>=0 && Y>=0 && X<Columns && Y<Rows && Depth[Y*Columns+X]>=-Margin-.71*Step;
}

FRiverField PaintRivers(const TArray<FRiverKnot>& Knots,const AWorkshopTerrain& Site,
    const TArray<FBasin>& Water,FVector2D Origin,int32 Grid,double Cell)
{
    FRiverField Field;
    if (Knots.IsEmpty()) return Field;
    FVector2D Low(Knots[0].P), High(Low);
    double Target=4., StampArea=0.;
    const FRiverKnot* Previous=nullptr;
    for (const auto& K:Knots)
    {
        const double R=K.Radius+24.;
        Low.X=FMath::Min(Low.X,K.P.X-R); Low.Y=FMath::Min(Low.Y,K.P.Y-R);
        High.X=FMath::Max(High.X,K.P.X+R); High.Y=FMath::Max(High.Y,K.P.Y+R);
        Target=FMath::Min(Target,K.Radius*.6);
        if (!K.bFirst && Previous)
        {
            const double Width=2.*FMath::Max(K.Radius,Previous->Radius)+32.;
            StampArea+=Width*Width*FMath::Max(4,FMath::CeilToInt((K.P-Previous->P).Size()*.25));
        }
        Previous=&K;
    }
    // Subdivide complete terrain cells, preserving both triangle diagonals.
    // Bound a hostile or remote import without moving the editor terrain.
    auto Lower=[&](double X){ return FMath::Clamp(FMath::FloorToInt(X/Cell),0,Grid-1); };
    auto Upper=[&](double X){ return FMath::Clamp(FMath::CeilToInt(X/Cell),0,Grid-1); };
    const int32 X0=Lower(Low.X-Origin.X), Y0=Lower(Low.Y-Origin.Y);
    const int32 W=Upper(High.X-Origin.X)-X0, H=Upper(High.Y-Origin.Y)-Y0;
    if (W<=0 || H<=0) return Field;
    // A long, repeatedly folded channel must not force tiny texels over
    // thousands of broad strokes. Reduce resolution for expensive imports.
    const double Budget=std::sqrt(StampArea/900000.);
    const int32 Desired=Budget>Target ? FMath::FloorToInt(Cell/Budget) : FMath::CeilToInt(Cell/Target);
    const int32 N=FMath::Clamp(Desired,1,512/FMath::Max(W,H));
    const double Step=Field.Step=Cell/N;
    Field.Origin=Origin+FVector2D(X0,Y0)*Cell;
    Field.Rows=H*N+1;
    Field.Columns=W*N+1;
    Field.Depth.Init(-1000000.f,Field.Columns*Field.Rows);
    auto Stamp=[&](FVector2D A,FVector2D B,double R,double S,bool bRoad)
    {
        const FVector2D AB=B-A;
        const double Inv=1./FMath::Max(AB.SizeSquared(),1.e-10);
        const double Pad=FMath::Max(R,S)+2.*Step+(bRoad ? 0. : 12.);
        const int32 X=FMath::Max(0,FMath::CeilToInt((FMath::Min(A.X,B.X)-Pad-Field.Origin.X)/Step));
        const int32 Y=FMath::Max(0,FMath::CeilToInt((FMath::Min(A.Y,B.Y)-Pad-Field.Origin.Y)/Step));
        const int32 EndX=FMath::Min(Field.Columns-1,FMath::FloorToInt((FMath::Max(A.X,B.X)+Pad-Field.Origin.X)/Step));
        const int32 EndY=FMath::Min(Field.Rows-1,FMath::FloorToInt((FMath::Max(A.Y,B.Y)+Pad-Field.Origin.Y)/Step));
        if (X>EndX || Y>EndY) return;
        for (int32 J=Y; J<=EndY; ++J)
        for (int32 I=X; I<=EndX; ++I)
        {
            const int32 K=J*Field.Columns+I;
            auto& Depth=Field.Depth[K];
            if (bRoad && Depth< -2.*Step) continue;
            const FVector2D D=Field.Origin+FVector2D(I,J)*Step-A;
            const double T=FMath::Clamp(FVector2D::DotProduct(D,AB)*Inv,0.,1.);
            const float Inside=float(FMath::Lerp(R,S,T)-(D-AB*T).Size());
            Depth=bRoad ? FMath::Min(Depth,-Inside) : FMath::Max(Depth,Inside);
        }
    };
    // Core/Watercourse.Sample. Bound each tangent by its shorter chord.
    auto Tangent=[&](int32 I)
    {
        if (Knots[I].bFirst) return Knots[I+1].P-Knots[I].P;
        const auto A=Knots[I].P-Knots[I-1].P;
        if (I+1==Knots.Num() || Knots[I+1].bFirst) return A;
        const auto B=Knots[I+1].P-Knots[I].P;
        return (A.GetSafeNormal()+B.GetSafeNormal())*(.5*FMath::Min(A.Size(),B.Size()));
    };
    for (int32 I=1; I<Knots.Num(); ++I)
    {
        const auto& A=Knots[I-1];
        const auto& B=Knots[I];
        if (B.bFirst) continue;
        const auto U=Tangent(I-1), V=Tangent(I);
        const int32 Count=FMath::Max(4,FMath::CeilToInt((A.P-B.P).Size()*.25));
        auto From=A.P;
        double R=A.Radius;
        for (int32 J=1; J<=Count; ++J)
        {
            const double T=double(J)/Count, S=1.-T;
            const auto To=A.P+(B.P-A.P)*(T*T*(3.-2.*T))+(U*S-V*T)*(S*T);
            const double Radius=FMath::Lerp(A.Radius,B.Radius,T);
            Stamp(From,To,R,Radius,false);
            From=To;
            R=Radius;
        }
    }
    // DecorationField.Deck reserves the driving surface. Also cover this
    // renderer's kerbs, runoff and the entire connecting pit apron.
    auto Limit=[&](const FRacePoint& P)
    {
        return FMath::Max(P.HalfWidth+8.4,Site.Pit.Offset(P.DistanceM,P.HalfWidth)+5.)+.72*Step;
    };
    for (int32 I=1; I<Site.Path.Num(); ++I)
    {
        const auto& A=Site.Path[I-1];
        const auto& B=Site.Path[I];
        Stamp({A.X,A.Y},{B.X,B.Y},Limit(A),Limit(B),true);
    }
    if (!Water.IsEmpty())
        for (int32 K=0; K<Field.Depth.Num(); ++K)
            if (Field.Depth[K]>-Step && Occupied(Water,Field.Point(K),Step))
                Field.Depth[K]=float(-Step);
    return Field;
}

TArray<float> Carve(const TArray<FBasin>& Water, TArray<double>& Land, int32 Grid, double Cell, double X0, double Y0)
{
    if (Water.IsEmpty()) return {};
    TArray<float> Anchor;
    Anchor.Init(0.f,Land.Num());
    for (const auto& B : Water)
    {
        const double RadiusM = std::sqrt(B.Half.X*B.Half.Y);
        const double MaxDepth = FMath::Clamp(B.Half.GetMin()*.085,2.4,6.8);
        const double Reach = B.Half.GetMax()+100.;
        auto Index = [Grid,Cell](double X) { return FMath::Clamp(FMath::RoundToInt(X/Cell),0,Grid-1); };
        const int32 Right = Index(B.Centre.X-X0+Reach), Bottom = Index(B.Centre.Y-Y0+Reach);
        const int32 Left = Index(B.Centre.X-X0-Reach), Top = Index(B.Centre.Y-Y0-Reach);
        for (int32 J=Top; J<=Bottom; ++J)
        for (int32 I=Left; I<=Right; ++I)
        {
            const int32 K = J*Grid+I;
            const double R = B.Ratio({X0+Cell*I,Y0+Cell*J});
            const double D = (R-1.)*RadiusM;
            if (D>88.) continue;
            if (D<=0.)
            {
                const double Z = B.Surface-.95*(1.-FMath::SmoothStep(.80,1.,R))-
                    (MaxDepth-.95)*(1.-FMath::SmoothStep(.14,.86,R));
                Land[K] = Anchor[K]>=1.f ? FMath::Min(Z,Land[K]) : Z;
                Anchor[K] = 1.f;
            }
            else if (Anchor[K]<1.f)
            {
                // Match the protected bank in TerrainHeightField. The road
                // still cuts the ground below asphalt via its seat ceiling.
                const float Keep = float(1.-FMath::SmoothStep(1.,1.18,R));
                Anchor[K] = FMath::Max(Anchor[K],Keep);
                const double Bank = B.Surface+.95*FMath::SmoothStep(0.,14.,D);
                Land[K] = FMath::Lerp(Bank,Land[K],FMath::SmoothStep(14.,88.,D));
            }
        }
        // Keep every triangle touching the inner bank below the surface,
        // even at the tight inlets of small ponds on a coarse editor grid.
        const int32 N = FMath::Clamp(FMath::CeilToInt(24.*B.Half.GetMax()/Cell),96,2048);
        for (int32 I=0; I<N; ++I)
        {
            const FVector2D P = B.Centre+B.Rim(I*UE_DOUBLE_TWO_PI/N);
            const int32 X = FMath::FloorToInt((P.X-X0)/Cell), Y = FMath::FloorToInt((P.Y-Y0)/Cell);
            for (int32 V=Y; V<=Y+1; ++V)
            for (int32 U=X; U<=X+1; ++U)
            {
                if (U<0 || U>=Grid || V<0 || V>=Grid) continue;
                const int32 K = V*Grid+U;
                Land[K] = FMath::Min(Land[K],B.Surface-.12);
                Anchor[K] = 1.f;
            }
        }
    }
    return Anchor;
}

namespace
{
struct FLayer
{
    TArray<FVector> P,N;
    TArray<FVector2D> UV;
    TArray<FColor> Colors;
    TArray<int32> Indices;

    int32 Add(FVector2D Point, double Z, FColor Tint, FVector Normal = FVector::UpVector)
    {
        UV.Add(Point);
        Colors.Add(Tint);
        N.Add(Normal);
        return P.Emplace(Point.X*100.,Point.Y*100.,Z*100.);
    }

    void Submit(UProceduralMeshComponent& Mesh, int32 Section) const
    {
        if (P.IsEmpty())
        {
            if (Mesh.GetProcMeshSection(Section)) Mesh.ClearMeshSection(Section);
            return;
        }
        // Lake/pond mixtures can change indices with the same vertex count.
        Mesh.CreateMeshSection(Section,P,Indices,N,UV,Colors,{},false);
    }
};

FColor Tint(int32 Hex, float Fetch=1.f)
{
    const FColor RGB(uint8(Hex>>16),uint8(Hex>>8),uint8(Hex),255);
    auto Linear = FLinearColor::FromSRGBColor(RGB);
    // Keep reflected sky readable in the shallow water under full sunlight.
    Linear *= FLinearColor(.32f,.17f,.12f,1.f);
    Linear.A = Fetch;
    return Linear.ToFColor(false);
}

// Clip each painted triangle against the shore. Intersections lie on
// the terrain itself, including on steep slopes and at edited road cuts.
void DrawRivers(const FRiverField& Field,AWorkshopTerrain& Site,FLayer& Film)
{
    if (Field.Depth.IsEmpty()) return;
    const auto& D=Field.Depth;
    TArray<int32> Vertices;
    Vertices.Init(INDEX_NONE,D.Num());
    const FColor Bank=Tint(0x756849,.04f), Pool=Tint(0x27494f,.57f), Deep=Tint(0x1e3c4b,.72f);
    auto Add=[&](FVector2D P,FColor TintColor)
    {
        return Film.Add(P,Site.GroundZMetres(P.X,P.Y)+.025,TintColor);
    };
    auto Triangle=[&](int32 A,int32 B,int32 C)
    {
        if (D[A]<=0.f && D[B]<=0.f && D[C]<=0.f) return;
        int32 V[4], Count=0, Last=C;
        for (int32 K : {A,B,C})
        {
            if (D[K]*D[Last]<0.f)
            {
                const double T=double(D[K])/(double(D[K])-D[Last]);
                V[Count++]=Add(Field.Point(K)+(Field.Point(Last)-Field.Point(K))*T,Bank);
            }
            if (D[K]>=0.f)
            {
                auto& Vertex=Vertices[K];
                if (Vertex==INDEX_NONE)
                    Vertex=Add(Field.Point(K),D[K]<1.f ? Bank : D[K]<8.f ? Pool : Deep);
                V[Count++]=Vertex;
            }
            Last=K;
        }
        Film.Indices.Append({V[0],V[1],V[2]});
        if (Count==4) Film.Indices.Append({V[0],V[2],V[3]});
    };
    const int32 W=Field.Columns;
    for (int32 Y=1; Y<Field.Rows; ++Y)
    for (int32 X=1; X<W; ++X)
    {
        const int32 K=Y*W+X;
        Triangle(K-W-1,K-1,K-W);
        Triangle(K-W,K-1,K);
    }
}
}

void Draw(const TArray<FBasin>& Water, const FRiverField& Rivers,
          AWorkshopTerrain& Site, UProceduralMeshComponent& Mesh, double Cell)
{
    FLayer Film, Bank;
    for (const auto& B : Water)
    {
        const int32 Count = B.bLake ? 128 : 88;
        const double Z = B.Surface;
        const float Wave = B.bLake ? .72f : .28f;
        const FColor Deep = Tint(B.bLake ? 0x1e3c4b : 0x24454b,Wave);
        const FColor Mid = Tint(B.bLake ? 0x27494f : 0x2b484d,Wave*.76f);
        const FColor Shelf = Tint(B.bLake ? 0x3c5a51 : 0x3d564e,Wave*.46f);
        const FColor Shore = Tint(B.bLake ? 0x556451 : 0x505e4a,.07f);
        const int32 Centre = Film.Add(B.Centre,Z,Deep);
        const int32 First = Bank.P.Num();
        for (int32 I=0; I<Count; ++I)
        {
            const double A = I*UE_DOUBLE_TWO_PI/Count;
            const auto Rim = B.Rim(A);
            const double ShelfBreak = .06*std::sin(5.*A)+.035*std::sin(12.*A+.6);
            const int32 K = Film.Add(B.Centre+Rim*(.39+ShelfBreak),Z,Deep);
            Film.Add(B.Centre+Rim*(.68+ShelfBreak*.8),Z,Mid);
            Film.Add(B.Centre+Rim*(.86+ShelfBreak*.5),Z,Shelf);
            Film.Add(B.Centre+Rim*.95,Z,Shore);
            Film.Add(B.Centre+Rim*1.012,Z,Shore);
            const int32 Next = I+1<Count ? K+5 : Centre+1;
            Film.Indices.Append({Centre,K,Next});
            for (int32 J=0; J<4; ++J)
                Film.Indices.Append({K+J,K+J+1,Next+J,Next+J,K+J+1,Next+J+1});

            const auto D = Rim.GetSafeNormal();
            const auto Edge = B.Centre+Rim;
            const double Span = FMath::Min3(Cell*1.8,Rim.Size()*.46,B.BankReach);
            const auto Outer = Edge+D*Span;
            const double Lift = .18+.06*std::sin(7.*A+.4)+.04*std::sin(23.*A);
            const FVector Normal = FVector(-.24*D.X,-.24*D.Y,1.).GetSafeNormal();
            const int32 Base = Bank.Add(B.Centre+Rim*.954,Z-.085,FColor(90,60,54),Normal);
            Bank.Add(Edge,Z+.04,FColor(146,85,66),Normal);
            Bank.Add(Edge+D*FMath::Min(1.7,Span*.4),Z+Lift,FColor(180,141,100),Normal);
            Bank.Add(Outer,Site.GroundZMetres(Outer.X,Outer.Y)-.21,FColor(176,202,165));
            const int32 Link = I+1<Count ? Base+4 : First;
            for (int32 J=0; J<3; ++J)
                Bank.Indices.Append({Base+J,Base+J+1,Link+J,Link+J,Base+J+1,Link+J+1});
        }

        // Tufts root in the damp margin. Fixed stations keep the shoreline
        // motionless while dragging an unrelated corner.
        FRandomStream Random(491+FMath::RoundToInt(7.*B.Centre.X-B.Centre.Y));
        for (int32 I=0; I<Count; ++I)
        {
            const double A = I*UE_DOUBLE_TWO_PI/Count;
            if (std::sin(6.*A+.25)+std::sin(11.*A)<.7) continue;
            for (int32 J=0; J<7; ++J)
            {
                const auto D = B.Rim(A+Random.FRandRange(-.024f,.024f));
                const auto Stem = B.Centre+D*Random.FRandRange(.978f,1.008f);
                const FVector2D Half = FVector2D(-D.Y,D.X).GetSafeNormal()*Random.FRandRange(.021f,.06f);
                const auto Top = Stem+FVector2D(Random.FRandRange(.04f,.29f),Random.FRandRange(-.19f,.15f));
                const int32 K = Bank.Add(Stem-Half,Z-.06,FColor(82,109,66));
                Bank.Add(Stem+Half,Z-.06,FColor(96,123,71));
                Bank.Add(Top,Z+Random.FRandRange(.41f,1.10f),J%3 ? FColor(191,203,119) : FColor(236,188,121));
                Bank.Indices.Append({K,K+1,K+2,K+2,K+1,K});
            }
        }
    }
    DrawRivers(Rivers,Site,Film);
    Film.Submit(Mesh,8);
    Bank.Submit(Mesh,9);
}
}
