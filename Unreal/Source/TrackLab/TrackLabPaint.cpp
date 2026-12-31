#include "TrackLabPaint.h"

#include "TrackLabDamage.h"
#include "Materials/MaterialInterface.h"
#include "Misc/FileHelper.h"
#include "ProceduralMeshComponent.h"

namespace TrackLab
{
namespace Paint
{
// Unaligned little-endian data in mm. Positive X is the nose, positive Y right.
static uint16 Word(const uint8* P) { return uint16(P[0]) | (uint16(P[1]) << 8); }

static double Height(ERaceModel Model, bool bSide)
{
    switch (Model)
    {
        case ERaceModel::Ironvale: return bSide ? .53 : .46;
        case ERaceModel::FunCup: return bSide ? .35 : .305;
        case ERaceModel::Vela: return bSide ? .44 : .185;
        case ERaceModel::Apex: return bSide ? .865 : .92;
        case ERaceModel::Clio:
        case ERaceModel::M2: return bSide ? .45 : .395;
        default: return bSide ? .435 : .34;
    }
}
}

bool FPaintTransfer::Decode()
{
    using Paint::Word;
    Grids.Reset();
    if (Profile.Num()<8 || FMemory::Memcmp(Profile.GetData(),"TLPS",4) ||
        Word(&Profile[4])!=1 || Word(&Profile[6])!=24) return false;
    int32 At = 8;
    for (int32 I=0; I<24; ++I)
    {
        if (Profile.Num()-At<12) return false;
        const uint8* P = &Profile[At];
        const FGrid G{P[0],P[1],P[2],P[3],int16(Word(P+4)),int16(Word(P+6)),Word(P+8),Word(P+10),At+12};
        const int32 Expected = I%2 ? 2+(I/6)%2 : I/12;
        if (G.Corner!=I/6 || G.Pose!=(I/2)%3 || G.Face!=Expected || G.Pitch!=15 ||
            G.Columns>512 || G.Rows>512 || (G.Columns==0)!=(G.Rows==0)) return false;
        At = G.Offset+4*G.Columns*G.Rows;
        if (At>Profile.Num()) return false;
        Grids.Add(G);
    }
    return At==Profile.Num();
}

void FPaintTransfer::Load(AActor* Owner, const FString& Folder)
{
    Reset();
    if (Mesh.IsValid()) Mesh->DestroyComponent();
    Mesh.Reset();
    Profile.Reset();
    Grids.Reset();
    const FString File = Folder/TEXT("paint.skin");
    if (!FFileHelper::LoadFileToArray(Profile,*File,FILEREAD_Silent)) return;
    if (!Decode())
    {
        UE_LOG(LogTemp,Warning,TEXT("TrackLabPaint rejected invalid exterior profile"));
        Profile.Reset();
        return;
    }
    auto* Ink = LoadObject<UMaterialInterface>(nullptr,TEXT("/Game/Inspection/Effects/Transfer.Transfer"),
                                               nullptr,LOAD_Quiet|LOAD_NoWarn);
    if (!Ink) return;
    auto* Overlay = NewObject<UProceduralMeshComponent>(Owner);
    Overlay->SetMobility(EComponentMobility::Movable);
    Overlay->SetCollisionEnabled(ECollisionEnabled::NoCollision);
    Overlay->SetGenerateOverlapEvents(false);
    Overlay->SetCanEverAffectNavigation(false);
    Overlay->SetCastShadow(false);
    Overlay->SetReceivesDecals(false);
    Overlay->SetMaterial(0,Ink);
    Overlay->SetupAttachment(Owner->GetRootComponent());
    Overlay->RegisterComponent();
    Mesh = Overlay;
}

void FPaintTransfer::Reset()
{
    Marks.Reset();
    bDirty = false;
    Cursor = PrevPose = 0;
    Cooldown = 0.;
    if (Mesh.IsValid()) Mesh->ClearAllMeshSections();
}

void FPaintTransfer::Position(const FTransform& Chassis, bool bParked)
{
    if (!Mesh.IsValid() || Marks.IsEmpty()) return;
    Mesh->SetVisibility(!bParked);
    if (!bParked) Mesh->SetWorldTransform(Chassis);
}

void FPaintTransfer::Accumulate(const FRaceDynamics& Car, ERaceModel Model, double Dt)
{
    // Ridgeback's exposed wheels reach the tyre wall well below the painted cab.
    if (!Mesh.IsValid() || Model==ERaceModel::Ridgeback) return;
    for (int32 I=0; I<Car.RubCount; ++I)
    {
        const auto& R = Car.Rubs[I];
        if (R.WorkJ<=0.) continue;
        const bool bSide = FMath::Abs(R.OutY)>FMath::Abs(R.OutX);
        const uint8 Face = bSide ? (R.OutY<0. ? 2 : 3) : (R.OutX>0. ? 0 : 1);
        FMark* Mark = Marks.FindByPredicate([&](const FMark& M){
            return Face==M.Face && FMath::Square(R.LocalX-M.X)+FMath::Square(R.LocalY-M.Y)<.09 &&
                   R.DirX*M.DX+R.DirY*M.DY>.7;
        });
        if (!Mark)
        {
            constexpr int32 Capacity = 12;
            const uint8 Seed = uint8(37*Cursor+93);
            if (Marks.Num()<Capacity) Marks.AddDefaulted();
            Mark = &Marks[Cursor];
            *Mark = {R.LocalX,R.LocalY,Paint::Height(Model,bSide)+.00031*(int(Seed)-128),
                     R.DirX,R.DirY,0.,R.HalfSpanM,Face,Seed};
            Cursor = (Cursor+1)%Capacity;
        }
        const double Before = Mark->Work;
        Mark->Work = FMath::Min(32000.,Before+R.WorkJ);
        bDirty |= (Before!=Mark->Work);
    }
    if (Marks.IsEmpty()) return;
    const FDamagePose Damage(Car);
    uint8 Pose = 0;
    for (int32 I=0; I<4; ++I) Pose |= uint8(Damage.Body[I])<<(2*I);
    Cooldown -= Dt;
    if (Pose!=PrevPose || (bDirty && Cooldown<=0.))
    {
        PrevPose = Pose;
        Refresh(Car);
        bDirty = false;
        Cooldown = .08;
    }
}

void FPaintTransfer::Refresh(const FRaceDynamics& Car)
{
    TArray<FVector> P, N;
    TArray<int32> Faces;
    TArray<FVector2D> UV;
    TArray<FColor> Colors;
    for (const FMark& M : Marks)
    {
        if (M.Work<18.) continue;
        const double Strength = FMath::Sqrt(M.Work/32000.);
        const bool Side = M.Face>=2;
        const double U = Side ? M.X : M.Y;
        const double Dir = (Side ? M.DX : M.DY)<0. ? -1. : 1.;
        const double Half = .12+.36*Strength+FMath::Min(.24,M.Span*.25);
        const double Centre = U+Dir*Half*.50;
        const double Tall = .038+.083*Strength;
        for (const FGrid& G : Grids)
        {
            if (G.Face!=M.Face || G.Pose!=((PrevPose>>(2*G.Corner))&3) || G.Columns<2 || G.Rows<2) continue;
            const int32 X0 = FMath::Max(0,FMath::FloorToInt((1000.*(Centre-Half)-G.U)/G.Pitch));
            const int32 X1 = FMath::Min(int32(G.Columns)-1,FMath::CeilToInt((1000.*(Centre+Half)-G.U)/G.Pitch));
            const int32 Z0 = FMath::Max(0,FMath::FloorToInt((1000.*(M.Z-Tall)-G.Z)/G.Pitch));
            const int32 Z1 = FMath::Min(int32(G.Rows)-1,FMath::CeilToInt((1000.*(M.Z+Tall)-G.Z)/G.Pitch));
            if (X1<=X0 || Z1<=Z0) continue;
            const double Sign = M.Face==0 || M.Face==3 ? 1. : -1.;
            const int32 Stride = X1-X0+1;
            TArray<int32> Index;
            Index.Init(INDEX_NONE,Stride*(Z1-Z0+1));
            const double Alpha = FMath::Clamp(.2+FMath::Loge(1.+M.Work/64.)*.15,0.,.98);
            for (int32 J=Z0; J<=Z1; ++J)
            for (int32 I=X0; I<=X1; ++I)
            {
                const uint8* Cell = Profile.GetData()+G.Offset+4*(J*G.Columns+I);
                const int16 Mm = int16(Paint::Word(Cell));
                if (Mm==MIN_int16) continue;
                const double D = .001*Mm;
                if (FMath::Abs(D-(Side ? M.Y : M.X)) > .48) continue;
                const double Nu = int8(Cell[2])/127., Nz = int8(Cell[3])/127.;
                const double Nd = Sign*FMath::Sqrt(FMath::Max(0.,1.-Nu*Nu-Nz*Nz));
                const double A = .001*(G.U+I*G.Pitch), Z = .001*(G.Z+J*G.Pitch);
                const FVector Normal = Side ? FVector(Nu,Nd,Nz) : FVector(Nd,Nu,Nz);
                const FVector Point = Side ? FVector(A,D,Z) : FVector(D,A,Z);
                const int32 At = (J-Z0)*Stride+(I-X0);
                Index[At] = P.Add(100.*Point+.14*Normal);
                N.Add(Normal);
                UV.Add(FVector2D(.5+.5*Dir*(A-Centre)/Half,.5+.5*(Z-M.Z)/Tall));
                Colors.Add(FColor(M.Seed,uint8(255*Strength),0,uint8(255*Alpha)));
                if (I==X0 || J==Z0) continue;
                auto Tri = [&](int32 A0, int32 A1, int32 A2)
                {
                    if (A0<0 || A1<0 || A2<0) return;
                    // Cut across broken edges, apertures and folds. Never bridge
                    // a missing cell with a projected mark on air or hardware.
                    if (FVector::DistSquared(P[A0],P[A1])>25. || FVector::DistSquared(P[A1],P[A2])>25. ||
                        FVector::DistSquared(P[A2],P[A0])>25. || FVector::DotProduct(N[A1],N[A2])<.6) return;
                    if ((Sign>0.)!=Side) Swap(A1,A2);
                    Faces.Append({A0,A1,A2});
                };
                Tri(Index[At-Stride-1],Index[At-Stride],Index[At-1]);
                Tri(Index[At],Index[At-1],Index[At-Stride]);
            }
        }
    }
    if (Faces.IsEmpty()) Mesh->ClearAllMeshSections();
    else Mesh->CreateMeshSection(0,P,Faces,N,UV,Colors,{},false);
    UE_LOG(LogTemp,Verbose,TEXT("TrackLabPaint marks=%d triangles=%d speed=%.2f"),Marks.Num(),Faces.Num()/3,Car.SpeedMps);
}
}
