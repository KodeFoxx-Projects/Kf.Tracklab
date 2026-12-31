#include "TrackLabGameMode.h"
#include "TrackLabAudio.h"
#include "TrackLabTheme.h"
#include "CarPaint.h"
#include "TrackLabDrive.h"
#include "Application/SlateApplicationBase.h"
#include "GenericPlatform/GenericApplication.h"
#include "Engine/Canvas.h"
#include "Engine/Engine.h"
#include "GameFramework/PlayerController.h"
#include "InputCoreTypes.h"
#include "Misc/App.h"
#include "Misc/CoreMisc.h"

namespace
{
constexpr int32 Main[] = {0,1,2,3,4,5,TrackLab::PaintMenu,9,8};
constexpr int32 Settings[] = {10,6,11,7,13,14,12};
constexpr int32 ControllerRows[] = {15,16,17,18,19,20,21,22};
using EDrift = TrackLab::FRacePad::EDrift;

bool PadAttached()
{
    if (!FSlateApplicationBase::IsInitialized()) return false;
    const auto App = FSlateApplicationBase::Get().GetPlatformApplication();
    return App && App->IsGamepadAttached();
}

void SampleNeutral(TrackLab::FRacePad& Pad, const APlayerController& PC)
{
    const double Now = FPlatformTime::Seconds();
    const FKey Axes[] = {EKeys::Gamepad_LeftX,EKeys::Gamepad_LeftTriggerAxis,EKeys::Gamepad_RightTriggerAxis};
    Pad.Sample(PC.GetInputAnalogKeyState(Axes[Pad.Axis]),Now-Pad.LastSample,PadAttached(),FApp::HasFocus());
    Pad.LastSample = Now;
}

FString DisplayModel(const FString& Key)
{
    static const TMap<FString,FString> Names{
        {TEXT("GT"),TEXT("Aldera GT")}, {TEXT("Ironvale"),TEXT("Ironvale RT")},
        {TEXT("FunCup"),TEXT("Fun Cup 1.8")}, {TEXT("Vela"),TEXT("Vela F26")},
        {TEXT("Clio"),TEXT("Clio Cup")}, {TEXT("M2"),TEXT("M2 CS Racing")},
        {TEXT("Apex"),TEXT("Apex Runner")}, {TEXT("Kessel"),TEXT("Kessel T8")},
        {TEXT("Boreal"),TEXT("Boreal HX")}, {TEXT("Montier"),TEXT("Montier 79")},
        {TEXT("Aster"),TEXT("Aster X1")}, {TEXT("Volante"),TEXT("Volante RS")},
        {TEXT("Mirage"),TEXT("Mirage LM")}, {TEXT("WildComet"),TEXT("Wild Comet")}
    };
    if (const auto* Name = Names.Find(Key)) return *Name;
    return Key;
}
}

void ATrackLabHUD::OpenSelection(ATrackLabDrive& Run, bool bOpen)
{
    Run.FinishPaint(false);
    Run.bControlsBlocked = bMenu = bOpen;
    Run.ShowSelection(bOpen);
    MenuRow = 0;
    bMenuSettings = false;
    Run.Pad.Drift = EDrift::Idle;
    PlayerOwner->bShowMouseCursor = bOpen;
    if (bOpen)
    {
        bPointer = false;
        PlayerOwner->SetInputMode(FInputModeGameAndUI().SetHideCursorDuringCapture(false)
            .SetLockMouseToViewportBehavior(EMouseLockMode::DoNotLock));
    }
    else
    {
        bPausedForPad = false;
        PlayerOwner->SetInputMode(FInputModeGameOnly());
        Run.ArmControls();
    }
}

