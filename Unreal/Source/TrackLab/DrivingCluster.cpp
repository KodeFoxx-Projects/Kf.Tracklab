#include "TrackLabGameMode.h"
#include "TrackLabDrive.h"
#include "CanvasItem.h"
#include "Engine/Canvas.h"
#include "GlobalRenderResources.h"

void ATrackLabHUD::DrawCluster(const ATrackLabDrive& Run,float S)
{
    if (!Canvas || S<=0.f || !GWhiteTexture) return;
    const float X = Canvas->SizeX*.5f, Y = Canvas->SizeY-76.f*S;
    const FVector2D Centre(X,Y);
    const auto& Car = Run.Car;
    const FLinearColor White = FLinearColor::White;
    const FLinearColor Soft = FLinearColor::FromSRGBColor(FColor(209,215,222));
    const FLinearColor Shade = FLinearColor::FromSRGBColor(FColor(7,10,18));
    const FLinearColor Go = FLinearColor::FromSRGBColor(FColor(85,238,140));
    const FLinearColor Coast = FLinearColor::FromSRGBColor(FColor(255,202,71));
    const FLinearColor Stop = FLinearColor::FromSRGBColor(FColor(255,55,73));
    const auto Alpha = [](FLinearColor C,float A) { C.A=A; return C; };

    // Batch the glass, dial and rev lights together. Canvas line items are
    // opaque, so use vertex alpha for the tinted plates and antialiased edges.
    FCanvasTriangleItem Batch(FCanvasUVTri{},GWhiteTexture);
    Batch.BlendMode = SE_BLEND_Translucent;
    Batch.TriangleList.Reset(800);
    auto Tri = [&](FVector2D A,FVector2D B,FVector2D C,FLinearColor I,FLinearColor J,FLinearColor K)
    {
        auto& T = Batch.TriangleList.AddDefaulted_GetRef();
        T.V0_Pos=A; T.V1_Pos=B; T.V2_Pos=C;
        T.V0_Color=I; T.V1_Color=J; T.V2_Color=K;
    };
    auto Band = [&](FVector2D A,FVector2D B,FVector2D C,FVector2D D,FLinearColor Inner,FLinearColor Outer)
    {
        Tri(A,B,C,Inner,Inner,Outer);
        Tri(A,C,D,Inner,Outer,Outer);
    };
    const FLinearColor Edge = Alpha(White,48.f/255.f);
    for (int32 Side : {-1,1})
    {
        auto Pt = [&](float DX,float DY) { return Centre+FVector2D(Side*DX*S,DY*S); };
        Band(Pt(35,-32),Pt(35,32),Pt(202,32),Pt(214,-32),Alpha(Shade,.81f),Alpha(Shade,.42f));
        Band(Pt(35,-32),Pt(214,-32),Pt(214,-31),Pt(35,-31),Edge,Edge);
    }

    // The original dial has a 57 px backing with a one-pixel glass rim.
    const FLinearColor Dial=Alpha(Shade,.78f);
    const FLinearColor Rim=Alpha(FMath::Lerp(Shade,White,.085f),.82f);
    const float Radius = 57*S;
    FVector2D A(1.,0.);
    for (int32 I=1; I<=96; ++I)
    {
        const double Angle=UE_DOUBLE_TWO_PI*I/96.;
        const FVector2D B(FMath::Cos(Angle),FMath::Sin(Angle));
        const FVector2D P=Centre+A*(Radius-S), Q=Centre+B*(Radius-S);
        Tri(Centre,P,Q,Dial,Dial,Dial);
        Band(P,Q,Centre+B*Radius,Centre+A*Radius,Dial,Rim);
        Band(Centre+A*Radius,Centre+B*Radius,Centre+B*(Radius+1.f),Centre+A*(Radius+1.f),Rim,Alpha(Rim,0.f));
        A=B;
    }

    const double Revs=FMath::Clamp(Car.EngineRpm/FMath::Max(Car.Spec.RedlineRpm,1.),0.,1.);
    for (int32 I=0; I<29; ++I)
    {
        const double Angle=FMath::DegreesToRadians(142.+256.*I/28.);
        const FVector2D U(FMath::Cos(Angle),FMath::Sin(Angle));
        const FVector2D V(-U.Y,U.X);
        const FLinearColor Lit=I<17 ? Go : I<24 ? Coast : Stop;
        const FLinearColor Ink=Revs*29.>I ? Lit : Alpha(White,.17f);
        const FVector2D P=Centre+U*(42*S), Q=Centre+U*(51*S);
        const FVector2D Inset=V*(2.2f*S-.5f), Outer=V*(2.2f*S+.5f);
        Band(P-Inset,Q-Inset,Q+Inset,P+Inset,Ink,Ink);
        Band(P-Inset,Q-Inset,Q-Outer,P-Outer,Ink,Alpha(Ink,0.f));
        Band(P+Inset,Q+Inset,Q+Outer,P+Outer,Ink,Alpha(Ink,0.f));
    }
    Canvas->DrawItem(Batch);

    RaceType(FString::FromInt(FMath::RoundToInt32(Car.SpeedMps*3.6)),X-119*S,Y-4*S,46*S,White,77*S,1.f);
    Type(TEXT("km/h"),X-108*S,Y+8*S,15*S,Soft,49*S,0.f,true);
    RaceType(Car.Gear<0 ? FString(TEXT("R")) : FString::FromInt(Car.Gear),X-S,Y-6*S,52*S,White,61*S,.5f);
    Type(TEXT("GEAR"),X,Y+29*S,10*S,Soft,49*S,.5f,true);
    auto Pedal = [&](float DY,const TCHAR* Caption,double Input,FLinearColor Ink)
    {
        Type(Caption,X+70*S,Y+DY*S,11*S,White,44*S,0.f,true);
        const float BarY=Y+(DY-4)*S;
        DrawRect(Alpha(White,.19f),X+119*S,BarY,70*S,8*S);
        if (Input>.01) DrawRect(Ink,X+119*S,BarY,70*S*float(FMath::Min(Input,1.)),8*S);
    };
    Pedal(-11,TEXT("GAS"),Run.LastInput.Throttle,Go);
    Pedal(11,TEXT("BRAKE"),Run.LastInput.Brake,Stop);
}
