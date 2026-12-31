#include "TrackLabCircuit.h"
#include "TrackLabRidges.h"

#include "Components/InstancedStaticMeshComponent.h"
#include "Materials/Material.h"
#include "Materials/MaterialInstanceDynamic.h"
#include "ProceduralMeshComponent.h"
#include "RaceRoute.h"

namespace TrackLab::Circuit
{
constexpr FRaceRoute Indy{false}, GrandPrix{true};
constexpr int32 NX = 361, NY = 391;
constexpr double X0 = -580., Y0 = -380., Cell = 4.;
constexpr double RepeatM = 4.;

struct FSheet
{
    TArray<FVector> Vertices, Normals;
    TArray<FVector2D> UV0;
    TArray<FLinearColor> Colors;
    TArray<int32> Indices;
    TArray<uint8> Kerbs; // temporary per-triangle kerb facets for paint sections

    // Vertices arrive in metres, ordered from left to right then down the track.
    void Quad(FVector A, FVector B, FVector C, FVector D, FVector2D TA, FVector2D TB, FVector2D TC, FVector2D TD,
              bool bWorldUV = false)
    {
        const int32 I = Vertices.Num();
        const FVector N = FVector::CrossProduct(C + D - A - B, B + D - A - C).GetSafeNormal();
        Vertices.Append({100. * A, 100. * B, 100. * C, 100. * D});
        Normals.Append({N, N, N, N});
        // Use the same tile origin across the entire quad. The default half
        // precision UV buffer would otherwise quantise V to metres on the GP.
        const double Base = bWorldUV ? 0. : RepeatM*std::round((TA.Y+TB.Y+TC.Y+TD.Y)*.25/RepeatM);
        TA.Y -= Base;
        TB.Y -= Base;
        TC.Y -= Base;
        TD.Y -= Base;
        UV0.Append({TA, TB, TC, TD});
        // A tapered pit entry or exit ends in one triangle.
        if (A != B) Indices.Append({I, I+1, I+2});
        if (C != D) Indices.Append({I+2, I+1, I+3});
    }

    void Verge(FVector A, FVector B, FVector C, FVector D)
    {
        Quad(A,B,C,D,{A.X,A.Y},{B.X,B.Y},{C.X,C.Y},{D.X,D.Y},true);
    }

    int32 Submit(UProceduralMeshComponent* Mesh, const TCHAR* Name, FLinearColor Color, bool bSolid) const
    {
        const FString Path = FString::Printf(TEXT("/Game/Inspection/Range/%s.%s"), Name, Name);
        auto* Material = LoadObject<UMaterialInterface>(nullptr, *Path, nullptr, LOAD_NoWarn | LOAD_Quiet);
        if (!Material)
        {
            auto* Basic = LoadObject<UMaterialInterface>(nullptr,
                TEXT("/Engine/BasicShapes/BasicShapeMaterial.BasicShapeMaterial"));
            if (Basic)
            {
                auto* Tint = UMaterialInstanceDynamic::Create(Basic, Mesh);
                Tint->SetVectorParameterValue(TEXT("Color"), Color);
                Material = Tint;
            }
            else Material = UMaterial::GetDefaultMaterial(MD_Surface);
        }
        const int32 Index = Mesh->GetNumSections();
        Mesh->CreateMeshSection_LinearColor(Index, Vertices, Indices, Normals, UV0, Colors, {}, bSolid);
        Mesh->SetMaterial(Index, Material);
        return Index;
    }
};

FVector Edge(const FRacePoint& P, double Offset, double Lift = 0.)
{
    return FVector(P.X - std::sin(P.YawRad) * Offset, P.Y + std::cos(P.YawRad) * Offset,
                   P.Z - std::tan(P.BankRad) * Offset + Lift);
}

// The two source layouts have slightly different knots through the junctions.
// Only add the GP pavement outside the Indy left edge, meeting it at its height.
struct FSection
{
    FRacePoint P;
    double R;
    FVector Right;
    FVector2D Origin, Across{1.,0.};

