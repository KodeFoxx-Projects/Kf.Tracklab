#pragma once

#include "BatchedElements.h"
#include "CanvasTypes.h"
#include "GlobalRenderResources.h"

namespace TrackLab
{
// Closed path in canvas pixels, excluding the repeated endpoint. Use the same
// translucent batch as Canvas triangles, sharing the joins across neighbours.
template<class FPointAt, class FColourAt>
void StrokeLoop(FCanvas* Canvas, int32 Count, double Width, FPointAt Point, FColourAt Ink)
{
    if (!Canvas || !GWhiteTexture || Count<3 || Width<=0.) return;
    auto* Batch=Canvas->GetBatchedElements(FCanvas::ET_Triangle,nullptr,GWhiteTexture,SE_BLEND_Translucent);
    const auto Hit=Canvas->GetHitProxyId();
    // One output pixel of coverage at each edge, independent of HUD scaling.
    // Subpixel rings keep their energy by reducing peak opacity instead.
    const double Inner=.5*FMath::Max(0.,Width-1.);
    const double Outer=Inner+1.;
    Batch->ReserveVertices(4*(Count+1));
    Batch->ReserveTriangles((Inner>0. ? 18 : 12)*Count,GWhiteTexture,SE_BLEND_Translucent);
    auto Centre=Point(0);
    auto Incoming=(Centre-Point(Count-1)).GetSafeNormal();
    int32 Previous[4]={};
    for (int32 J=0; J<=Count; ++J)
    {
        const auto Next=Point((J+1)%Count);
        const auto Outgoing=(Next-Centre).GetSafeNormal();
        auto Bisector=(Incoming+Outgoing).GetSafeNormal();
        if (Bisector.IsNearlyZero()) Bisector=Outgoing;
        const auto Normal=FVector2D(-Bisector.Y,Bisector.X)/
            FMath::Max(.55,FVector2D::DotProduct(Outgoing,Bisector));
        FLinearColor Solid=Ink(J);
        Solid.A*=float(FMath::Min(1.,Width));
        const auto Clear=Solid.CopyWithNewOpacity(0.f);
        auto Vertex=[&](double Offset,FLinearColor Colour)
        {
            const auto P=Centre+Normal*Offset;
            return Batch->AddVertexf(FVector4f(float(P.X),float(P.Y),0.f,1.f),FVector2f(0.f,0.f),Colour,Hit);
        };
        const int32 Row[]={Vertex(-Outer,Clear),Vertex(-Inner,Solid),Vertex(Inner,Solid),Vertex(Outer,Clear)};
        if (J)
        {
            for (int32 K=0; K<3; ++K)
            {
                if (K==1 && Inner==0.) continue;
                Batch->AddTriangle(Previous[K],Row[K],Row[K+1],GWhiteTexture,SE_BLEND_Translucent);
                Batch->AddTriangle(Previous[K],Row[K+1],Previous[K+1],GWhiteTexture,SE_BLEND_Translucent);
            }
        }
        for (int32 K=0; K<4; ++K) Previous[K]=Row[K];
        Centre=Next;
        Incoming=Outgoing;
    }
}
}
