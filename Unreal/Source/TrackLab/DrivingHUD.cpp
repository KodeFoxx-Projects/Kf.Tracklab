#include "TrackLabGameMode.h"
#include "TrackLabDrive.h"
#include "TrackLabTheme.h"
#include "CanvasStroke.h"
#include "TyreReadout.h"
#include "Engine/Canvas.h"

void ATrackLabHUD::DrawRaceFlag(const ATrackLabDrive& Run,float S,float Top)
{
    const auto& T=TrackLab::Theme(ThemeIndex);
    const auto Glass=T.Base.CopyWithNewOpacity(.82f);
    const auto Detail=FMath::Lerp(T.Muted,T.Text,.85f);
    const auto Notice=Run.RaceSignal();
    using EFlag=TrackLab::ERaceFlag;
    if (Notice.Flag!=EFlag::None)
    {
        const FLinearColor Yellow(1.f,.67f,.025f);
        FLinearColor Colour=Yellow;
        const TCHAR* Title=TEXT("Yellow");
        const TCHAR* Action=TEXT("Slow down");
        switch (Notice.Flag)
        {
        case EFlag::White:
            Colour=FLinearColor::White;
            Title=TEXT("White");
            Action=Notice.bRival ? TEXT("Slow rival on track") : TEXT("Slow on track");
            break;
        case EFlag::DoubleYellow:
            Title=TEXT("Double yellow");
            Action=TEXT("Prepare to stop");
            break;
        case EFlag::Green:
            Colour=FLinearColor(.06f,.93f,.34f);
            Title=TEXT("Green");
            Action=TEXT("Track clear");
            break;
        case EFlag::Warning:
            Title=TEXT("Track limits");
            Action=TEXT("Stay inside the lines");
            break;
        case EFlag::Mechanical:
            Colour=FLinearColor(1.f,.3f,.03f);
            Title=TEXT("Damage");
            Action=TEXT("Pit for inspection");
            break;
        case EFlag::Black:
            Colour=FLinearColor::Black;
            Title=TEXT("Black flag");
            Action=Run.CanService() ? (bUsingPad ? TEXT("D-pad right   Service") : TEXT("P   Service in pits")) :
                Run.CanRequestRecovery() ? (bUsingPad ? TEXT("Menu   Call flatbed") : TEXT("G   Return to pits")) :
                TEXT("Return to pits");
            break;
        case EFlag::Red:
            Colour=FLinearColor(1.f,.01f,.025f);
            Title=TEXT("Stop safely");
            Action=bUsingPad ? TEXT("Menu   Call flatbed") : TEXT("G   Call flatbed");
            break;
        case EFlag::Chequered:
            Colour=FLinearColor::White;
            Title=TEXT("Finish");
            Action=TEXT("Lap complete");
            break;
        default:
            if (Run.Signals.bWrongWay) Action=TEXT("Wrong way");
            else if (Notice.bRival) Action=TEXT("Car in trouble");
            break;
        }
        const FString Heading=Notice.Sector ?
            FString::Printf(TEXT("%s   /   S%d"),Title,Notice.Sector) : FString(Title);
        RoundPanel(20*S,Top,206*S,55*S,8*S,Glass);
        RoundPanel(30*S,Top+10*S,9*S,35*S,4*S,T.Text);
        RoundPanel(31*S,Top+11*S,7*S,33*S,3*S,Colour);
        Type(Heading,49*S,Top+16*S,17*S,T.Text,167*S,0,true);
        Type(Action,49*S,Top+38*S,16*S,Detail,167*S);
    }
}