    FVector2D UV(double Offset) const { return Origin + Across * Offset; }

    FSection(const FRaceRoute& Route, double S) : P(Route.Sample(S)), R(P.HalfWidth), Right(Edge(P, R))
    {
        const double Length = Route.LengthM();
        const double Period = RepeatM*std::round(Length/RepeatM);
        Origin = FVector2D(0.,S*Period/Length);
        if (!Route.bGP || (S > Route.SplitM()+130. && S < Route.MergeM()-210.)) return;
        FRacePoint Join = Indy.Project(Right.X, Right.Y);
        if (Join.OffsetM > -Join.HalfWidth)
        {
            const FVector Left = Edge(P, -R);
            const FRacePoint L = Indy.Project(Left.X, Left.Y);
            const double Fraction = FMath::Clamp((-L.HalfWidth-L.OffsetM) / (Join.OffsetM-L.OffsetM), 0., 1.);
            R *= 2. * Fraction - 1.;
            Right = Edge(P, R);
            Join = Indy.Project(Right.X, Right.Y);
            Right.Z = Join.Z;
        }
        // At a physical fork, continue the Indy coordinate system over the
        // adjoining wedge, then ease back to GP lateral and longitudinal UVs.
        const double Blend = 1.-FMath::SmoothStep(0.,24.,-Join.OffsetM-Join.HalfWidth);
        const double IndyPeriod = RepeatM*std::round(Indy.LengthM()/RepeatM);
        const double Extra = S > .5*(Route.SplitM()+Route.MergeM()) ? Period-IndyPeriod : 0.;
        const FVector2D Seam(Join.OffsetM,Join.DistanceM*IndyPeriod/Indy.LengthM()+Extra);
        const double Turn = P.YawRad-Join.YawRad;
        const FVector2D Axis(std::cos(Turn),-std::sin(Turn));
        Across = Across*(1.-Blend)+Axis*Blend;
        Origin = Origin*(1.-Blend)+(Seam-Axis*R)*Blend;
    }
};

void Band(FSheet& Sheet, const FSection& A, const FSection& B, double L, double R, double Lift)
{
    Sheet.Quad(Edge(A.P,L,Lift), Edge(A.P,R,Lift), Edge(B.P,L,Lift), Edge(B.P,R,Lift),
               A.UV(L), A.UV(R), B.UV(L), B.UV(R));
}

void Paint(FSheet& Sheet, double S0, double S1, double L, double R, double Lift)
{
    Band(Sheet,FSection(Indy,S0),FSection(Indy,S1),L,R,Lift);
}

// A single terrain grid surrounds both routes. Nearby vertices follow the grade
// and bank, then blend into a low-frequency interpolation of the surveyed road.
struct FGroundSample
{
    double Nearest2 = 1.e20, NearZ = 0., Ceiling = 1.e20, Sum = 0., Weight = 0.;
};

void Landscape(FSheet& Grass, TArray<float>& Terrain)
{
    TArray<FGroundSample> Grid;
    Grid.SetNum(NX * NY);
    for (const FRaceRoute Route : {Indy, GrandPrix})
    {
        const double End = Route.bGP ? Route.MergeM() : Route.LengthM();
        for (double S = Route.bGP ? Route.SplitM() : 0.; S < End; S += 4.)
        {
            const FRacePoint P = Route.Sample(S);
            const int32 IX = FMath::RoundToInt((P.X-X0)/Cell), IY = FMath::RoundToInt((P.Y-Y0)/Cell);
            const double C = std::cos(P.YawRad), T = std::sin(P.YawRad), Bank = std::tan(P.BankRad);
            for (int32 J = FMath::Max(0, IY-32); J <= FMath::Min(NY-1, IY+32); ++J)
            for (int32 I = FMath::Max(0, IX-32); I <= FMath::Min(NX-1, IX+32); ++I)
            {
                const double X = X0 + I*Cell - P.X, Y = Y0 + J*Cell - P.Y;
                const double D2 = X*X + Y*Y;
                if (D2 >= 128.*128.) continue;
                auto& G = Grid[J*NX+I];
                const double W = FMath::Square((1. - D2/(128.*128.)) / (D2 + 256.));
                G.Sum += W*P.Z;
                G.Weight += W;
                const double Z = P.Z + P.Grade*(C*X + T*Y) - Bank*(C*Y - T*X);
                // Where the ribbons approach, a nearer but higher road must
                // never raise the ground through its lower neighbour.
                if (D2 < 14.*14.) G.Ceiling = FMath::Min(G.Ceiling, Z);
                if (D2 < G.Nearest2)
                {
                    G.Nearest2 = D2;
                    G.NearZ = Z;
                }
            }
        }
    }
    Terrain.SetNum(NX*NY);
    for (int32 J = 0; J < NY; ++J)
    for (int32 I = 0; I < NX; ++I)
    {
        const int32 K = J*NX+I;
        const auto& G = Grid[K];
        const double X = X0+I*Cell, Y = Y0+J*Cell;
        const double D = std::sqrt(G.Nearest2);
        const double Hills = 17.+6.*std::sin(X*.017)*std::cos(Y*.021);
        const double FarZ = FMath::Lerp(G.Weight > 0. ? G.Sum / G.Weight : Hills, Hills, FMath::SmoothStep(60., 125., D));
        const double Z = FMath::Lerp(G.NearZ-.13, FarZ, FMath::SmoothStep(13., 46., D));
        Terrain[K] = static_cast<float>(FMath::Min(Z, G.Ceiling-.08));
        Grass.Vertices.Add(FVector(X,Y,Terrain[K])*100.);
        Grass.UV0.Add(FVector2D(X,Y));
        if (I && J) Grass.Indices.Append({K-NX-1, K-1, K-NX, K-NX, K-1, K});
    }
    for (int32 J = 0; J < NY; ++J)
    for (int32 I = 0; I < NX; ++I)
    {
        const int32 K = J*NX+I;
        const double DX = Terrain[K+(I+1<NX)] - Terrain[K-(I>0)];
        const double DY = Terrain[K+NX*(J+1<NY)] - Terrain[K-NX*(J>0)];
        Grass.Normals.Add(FVector(-DX, -DY, 2.*Cell).GetSafeNormal());
    }
}
}

