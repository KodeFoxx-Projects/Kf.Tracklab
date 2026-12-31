#pragma once

#include "CoreMinimal.h"
#include "ProceduralMeshComponent.h"
#include <cmath>

namespace TrackLab
{
// Continue every boundary vertex into broad, irregular hills. All distances
// are in metres. Only the editable terrain and the circuit carry contacts.
template<class Height>
void BuildRidges(UProceduralMeshComponent* Mesh, int32 Section, const TArray<Height>& Base,
                 int32 Columns, int32 Rows, double Step, double X0, double Y0)
{
    const int32 W = Columns-1, H = Rows-1, Count = 2*(W+H);
    constexpr double Ranges[] = {0., 40., 125., 265., 495., 880., 1550.};
    const int32 Total = Count*UE_ARRAY_COUNT(Ranges);
    TArray<FVector> P, N;
    TArray<FVector2D> UV;
    TArray<FColor> Colors;
    TArray<int32> Indices;
    P.Reserve(Total);
    N.SetNum(Total);
    UV.Reserve(Total);
    Colors.Reserve(Total);
    Indices.Reserve(6*(Total-Count));
    for (double Range : Ranges)
    for (int32 I=0; I<Count; ++I)
    {
        const int32 A = I<W ? I : I<W+H ? W : I<2*W+H ? 2*W+H-I : 0;
        const int32 B = I<W ? 0 : I<W+H ? I-W : I<2*W+H ? H : Count-I;
        const double East = X0+A*Step, South = Y0+B*Step;
        const double Meander = 1.+.13*std::sin(East*.018+South*.013)+.08*std::cos(South*.057-East*.016);
        const double X = East+Range*Meander*(2.*A/W-1.);
        const double Y = South+Range*Meander*(2.*B/H-1.);
        const double Wood = .5+.26*std::sin(.032*X+.019*Y)+.18*std::cos(.016*X-.058*Y)
                            + .06*std::sin(.17*X+.11*Y);
        const double Relief = 18.*std::sin(.009*X+.006*Y)+12.*std::cos(.013*Y-.005*X)
                            + 22.*std::cos(.004*X-.006*Y);
        const double Near = FMath::SmoothStep(0.,175.,Range);
        const double Far = FMath::SmoothStep(0.,780.,Range);
        const double Z = FMath::Lerp(double(Base[B*Columns+A]),17.,Near) + .059*Range
                       + Relief*(.25*Near+.75*Far)+Near*Wood*7.;
        const double Shade = Near*(.36+.5*Wood);
        Colors.Add(FColor(uint8(255.-190.*Shade),uint8(255.-130.*Shade),uint8(255.-92.*Shade)));
        const int32 K = P.Add(FVector(X,Y,Z)*100.);
        UV.Add(FVector2D(X,Y));
        if (K>=Count)
        {
            const int32 Next = I+1<Count ? K+1 : K+1-Count;
            Indices.Append({K-Count,Next-Count,K, K,Next-Count,Next});
        }
    }
    for (int32 K=0; K<Total; ++K)
    {
        const FVector Along = P[K%Count==Count-1 ? K+1-Count : K+1]-P[K];
        const FVector Out = P[K+Count<Total ? K+Count : K]-P[K<Count ? K : K-Count];
        N[K] = FVector::CrossProduct(Out,Along).GetSafeNormal();
    }
    const auto* Previous = Mesh->GetProcMeshSection(Section);
    if (Previous && Previous->ProcVertexBuffer.Num()==Total)
        Mesh->UpdateMeshSection(Section,P,N,UV,Colors,{});
    else Mesh->CreateMeshSection(Section,P,Indices,N,UV,Colors,{},false);
}
}
