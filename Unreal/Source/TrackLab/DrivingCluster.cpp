#include "TrackLabGameMode.h"
#include "TrackLabDrive.h"
#include "CanvasItem.h"
#include "Engine/Canvas.h"
#include "GlobalRenderResources.h"

// Screen centres and half extents are the active glass in race_driver.py,
// in chassis centimetres. Project the fixed logger, never the rotating rim.
bool ATrackLabHUD::DrawInstruments(const ATrackLabDrive& Run)
{
    FTransform Frame;
    if (!Run.InstrumentFrame(Frame)) return false;
    FVector Centre;
    double U=8.6, V=2.7;
    if (Run.CarId==TEXT("GT")) { Centre={36.5,-34.3,84.8}; U=9.; V=2.3; }
    else if (Run.CarId==TEXT("FunCup")) { Centre={36.5,-26.8,96.7}; U=4.65; V=1.55; }
    else if (Run.Car.Chassis==TrackLab::ERaceModel::Ridgeback) Centre={61.5,0.,259.1};
    else if (Run.CarId==TEXT("Ironvale")) Centre={88.,-47.7,189.3};
    else if (Run.CarId==TEXT("Kessel")) Centre={222.5,-47.9,164.5};
    else if (Run.CarId==TEXT("Boreal")) Centre={189.5,-47.9,165.1};
    else return false;

    const auto Face=[&](double Across,double Up)
    {
        return Project(Frame.TransformPosition(Centre+FVector(.22*Up,Across,Up)));
    };
    const FVector A=Face(-U,V), B=Face(U,-V);
    const float X=A.X, Y=A.Y, W=B.X-A.X, H=B.Y-A.Y;
    // Keep the normal cluster if this aspect crops the binnacle.
    if (A.Z<=0. || B.Z<=0. || X<0.f || Y<0.f || B.X>Canvas->SizeX ||
        B.Y>Canvas->SizeY || W<94.f || H<31.f) return false;

    const auto& R=Run.Review;
    const int32 Gear=R.bActive ? R.Gear : Run.Car.Gear;
    const double Rpm=R.bActive ? R.Rpm : Run.Car.EngineRpm;
    const double Speed=R.bActive ? R.SpeedMps : Run.Car.SpeedMps;
    const double Rev=Rpm/FMath::Max(1.,Run.Car.Spec.RedlineRpm);
    const FLinearColor Mint=FLinearColor::FromSRGBColor(FColor(67,243,167));
    const FLinearColor Hot=FLinearColor::FromSRGBColor(FColor(255,66,72));
    const FLinearColor Warm=FLinearColor::FromSRGBColor(FColor(255,194,44));
    const FLinearColor Ink(.88f,.95f,1.f);
    for (int32 I=0; I<10; ++I)
    {
        const auto Lens=Face((I-4.5)*.2*U,.76*V);
        const auto Lit=I<6 ? Mint : I<8 ? Warm : Hot;
        DrawRect(Rev>=.50+.05*I ? Lit : Lit*.095f,Lens.X-.034*W,Lens.Y-.04*H,.068*W,.08*H);
    }
    const float Mid=Y+.455f*H;
    const auto Number=[&](int32 Value,float Offset,const TCHAR* Unit)
    {
        RaceType(FString::FromInt(Value),X+W*Offset,Mid,H*.50f,Ink,W*.36f,.5f);
        if (H>=39.f) Type(Unit,X+W*Offset,Y+H*.765f,H*.21f,Ink,W*.34f,.5f,true);
    };
    Number(FMath::RoundToInt32(Speed*3.6),.19f,TEXT("km/h"));
    Number(FMath::RoundToInt32(Rpm),.80f,TEXT("RPM"));
    RaceType(Gear<0 ? TEXT("R") : FString::FromInt(Gear),X+W*.49f,Y+.565f*H,H*.85f,
             Rev>.95 ? Hot : Warm,W*.205f,.5f);
    const auto Pedal=[&](float Offset,double Value,FLinearColor Light)
    {
        DrawRect(FLinearColor(.04f,.05f,.06f),X+W*Offset,Y+.91f*H,W*.35f,H*.06f);
        if (Value>0.) DrawRect(Light,X+W*Offset,Y+.91f*H,W*.35f*FMath::Min(1.,Value),H*.06f);
    };
    Pedal(.02f,R.bActive ? R.Brake : Run.LastInput.Brake,Hot);
    Pedal(.63f,R.bActive ? R.Throttle : Run.LastInput.Throttle,Mint);
    return true;
}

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