void ATrackLabCircuit::NearbyBarriers(const TrackLab::FRaceDynamics& Car, TArray<TrackLab::FRaceBarrier>& Out) const
{
    Out.Reset();
    Safety.Nearby(Car,[&](const TrackLab::FRaceBarrier& Box) { Out.Add(Box); });
}

ATrackLabCircuit::ATrackLabCircuit()
{
    auto* Surface = CreateDefaultSubobject<UProceduralMeshComponent>(TEXT("BrandsHatch"));
    Surface->SetCanEverAffectNavigation(false);
    Surface->SetCollisionProfileName(TEXT("BlockAll"));
    Surface->bUseComplexAsSimpleCollision = true;
    Surface->bUseAsyncCooking = true;
    RootComponent = Surface;
}

double ATrackLabCircuit::GroundZMetres(double X, double Y) const
{
    using namespace TrackLab::Circuit;
    if (Terrain.IsEmpty()) return 0.;
    const double U = FMath::Clamp((X-X0)/Cell, 0., double(NX-1));
    const double V = FMath::Clamp((Y-Y0)/Cell, 0., double(NY-1));
    const int32 I = FMath::Min(int32(U), NX-2), J = FMath::Min(int32(V), NY-2);
    const int32 K = J*NX+I;
    const double A = U-I, B = V-J;
    if (A+B <= 1.) return (1.-A-B)*Terrain[K]+A*Terrain[K+1]+B*Terrain[K+NX];
    return (A+B-1.)*Terrain[K+NX+1]+(1.-A)*Terrain[K+NX]+(1.-B)*Terrain[K+1];
}