// Cache the two public layouts in metres. Only the marker positions change
// as the cars move. Both boundaries use the same timing beams as the clock.
void ATrackLabHUD::DrawCircuitMap(const ATrackLabDrive& Run,float S)
{
    struct FMap
    {
        static constexpr int32 Steps() { return 144; }
        TArray<FVector2D> Line;
        FVector2D Origin;
        FVector2D Extent;
        std::array<double,2> Gates;
        explicit FMap(const TrackLab::FRaceRoute& Route)
        {
            FBox2D Bounds(ForceInit);
            for (int I=0; I<=Steps(); ++I)
            {
                const auto P=Route.Sample(Route.LengthM()*I/Steps());
                const FVector2D Point(P.X,P.Y);
                Bounds+=Point;
                Line.Add(Point);
            }
            Origin=Bounds.GetCenter();
            Extent=Bounds.GetSize();
            Gates=Route.SectorGatesM();
        }
    };
    static const FMap Indy(TrackLab::FRaceRoute{false}), GP(TrackLab::FRaceRoute{true});
    const auto& Map=Run.Route.bGP ? GP : Indy;
    // FPS has a one-to-one minimum scale. Leave space for the car marker
    // at the northernmost bend even at 960 x 600.
    const float Top=bShowFPS ? FMath::Max(78*S,60.f*FMath::Max(1.f,S)+14*S) : 78*S;
    const FVector2D Centre(Canvas->SizeX-140*S,.5*(Top+200*S));
    const double Zoom=FMath::Min(212.*S/Map.Extent.X,(200.*S-Top)/Map.Extent.Y);
    auto Project=[&](FVector2D P) { return Centre+(P-Map.Origin)*Zoom; };
    const auto Black=FLinearColor(.006f,.009f,.017f);
    const auto White=FLinearColor::White;
    const auto Blue=FLinearColor(.07f,.74f,1.f);
    const auto Orange=FLinearColor(1.f,.27f,.04f);
    const double Length=Run.Route.LengthM();
    auto Pos=[&](int32 I) { return Project(Map.Line[I]); };
    TrackLab::StrokeLoop(Canvas->Canvas,Map.Steps(),7.*S,Pos,[&](int32){ return Black; });
    TrackLab::StrokeLoop(Canvas->Canvas,Map.Steps(),3.5*S,Pos,[&](int32 I)
    {
        const double M=Length*I/Map.Steps();
        return M<Map.Gates[0] ? Blue : M<Map.Gates[1] ? Orange : White;
    });
    auto Dot=[&](const TrackLab::FRacePoint& P,float R,FLinearColor Ink,FLinearColor Edge)
    {
        const auto Point=Project({P.X,P.Y});
        for (int I=0; I<2; ++I)
        {
            const float Radius=(I ? R : R+2)*S;
            RoundPanel(Point.X-Radius,Point.Y-Radius,Radius*2,Radius*2,Radius,I ? Ink : Edge);
        }
    };
    for (const double Gate : Map.Gates) Dot(Run.Route.Sample(Gate),3,White,Black);
    const auto* Rival=Run.RivalDriver();
    if (IsValid(Rival) && Rival->bReady) Dot(Rival->Road,5,Orange,Black);
    Dot(Run.Road,6,FLinearColor(.94f,.005f,.04f),White);
}

