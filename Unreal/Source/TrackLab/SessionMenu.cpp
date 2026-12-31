#include "TrackLabGameMode.h"
#include "TrackLabAudio.h"
#include "TrackLabTheme.h"
#include "TrackLabDrive.h"
#include "Engine/Canvas.h"
#include "Engine/Engine.h"
#include "GameFramework/PlayerController.h"
#include "InputCoreTypes.h"
#include "Misc/CoreMisc.h"

namespace
{
constexpr int32 Main[] = {0,1,2,3,4,5,9,8};
constexpr int32 Settings[] = {10,6,11,7,13,12};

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
    Run.bControlsBlocked = bMenu = bOpen;
    Run.ShowSelection(bOpen);
    MenuRow = 0;
    bMenuSettings = false;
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
    case 8: RequestEngineExit(TEXT("TrackLab desktop exit")); break;
    }
}

void ATrackLabHUD::DrawSelection(ATrackLabDrive& Run)
{
    auto Press = [this](const FKey& A,const FKey& B)
    {
        return PlayerOwner->WasInputKeyJustPressed(A) || PlayerOwner->WasInputKeyJustPressed(B);
    };
    const auto Adjustable = [](int I){return (I>=1 && I<=3) || I==6 || I==7 || I==10 || I==11;};
    if (!bOptionsVisible)
    {
        const auto* Rows = bMenuSettings ? Settings : Main;
        const int32 Count = bMenuSettings ? UE_ARRAY_COUNT(Settings) : UE_ARRAY_COUNT(Main);
        int32 Index = 0;
        while (Index<Count-1 && Rows[Index]!=MenuRow) ++Index;
        const bool bTab = PlayerOwner->WasInputKeyJustPressed(EKeys::Tab);
        const bool bShift = PlayerOwner->IsInputKeyDown(EKeys::LeftShift) || PlayerOwner->IsInputKeyDown(EKeys::RightShift);
        if (Press(EKeys::Up,EKeys::Gamepad_DPad_Up) || PadStep==1 || (bTab && bShift))
            MenuRow = Rows[(Index+Count-1)%Count];
        else if (Press(EKeys::Down,EKeys::Gamepad_DPad_Down) || PadStep==2 || (bTab && !bShift))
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
            if (bMenuSettings) { bMenuSettings = false; MenuRow = 9; }
            else if (bStarted) OpenSelection(Run,false);
            else { bMenuSettings = true; MenuRow = 10; }
        }
        else if (Adjustable(MenuRow) && (bLess || bMore)) SelectAction(Run,bLess ? -1 : 1);
        else if ((MenuRow==8 || MenuRow==9) && (bLess || bMore)) MenuRow = bLess ? 9 : 8;
        else if (Press(EKeys::Enter,EKeys::Gamepad_FaceButton_Bottom)) SelectAction(Run,1);
        else if (Press(EKeys::Escape,EKeys::Gamepad_FaceButton_Right))
        {
            if (bMenuSettings) { bMenuSettings = false; MenuRow = 9; }
            else if (bStarted) OpenSelection(Run,false);
        }
    }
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
    Label(bMenuSettings ? TEXT("Settings") : bStarted ? TEXT("Paused") : TEXT("Quick drive"),
        23,96,39,T.Text,324,0,true);
    const FString Captions[] = {bStarted ? TEXT("Resume drive") : TEXT("Start driving"), TEXT("Car"), TEXT("Track"), TEXT("Weather"),
        Run.bCircuit ? TEXT("Watch a lap") : TEXT("Watch a crash"), TEXT("Design a circuit"), TEXT("Volume"),
        TEXT("Show FPS"),TEXT("Quit"),TEXT("Settings"),TEXT("Theme"),TEXT("Sound"),TEXT("Back"),TEXT("Test graphics")};
    const FString Values[] = {TEXT(""),DisplayModel(Run.CarId), Run.bCircuit ?
            (Run.Route.bGP ? TEXT("Brands Hatch GP") : TEXT("Brands Hatch Indy")) : TEXT("Crash range"),
        Run.bRaining ? TEXT("Rain") : TEXT("Sunshine"),TEXT(""),TEXT("F4"),
        Run.Audio ? FString::Printf(TEXT("%d%%"),Run.Audio->VolumePercent()) : TEXT("Off"),
        bShowFPS ? TEXT("On") : TEXT("Off"),TEXT(""),TEXT(""),T.Name,
        bMuted ? TEXT("Muted") : bZero ? TEXT("Silent (0%)") : TEXT("On"),TEXT("")};
    auto Row = [&](int32 I,float U,float V,float W,float H,bool bMain=false)
    {
        const bool bSel=!bPointer && I==MenuRow, bOver=bPointer && MX>=U && MX<U+W && MY>=V && MY<V+H;
        const bool bStep=Adjustable(I);
        const auto Face = bMain ? T.OnPrimary : T.Text;
        if (bSel) Box(U-3,V-3,W+6,H+6,16,T.Highlight);
        Box(U,V,W,H,13,bMain ? T.Primary : bSel ? T.Active : bOver ? T.Hover : T.Surface);
        Label(Captions[I],U+16,V+H*.5f,bMain ? 24 : bStep ? 17 : 19,bStep ? T.Muted : Face,
            bStep ? 69 : W-54,0,!bStep);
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
    if (bMenuSettings)
    {
        Row(10,21,133,334,51);
        for (int I=0; I<4; ++I)
        {
            Box(38+77*I,197,65,19,9,TrackLab::Theme(I).Primary);
            if (I==ThemeIndex) Box(50+77*I,221,41,3,1,T.Text);
        }
        Row(6,21,239,334,49);
        Row(11,21,296,334,49);
        const TCHAR* AudioHelp = bZero ? TEXT("Raise the volume to hear the car.") :
            bMuted ? TEXT("Changing volume keeps sound muted.") :
            bUsingPad ? TEXT("Use left or right to adjust the volume.") : TEXT("M   Mute sound       [  ]   Adjust volume");
        Label(AudioHelp,188,365,15,T.Muted,330,.5f);
        Row(7,21,388,334,49);
        Row(13,21,445,334,49);
        Label(TEXT("Stationary view    /    About 7 to 19 seconds"),188,514,15,T.Muted,330,.5f);
        Row(12,21,539,334,51,true);
    }
    else
    {
        Row(0,21,139,334,62,true);
        Row(1,21,225,334,53);
        Row(2,21,289,334,53);
        Row(3,21,353,334,53);
        Row(4,21,432,334,47);
        Row(5,21,489,334,47);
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