// Reuse the terrain's four-metre grid. Each link addresses the original
// procedural mesh indices, without copying its vertex buffers or cooking traces.
void ATrackLabCircuit::IndexSurface(int32 Section, int32 Start, int32 End, const TArray<uint8>* Kerbs)
{
    using namespace TrackLab::Circuit;
    const auto* Sheet = CastChecked<UProceduralMeshComponent>(GetRootComponent())->GetProcMeshSection(Section);
    check(Section>=0 && Section<8 && End<=Sheet->ProcIndexBuffer.Num());
    for (int32 I=Start; I<End; I+=3)
    {
        const FVector& A = Sheet->ProcVertexBuffer[Sheet->ProcIndexBuffer[I]].Position;
        const FVector& B = Sheet->ProcVertexBuffer[Sheet->ProcIndexBuffer[I+1]].Position;
        const FVector& C = Sheet->ProcVertexBuffer[Sheet->ProcIndexBuffer[I+2]].Position;
        const FVector Low = A.ComponentMin(B).ComponentMin(C)*.01;
        const FVector High = A.ComponentMax(B).ComponentMax(C)*.01;
        const int32 MinX = FMath::Max(0,FMath::FloorToInt((Low.X-X0)/Cell));
        const int32 MinY = FMath::Max(0,FMath::FloorToInt((Low.Y-Y0)/Cell));
        const int32 MaxX = FMath::Min(NX-1,FMath::FloorToInt((High.X-X0)/Cell));
        const int32 MaxY = FMath::Min(NY-1,FMath::FloorToInt((High.Y-Y0)/Cell));
        // Pack four facet bits above the three section bits. No extra storage
        // per road link. Zero means plain pavement, paint or grass.
        const int32 Facet = Kerbs && Kerbs->IsValidIndex(I/3) ? (*Kerbs)[I/3] : 0;
        const int32 Face = I*128+Facet*8+Section;
        for (int32 Row=MinY; Row<=MaxY; ++Row)
        for (int32 Col=MinX; Col<=MaxX; ++Col)
        {
            int32& Head = First[Row*NX+Col];
            Head = Links.Add({Face,Head});
        }
    }
}

double ATrackLabCircuit::SurfaceZMetres(double X, double Y, bool* bPaved, TrackLab::FRaceWheel* Wheel) const
{
    using namespace TrackLab::Circuit;
    if (bPaved) *bPaved = false;
    if (Wheel)
    {
        Wheel->Surface = TrackLab::ERaceSurface::Grass;
        Wheel->KerbHeightM = 0.;
    }
    double Z = GroundZMetres(X,Y);
    const int32 I = FMath::FloorToInt((X-X0)/Cell), J = FMath::FloorToInt((Y-Y0)/Cell);
    if (First.IsEmpty() || I<0 || I>=NX || J<0 || J>=NY) return Z;
    auto* Mesh = CastChecked<UProceduralMeshComponent>(GetRootComponent());
    for (int32 K=First[J*NX+I]; K!=INDEX_NONE; K=Links[K].Next)
    {
        const int32 Section = Links[K].Face%8, Index = Links[K].Face/128;
        const auto* Sheet = Mesh->GetProcMeshSection(Section);
        const FVector& A = Sheet->ProcVertexBuffer[Sheet->ProcIndexBuffer[Index]].Position;
        const FVector& B = Sheet->ProcVertexBuffer[Sheet->ProcIndexBuffer[Index+1]].Position;
        const FVector& C = Sheet->ProcVertexBuffer[Sheet->ProcIndexBuffer[Index+2]].Position;
        const double DX = X*100.-A.X, DY = Y*100.-A.Y;
        const double BX = B.X-A.X, BY = B.Y-A.Y, CX = C.X-A.X, CY = C.Y-A.Y;
        const double Det = BX*CY-BY*CX;
        if (std::abs(Det)<1.e-10) continue;
        const double U = (DX*CY-DY*CX)/Det, V = (BX*DY-BY*DX)/Det;
        if (U< -1.e-7 || V< -1.e-7 || U+V>1.0000001) continue;
        const double Height = .01*(A.Z+U*(B.Z-A.Z)+V*(C.Z-A.Z));
        if (Height<Z) continue;
        Z = Height;
        if (bPaved) *bPaved = Section!=VergeSection;
        if (Wheel)
        {
            const int32 Tri = Links[K].Face/8%16-1;
            Wheel->Surface = Tri>=0 ? TrackLab::ERaceSurface::Kerb :
                Section==VergeSection ? TrackLab::ERaceSurface::Grass : TrackLab::ERaceSurface::Asphalt;
            // Quad indices are L,R,L then L,R,R. Interpolate only the
            // raised crown, leaving bank and grade to the road profile.
            const double BandT = U + (Tri%2 ? V : 0.);
            Wheel->KerbHeightM = Tri<0 ? 0. : TrackLab::FRaceRoute::KerbHeightM((Tri/2+BandT)*.5625);
        }
    }
    return Z;
}