void ATrackLabHUD::SelectAction(ATrackLabDrive& Run,int32 Direction)
{
    if (MenuRow>=TrackLab::FirstPaint)
    {
        if (MenuRow<TrackLab::ApplyPaint)
        {
            Run.PreviewPaint(MenuRow-TrackLab::FirstPaint);
            if (!bPointer) MenuRow=TrackLab::ApplyPaint;
        }
        else
        {
            Run.FinishPaint(MenuRow==TrackLab::ApplyPaint);
            MenuRow=TrackLab::PaintMenu;
        }
        return;
    }
    auto& Pad = Run.Pad;
    auto& Axis = Pad.Axes[Pad.Axis];
    if (MenuRow!=20) Pad.Drift=EDrift::Idle;
    switch (MenuRow)
    {
    case 0:
        if (!bStarted) Run.StartTrial(false);
        bStarted = true;
        OpenSelection(Run,false);
        break;
    case 1:
        Run.CycleModel(Direction);
        bStarted = false;
        break;
    case 2:
        Run.SelectLayout(Direction);
        bStarted = false;
        break;
    case 3: Run.bRaining = !Run.bRaining; break;
    case 4:
        Run.StartTrial(true);
        bStarted = true;
        OpenSelection(Run,false);
        break;
    case 5: Workshop.bOpen = true; break;
    case 6:
        if (Run.Audio) Run.Audio->AdjustVolume(5*Direction);
        break;
    case 7: ToggleFPS(); break;
    case 9: bMenuSettings = true; MenuRow = 10; break;
    case 10:
        ThemeIndex = (ThemeIndex+4+Direction)%4;
        GConfig->SetInt(TEXT("TrackLab.Display"),TEXT("Theme"),ThemeIndex,GGameUserSettingsIni);
        GConfig->Flush(false,GGameUserSettingsIni);
        break;
    case 11: if (Run.Audio) Run.Audio->ToggleMute(); break;
    case 12: bMenuSettings = false; MenuRow = 9; break;
    case 13: if (Run.bReady && !Run.bTelemetry) StartGraphicsTest(); break;
    case 14: MenuRow=15; break;
    case 15: Run.AdjustRumble(Direction); break;
    case 16: Pad.Axis=(Pad.Axis+3+Direction)%3; break;
    case 17: Axis.Dead+=Direction; Run.SavePadAxis(); break;
    case 18: Axis.Full+=Direction; Run.SavePadAxis(); break;
    case 19: Axis.Curve+=10*Direction; Run.SavePadAxis(); break;
    case 20:
        if (Pad.Drift==EDrift::Review)
        {
            SampleNeutral(Pad,*PlayerOwner);
            if (Pad.Drift!=EDrift::Review) break;
            Axis.Dead=Pad.Suggestion();
            Run.SavePadAxis();
            Pad.Drift=EDrift::Applied;
        }
        else if (Pad.Drift==EDrift::Measuring) Pad.Drift=EDrift::Cancelled;
        else
        {
            Pad.Drift=EDrift::Measuring;
            Pad.Elapsed=Pad.Peak=0.;
            Pad.LastSample=FPlatformTime::Seconds();
            SampleNeutral(Pad,*PlayerOwner);
        }
        break;
    case 21:
        Axis=TrackLab::FRacePad{}.Axes[Pad.Axis];
        Run.SavePadAxis();
        break;
    case 22: MenuRow=14; break;
    case TrackLab::PaintMenu:
        if (Run.CanPaint()) MenuRow=TrackLab::FirstPaint+Run.CurrentPaint();
        break;
    case 8: RequestEngineExit(TEXT("TrackLab desktop exit")); break;
    }
}