void ATrackLabHUD::DrawDriving(const ATrackLabDrive& Run)
{
    const float S=FMath::Min(Canvas->SizeX/1280.f,Canvas->SizeY/800.f);
    if (S<=0.f) return;
    const float W=Canvas->SizeX/S,H=Canvas->SizeY/S;
    const auto& T=TrackLab::Theme(ThemeIndex);
    const auto Text=T.Text, Dim=FMath::Lerp(T.Muted,Text,.74f);
    const auto Glass=T.Base.CopyWithNewOpacity(.71f);
    const auto Rule=Text.CopyWithNewOpacity(.24f);
    const bool Light=ThemeIndex==3;
    const auto Cyan=Light ? FLinearColor(.005f,.17f,.31f) : FLinearColor(.08f,.76f,1.f);
    const auto Orange=Light ? FLinearColor(.4f,.08f,.003f) : FLinearColor(1.f,.4f,.07f);
    const auto Green=Light ? FLinearColor(.003f,.18f,.04f) : FLinearColor(.12f,.96f,.32f);
    const auto Ink=[&](const FString& Str,float X,float Y,float Size,float Max,FLinearColor C,float Align=0.f,bool Bold=false)
    {
        Type(Str,X*S,Y*S,Size*S,C,Max*S,Align,Bold);
    };
    auto Pane=[&](float X,float Y,float Width,float Height,float Opacity)
    {
        RoundPanel(X*S,Y*S,Width*S,Height*S,7*S,T.Base.CopyWithNewOpacity(Opacity));
    };
    const auto& Clock=Run.Timing;
    const int Live=Clock.ActiveSector();
    auto Time=[](double Seconds)
    {
        return Seconds>0. ? LapClock(Seconds) : FString(TEXT("—"));
    };
    const auto* Other=Run.RivalDriver();
    const bool Pair=IsValid(Other) && Other->bReady && Other->Route.bGP==Run.Route.bGP;
    const bool Tow=Run.Recovery.bAdvised && Run.CanRequestRecovery();
    Pane(24,22,298,38,.9f);
    for (int I=0; I<3; ++I)
        DrawLine((35+8*I)*S,50*S,(44+8*I)*S,32*S,T.Primary,5*S);
    RaceType(Run.Route.bGP ? TEXT("BRANDS HATCH GP") : TEXT("BRANDS HATCH INDY"),
             70*S,40*S,23*S,Text,235*S);
    DrawRect(T.Primary,24*S,57*S,298*S,3*S);
    Pane(24,61,298,152,.72f);
    Ink(FString::Printf(TEXT("LAP  %02d"),Run.CompletedLaps+1),36,78,14,100,Dim,0,true);
    const TCHAR* Phase=Run.ServiceTime>=0. ? TEXT("Pit stop") :
        Run.Signals.BlockTiming() ? TEXT("Pit required") :
        Clock.bFinishRequested ? (Live<0 ? TEXT("Finish next valid lap") : TEXT("Finish this lap")) :
        Live<0 ? (Clock.bInterrupted ? TEXT("Lap invalid") : TEXT("Cross line to start")) :
        Clock.LiveOwner==TrackLab::ELapOwner::Assisted ? TEXT("Assisted") : TEXT("Timed");
    Ink(Phase,309,78,14,165,Text,1,true);
    RaceType(LapClock(Run.LapStart<0. ? -1. : Run.Elapsed-Run.LapStart),35*S,107*S,40*S,Text,235*S);
    DrawRect(Rule,35*S,131*S,275*S,S);
    using EOwner=TrackLab::ELapOwner;
    using EResult=TrackLab::ETimingResult;
    auto DriverTag=[&](EOwner Who,float Y)
    {
        if (Who==EOwner::None) return;
        Ink(Who==EOwner::AI ? TEXT("AI") : Who==EOwner::You ? TEXT("YOU") : TEXT("ASSISTED"),
            194,Y,12,65,Who==EOwner::AI ? Cyan : Who==EOwner::You ? Orange : Dim,1,true);
    };
    const auto ResultInk=[&](EResult Result)
    {
        return Result==EResult::Fastest ? (Light ? FLinearColor(.24f,.025f,.44f) : FLinearColor(.78f,.42f,1.f)) :
            Result==EResult::Personal ? Green : Result==EResult::Slower ? Orange : Text;
    };
    const auto Result=Clock.Results[0];
    Ink(TEXT("Last"),36,145,15,51,Dim);
    Ink(Result==EResult::Fastest ? TEXT("TOP") : Result==EResult::Personal ? TEXT("PB") :
        Result==EResult::Slower ? TEXT("+") : Result==EResult::Equal ? TEXT("=") : TEXT(""),
        89,145,12,37,ResultInk(Result),0,true);
    DriverTag(Clock.LastOwner,145);
    Ink(Time(Run.LastLap),309,145,16,109,ResultInk(Result),1,true);
    Ink(TEXT("Session best"),36,166,15,89,Dim);
    DriverTag(Clock.BestOwner,166);
    Ink(Time(Run.BestLap),309,166,16,109,Text,1,true);
    DrawRect(Rule,35*S,179*S,275*S,S);
    Ink(TEXT("YOU"),36,196,13,35,Orange,0,true);
    Ink(Time(Clock.You.BestLap),158,196,14,86,Text,1,true);
    Ink(TEXT("AI"),180,196,13,22,Cyan,0,true);
    Ink(Time(Clock.AI.BestLap),309,196,14,101,Text,1,true);
    Pane(24,215,298,35,.83f);
    const FLinearColor Splits[]={Cyan,Orange,Text};
    Ink(Live>=0 ? FString::Printf(TEXT("S%d   LIVE"),Live+1) : FString(TEXT("NO LIVE SPLIT")),
        36,232,14,132,Live>=0 ? Splits[Live] : Dim,0,true);
    RaceType(Live>=0 ? LapClock(FMath::Max(0.,Run.Elapsed-Clock.GateTime)) : FString(TEXT("—")),
        309*S,232*S,25*S,Text,137*S,1);
    Pane(24,252,298,128,.66f);
    const TCHAR* Labels[]={TEXT("BEST"),TEXT("LATEST"),TEXT("YOU"),TEXT("AI")};
    const float End[]={120,184,249,312};
    const auto Latest=Clock.DisplayLatest();
    for (int I=0; I<4; ++I) Ink(Labels[I],End[I],267,12,57,I==2 ? Orange : I==3 ? Cyan : Dim,1,true);
    for (int I=0; I<3; ++I)
    {
        const float Y=294+29*I;
        DrawRect(Rule,34*S,(Y-15)*S,277*S,S);
        RoundPanel(34*S,(Y-10)*S,26*S,20*S,4*S,Splits[I]);
        Ink(FString::Printf(TEXT("S%d"),I+1),47,Y,14,24,T.Base,.5f,true);
        auto Best=[&](double Value)
        {
            if (Value<=0.) return 0.;
            if (Value==Clock.LatestSectors[I]) return Latest[I];
            return Value<Clock.LatestSectors[I] ? FMath::Min(Value,Latest[I]) : Value;
        };
        const double Values[]={Best(Clock.BestSectors[I]),Latest[I],Best(Clock.You.BestSectors[I]),Best(Clock.AI.BestSectors[I])};
        for (int J=0; J<4; ++J)
        {
            Ink(Values[J]>0. ? FString::Printf(TEXT("%.3f"),.001*Clock.Milliseconds(Values[J])) : FString(TEXT("—")),
                End[J],Y,14,57,J==1 ? ResultInk(Clock.Results[I+1]) : Text,1,J==0);
        }
    }
    DrawRaceFlag(Run,S,388*S);
    if (!bInstrumentsVisible) DrawCluster(Run,S);
    const auto& Car=Run.Car;
    const auto Label=[&](TrackLab::ERaceTyre Set)
    {
        using TSet=TrackLab::ERaceTyre;
        switch (Set)
        {
        case TSet::Soft: return TEXT("Soft");
        case TSet::FormulaHard: return TEXT("Hard");
        case TSet::Intermediate: return TEXT("Inter");
        case TSet::Wet: return TEXT("Wet");
        default: return Car.Chassis==TrackLab::ERaceModel::Vela ? TEXT("Medium") :
            Car.NextTyre(Set)==TSet::Wet ? TEXT("Standard") : TEXT("Hard");
        }
    };
    const bool bInService=Run.ServiceTime>=0.;
    const bool bPitReady=!bInService && Run.CanService();
    // The data pages replace the right tyre panel but leave service controls live.
    if (bDiagnosticsVisible && !bOptionsVisible && (bPitReady || bInService))
    {
        Pane(24,H-112,270,91,.79f);
        Ink(bInService ? TEXT("IN SERVICE") : TEXT("PIT STOP"),37,H-94,14,118,Text,0,true);
        if (!bInService)
            Ink(bUsingPad ? TEXT("D-pad right   Fit") : TEXT("P   Fit"),281,H-94,14,136,Cyan,1,true);
        DrawRect(Rule,37*S,(H-78)*S,244*S,S);
        Ink(FString::Printf(TEXT("%s   %s"),bInService ? TEXT("Fitting") :
            bUsingPad ? TEXT("Tap L3") : TEXT("U / wheel"),Label(Run.PitTyre)),37,H-62,15,242,Cyan,0,true);
        Ink(bInService ? FString::Printf(TEXT("Elapsed   %.1f s"),Run.ServiceTime) :
            FString::Printf(TEXT("Suggested   %s"),Label(Car.RecommendedTyre(Run.Wetness))),37,H-37,15,242,Text);
    }
    else if (!Tow && !bInService)
    {
        Pane(24,H-112,270,91,.71f);
        Ink(Run.bDemo ? TEXT("AI DRIVER") : TEXT("MANUAL"),37,H-94,14,118,Text,0,true);
        Ink(bUsingPad ? (Run.bDemo ? TEXT("X   Take control") : TEXT("X   Guide")) :
            (Run.bDemo ? TEXT("T   Take control") : TEXT("T   Guide")),281,H-94,14,136,Cyan,1,true);
        DrawRect(Rule,37*S,(H-78)*S,244*S,S);
        Ink(bUsingPad ? TEXT("RB   Camera      Y   Restart") : TEXT("C   Camera       R   Restart"),
            37,H-62,15,242,Text);
        Ink(Run.bDemo ? (bUsingPad ? TEXT("D-pad up    Weather") : TEXT("V   Weather       L   Layout")) :
            (bUsingPad ? TEXT("RT / LT   Drive      B   Reverse") : TEXT("WASD   Drive      Space   Handbrake")),
            37,H-37,15,242,Dim);
    }
    if (bDiagnosticsVisible || bOptionsVisible) return;
    const float X=W-232;
    DrawCircuitMap(Run,S);
    const TCHAR* Actions[]={bUsingPad ? TEXT("Menu   Pause") : TEXT("Esc   Pause"),
        bInService ? TEXT("In service") : bUsingPad ? TEXT("D-pad right   Pit") : TEXT("P   Pit stop"),
        bUsingPad ? TEXT("L3 + R3   Data") : TEXT("F6   Data")};
    for (int I=0; I<3; ++I)
    {
        const float Left=W*.5f-188+127*I;
        RoundPanel(Left*S,43*S,122*S,33*S,6*S,Glass);
        Ink(Actions[I],Left+61,59,14,112,Text,.5f,true);
    }
    Pane(X-20,220,228,70,.79f);
    Ink(Run.bDemo ? TEXT("AI  /  GUIDED LAP") : TEXT("DRIVER  /  PRACTICE"),X-7,239,14,203,Cyan,0,true);
    FString State=Run.Status;
    if (Pair)
    {
        const auto Gap=Run.LapProgress.LeadM(Other->LapProgress);
        State=!Gap ? FString(TEXT("Rival • untimed")) : *Gap==0. ? FString(TEXT("Rival • level")) :
            FString::Printf(TEXT("P%d / 2     %.1f m %s"),*Gap>0. ? 1 : 2,FMath::Abs(*Gap),*Gap>0. ? TEXT("ahead") : TEXT("behind"));
    }
    Ink(State,X-7,266,16,202,Text,0,true);
    const double Lat=Car.LateralG(), Long=Car.LongitudinalG();
    Pane(X,H-380,208,80,.68f);
    const float CX=X+42,CY=H-340;
    static const auto Circle=[]
    {
        std::array<FVector2D,48> P;
        for (int32 I=0; I<int32(P.size()); ++I)
        {
            const double A=2.*UE_DOUBLE_PI*I/int32(P.size());
            P[I]=FVector2D(FMath::Cos(A),FMath::Sin(A));
        }
        return P;
    }();
    for (const double R : {31.,16.})
        TrackLab::StrokeLoop(Canvas->Canvas,int32(Circle.size()),S,
            [&](int32 I){ return (FVector2D(CX,CY)+Circle[I]*R)*S; },[&](int32){ return T.Muted; });
    DrawRect(Rule,(CX-32)*S,CY*S,64*S,S);
    DrawRect(Rule,CX*S,(CY-32)*S,S,64*S);
    const float Scale=31/FMath::Max(2.,FMath::Sqrt(Lat*Lat+Long*Long));
    RoundPanel((CX+Lat*Scale-5)*S,(CY-Long*Scale-5)*S,10*S,10*S,5*S,T.Primary);
    Ink(TEXT("G-FORCE"),X+84,H-363,14,112,Text,0,true);
    for (int I=0; I<2; ++I)
    {
        Ink(I ? TEXT("LONG") : TEXT("LAT"),X+84,H-340+21*I,12,43,Dim,0,true);
        Ink(FString::Printf(TEXT("%+.2f g"),I ? Long : Lat),X+196,H-340+21*I,14,67,Text,1,true);
    }
    const float Y=H-284;
    Pane(X,Y,208,233,.73f);
    Ink(Run.CarId,X+12,Y+17,15,108,Text,0,true);
    Ink(Run.bRaining ? TEXT("RAIN") : Run.Wetness>.02f ? TEXT("DAMP") : TEXT("DRY"),
        X+196,Y+17,14,75,Run.bRaining ? Cyan : Dim,1,true);
    DrawRect(Rule,(X+10)*S,(Y+34)*S,188*S,S);
    RoundPanel((X+88)*S,(Y+52)*S,32*S,113*S,10*S,Dim);
    RoundPanel((X+92)*S,(Y+77)*S,24*S,53*S,8*S,T.Base);
    RoundPanel((X+94)*S,(Y+90)*S,20*S,29*S,5*S,T.Muted);
    const TCHAR* WheelNames[]={TEXT("FL"),TEXT("FR"),TEXT("RL"),TEXT("RR")};
    for (int I=0; I<4; ++I)
    {
        const auto& Tire=Car.Wheels[I];
        const float L=X+((I&1) ? 137 : 10), Top=Y+48+68*(I/2);
        const auto Health=TrackLab::FTyreReadout::From(Tire);
        using EState=TrackLab::FTyreReadout::EState;
        const auto Colour=Health.State==EState::Critical ? T.Highlight : Health.State==EState::Warning ?
            Orange : Health.State==EState::Cold ? Cyan : Green;
        RoundPanel((X+((I&1) ? 123 : 75))*S,(Top+10)*S,10*S,32*S,4*S,Colour);
        Ink(WheelNames[I],L,Top+6,13,20,Dim,0,true);
        if (!Tire.bWheelReleased)
        {
            Ink(FString::Printf(TEXT("%.0f%%"),100*Health.Life),L+60,Top+6,15,40,Text,1,true);
            Ink(FString::Printf(TEXT("%.0f°C"),Tire.TemperatureC),L,Top+26,16,60,Colour,0,true);
        }
        Ink(Health.Label,L,Top+44,14,61,Colour,0,true);
    }
    DrawRect(Rule,(X+10)*S,(Y+178)*S,188*S,S);
    if (bInService || bPitReady)
    {
        if (bInService)
        {
            Ink(FString::Printf(TEXT("In service   %.1f s"),Run.ServiceTime),X+12,Y+194,14,184,Text,0,true);
            Ink(FString::Printf(TEXT("Fitting   %s"),Label(Run.PitTyre)),X+12,Y+216,14,184,Cyan);
        }
        else
        {
            Ink(FString::Printf(TEXT("%s   %s"),bUsingPad ? TEXT("L3") : TEXT("U / wheel"),Label(Run.PitTyre)),
                X+12,Y+194,14,184,Cyan,0,true);
            Ink(FString::Printf(TEXT("Suggested   %s"),Label(Car.RecommendedTyre(Run.Wetness))),
                X+12,Y+216,14,184,Text);
        }
        return;
    }
    Ink(FString::Printf(TEXT("%d RPM"),FMath::RoundToInt32(Car.EngineRpm)),X+12,Y+194,14,103,Dim,0,true);
    Ink(Run.bDemo ? TEXT("GUIDE") : TEXT("MANUAL"),X+196,Y+194,13,78,Dim,1,true);
    Ink(Run.PartsReleased>0 ? FString::Printf(TEXT("Parts lost   %d"),Run.PartsReleased) :
        FString::Printf(TEXT("%s   •   life remaining"),Label(Car.Wheels[0].Compound)),X+12,Y+216,14,184,Text);
}