TrackLab::FRaceContacts ATrackLabCircuit::Contacts() const
{
    return {this, [](const void* Source, TrackLab::FRaceDynamics& Car)
    {
        const auto* Circuit = static_cast<const ATrackLabCircuit*>(Source);
        const double C = std::cos(Car.YawRad), S = std::sin(Car.YawRad);
        // Project the same hub centres as PositionVehicle, including its
        // road pitch and roll. A high axle on a steep grade can shift cm.
        double Grade = 0., Cross = 0.;
        for (const auto& W : Car.Wheels)
        {
            Grade += .25*W.Grade;
            Cross += .25*W.CrossGrade;
        }
        const double CP = 1./std::sqrt(1.+Grade*Grade), CR = 1./std::sqrt(1.+Cross*Cross);
        for (int32 I=0; I<4; ++I)
        {
            auto& W = Car.Wheels[I];
            const double Setback = std::abs(W.ToeRad)*.25;
            const double Axle = (I<2 ? 1. : -1.)*(.5*Car.Spec.Wheelbase-Setback);
            const double Side = (I%2 ? .5 : -.5)*(Car.Spec.TrackWidth+Setback);
            const double X = W.bWheelReleased ? W.Ground.LocalX :
                CP*(Axle-Grade*CR*(Car.Spec.WheelRadius+Cross*Side));
            const double Y = W.bWheelReleased ? W.Ground.LocalY : CR*(Side-Cross*Car.Spec.WheelRadius);
            Circuit->SurfaceZMetres(Car.X+C*X-S*Y,Car.Y+S*X+C*Y,nullptr,&W);
        }
    }, [](const void* Source, double X, double Y)
    {
        return static_cast<const ATrackLabCircuit*>(Source)->SurfaceZMetres(X,Y);
    }};
}

void ATrackLabCircuit::AddWoodland(UInstancedStaticMeshComponent* Trees) const
{
    using namespace TrackLab::Circuit;
    if (!Trees) return;
    // Break the empty skyline near Brabham Straight with stands beyond the
    // safety fence. Only the cluster centres need nearest-road searches.
    FRandomStream Random(31851);
    TArray<FTransform> Plants;
    Plants.Reserve(220);
    for (int32 I=0; I<22; ++I)
    {
        const double S = (I<8 ? -125.+I*44. : Indy.LengthM()*(I-8)/14.);
        const double Offset = Random.FRandRange(72.f,160.f)*(I<8 || I%2 ? -1. : 1.);
        const auto Centre = Indy.Sample(S,Offset);
        if (std::abs(Indy.Project(Centre.X,Centre.Y).OffsetM)<57. ||
            std::abs(GrandPrix.Project(Centre.X,Centre.Y).OffsetM)<57.) continue;
        const double Twist = Random.FRand()*UE_DOUBLE_TWO_PI;
        for (int32 K=0; K<10; ++K)
        {
            const double Angle = Twist+2.39996323*K;
            const double D = std::sqrt(double(K))*Random.FRandRange(6.f,10.f);
            const double X = Centre.X+D*std::cos(Angle), Y = Centre.Y+.78*D*std::sin(Angle);
            const double Scale = Random.FRandRange(2.85f,4.35f);
            const double Height = Scale*Random.FRandRange(.82f,1.31f);
            Plants.Emplace(FRotator(0.,Random.FRand()*360.,0.),FVector(X,Y,GroundZMetres(X,Y)-.25)*100.,
                           FVector(Scale,Scale,Height));
        }
    }
    if (!Plants.IsEmpty()) Trees->AddInstances(Plants,false,false,false);
}