void ATrackLabHUD::DrawSelection(ATrackLabDrive& Run)
{
    auto Press = [this](const FKey& A,const FKey& B)
    {
        return PlayerOwner->WasInputKeyJustPressed(A) || PlayerOwner->WasInputKeyJustPressed(B);
    };
    const auto Adjustable = [](int I){return (I>=1 && I<=3) || I==6 || I==7 || I==10 || I==11 || (I>=15 && I<=19);};
    auto& Pad=Run.Pad;
    const bool bMeasuring=Pad.Drift==EDrift::Measuring;
    if (MenuRow==20 && (bMeasuring || Pad.Drift==EDrift::Review)) SampleNeutral(Pad,*PlayerOwner);
    auto Back = [&]()
    {
        if (Pad.Drift==EDrift::Measuring || Pad.Drift==EDrift::Review) Pad.Drift=EDrift::Cancelled;
        else if (bMenuSettings && MenuRow>=15) MenuRow=14;
        else if (bMenuSettings) { bMenuSettings=false; MenuRow=9; }
        else if (bStarted) OpenSelection(Run,false);
    };
    if (!bOptionsVisible && MenuRow>=TrackLab::FirstPaint)
    {
        const bool bTab=PlayerOwner->WasInputKeyJustPressed(EKeys::Tab);
        const bool bShift=PlayerOwner->IsInputKeyDown(EKeys::LeftShift) || PlayerOwner->IsInputKeyDown(EKeys::RightShift);
        const bool bUp=Press(EKeys::Up,EKeys::Gamepad_DPad_Up) || PadStep==1 || (bTab && bShift);
        const bool bDown=Press(EKeys::Down,EKeys::Gamepad_DPad_Down) || PadStep==2 || (bTab && !bShift);
        const bool bLess=Press(EKeys::Left,EKeys::Gamepad_DPad_Left) || PadStep==3;
        const bool bMore=Press(EKeys::Right,EKeys::Gamepad_DPad_Right) || PadStep==4;
        if (Press(EKeys::Escape,EKeys::Gamepad_FaceButton_Right) || PlayerOwner->WasInputKeyJustPressed(EKeys::Gamepad_Special_Right))
        {
            Run.FinishPaint(false);
            MenuRow=TrackLab::PaintMenu;
        }
        else if (Press(EKeys::Enter,EKeys::Gamepad_FaceButton_Bottom)) SelectAction(Run,1);
        else if (bUp || bDown || bLess || bMore)
        {
            if ((bLess || bMore) && MenuRow>=TrackLab::ApplyPaint)
                MenuRow=bLess ? TrackLab::ApplyPaint : TrackLab::CancelPaint;
            else
            {
                MenuRow+=bUp || bLess ? -1 : 1;
                if (MenuRow<TrackLab::FirstPaint) MenuRow=TrackLab::CancelPaint;
                if (MenuRow>TrackLab::CancelPaint) MenuRow=TrackLab::FirstPaint;
            }
            if (MenuRow<TrackLab::ApplyPaint) Run.PreviewPaint(MenuRow-TrackLab::FirstPaint);
        }
    }
    else if (!bOptionsVisible)
    {
        const bool bControllerPage=bMenuSettings && MenuRow>=15;
        const auto* Rows = bControllerPage ? ControllerRows : bMenuSettings ? Settings : Main;
        const int32 Count = bControllerPage ? UE_ARRAY_COUNT(ControllerRows) : bMenuSettings ? UE_ARRAY_COUNT(Settings) : UE_ARRAY_COUNT(Main);
        int32 Index = 0;
        while (Index<Count-1 && Rows[Index]!=MenuRow) ++Index;
        const bool bTab = PlayerOwner->WasInputKeyJustPressed(EKeys::Tab);
        const bool bShift = PlayerOwner->IsInputKeyDown(EKeys::LeftShift) || PlayerOwner->IsInputKeyDown(EKeys::RightShift);
        if (Press(EKeys::Up,EKeys::Gamepad_DPad_Up) || (!bMeasuring && PadStep==1) || (bTab && bShift))
            MenuRow = Rows[(Index+Count-1)%Count];
        else if (Press(EKeys::Down,EKeys::Gamepad_DPad_Down) || (!bMeasuring && PadStep==2) || (bTab && !bShift))
            MenuRow = Rows[(Index+1)%Count];
        const bool bLess = Press(EKeys::Left,EKeys::Gamepad_DPad_Left) || PadStep==3;
        const bool bMore = Press(EKeys::Right,EKeys::Gamepad_DPad_Right) || PadStep==4;
        if (Run.Audio)
        {
            if (PlayerOwner->WasInputKeyJustPressed(EKeys::M)) Run.Audio->ToggleMute();
            if (PlayerOwner->WasInputKeyJustPressed(EKeys::LeftBracket)) Run.Audio->AdjustVolume(-5);
            if (PlayerOwner->WasInputKeyJustPressed(EKeys::RightBracket)) Run.Audio->AdjustVolume(5);
        }
        if (PlayerOwner->WasInputKeyJustPressed(EKeys::T)) { const int32 Row = MenuRow; MenuRow = 10; SelectAction(Run,1); MenuRow = Row; }
        if (PlayerOwner->WasInputKeyJustPressed(EKeys::Gamepad_Special_Right))
        {
            if (bMenuSettings || bStarted) Back();
            else { bMenuSettings = true; MenuRow = 10; }
        }
        else if (Adjustable(MenuRow) && (bLess || bMore)) SelectAction(Run,bLess ? -1 : 1);
        else if ((MenuRow==8 || MenuRow==9) && (bLess || bMore)) MenuRow = bLess ? 9 : 8;
        else if ((MenuRow==5 || MenuRow==TrackLab::PaintMenu) && (bLess || bMore)) MenuRow=bLess ? 5 : TrackLab::PaintMenu;
        else if (Press(EKeys::Enter,EKeys::Gamepad_FaceButton_Bottom)) SelectAction(Run,1);
        else if (Press(EKeys::Escape,EKeys::Gamepad_FaceButton_Right)) Back();
    }
    if (MenuRow!=20) Pad.Drift=EDrift::Idle;
    if (!bMenu) return;
    const auto& T = TrackLab::Theme(ThemeIndex);
    const float S = FMath::Min(Canvas->SizeY/720.f,Canvas->SizeX/1152.f);
    const float X = 32*S, Y = (Canvas->SizeY-650*S)*.5f;
    const auto Box = [&](float U,float V,float W,float H,float R,FLinearColor C)
    {
        RoundPanel(X+U*S,Y+V*S,W*S,H*S,R*S,C);
    };
    const auto Label = [&](const FString& Text,float U,float V,float Size,FLinearColor C,float Max,float Align=0.f,bool bBold=false)
    {
        Type(Text,X+S*U,Y+S*V,Size*S,C,S*Max,Align,bBold);
    };
    const auto Hit = [&](int32 I,float U,float V,float W,float H)
    {
        for (int32 D=0; D<2; ++D)
            AddHitBox({X+(U+.5f*W*D)*S,Y+V*S},{.5f*W*S,H*S},
                FName(*FString::Printf(TEXT("Session_%d"),2*I+D)),true);
    };
    float MX=-1.f, MY=-1.f;
    PlayerOwner->GetMousePosition(MX,MY);
    MX=(MX-X)/S;
    MY=(MY-Y)/S;
    Box(0,6,376,650,26,FLinearColor(0,0,0,.24f));
    Box(0,0,376,650,26,T.Base);
    for (int32 I=0;I<3;++I)
        DrawLine(X+(25+10*I)*S,Y+51*S,X+(37+10*I)*S,Y+24*S,I==2 ? T.Text : T.Primary,6*S);
    Label(TEXT("TRACKLAB"),72,37,26,T.Text,165,0,true);
    Box(262,22,92,29,14,T.Hover);
    const bool bMuted = !Run.Audio || Run.Audio->IsMuted();
    const bool bZero = Run.Audio && Run.Audio->VolumePercent()==0;
    Label(bMuted ? TEXT("MUTED") : bZero ? TEXT("SILENT") : TEXT("PREVIEW"),308,36,14,T.Text,79,.5f,true);
    if (MenuRow>=TrackLab::FirstPaint)
    {
        Label(TEXT("Car paint"),23,96,39,T.Text,324,0,true);
        Label(DisplayModel(Run.CarId),24,139,17,T.Muted,326);
        const auto Tile=[&](int32 I,float U,float V,float W,float H,bool bMain)
        {
            const bool bFocus=!bPointer && MenuRow==I;
            const bool bHover=bPointer && MX>=U && MX<U+W && MY>=V && MY<V+H;
            if (bFocus) Box(U-3,V-3,W+6,H+6,15,T.Highlight);
            Box(U,V,W,H,12,bMain ? T.Primary : bFocus ? T.Active : bHover ? T.Hover : T.Surface);
            Hit(I,U,V,W,H);
        };
        for (int32 I=0; I<UE_ARRAY_COUNT(TrackLab::Paints); ++I)
        {
            const auto& Scheme=TrackLab::Paints[I];
            const float V=162.f+51.f*I;
            Tile(TrackLab::FirstPaint+I,21,V,334,43,false);
            if (I)
            {
                Box(34,V+9,57,25,6,TrackLab::PaintColour(Scheme.Body));
                Box(69,V+9,10,25,0,TrackLab::PaintColour(Scheme.Trim));
            }
            else Label(TEXT("Stock"),62,V+21.5f,15,T.Muted,60,.5f);
            Label(Scheme.Name,105,V+21.5f,19,T.Text,149,0,true);
            if (I==Run.CurrentPaint() || I==Run.SavedPaint())
                Label(I==Run.SavedPaint() ? TEXT("Saved") : TEXT("Preview"),340,V+21.5f,15,T.Text,78,1);
        }
        Tile(TrackLab::ApplyPaint,21,535,181,54,true);
        Tile(TrackLab::CancelPaint,213,535,142,54,false);
        Label(TEXT("Apply"),111,562,21,T.OnPrimary,158,.5f,true);
        Label(TEXT("Cancel"),284,562,19,T.Text,128,.5f,true);
        Label(bUsingPad ? TEXT("D-pad  Preview     A  Select     B  Cancel") :
                          TEXT("Arrows  Preview    Enter  Select    Esc  Cancel"),188,619,16,T.Muted,335,.5f);
        return;
    }
    const bool bController = bMenuSettings && MenuRow>=15;
    Label(bController ? TEXT("Controller") : bMenuSettings ? TEXT("Settings") : bStarted ? TEXT("Paused") : TEXT("Quick drive"),
        23,96,39,T.Text,324,0,true);
    const auto& Axis=Pad.Axes[Pad.Axis];
    const TCHAR* AxisNames[]={TEXT("Steering"),TEXT("LT   Brake"),TEXT("RT   Throttle")};
    const FString Measure = Pad.Drift==EDrift::Measuring ? TEXT("Cancel measurement") :
        Pad.Drift==EDrift::Review ? FString::Printf(TEXT("Apply %d%% dead zone"),Pad.Suggestion()) : TEXT("Measure drift");
    const FString Captions[] = {bStarted ? TEXT("Resume drive") : TEXT("Start driving"), TEXT("Car"), TEXT("Track"), TEXT("Weather"),
        Run.bCircuit ? TEXT("Watch a lap") : TEXT("Watch a crash"), TEXT("Design track"), TEXT("Volume"),
        TEXT("Show FPS"),TEXT("Quit"),TEXT("Settings"),TEXT("Theme"),TEXT("Sound"),TEXT("Back"),TEXT("Test graphics"),
        TEXT("Controller"),TEXT("Rumble"),TEXT("Axis"),TEXT("Dead zone"),TEXT("Full at"),TEXT("Curve"),Measure,
        TEXT("Reset this axis"),TEXT("Back"),Run.CanPaint() ? TEXT("Paint") : TEXT("Paint off")};
    const FString Values[] = {TEXT(""),DisplayModel(Run.CarId), Run.bCircuit ?
            (Run.Route.bGP ? TEXT("Brands Hatch GP") : TEXT("Brands Hatch Indy")) : TEXT("Crash range"),
        Run.bRaining ? TEXT("Rain") : TEXT("Sunshine"),TEXT(""),TEXT("F4"),
        Run.Audio ? FString::Printf(TEXT("%d%%"),Run.Audio->VolumePercent()) : TEXT("Off"),
        bShowFPS ? TEXT("On") : TEXT("Off"),TEXT(""),TEXT(""),T.Name,
        bMuted ? TEXT("Muted") : bZero ? TEXT("Silent (0%)") : TEXT("On"),TEXT(""),TEXT(""),
        TEXT(""),Run.RumblePercent() ? FString::Printf(TEXT("%d%%"),Run.RumblePercent()) : TEXT("Off"),
        AxisNames[Pad.Axis],FString::Printf(TEXT("%d%%"),Axis.Dead),FString::Printf(TEXT("%d%%"),Axis.Full),
        FString::Printf(TEXT("%.2f   %s"),Axis.Curve*.01,Axis.Curve==100 ? TEXT("Linear") :
            Axis.Curve>100 ? TEXT("Gentle") : TEXT("Quick"))};
    auto Row = [&](int32 I,float U,float V,float W,float H,bool bMain=false)
    {
        const bool bSel=!bPointer && I==MenuRow, bOver=bPointer && MX>=U && MX<U+W && MY>=V && MY<V+H;
        const bool bStep=Adjustable(I);
        const auto Face = bMain ? T.OnPrimary : T.Text;
        if (bSel) Box(U-3,V-3,W+6,H+6,16,T.Highlight);
        Box(U,V,W,H,13,bMain ? T.Primary : bSel ? T.Active : bOver ? T.Hover : T.Surface);
        Label(Captions[I],U+16,V+H*.5f,bMain ? 24 : bStep ? 17 : 19,bStep ? T.Muted : Face,
            bStep ? 69 : I==5 ? W-80 : W-54,0,!bStep);
        auto Arrow = [&](float A, int32 Sign)
        {
            const float Start=X+(U+A-3*Sign)*S, End=X+(U+A+3*Sign)*S, Mid=Y+(V+H*.5f)*S;
            for (int D : {-1,1}) DrawLine(Start,Mid+D*6*S,End,Mid,Face,2*S);
        };
        if (bStep)
        {
            Arrow(101,-1);
            Arrow(W-21,1);
            Label(Values[I],U+W*.5f+40,V+H*.5f,19,T.Text,W-146,.5f,true);
        }
        else if (I==5) Label(bUsingPad ? TEXT("View") : TEXT("F4"),U+W-16,V+H*.5f,16,T.Muted,52,1);
        else if (I!=8) Arrow(W-22,1);
        Hit(I,U,V,W,H);
    };
    if (bController)
    {
        for (int I=15; I<=20; ++I) Row(I,21,130+(I-15)*53,334,45);
        const TCHAR* Hint=TEXT("Release the selected control for 2 seconds.");
        if (MenuRow==15) Hint=TEXT("Feel kerbs, locked brakes and impacts.");
        if (MenuRow==17) Hint=TEXT("Ignore small movements near rest.");
        if (MenuRow==18) Hint=TEXT("Travel needed to reach maximum input.");
        if (MenuRow==19) Hint=TEXT("Gentle softens the first part of travel.");
        if (MenuRow==21) Hint=TEXT("Restore this axis only.");
        if (Pad.Drift==EDrift::Measuring) Hint=TEXT("Keep this control still for 2 seconds.");
        if (Pad.Drift==EDrift::Review) Hint=TEXT("Peak drift rounded up plus one point.");
        if (Pad.Drift==EDrift::Applied) Hint=TEXT("Dead zone saved. Release before driving.");
        if (Pad.Drift==EDrift::Movement) Hint=TEXT("Too much movement. Release and retry.");
        if (Pad.Drift==EDrift::Disconnected) Hint=TEXT("Connect a gamepad and try again.");
        if (Pad.Drift==EDrift::Cancelled) Hint=TEXT("Cancelled. The dead zone is unchanged.");
        Label(Hint,188,462,15,T.Muted,326,.5f);
        if (Pad.Drift==EDrift::Measuring)
            Box(32,477,FMath::Max(4.f,float(Pad.Elapsed)*156.f),4,2,T.Primary);
        Row(21,21,489,334,45);
        Row(22,21,542,334,48,true);
    }
    else if (bMenuSettings)
    {
        Row(10,21,130,334,47);
        for (int I=0; I<4; ++I)
        {
            Box(38+77*I,184,65,16,8,TrackLab::Theme(I).Primary);
            if (I==ThemeIndex) Box(50+77*I,205,41,3,1,T.Text);
        }
        Row(6,21,218,334,47);
        Row(11,21,274,334,47);
        const TCHAR* AudioHelp = bZero ? TEXT("Raise the volume to hear the car.") :
            bMuted ? TEXT("Changing volume keeps sound muted.") :
            bUsingPad ? TEXT("Use left or right to adjust the volume.") : TEXT("M   Mute sound       [  ]   Adjust volume");
        Label(AudioHelp,188,336,15,T.Muted,330,.5f);
        Row(7,21,352,334,44);
        Row(13,21,404,334,44);
        Label(TEXT("Stationary view    /    About 7 to 19 seconds"),188,463,15,T.Muted,330,.5f);
        Row(14,21,479,334,44);
        Row(12,21,535,334,51,true);
    }
    else
    {
        Row(0,21,139,334,62,true);
        Row(1,21,225,334,53);
        Row(2,21,289,334,53);
        Row(3,21,353,334,53);
        Row(4,21,432,334,47);
        Row(5,21,489,193,47);
        Row(TrackLab::PaintMenu,225,489,130,47);
        Row(9,21,546,193,44);
        Row(8,225,546,130,44);
    }
    const TCHAR* Help = bUsingPad ?
        (bMenuSettings ? TEXT("Stick or D-pad    Adjust      A   Select      B   Back") :
         bStarted ? TEXT("Stick or D-pad    Choose      A   Select      B   Resume") :
                    TEXT("Stick or D-pad    Choose      A   Select      Menu   Settings")) :
        (bMenuSettings || bStarted ? TEXT("Arrows   Choose      Enter   Select      Esc   Back") :
                                     TEXT("Arrows   Choose      Enter   Select      T   Theme"));
    const TCHAR* LostHelp = bUsingPad ? TEXT("Paused after disconnect      B   Resume") :
                                        TEXT("Paused after disconnect      Esc   Resume");
    Label(bPausedForPad && !bMenuSettings && bStarted ? LostHelp : Help,188,619,16,T.Muted,335,.5f);
}