void ATrackLabCircuit::BeginPlay()
{
    using namespace TrackLab;
    using namespace TrackLab::Circuit;
    Super::BeginPlay();
    FSheet Road, Grass, White, Red, Black, Pit;
    Landscape(Grass, Terrain);
    const int32 VergeStart = Grass.Indices.Num();
    for (const FRaceRoute Route : {Indy, GrandPrix})
    {
        const double Start = Route.bGP ? Route.SplitM() : 0.;
        const double End = Route.bGP ? Route.MergeM() : Route.LengthM();
        const int32 Count = FMath::CeilToInt((End-Start)/1.5);
        FSection A(Route, Start);
        for (int32 N = 1; N <= Count; ++N)
        {
            const FSection B(Route, Start + (End-Start)*N/Count);
            const double Width = A.P.HalfWidth;
            if (A.R > -Width+.001 && B.R > -Width+.001)
            {
                // Narrow triangles retain the cross-slope as the GP branch
                // rolls away from the shared Indy plane.
                const FVector L0 = Edge(A.P,-Width), L1 = Edge(B.P,-Width);
                const FVector Delta0 = (A.Right-L0)*.25, Delta1 = (B.Right-L1)*.25;
                for (int32 Lane = 0; Lane < 4; ++Lane)
                {
                    const double DA = (Width+A.R)*.25, DB = (Width+B.R)*.25;
                    Road.Quad(L0+Delta0*Lane, L0+Delta0*(Lane+1), L1+Delta1*Lane, L1+Delta1*(Lane+1),
                              A.UV(DA*Lane-Width),A.UV(DA*(Lane+1)-Width),
                              B.UV(DB*Lane-Width),B.UV(DB*(Lane+1)-Width));
                }
                const double ApronA = Route.PitExtensionM(A.P.DistanceM);
                const double ApronB = Route.PitExtensionM(B.P.DistanceM);
                if (ApronA > 0. || ApronB > 0.)
                {
                    // Offset from the service centre and distance along an 8 m
                    // garage. Keep both ends on the same local tile, including
                    // the segment that crosses the timing line.
                    const double S = std::remainder(A.P.DistanceM,Route.LengthM());
                    const double T = S+std::remainder(B.P.DistanceM-A.P.DistanceM,Route.LengthM());
                    const double Bay = 5.+8.*std::round(((S+T)*.5-5.)/8.);
                    const double L = Width-11.;
                    Pit.Quad(A.Right, Edge(A.P, Width+ApronA), B.Right, Edge(B.P, Width+ApronB),
                             {L,S-Bay},{L+ApronA,S-Bay},{L,T-Bay},{L+ApronB,T-Bay},true);
                    // The 19 garages run from bay -91 to bay +53.
                    for (const double At : {S,S,T,T})
                        Pit.Colors.Add(At>=-95. && At<=57. ? FLinearColor::White : FLinearColor::Black);
                    if (ApronA >= 1. && ApronB >= 1.)
                    {
                        White.Quad(Edge(A.P,Width+ApronA-.25,.005), Edge(A.P,Width+ApronA-.1,.005),
                                   Edge(B.P,Width+ApronB-.25,.005), Edge(B.P,Width+ApronB-.1,.005),
                                   A.UV(Width+ApronA-.25),A.UV(Width+ApronA-.1),
                                   B.UV(Width+ApronB-.25),B.UV(Width+ApronB-.1));
                    }
                }
                for (const double Side : {-1., 1.})
                {
                    if (Side > 0. && (A.R < Width || B.R < Width)) continue;
                    if (Side < 0. && !Route.bGP && A.P.DistanceM > Route.SplitM() && A.P.DistanceM < Route.MergeM())
                    {
                        const FVector E = Edge(A.P,-Width);
                        const FRacePoint Other = GrandPrix.Project(E.X,E.Y);
                        if (std::abs(Other.OffsetM) < Other.HalfWidth-.05) continue;
                    }
                    if (Side < 0. || ApronA == 0. || ApronA == 10. || N%4 < 2)
                    {
                        const double Stripe = Side*(Width-.18);
                        Band(White, A, B, Stripe-.075, Stripe+.075, .009);
                    }
                    const bool bKerb = Side < 0. ? A.P.bLeftKerb : A.P.bRightKerb;
                    if (bKerb)
                    {
                        // Same half-sine, width and crown height as the contact model.
                        const double Left = Side < 0. ? -Width-2.25 : Width;
                        for (int32 K = 0; K < 4; ++K)
                        {
                            const double L = Left + K*.5625, R = L+.5625;
                            const double H0 = FRaceRoute::KerbHeightM(K*.5625);
                            const double H1 = FRaceRoute::KerbHeightM((K+1)*.5625);
                            auto& PaintSheet = N%2 ? White : Red;
                            PaintSheet.Quad(Edge(A.P,L,H0), Edge(A.P,R,H1), Edge(B.P,L,H0), Edge(B.P,R,H1),
                                            A.UV(L),A.UV(R),B.UV(L),B.UV(R));
                            const int32 EndTri = PaintSheet.Indices.Num()/3;
                            PaintSheet.Kerbs.SetNumZeroed(EndTri);
                            PaintSheet.Kerbs[EndTri-2] = uint8(1+2*K);
                            PaintSheet.Kerbs[EndTri-1] = uint8(2+2*K);
                        }
                    }
                    // The outer skirt intersects the common terrain without any open seams.
                    const double L = Side * (Width + (Side > 0. ? ApronA : 0.) + (bKerb ? 2.25 : 0.));
                    const double R = Side * (Width + (Side > 0. ? ApronB : 0.) + (bKerb ? 2.25 : 0.));
                    const FVector InA = Edge(A.P,L), InB = Edge(B.P,R);
                    FVector OutA = Edge(A.P,L+3.*Side), OutB = Edge(B.P,R+3.*Side);
                    OutA.Z = GroundZMetres(OutA.X,OutA.Y)-.1;
                    OutB.Z = GroundZMetres(OutB.X,OutB.Y)-.1;
                    if (Side > 0.) Grass.Verge(InA,OutA,InB,OutB);
                    else Grass.Verge(OutA,InA,OutB,InB);
                }
            }
            A = B;
        }
    }

    // Timing stripe and staggered grid. Pit-box paint is part of the slab finish.
    for (int32 Row = 0; Row < 2; ++Row)
    for (int32 I = 0; I < 30; ++I)
    {
        const double L = -.4*15.+.4*I;
        Paint((I+Row)%2 ? White : Black, .4*Row-.4, .4*Row, L,L+.4,.014);
    }
    for (int32 Slot = 0; Slot < 24; ++Slot)
    {
        const double S = -9.-5.*Slot, Offset = Slot%2 ? 2.45 : -2.45;
        Paint(White, S-.13, S, Offset-1.42, Offset+1.42, .012);
        for (const double Side : {-1.,1.})
        {
            const double Mark = Offset + Side*1.35;
            Paint(White, S-1.35, S-.13, Mark-.07, Mark+.07, .012);
        }
    }
    auto* Surface = CastChecked<UProceduralMeshComponent>(GetRootComponent());
    // Reflectors and rail posts share paint materials but are not driveable.
    const int32 WhiteEnd = White.Indices.Num(), RedEnd = Red.Indices.Num(), BlackEnd = Black.Indices.Num();
    Safety.Build();
    FSheet Metal;
    for (const auto& W : Safety.Walls)
    {
        // Existing pit modules supply the geometry for their own footprints.
        if (W.Id>=FRaceSafety::PitWall) continue;
        const FVector Along(std::cos(W.YawRad),std::sin(W.YawRad),0.);
        const FVector Across(-Along.Y,Along.X,0.);
        const FVector Mid(W.X,W.Y,0.);
        const auto A = Mid-W.HalfLength*Along, B = Mid+W.HalfLength*Along;
        const double ZA = GroundZMetres(A.X,A.Y), ZB = GroundZMetres(B.X,B.Y);
        auto At = [&](double X, double Y, double Z)
        {
            const double Height = FMath::Lerp(ZA,ZB,.5+.5*X/W.HalfLength);
            return Mid+X*Along+Y*Across+FVector(0.,0.,Height+Z);
        };
        auto Face = [](FSheet& Sheet, FVector P, FVector Q, FVector R, FVector S)
        {
            Sheet.Quad(P,Q,R,S,{0.,0.},{1.,0.},{0.,1.},{1.,1.});
        };
        // Rolled W-beam, top flange, steel uprights and alternating reflectors.
        const double L = W.HalfLength, D = W.HalfWidth;
        const FVector2D Flutes[] = {{.092,.37},{D,.47},{.103,.61},{D,.75},{.092,.85}};
        for (const double Side : {-1.,1.})
        {
            const double X = Side*L;
            for (int32 K=1; K<UE_ARRAY_COUNT(Flutes); ++K)
            {
                const FVector2D U = Flutes[K-1], V = Flutes[K];
                Face(Metal,At(-X,Side*U.X,U.Y),At(X,Side*U.X,U.Y),
                           At(-X,Side*V.X,V.Y),At(X,Side*V.X,V.Y));
            }
            const double H = Side*.074, Y = Side*.084;
            Face(Black,At(-H,Y,-.18),At(H,Y,-.18),At(-H,Y,.83),At(H,Y,.83));
            Face(Black,At(H,Y,-.18),At(H,-Y,-.18),At(H,Y,.83),At(H,-Y,.83));
            if (W.Id%3==0)
                Face(W.Id%2 ? White : Red,At(-H*2.,Side*.165,.68),At(H*2.,Side*.165,.68),
                     At(-H*2.,Side*.165,.82),At(H*2.,Side*.165,.82));
        }
        Face(Metal,At(-L,-.092,.85),At(-L,.092,.85),At(L,-.092,.85),At(L,.092,.85));
    }
    First.Init(INDEX_NONE,NX*NY);
    Links.Reset();
    Links.Reserve(2*Road.Indices.Num());
    IndexSurface(White.Submit(Surface,TEXT("WarmWhite"),FLinearColor(.78f,.755f,.7f),false),0,WhiteEnd,&White.Kerbs);
    IndexSurface(Red.Submit(Surface,TEXT("SignalRed"),FLinearColor(.68f,.033f,.011f),false),0,RedEnd,&Red.Kerbs);
    IndexSurface(Black.Submit(Surface,TEXT("Graphite"),FLinearColor(.028f,.034f,.045f),false),0,BlackEnd);
    IndexSurface(Pit.Submit(Surface,TEXT("PitApron"),FLinearColor(.16f,.155f,.14f),true),0,Pit.Indices.Num());
    IndexSurface(Road.Submit(Surface,TEXT("TrackSurface"),FLinearColor(.09f,.09f,.09f),true),0,Road.Indices.Num());
    VergeSection = Grass.Submit(Surface,TEXT("TrackVerge"),FLinearColor(.12f,.18f,.05f),true);
    IndexSurface(VergeSection,VergeStart,Grass.Indices.Num());
    Metal.Submit(Surface,TEXT("Steel"),FLinearColor(.42f,.415f,.391f),false);
    const int32 Skyline = Surface->GetNumSections();
    Surface->SetMaterial(Skyline,Surface->GetMaterial(VergeSection));
    BuildRidges(Surface,Skyline,Terrain,NX,NY,Cell,X0,Y0);
    UE_LOG(LogTemp, Display, TEXT("TrackLabCircuit road_triangles=%d verge_triangles=%d sections=%d barriers=%d"),
        Road.Indices.Num()/3, Grass.Indices.Num()/3, Surface->GetNumSections(),int32(Safety.Walls.size()));
}