void ATrackLabHUD::DrawGraphicsTest()
{
    const bool bRunning = BenchmarkHandle.IsValid();
    const auto Press = [&](const FKey& Key){ return PlayerOwner->WasInputKeyJustPressed(Key); };
    if (Press(EKeys::Escape) || Press(EKeys::Gamepad_FaceButton_Right))
    {
        ChooseGraphicsResult(false);
        return;
    }
    if (bCanApply)
    {
        if (Press(EKeys::Tab)) bApplyFocused = !bApplyFocused;
        if (Press(EKeys::Left) || Press(EKeys::Gamepad_DPad_Left) || PadStep==3) bApplyFocused = false;
        if (Press(EKeys::Right) || Press(EKeys::Gamepad_DPad_Right) || PadStep==4) bApplyFocused = true;
    }
    if (Press(EKeys::Enter) || Press(EKeys::Gamepad_FaceButton_Bottom))
    {
        ChooseGraphicsResult(bCanApply && bApplyFocused);
        return;
    }
    const auto& T = TrackLab::Theme(ThemeIndex);
    const float S = FMath::Min(Canvas->SizeY/720.f,Canvas->SizeX/1152.f);
    const float H = bRunning ? 124.f : 420.f;
    const float X = (Canvas->SizeX-536*S)*.5f, Y = bRunning ? Canvas->SizeY-158*S : (Canvas->SizeY-H*S)*.5f;
    RoundPanel(X,Y,536*S,H*S,22*S,T.Base);
    const auto Text = [&](const FString& Value,float U,float V,float Size,float Limit,
                          bool bStrong=false,float Align=0.f)
    {
        Type(Value,X+U*S,Y+V*S,Size*S,bStrong ? T.Text : T.Muted,Limit*S,Align,bStrong);
    };
    float MX=-1.f, MY=-1.f;
    PlayerOwner->GetMousePosition(MX,MY);
    const auto Button = [&](const FString& Caption,float U,float V,float W,bool bApply=false)
    {
        const float BX=X+U*S, BY=Y+V*S;
        const bool bFocus = bPointer ? MX>=BX && MX<BX+W*S && MY>=BY && MY<BY+52*S : bApply==bApplyFocused;
        if (bFocus) RoundPanel(BX-3*S,BY-3*S,(W+6)*S,58*S,15*S,T.Highlight);
        RoundPanel(BX,BY,W*S,52*S,12*S,bFocus ? T.Active : T.Surface);
        Text(Caption,U+W*.5f,V+26,19,W-24,true,.5f);
        AddHitBox({BX,BY},{W*S,52*S},bApply ? TEXT("GraphicsApply") : TEXT("GraphicsKeep"),true);
    };
    if (bRunning)
    {
        const TCHAR* Preset = BenchmarkQuality==3 ? TEXT("Epic") : BenchmarkQuality==2 ? TEXT("High") : TEXT("Balanced");
        Text(FString::Printf(TEXT("Testing %s"),Preset),24,32,24,302,true);
        Text(TEXT("Stationary view    /    Keep the game active"),24,65,16,317);
        Text(SampleStart==0. ? FString(TEXT("Warming up")) :
            FString::Printf(TEXT("Sampling    %.1f / 5 seconds"),FPlatformTime::Seconds()-SampleStart),24,93,17,300,true);
        Button(bUsingPad ? TEXT("B   Cancel") : TEXT("Esc   Cancel"),360,36,152);
        return;
    }
    Text(TEXT("Graphics test"),24,38,31,280,true);
    Text(FString::Printf(TEXT("%d x %d"),TestSize.X,TestSize.Y),512,38,18,190,false,1.f);
    Text(TEXT("Stationary view. Driving and rain can cost more."),24,79,18,488);
    Text(TEXT("Preset"),24,124,16,132);
    Text(TEXT("FPS"),224,124,16,78,false,1.f);
    Text(TEXT("Frame p95"),364,124,16,126,false,1.f);
    Text(TEXT("GPU p95"),512,124,16,122,false,1.f);
    int32 Index=0;
    for (const auto& Result : GraphicsResults)
    {
        const float V=158+33*Index++;
        Text(Result.Quality,24,V,18,132,true);
        Text(FString::Printf(TEXT("%.1f"),Result.FPS),224,V,18,78,true,1.f);
        Text(FString::Printf(TEXT("%.1f ms"),Result.P95),364,V,18,126,true,1.f);
        Text(Result.GPUP95>0 ? FString::Printf(TEXT("%.1f ms"),Result.GPUP95) : FString(TEXT("N/A")),
            512,V,18,122,true,1.f);
    }
    Text(GraphicsMessage,24,265,19,488,true);
    Text(bCanApply ? FString::Printf(TEXT("This session only    /    %d%% render scale    /    60 FPS cap"),
        BenchmarkQuality==1 ? 85 : 100) : FString(TEXT("Your settings are unchanged.")),24,296,17,488);
    Button(TEXT("Keep current"),24,322,bCanApply ? 236 : 488);
    if (bCanApply) Button(TEXT("Apply ")+GraphicsResults.Last().Quality,276,322,236,true);
    Text(bUsingPad ? TEXT("Stick   Choose      A   Select      B   Back") :
        TEXT("Arrows   Choose      Enter   Select      Esc   Back"),268,397,15,480,false,.5f);
}
