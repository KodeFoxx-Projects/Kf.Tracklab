#include "TrackLabGameMode.h"
#include "TrackLabAudio.h"
#include "TrackLabTheme.h"
#include "CarPaint.h"
#include "LocalProfile.h"
#include "TrackLabDrive.h"
#include "Application/SlateApplicationBase.h"
#include "GenericPlatform/GenericApplication.h"
#include "Engine/Canvas.h"
#include "Engine/Engine.h"
#include "GameFramework/PlayerController.h"
#include "InputCoreTypes.h"
#include "Misc/App.h"
#include "Misc/CoreMisc.h"
#include "Misc/CommandLine.h"
#include "Misc/Parse.h"

namespace
{
constexpr int32 GroupSize=TrackLab::PaintGroupSize;
constexpr int32 GroupCount=(UE_ARRAY_COUNT(TrackLab::Paints)-1)/GroupSize;
constexpr int32 CollectionRow=TrackLab::FirstPaint+UE_ARRAY_COUNT(TrackLab::Paints);
constexpr int32 EditRow=CollectionRow+1, NumberRow=EditRow+1, SponsorRow=NumberRow+1, PatternRow=SponsorRow+1;
constexpr int32 BodyRow=PatternRow+1, TrimRow=BodyRow+1, AccentRow=TrimRow+1, DoneRow=AccentRow+1;
static_assert(DoneRow+1==TrackLab::ApplyPaint && GroupSize==9);
// The same thirteen showroom swatches are available for each channel, plus the design colour.
constexpr uint32 Swatches[]={0x131627,0xf6f7fb,0xc0c6d6,0xff302e,0xff8714,0xffdc13,0xadff31,
                             0x00a876,0x03e3ec,0x187bff,0x3c35b9,0x9751ff,0xff61ae};

int32 FirstDesign(int32 Group) { return TrackLab::FirstPaint+1+Group*GroupSize; }

void AdjustDesign(ATrackLabDrive& Run,int32 Row,int32 Step)
{
    auto Design=Run.CurrentLivery();
    if (Row==NumberRow) Design.Number=(Design.Number+1+101+Step)%101-1;
    else if (Row==SponsorRow)
    {
        constexpr int32 Count=TrackLab::SponsorCount+1;
        Design.Sponsor=(Design.Sponsor+1+Count+Step)%Count-1;
    }
    else if (!Design.Choice) return;
    else if (Row==PatternRow)
    {
        const bool bGT=Run.CarId==TEXT("GT") || Run.CarId==TEXT("Volante") || Run.CarId==TEXT("Mirage");
        do Design.Scheme=(Design.Scheme+1+20+Step)%20-1;
        while (Design.Scheme==9 && !bGT);
    }
    else
    {
        const auto& Base=TrackLab::Paints[Design.Choice];
        auto& Colour=Row==BodyRow ? Design.Body : Row==TrimRow ? Design.Trim : Design.Accent;
        const uint32 Original=Row==BodyRow ? Base.Body : Row==TrimRow ? Base.Trim : Base.Accent;
        constexpr int32 Count=UE_ARRAY_COUNT(Swatches)+1;
        int32 Index=0;
        while (Index<Count-1 && Colour!=Original && Colour!=Swatches[Index]) ++Index;
        if (Colour==Original) Index=Count-1;
        do
        {
            Index=(Index+Count+Step)%Count;
            Colour=Index==Count-1 ? Original : Swatches[Index];
        } while (Index!=Count-1 && Colour==Original);
    }
    Run.PreviewLivery(Design);
}

constexpr int32 ProfileMenu = TrackLab::CancelPaint+1;
constexpr int32 FirstDriver = ProfileMenu+1;
constexpr int32 ApplyDriver = FirstDriver+TrackLab::ProfileCount;
constexpr int32 CancelDriver = ApplyDriver+1;
constexpr int32 RenameDriver = CancelDriver+1;
constexpr int32 FirstLetter = RenameDriver+1;
constexpr TCHAR Letters[] = TEXT("ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789-.'_");
constexpr int32 LetterCount = UE_ARRAY_COUNT(Letters)-1;
constexpr int32 CaseKey = FirstLetter+LetterCount, SpaceKey=CaseKey+1, EraseKey=CaseKey+2;
constexpr int32 SaveName=CaseKey+3, LeaveName=CaseKey+4;
constexpr int32 GridButton=LeaveName+1;
constexpr int32 BrowseButton=GridButton+1;

// Keep the existing command-line fixture and pause/resume paths intact.
bool CanChooseGrid(const ATrackLabDrive& Run)
{
    static const bool bForced = FParse::Param(FCommandLine::Get(),TEXT("TrackLabRival"));
    return Run.bCircuit && Run.bSelecting && !Run.bTelemetry && !Run.bScriptedBenchmark && !bForced;
}
constexpr int32 Main[] = {0,1,2,3,4,5,TrackLab::PaintMenu,9,8,ProfileMenu};
constexpr int32 TowRows[] = {0,6,11,8};
constexpr int32 Settings[] = {10,6,11,7,13,14,TrackLab::CameraMenu,12};
constexpr int32 LookRow=TrackLab::CameraMenu+1, TapeRow=LookRow+1, MotionRow=LookRow+2, LensRow=LookRow+3, ReturnRow=LookRow+4;
constexpr int32 CameraRows[] = {LookRow,TapeRow,MotionRow,LensRow,ReturnRow};
static_assert(ReturnRow+1==TrackLab::FirstPaint);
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
    VenueIndex=VenueLayout=INDEX_NONE;
    bVenueDetail=false;
    Run.FinishPaint(false);
    Run.bControlsBlocked = bMenu = bOpen;
    if (!Run.Recovery.Committed()) Run.ShowSelection(bOpen);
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

bool UTrackLabViewport::InputChar(FViewport* InViewport,int32 ControllerId,TCHAR Character)
{
    if (UWorld* PlayWorld=GetWorld())
        if (auto* Player=PlayWorld->GetFirstPlayerController())
            if (auto* Hud=Cast<ATrackLabHUD>(Player->GetHUD()); Hud && Hud->TypeDriverCharacter(Character))
                return true;
    return Super::InputChar(InViewport,ControllerId,Character);
}

void ATrackLabHUD::BeginDriverName()
{
    if (MenuRow>=FirstDriver && MenuRow<ApplyDriver) PendingProfile=MenuRow-FirstDriver+1;
    bNaming=true;
    bLowerCase=false;
    ProfileMessage.Reset();
    DriverDraft=TrackLab::ProfileLabel(PendingProfile);
    if (DriverDraft==FString::Printf(TEXT("Driver %d"),PendingProfile)) DriverDraft.Reset();
    MenuRow=FirstLetter;
}

bool ATrackLabHUD::TypeDriverCharacter(TCHAR Ch)
{
    if (!bNaming || !bMenu) return false;
    if (Ch<32 || Ch==127) return true;
    int32 Count=0;
    for (TCHAR C : DriverDraft) if (!StringConv::IsLowSurrogate(C)) ++Count;
    if (Count<TrackLab::ProfileNameLimit || StringConv::IsLowSurrogate(Ch))
    {
        DriverDraft.AppendChar(Ch);
        ProfileMessage.Reset();
    }
    else ProfileMessage=TEXT("Use up to 16 characters.");
    return true;
}

void ATrackLabHUD::EditDriverName(int32 Key)
{
    ProfileMessage.Reset();
    if (Key>=FirstLetter && Key<CaseKey)
    {
        const TCHAR Letter=Letters[Key-FirstLetter];
        TypeDriverCharacter(bLowerCase ? FChar::ToLower(Letter) : Letter);
    }
    else if (Key==CaseKey) bLowerCase=!bLowerCase;
    else if (Key==SpaceKey) TypeDriverCharacter(' ');
    else if (Key==EraseKey && !DriverDraft.IsEmpty())
    {
        const bool bPair=DriverDraft.Len()>1 && StringConv::IsLowSurrogate(DriverDraft[DriverDraft.Len()-1]);
        DriverDraft.LeftChopInline(bPair ? 2 : 1);
    }
    else if (Key==SaveName || Key==LeaveName)
    {
        if (Key==SaveName && !TrackLab::RenameProfile(PendingProfile,DriverDraft))
        {
            ProfileMessage=TEXT("Unable to save. Check the name or folder.");
            return;
        }
        bNaming=false;
        DriverDraft.Reset();
        MenuRow=FirstDriver+PendingProfile-1;
        if (Key==SaveName) ProfileMessage=TEXT("Name saved. Your files stay in the same folder.");
    }
}

void ATrackLabHUD::SelectAction(ATrackLabDrive& Run,int32 Direction)
{
    if (MenuRow>=BrowseButton)
    {
        VenueAction(Run,MenuRow-BrowseButton);
        return;
    }
    using TrackLab::EMenuCue;
    if (MenuRow==GridButton)
    {
        if (Run.Audio) Run.Audio->MenuCue(EMenuCue::Click);
        if (bMenu && !bStarted && !bMenuSettings && !bGraphicsTest && CanChooseGrid(Run))
            Run.bRivalEnabled = !Run.bRivalEnabled;
        MenuRow=0;
        return;
    }
    // The top-right menu button serves the driver list at home and recovery on pause.
    if (bStarted && MenuRow==ProfileMenu)
    {
        if (bMenu && !bMenuSettings && !Run.RequestRecovery()) MenuRow=0;
        return;
    }
    if (MenuRow>=ProfileMenu)
    {
        if (!bMenu || bStarted || bMenuSettings || bOptionsVisible || bGraphicsTest || Workshop.bOpen || Run.bTelemetry)
        {
            MenuRow=0;
            return;
        }
        if (Run.Audio && MenuRow!=ApplyDriver)
            Run.Audio->MenuCue(MenuRow==CancelDriver ? EMenuCue::Back : EMenuCue::Click);
        ProfileMessage.Reset();
        if (bNaming) EditDriverName(MenuRow);
        else if (MenuRow==RenameDriver) BeginDriverName();
        else if (MenuRow==ProfileMenu)
        {
            PendingProfile=TrackLab::ActiveProfile();
            MenuRow=FirstDriver+PendingProfile-1;
        }
        else if (MenuRow<ApplyDriver)
        {
            PendingProfile=MenuRow-FirstDriver+1;
            if (!bPointer && PendingProfile!=TrackLab::ActiveProfile()) MenuRow=ApplyDriver;
        }
        else if (MenuRow==ApplyDriver)
        {
            if (PendingProfile==TrackLab::ActiveProfile()) ProfileMessage=TEXT("Choose a different driver first.");
            else if (Workshop.HasUnsavedChanges()) ProfileMessage=TEXT("Save or revert your track first.");
            else if (!TrackLab::SwitchProfile(PendingProfile)) ProfileMessage=TEXT("Could not switch. Check folder access.");
            else
            {
                ReloadProfile(Run);
                if (Run.Audio) Run.Audio->MenuCue(EMenuCue::Confirm);
                MenuRow=ProfileMenu;
            }
        }
        else MenuRow=ProfileMenu;
        return;
    }
    if (MenuRow>=TrackLab::FirstPaint)
    {
        if (Run.Audio) Run.Audio->MenuCue(MenuRow==TrackLab::ApplyPaint ? EMenuCue::Confirm :
            MenuRow==TrackLab::CancelPaint ? EMenuCue::Back : EMenuCue::Click);
        if (MenuRow<CollectionRow)
        {
            Run.PreviewPaint(MenuRow-TrackLab::FirstPaint);
            if (!bPointer) MenuRow=TrackLab::ApplyPaint;
        }
        else if (MenuRow==CollectionRow) PaintGroup=(PaintGroup+GroupCount+Direction)%GroupCount;
        else if (MenuRow==EditRow) MenuRow=NumberRow;
        else if (MenuRow==DoneRow) MenuRow=TrackLab::ApplyPaint;
        else if (MenuRow<DoneRow) AdjustDesign(Run,MenuRow,Direction);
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
    if (Run.Audio && !(MenuRow==2 && !Direction) && MenuRow!=6 && MenuRow!=11)
    {
        const bool bDrive = MenuRow==0 || (MenuRow==4 && !bStarted);
        const bool bReturn = MenuRow==12 || MenuRow==22 || MenuRow==ReturnRow;
        Run.Audio->MenuCue(bDrive ? EMenuCue::Confirm : bReturn ? EMenuCue::Back : EMenuCue::Click);
    }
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
        if (!Direction) { VenueAction(Run,0); break; }
        Run.SelectLayout(Direction);
        bStarted = false;
        break;
    case 3: Run.ToggleMenuWeather(); break;
    case 4:
        if (bStarted && Run.bCircuit && !Run.bTelemetry)
        {
            SessionPage = ESessionPage::Finish;
            SessionChoice = 0;
            break;
        }
        Run.StartTrial(true);
        bStarted = true;
        OpenSelection(Run,false);
        break;
    case 5: Workshop.bOpen = true; break;
    case 6:
        if (Run.Audio) { Run.Audio->AdjustVolume(5*Direction); Run.Audio->MenuCue(EMenuCue::Click); }
        break;
    case 7: ToggleFPS(); break;
    case 9: bMenuSettings = true; MenuRow = 10; break;
    case 10:
        ThemeIndex = (ThemeIndex+4+Direction)%4;
        GConfig->SetInt(TEXT("TrackLab.Display"),TEXT("Theme"),ThemeIndex,TrackLab::ProfileSettings());
        GConfig->Flush(false,TrackLab::ProfileSettings());
        break;
    case 11:
        if (Run.Audio) { Run.Audio->ToggleMute(); Run.Audio->MenuCue(EMenuCue::Click); }
        break;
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
    case TrackLab::CameraMenu: MenuRow=LookRow; break;
    case ReturnRow: MenuRow=TrackLab::CameraMenu; break;
    case LensRow:
        Run.bLensDrops=!Run.bLensDrops;
        GConfig->SetBool(TEXT("TrackLab.Display"),TEXT("LensDrops"),Run.bLensDrops,TrackLab::ProfileSettings());
        GConfig->Flush(false,TrackLab::ProfileSettings());
        break;
    case LookRow:
    case TapeRow:
    case MotionRow:
    {
        if (MenuRow==MotionRow) Run.bReduceMotion=!Run.bReduceMotion;
        Run.SetBroadcast((Run.BroadcastEra+4+(MenuRow==LookRow ? Direction : 0))%4,
                         (Run.TapeStrength+3+(MenuRow==TapeRow ? Direction : 0))%3);
        const auto File=TrackLab::ProfileSettings();
        GConfig->SetInt(TEXT("TrackLab.Display"),TEXT("Broadcast"),Run.BroadcastEra,File);
        GConfig->SetInt(TEXT("TrackLab.Display"),TEXT("TapeStrength"),Run.TapeStrength,File);
        GConfig->SetBool(TEXT("TrackLab.Display"),TEXT("ReduceMotion"),Run.bReduceMotion,File);
        GConfig->Flush(false,File);
        break;
    }
    case TrackLab::PaintMenu:
        if (Run.CanPaint())
        {
            PaintGroup=Run.CurrentPaint()>0 ? (Run.CurrentPaint()-1)/GroupSize : 0;
            MenuRow=TrackLab::FirstPaint+Run.CurrentPaint();
        }
        break;
    case 8: RequestEngineExit(TEXT("TrackLab desktop exit")); break;
    }
}

FString ATrackLabHUD::LapClock(double Seconds)
{
    if (Seconds<0.) return TEXT("--:--.---");
    const int64 Ms=TrackLab::FRaceLapClock::Milliseconds(Seconds);
    return FString::Printf(TEXT("%02d:%02d.%03d"),int32(Ms/60000),int32(Ms/1000%60),int32(Ms%1000));
}

void ATrackLabHUD::ChooseFinish(ATrackLabDrive& Run,int32 Choice)
{
    if (SessionPage==ESessionPage::Review)
    {
        switch (Choice)
        {
        case 0:
            Run.EndReview();
            SessionPage=ESessionPage::Results;
            SessionChoice=2;
            break;
        case 1: Run.SeekReview(Run.Review.Seconds-2.); break;
        case 2: Run.PauseReview(); break;
        case 3: Run.SeekReview(Run.Review.Seconds+2.); break;
        case 4: Run.CycleReviewCamera(); break;
        }
        return;
    }
    if (SessionPage==ESessionPage::Results && Choice==2)
    {
        SessionChoice=2;
        if (Run.BeginReview()) SessionPage=ESessionPage::Review;
        return;
    }
    if (SessionPage==ESessionPage::Finish)
    {
        if (Choice==1)
        {
            SessionPage=ESessionPage::Results;
            SessionChoice=0;
            return;
        }
        SessionPage=ESessionPage::Drive;
        MenuRow=4;
        if (Choice==3) return;
        if (Choice==0) Run.Timing.bFinishRequested=!Run.Timing.bFinishRequested;
        else Run.StartTrial(true);
        OpenSelection(Run,false);
        return;
    }
    const bool bGuided=Run.bDemo;
    SessionPage=ESessionPage::Drive;
    bStarted=Choice==1;
    // Leave the selected car, layout and weather intact for the next attempt.
    Run.StartTrial(bStarted && bGuided);
    OpenSelection(Run,!bStarted);
}

void ATrackLabHUD::DrawLapReview(ATrackLabDrive& Run)
{
    const auto& R=Run.Review;
    auto Press=[this](const FKey& Key){ return PlayerOwner->WasInputKeyJustPressed(Key); };
    if (!R.bActive || Press(EKeys::Escape) || Press(EKeys::Gamepad_FaceButton_Right) || Press(EKeys::Gamepad_Special_Right))
        return ChooseFinish(Run,0);
    if (Press(EKeys::SpaceBar) || Press(EKeys::Enter) || Press(EKeys::Gamepad_FaceButton_Bottom))
        ChooseFinish(Run,2);
    else if (Press(EKeys::Left) || Press(EKeys::Gamepad_DPad_Left) || PadStep==3) ChooseFinish(Run,1);
    else if (Press(EKeys::Right) || Press(EKeys::Gamepad_DPad_Right) || PadStep==4) ChooseFinish(Run,3);
    else if (Press(EKeys::C) || Press(EKeys::Gamepad_RightShoulder)) ChooseFinish(Run,4);

    const float S=FMath::Min(Canvas->SizeY/720.f,Canvas->SizeX/1152.f);
    // Keep the scrubber clear of low-mounted instruments and the driver's hands.
    const float X=(Canvas->SizeX-752*S)*.5f, Y=R.bCockpitView ? 16*S : Canvas->SizeY-133*S;
    const auto& T=TrackLab::Theme(ThemeIndex);
    FLinearColor Surface=T.Base;
    Surface.A=.78f;
    RoundPanel(X,Y,752*S,111*S,20*S,Surface);
    const TCHAR* Names[]={TEXT("Recorded"),TEXT("Chase"),TEXT("Overhead")};
    const FString State=FString::Printf(TEXT("%s   /   %s     %.1f  /  %.1f s      %.0f km/h"),
        R.bPlaying ? TEXT("REPLAY") : TEXT("PAUSED"),Names[R.Camera],R.Seconds,R.Duration,R.SpeedMps*3.6);
    Type(State,X+17*S,Y+23*S,19*S,T.Text,490*S,0,true);
    FString Sound=TEXT("No audio");
    if (Run.Audio)
    {
        if (Run.Audio->IsMuted()) Sound=bUsingPad ? TEXT("Muted") : TEXT("M   Unmute");
        else if (!Run.Audio->VolumePercent()) Sound=bUsingPad ? TEXT("0%") : TEXT("]   Volume up");
        else Sound=FString::Printf(TEXT("%s %d%%"),bUsingPad ? TEXT("Audio") : TEXT("M   Mute"),Run.Audio->VolumePercent());
    }
    const FString Detail=R.Dropped ? FString::Printf(TEXT("%s  /  %d missed"),*Sound,R.Dropped) : Sound;
    Type(Detail,X+735*S,Y+23*S,16*S,T.Muted,219*S,1,false);
    RoundPanel(X+17*S,Y+42*S,718*S,4*S,2*S,T.Muted);
    RoundPanel(X+17*S,Y+42*S,718*S*FMath::Clamp(float(R.Seconds/R.Duration),.006f,1.f),4*S,2*S,T.Highlight);
    const TCHAR* Keys[]={TEXT("Esc   Back"),TEXT("Left   -2 s"),R.bPlaying ? TEXT("Space   Pause") : TEXT("Space   Play"),
                         TEXT("Right   +2 s"),TEXT("C   Camera")};
    const TCHAR* Pad[]={TEXT("B   Back"),TEXT("Left   -2 s"),R.bPlaying ? TEXT("A   Pause") : TEXT("A   Play"),
                        TEXT("Right   +2 s"),TEXT("RB   Camera")};
    float MX=-1,MY=-1;
    PlayerOwner->GetMousePosition(MX,MY);
    for (int32 I=0;I<5;++I)
    {
        const float Left=X+(17+145*I)*S, Top=Y+58*S, W=138*S, H=40*S;
        const bool bOver=bPointer && MX>=Left && MX<Left+W && MY>=Top && MY<Top+H;
        RoundPanel(Left,Top,W,H,10*S,bOver ? T.Hover : I==2 ? T.Primary : T.Surface);
        Type(bUsingPad ? Pad[I] : Keys[I],Left+W*.5f,Top+H*.5f,17*S,I==2 && !bOver ? T.OnPrimary : T.Text,W-12*S,.5f,true);
        AddHitBox({Left,Top},{W,H},FName(*FString::Printf(TEXT("Finish_%d"),I)),true);
    }
}

void ATrackLabHUD::DrawFinish(ATrackLabDrive& Run)
{
    if (SessionPage==ESessionPage::Review) return DrawLapReview(Run);
    const bool bResults=SessionPage==ESessionPage::Results;
    const int32 Count=bResults ? 3 : 4;
    auto Press=[this](const FKey& Key){ return PlayerOwner->WasInputKeyJustPressed(Key); };
    if (Press(EKeys::Escape) || Press(EKeys::Gamepad_FaceButton_Right) || Press(EKeys::Gamepad_Special_Right))
        return ChooseFinish(Run,bResults ? 0 : 3);
    const bool bShift=PlayerOwner->IsInputKeyDown(EKeys::LeftShift) || PlayerOwner->IsInputKeyDown(EKeys::RightShift);
    const bool bTab=Press(EKeys::Tab);
    if (Press(EKeys::Up) || Press(EKeys::Gamepad_DPad_Up) || PadStep==1 || (bTab && bShift))
        SessionChoice=(SessionChoice+Count-1)%Count;
    if (Press(EKeys::Down) || Press(EKeys::Gamepad_DPad_Down) || PadStep==2 || (bTab && !bShift))
        SessionChoice=(SessionChoice+1)%Count;
    if (Press(EKeys::Enter) || Press(EKeys::Gamepad_FaceButton_Bottom))
        return ChooseFinish(Run,SessionChoice);

    const auto& T=TrackLab::Theme(ThemeIndex);
    const float S=FMath::Min(Canvas->SizeY/720.f,Canvas->SizeX/1152.f);
    const float Height=bResults ? 586.f : 520.f;
    const float X=32*S, Y=(Canvas->SizeY-Height*S)*.5f;
    RoundPanel(X,Y,440*S,Height*S,24*S,T.Base);
    auto TextAt=[&](const FString& Value,float U,float V,float H,FLinearColor Ink,float Width,bool Bold=false,float Align=0.f)
    {
        Type(Value,X+U*S,Y+V*S,H*S,Ink,Width*S,Align,Bold);
    };
    TextAt(Run.Route.bGP ? TEXT("BRANDS HATCH   /   GP") : TEXT("BRANDS HATCH   /   INDY"),
           26,35,16,T.Highlight,362,true);
    const TCHAR* Heading=bResults ? (Run.Timing.bFinished ? TEXT("Lap complete") : TEXT("Session ended")) : TEXT("Finish or restart");
    TextAt(Heading,25,78,35,T.Text,385,true);
    TextAt(DisplayModel(Run.CarId),26,117,19,T.Muted,380);
    if (bResults)
    {
        const bool bTimed=Run.CompletedLaps>0;
        const auto Splits=Run.Timing.DisplaySplits();
        TextAt(bTimed ? FString::Printf(TEXT("Timed laps   %d"),Run.CompletedLaps) : FString(TEXT("No valid lap recorded")),
               26,156,20,T.Text,380,true);
        const TCHAR* Names[]={TEXT("S1"),TEXT("S2"),TEXT("S3"),TEXT("LAP")};
        TextAt(TEXT("LAST"),237,190,15,T.Muted,125,true,1);
        TextAt(TEXT("BEST BY ROW"),406,190,15,T.Muted,140,true,1);
        for (int32 I=0;I<4;++I)
        {
            const float V=215+I*33;
            const double Last=I==3 ? Run.LastLap : Splits[I];
            const double Best=I==3 ? Run.BestLap :
                Run.Timing.BestSectors[I]==Run.Timing.LastSectors[I] ? Last : FMath::Min(Last,Run.Timing.BestSectors[I]);
            TextAt(Names[I],26,V,17,T.Muted,48,true);
            TextAt(LapClock(bTimed ? Last : -1.),237,V,20,T.Text,140,I==3,1);
            TextAt(LapClock(bTimed ? Best : -1.),406,V,20,T.Text,140,I==3,1);
        }
        const int32 BestMs=Run.DriverBests.TimeMs(Run.bRaining);
        const TCHAR* Label=Run.bRaining ? TEXT("Manual best   /   Rain") : TEXT("Manual best   /   Dry");
        TextAt(Label,26,349,17,T.Highlight,208,true);
        const FString Clock=LapClock(BestMs>0 ? .001*BestMs : -1.);
        TextAt(Run.DriverBests.Unsaved(Run.bRaining) ? TEXT("Unsaved   ")+Clock : Clock,
               406,349,17,T.Text,170,true,1);
    }
    else
    {
        TextAt(TEXT("Finish at the next valid lap crossing."),26,166,19,T.Text,388);
        TextAt(TEXT("Ending now keeps completed times only."),26,196,18,T.Muted,388);
    }
    const TCHAR* Actions[]={Run.Timing.bFinishRequested ? TEXT("Cancel finish and resume") : TEXT("Finish this lap"),
                            TEXT("End now"),TEXT("Restart guided lap"),TEXT("Back")};
    const FString ReviewTitle=Run.Review.Reason.IsEmpty() ?
        FString::Printf(TEXT("Review last %.1f s"),Run.Review.Duration) : Run.Review.Reason;
    const TCHAR* Results[]={TEXT("Back to setup"),TEXT("Retry"),*ReviewTitle};
    float MX=-1,MY=-1;
    PlayerOwner->GetMousePosition(MX,MY);
    for (int32 I=0;I<Count;++I)
    {
        const float Top=bResults ? 366+58*I : 222+62*I;
        const float Left=X+24*S, V=Y+Top*S;
        const bool bFocus=!bPointer && I==SessionChoice;
        const bool bOver=bPointer && MX>=Left && MX<Left+392*S && MY>=V && MY<V+52*S;
        RoundPanel(Left,V,392*S,52*S,12*S,bFocus ? T.Primary : bOver ? T.Hover : T.Surface);
        TextAt(bResults ? Results[I] : Actions[I],220,Top+26,21,bFocus ? T.OnPrimary : T.Text,360,true,.5f);
        AddHitBox({Left,V},{392*S,52*S},FName(*FString::Printf(TEXT("Finish_%d"),I)),true);
    }
    TextAt(bUsingPad ? TEXT("D-pad    Choose      A    Select      B    Back") :
                       TEXT("Arrows    Choose      Enter    Select      Esc    Back"),220,bResults ? 555 : 487,16,T.Muted,392,false,.5f);
}

void ATrackLabHUD::DrawSelection(ATrackLabDrive& Run)
{
    const int32 PreviousRow=MenuRow;
    const bool bWasBrowsing=VenueIndex!=INDEX_NONE;
    if (bWasBrowsing)
    {
        DrawVenues(Run,BrowseButton);
        if (VenueIndex!=INDEX_NONE) return;
        // Restore the sheet immediately without consuming Enter or Back twice.
    }
    auto Press = [this](const FKey& A,const FKey& B)
    {
        return PlayerOwner->WasInputKeyJustPressed(A) || PlayerOwner->WasInputKeyJustPressed(B);
    };
    const bool bTow=Run.Recovery.Committed();
    const bool bCanCall=bStarted && Run.CanRequestRecovery();
    const auto Adjustable = [](int I){return (I>=1 && I<=3) || I==6 || I==7 || I==10 || I==11 || (I>=15 && I<=19) || (I>=LookRow && I<=LensRow);};
    auto& Pad=Run.Pad;
    const bool bMeasuring=Pad.Drift==EDrift::Measuring;
    if (MenuRow==20 && (bMeasuring || Pad.Drift==EDrift::Review)) SampleNeutral(Pad,*PlayerOwner);
    auto Back = [&]()
    {
        if (Run.Audio && (bMenuSettings || bStarted)) Run.Audio->MenuCue(TrackLab::EMenuCue::Back);
        if (Pad.Drift==EDrift::Measuring || Pad.Drift==EDrift::Review) Pad.Drift=EDrift::Cancelled;
        else if (bMenuSettings && MenuRow>=LookRow) MenuRow=TrackLab::CameraMenu;
        else if (bMenuSettings && MenuRow>=15 && MenuRow<=22) MenuRow=14;
        else if (bMenuSettings) { bMenuSettings=false; MenuRow=9; }
        else if (bStarted) OpenSelection(Run,false);
    };
    if (!bOptionsVisible && MenuRow>=TrackLab::FirstPaint && MenuRow!=ProfileMenu)
    {
        const bool bTab=PlayerOwner->WasInputKeyJustPressed(EKeys::Tab);
        const bool bShift=PlayerOwner->IsInputKeyDown(EKeys::LeftShift) || PlayerOwner->IsInputKeyDown(EKeys::RightShift);
        const bool bUp=Press(EKeys::Up,EKeys::Gamepad_DPad_Up) || PadStep==1 || (bTab && bShift);
        const bool bDown=Press(EKeys::Down,EKeys::Gamepad_DPad_Down) || PadStep==2 || (bTab && !bShift);
        const bool bLess=Press(EKeys::Left,EKeys::Gamepad_DPad_Left) || PadStep==3;
        const bool bMore=Press(EKeys::Right,EKeys::Gamepad_DPad_Right) || PadStep==4;
        const int32 Jump=Press(EKeys::PageUp,EKeys::Gamepad_LeftShoulder) ? -1 :
                         Press(EKeys::PageDown,EKeys::Gamepad_RightShoulder) ? 1 : 0;
        const bool bDrivers=MenuRow>=FirstDriver;
        const bool bCustom=MenuRow>=NumberRow && MenuRow<=DoneRow;
        if (bNaming)
        {
            if (Press(EKeys::Escape,EKeys::Gamepad_FaceButton_Right)) EditDriverName(LeaveName);
            else if (Press(EKeys::F2,EKeys::Gamepad_Special_Right)) EditDriverName(SaveName);
            else if (Press(EKeys::BackSpace,EKeys::Gamepad_FaceButton_Left)) EditDriverName(EraseKey);
            else if (Press(EKeys::Enter,EKeys::Gamepad_FaceButton_Bottom)) EditDriverName(MenuRow);
            else if (bTab || bLess || bMore)
            {
                const int32 Count=LeaveName-FirstLetter+1;
                MenuRow=FirstLetter+(MenuRow-FirstLetter+Count+(bLess || (bTab && bShift) ? -1 : 1))%Count;
            }
            else if (bUp || bDown)
            {
                const int32 K=MenuRow-FirstLetter;
                if (MenuRow<CaseKey)
                {
                    if (bUp && K<8) MenuRow=K<4 ? SaveName : LeaveName;
                    else if (bDown && K>=LetterCount-8) MenuRow=K%8<2 ? CaseKey : K%8<6 ? SpaceKey : EraseKey;
                    else MenuRow+=bUp ? -8 : 8;
                }
                else if (MenuRow<SaveName)
                    MenuRow=bUp ? CaseKey-8+(MenuRow==CaseKey ? 0 : MenuRow==SpaceKey ? 3 : 7) :
                        MenuRow==EraseKey ? LeaveName : SaveName;
                else MenuRow=bUp ? (MenuRow==SaveName ? SpaceKey : EraseKey) :
                    FirstLetter+(MenuRow==SaveName ? 0 : 7);
            }
        }
        else if (bDrivers && Press(EKeys::F2,EKeys::Gamepad_FaceButton_Left)) BeginDriverName();
        else if (Press(EKeys::Escape,EKeys::Gamepad_FaceButton_Right) || PlayerOwner->WasInputKeyJustPressed(EKeys::Gamepad_Special_Right))
        {
            if (Run.Audio) Run.Audio->MenuCue(TrackLab::EMenuCue::Back);
            if (bDrivers) MenuRow=ProfileMenu;
            else if (bCustom) MenuRow=EditRow;
            else
            {
                Run.FinishPaint(false);
                MenuRow=TrackLab::PaintMenu;
            }
        }
        else if (Press(EKeys::Enter,EKeys::Gamepad_FaceButton_Bottom)) SelectAction(Run,1);
        else if (bDrivers)
        {
            // Keep the existing vertical route to Switch and Cancel.
            constexpr int32 Cells=CancelDriver-FirstDriver+1;
            const int32 Cell=MenuRow-FirstDriver;
            if (MenuRow==RenameDriver)
                MenuRow=bUp || bDown ? FirstDriver+PendingProfile-1 :
                    bLess || (bTab && bShift) ? ApplyDriver : bMore || bTab ? CancelDriver : RenameDriver;
            else if ((bMore || (bTab && !bShift)) && MenuRow==ApplyDriver) MenuRow=RenameDriver;
            else if ((bLess || (bTab && bShift)) && MenuRow==CancelDriver) MenuRow=RenameDriver;
            else if (bTab) MenuRow=FirstDriver+(Cell+Cells+(bShift ? -1 : 1))%Cells;
            else if (bUp || bDown) MenuRow=FirstDriver+(Cell+Cells+(bUp ? -2 : 2))%Cells;
            else if (bLess || bMore) MenuRow=FirstDriver+(Cell^1);
        }
        else if (bCustom)
        {
            const int32 Last=Run.CurrentPaint() ? AccentRow : SponsorRow;
            if (bUp) MenuRow=MenuRow==NumberRow ? DoneRow : MenuRow==DoneRow ? Last : MenuRow-1;
            else if (bDown) MenuRow=MenuRow==Last ? DoneRow : MenuRow==DoneRow ? NumberRow : MenuRow+1;
            else if (Jump && MenuRow<=SponsorRow) SelectAction(Run,10*Jump);
            else if ((bLess || bMore) && MenuRow!=DoneRow) SelectAction(Run,bLess ? -1 : 1);
        }
        else if (Press(EKeys::C,EKeys::Gamepad_FaceButton_Left)) MenuRow=NumberRow;
        else if (Jump || (MenuRow==CollectionRow && (bLess || bMore)))
        {
            const int32 Cell=MenuRow-FirstDesign(PaintGroup);
            PaintGroup=(PaintGroup+GroupCount+(Jump ? Jump : bLess ? -1 : 1))%GroupCount;
            if (Cell>=0 && Cell<GroupSize)
            {
                MenuRow=FirstDesign(PaintGroup)+Cell;
                Run.PreviewPaint(MenuRow-TrackLab::FirstPaint);
            }
        }
        else if (bUp || bDown || bLess || bMore)
        {
            // Collection, Original / Customize, 3 x 3 previews, Apply / Cancel.
            const int32 First=FirstDesign(PaintGroup);
            const int32 Rows[]={CollectionRow,TrackLab::FirstPaint,EditRow,First,First+1,First+2,
                First+3,First+4,First+5,First+6,First+7,First+8,TrackLab::ApplyPaint,TrackLab::CancelPaint};
            constexpr int32 Count=UE_ARRAY_COUNT(Rows);
            int32 Cell=0;
            while (Cell<Count-1 && Rows[Cell]!=MenuRow) ++Cell;
            if (bTab) Cell=(Cell+Count+(bShift ? -1 : 1))%Count;
            else if (bUp || bDown)
            {
                constexpr int32 Above[]={12,0,0,1,1,2,3,4,5,6,7,8,9,11};
                constexpr int32 Below[]={1,3,5,6,7,8,9,10,11,12,12,13,0,0};
                Cell=bUp ? Above[Cell] : Below[Cell];
            }
            else if (Cell>=3 && Cell<=11) Cell=3+(Cell-3+GroupSize+(bLess ? -1 : 1))%GroupSize;
            else if (Cell>=12) Cell=bLess ? 12 : 13;
            else Cell=bLess ? 1 : 2;
            MenuRow=Rows[Cell];
            // Passing Original on the way to Customize must not discard the preview.
            if (MenuRow>TrackLab::FirstPaint && MenuRow<CollectionRow)
                Run.PreviewPaint(MenuRow-TrackLab::FirstPaint);
        }
    }
    else if (!bOptionsVisible && !bWasBrowsing)
    {
        const bool bCameraPage=bMenuSettings && MenuRow>=LookRow;
        const bool bControllerPage=bMenuSettings && MenuRow>=15 && MenuRow<=22;
        const auto* Rows = bTow ? TowRows : bCameraPage ? CameraRows : bControllerPage ? ControllerRows : bMenuSettings ? Settings : Main;
        const int32 Count = bTow ? UE_ARRAY_COUNT(TowRows) : bCameraPage ? UE_ARRAY_COUNT(CameraRows) :
            bControllerPage ? UE_ARRAY_COUNT(ControllerRows) :
            bMenuSettings ? UE_ARRAY_COUNT(Settings) : UE_ARRAY_COUNT(Main)-((bStarted && !bCanCall) || Run.bTelemetry ? 1 : 0);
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
            const bool bMute=PlayerOwner->WasInputKeyJustPressed(EKeys::M);
            const bool bLower=PlayerOwner->WasInputKeyJustPressed(EKeys::LeftBracket);
            const bool bRaise=PlayerOwner->WasInputKeyJustPressed(EKeys::RightBracket);
            if (bMute) Run.Audio->ToggleMute();
            if (bLower!=bRaise) Run.Audio->AdjustVolume(bLower ? -5 : 5);
            if (bMute || bLower!=bRaise) Run.Audio->MenuCue(TrackLab::EMenuCue::Click);
        }
        if (PlayerOwner->WasInputKeyJustPressed(EKeys::T)) { const int32 Row = MenuRow; MenuRow = 10; SelectAction(Run,1); MenuRow = Row; }
        if (PlayerOwner->WasInputKeyJustPressed(EKeys::Gamepad_Special_Right))
        {
            if (bMenuSettings || bStarted) Back();
            else { bMenuSettings = true; MenuRow = 10; }
        }
        else if (!bStarted && MenuRow==0 && (bLess || bMore) && CanChooseGrid(Run))
        {
            MenuRow=GridButton;
            SelectAction(Run,1);
        }
        else if (Adjustable(MenuRow) && (bLess || bMore)) SelectAction(Run,bLess ? -1 : 1);
        else if (!bTow && (MenuRow==8 || MenuRow==9) && (bLess || bMore)) MenuRow = bLess ? 9 : 8;
        else if ((MenuRow==14 || MenuRow==TrackLab::CameraMenu) && (bLess || bMore))
            MenuRow=bLess ? 14 : TrackLab::CameraMenu;
        else if ((MenuRow==5 || MenuRow==TrackLab::PaintMenu) && (bLess || bMore)) MenuRow=bLess ? 5 : TrackLab::PaintMenu;
        else if (Press(EKeys::Enter,EKeys::Gamepad_FaceButton_Bottom)) SelectAction(Run,MenuRow==2 ? 0 : 1);
        else if (Press(EKeys::Escape,EKeys::Gamepad_FaceButton_Right)) Back();
    }
    if (!bWasBrowsing && PreviousRow!=MenuRow && Run.Audio) Run.Audio->MenuCue(TrackLab::EMenuCue::Focus);
    if (MenuRow!=20) Pad.Drift=EDrift::Idle;
    if (!bMenu || Run.Recovery.Stage==TrackLab::ERecoveryStage::Confirm) return;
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
    const auto Tile=[&](int32 I,float U,float V,float W,float H,bool bMain)
    {
        const bool bFocus=!bPointer && MenuRow==I;
        const bool bHover=bPointer && MX>=U && MX<U+W && MY>=V && MY<V+H;
        if (bFocus) Box(U-3,V-3,W+6,H+6,15,T.Highlight);
        Box(U,V,W,H,12,bMain ? T.Primary : bFocus ? T.Active : bHover ? T.Hover : T.Surface);
        Hit(I,U,V,W,H);
    };
    if (bNaming)
    {
        Label(TEXT("Driver name"),23,96,39,T.Text,324,0,true);
        Label(FString::Printf(TEXT("Driver %d    /    Up to 16 characters"),PendingProfile),24,137,17,T.Muted,326);
        Box(21,157,334,55,14,T.Well);
        Label(DriverDraft.IsEmpty() ? TEXT("Type or choose letters") : DriverDraft+TEXT("|"),
              37,184,22,DriverDraft.IsEmpty() ? T.Muted : T.Text,300,0,true);
        for (int32 I=0;I<LetterCount;++I)
        {
            const float U=21.f+42.25f*(I%8), V=229.f+43.f*(I/8);
            Tile(FirstLetter+I,U,V,38,38,false);
            Label(FString::Chr(bLowerCase ? FChar::ToLower(Letters[I]) : Letters[I]),U+19,V+19,19,T.Text,32,.5f,true);
        }
        Tile(CaseKey,21,446,78,40,false);
        Tile(SpaceKey,105,446,159,40,false);
        Tile(EraseKey,270,446,85,40,false);
        Label(TEXT("Aa"),60,466,18,T.Text,66,.5f,true);
        Label(TEXT("Space"),184,466,18,T.Text,148,.5f);
        Label(TEXT("Delete"),312,466,17,T.Text,74,.5f);
        Label(ProfileMessage.IsEmpty() ? TEXT("Save an empty name to reset it.") : ProfileMessage,
              188,510,16,T.Muted,330,.5f);
        Tile(SaveName,21,535,198,54,true);
        Tile(LeaveName,229,535,126,54,false);
        Label(TEXT("Save name"),120,562,20,T.OnPrimary,176,.5f,true);
        Label(TEXT("Cancel"),292,562,19,T.Text,106,.5f,true);
        Label(bUsingPad ? TEXT("A  Add    X  Delete    Menu  Save    B  Back") :
                          TEXT("Enter  Add    F2  Save    Esc  Cancel"),188,619,16,T.Muted,335,.5f);
        return;
    }
    if (MenuRow>=FirstDriver)
    {
        const int32 Current=TrackLab::ActiveProfile();
        const bool bChange=PendingProfile!=Current;
        Label(TEXT("Local drivers"),23,96,39,T.Text,324,0,true);
        Label(TEXT("No password. Anyone here can switch."),24,138,17,T.Muted,326);
        Box(21,161,334,69,12,T.Well);
        Label(TrackLab::ProfileLabel(Current)+TEXT("   /   Current folder"),36,181,17,T.Text,304,0,true);
        Label(TrackLab::ProfileLocation(),36,207,16,T.Muted,304);
        for (int32 I=0; I<TrackLab::ProfileCount; ++I)
        {
            const float U=21.f+172.f*(I%2), V=246.f+58.f*(I/2);
            const bool bCurrent=I+1==Current, bChosen=I+1==PendingProfile;
            Tile(FirstDriver+I,U,V,162,48,false);
            Label(TrackLab::ProfileLabel(I+1),U+12,V+16,18,T.Text,140,0,true);
            Label(FString::Printf(TEXT("%02d   %s"),I+1,bCurrent ? TEXT("Active") : bChosen ? TEXT("Picked") : TEXT("")),
                U+12,V+35,14,bChosen ? T.Text : T.Muted,137);
        }
        Label(ProfileMessage.IsEmpty() ? TEXT("Each driver has separate settings and tracks.") : ProfileMessage,
              188,501,17,ProfileMessage.IsEmpty() ? T.Muted : T.Text,333,.5f,!ProfileMessage.IsEmpty());
        Tile(ApplyDriver,21,535,113,54,bChange);
        Tile(RenameDriver,142,535,110,54,false);
        Tile(CancelDriver,260,535,95,54,false);
        Label(TEXT("Switch"),77,562,19,bChange ? T.OnPrimary : T.Muted,97,.5f,true);
        Label(TEXT("Rename"),197,562,19,T.Text,96,.5f,true);
        Label(TEXT("Cancel"),307,562,19,T.Text,83,.5f,true);
        Label(bUsingPad ? TEXT("A  Select    X  Rename    B  Cancel") :
                          TEXT("Enter  Select    F2  Rename    Esc  Cancel"),188,619,16,T.Muted,335,.5f);
        return;
    }
    if (MenuRow>=TrackLab::FirstPaint && MenuRow<=TrackLab::CancelPaint)
    {
        const auto& Design=Run.CurrentLivery();
        const auto& Base=TrackLab::Paints[Design.Choice];
        const bool bCustom=MenuRow>=NumberRow && MenuRow<=DoneRow;
        Label(bCustom ? TEXT("Customize") : TEXT("Car paint"),23,96,39,T.Text,324,0,true);
        Label(DisplayModel(Run.CarId)+TEXT("   /   ")+Base.Name,24,132,17,T.Muted,326);
        const auto Arrows=[&](float U,float V,float W)
        {
            for (int D : {-1,1})
            {
                DrawLine(X+(U+5)*S,Y+(V+D*5)*S,X+U*S,Y+V*S,T.Text,2*S);
                DrawLine(X+(U+W-5)*S,Y+(V+D*5)*S,X+(U+W)*S,Y+V*S,T.Text,2*S);
            }
        };
        if (bCustom)
        {
            const auto Field=[&](int32 Id,const TCHAR* Caption,const FString& Value,uint32 Colour=0)
            {
                const float V=157.f+55.f*(Id-NumberRow);
                Tile(Id,21,V,334,46,false);
                Arrows(39,V+23,298);
                Label(Caption,59,V+23,17,T.Muted,78);
                if (Id>=BodyRow) Box(148,V+10,47,26,6,TrackLab::PaintColour(Colour));
                Label(Value,318,V+23,18,T.Text,Id>=BodyRow ? 113.f : 174.f,1,true);
            };
            Field(NumberRow,TEXT("Number"),Design.Number<0 ? TEXT("Original") : FString::FromInt(Design.Number));
            Field(SponsorRow,TEXT("Sponsor"),TrackLab::SponsorName(Design.Sponsor));
            if (Design.Choice)
            {
                const TCHAR* Names[]={TEXT("Twin stripe"),TEXT("Chevron"),TEXT("Diagonal"),TEXT("Apex fade"),TEXT("Checker"),
                    TEXT("Lightning"),TEXT("Offset"),TEXT("Sweep"),TEXT("Pulse"),TEXT("Comet")};
                const FString Pattern=Design.Scheme<0 ? TEXT("Solid") : Design.Scheme<10 ?
                    Names[Design.Scheme] : FString::Printf(TEXT("Pattern %d"),Design.Scheme+1);
                Field(PatternRow,TEXT("Pattern"),Pattern);
                Field(BodyRow,TEXT("Body"),FString::Printf(TEXT("#%06X"),Design.Body),Design.Body);
                Field(TrimRow,TEXT("Trim"),FString::Printf(TEXT("#%06X"),Design.Trim),Design.Trim);
                Field(AccentRow,TEXT("Accent"),FString::Printf(TEXT("#%06X"),Design.Accent),Design.Accent);
            }
            else
            {
                Label(TEXT("Original finish"),188,341,22,T.Text,320,.5f,true);
                Label(TEXT("Choose a design to edit colours and pattern."),188,375,17,T.Muted,324,.5f);
            }
            const TCHAR* Hint=MenuRow<=SponsorRow ?
                (bUsingPad ? TEXT("LB / RB   Jump by 10") : TEXT("Page Up / Page Down   Jump by 10")) :
                TEXT("Apply on the next screen to save.");
            Label(Hint,188,504,16,T.Muted,330,.5f);
            Tile(DoneRow,21,535,334,54,true);
            Label(TEXT("Review paint"),188,562,21,T.OnPrimary,293,.5f,true);
            Label(bUsingPad ? TEXT("Stick or D-pad    Adjust     B  Back") :
                              TEXT("Left / Right    Adjust     Esc  Back"),188,619,16,T.Muted,335,.5f);
            return;
        }
        const int32 First=FirstDesign(PaintGroup);
        Tile(CollectionRow,21,155,334,43,false);
        Arrows(39,176,298);
        Label(TrackLab::Paints[First-TrackLab::FirstPaint].Group,60,176,19,T.Text,175,0,true);
        Label(FString::Printf(TEXT("%d / %d"),PaintGroup+1,GroupCount),315,176,16,T.Muted,75,1);
        Tile(TrackLab::FirstPaint,21,208,161,42,false);
        Tile(EditRow,192,208,163,42,false);
        Label(TEXT("Original"),101,229,18,T.Text,132,.5f,true);
        Label(TEXT("Customize"),273,229,18,T.Text,132,.5f,true);
        for (int32 I=0; I<GroupSize; ++I)
        {
            const int32 Choice=First-TrackLab::FirstPaint+I;
            const auto& Scheme=TrackLab::Paints[Choice];
            const float U=21.f+114.f*(I%3), V=261.f+75.f*(I/3);
            const bool bCurrent=Choice==Design.Choice;
            Tile(First+I,U,V,106,65,false);
            Box(U+9,V+9,88,21,5,TrackLab::PaintColour(bCurrent ? Design.Body : Scheme.Body));
            Box(U+59,V+9,18,21,0,TrackLab::PaintColour(bCurrent ? Design.Trim : Scheme.Trim));
            Box(U+79,V+9,6,21,0,TrackLab::PaintColour(bCurrent ? Design.Accent : Scheme.Accent));
            Label(Scheme.Name,U+53,V+46,16,T.Text,96,.5f,true);
            if (bCurrent) Box(U+37,V+59,32,3,1,T.Text);
        }
        Label(bUsingPad ? TEXT("LB / RB   Collection       X   Customize") : TEXT("PgUp / PgDn   Collection       C   Customize"),
              188,504,16,T.Muted,332,.5f);
        Tile(TrackLab::ApplyPaint,21,535,181,54,true);
        Tile(TrackLab::CancelPaint,213,535,142,54,false);
        Label(TEXT("Apply"),111,562,21,T.OnPrimary,158,.5f,true);
        Label(TEXT("Cancel"),284,562,19,T.Text,128,.5f,true);
        Label(bUsingPad ? TEXT("D-pad  Preview     A  Select     B  Cancel") :
                          TEXT("Arrows  Preview    Enter  Select    Esc  Cancel"),188,619,16,T.Muted,335,.5f);
        return;
    }
    const bool bController = bMenuSettings && MenuRow>=15 && MenuRow<=22;
    const bool bCamera = bMenuSettings && MenuRow>=LookRow;
    const bool bShowDriver = !bMenuSettings && (!bStarted || bCanCall) && !Run.bTelemetry;
    Label(bCamera ? TEXT("Cameras") : bController ? TEXT("Controller") : bMenuSettings ? TEXT("Settings") : bStarted ? TEXT("Paused") : TEXT("Quick drive"),
        23,96,39,T.Text,bShowDriver ? 190.f : 324.f,0,true);
    if (bShowDriver)
    {
        Tile(ProfileMenu,225,75,130,42,false);
        if (bCanCall) Label(TEXT("Call flatbed"),236,96,18,T.Text,94,0,true);
        else Label(TrackLab::ProfileLabel(TrackLab::ActiveProfile()),241,96,19,T.Text,83,0,true);
        for (int D : {-1,1}) DrawLine(X+332*S,Y+(96+D*5)*S,X+337*S,Y+96*S,T.Text,2*S);
    }
    const auto& Axis=Pad.Axes[Pad.Axis];
    const TCHAR* AxisNames[]={TEXT("Steering"),TEXT("LT   Brake"),TEXT("RT   Throttle")};
    const FString Measure = Pad.Drift==EDrift::Measuring ? TEXT("Cancel measurement") :
        Pad.Drift==EDrift::Review ? FString::Printf(TEXT("Apply %d%% dead zone"),Pad.Suggestion()) : TEXT("Measure drift");
    const FString Captions[] = {bStarted ? TEXT("Resume drive") : TEXT("Start driving"), TEXT("Car"), TEXT("Track"), TEXT("Weather"),
        bStarted && Run.bCircuit && !Run.bTelemetry ? TEXT("Finish or restart") :
        Run.bCircuit ? TEXT("Watch a lap") : TEXT("Watch a crash"), TEXT("Design track"), TEXT("Volume"),
        TEXT("Show FPS"),TEXT("Quit"),TEXT("Settings"),TEXT("Theme"),TEXT("Sound"),TEXT("Back"),TEXT("Test graphics"),
        TEXT("Controller"),TEXT("Rumble"),TEXT("Axis"),TEXT("Dead zone"),TEXT("Full at"),TEXT("Curve"),Measure,
        TEXT("Reset this axis"),TEXT("Back"),Run.CanPaint() ? TEXT("Paint") : TEXT("Paint off"),
        TEXT("Cameras"),TEXT("TV look"),TEXT("Tape"),TEXT("Motion"),TEXT("Drops"),TEXT("Back")};
    const TCHAR* Looks[]={TEXT("Clean"),TEXT("80s TV"),TEXT("90s TV"),TEXT("2000s TV")};
    const TCHAR* Tapes[]={TEXT("Subtle"),TEXT("Classic"),TEXT("Worn")};
    const FString Values[] = {TEXT(""),DisplayModel(Run.CarId), Run.bCircuit ?
            (Run.Route.bGP ? TEXT("Brands Hatch GP") : TEXT("Brands Hatch Indy")) : TEXT("Crash range"),
        Run.bRaining ? TEXT("Rain") : TEXT("Sunshine"),TEXT(""),TEXT("F4"),
        Run.Audio ? FString::Printf(TEXT("%d%%"),Run.Audio->VolumePercent()) : TEXT("Off"),
        bShowFPS ? TEXT("On") : TEXT("Off"),TEXT(""),TEXT(""),T.Name,
        bMuted ? TEXT("Muted") : bZero ? TEXT("Silent (0%)") : TEXT("On"),TEXT(""),TEXT(""),
        TEXT(""),Run.RumblePercent() ? FString::Printf(TEXT("%d%%"),Run.RumblePercent()) : TEXT("Off"),
        AxisNames[Pad.Axis],FString::Printf(TEXT("%d%%"),Axis.Dead),FString::Printf(TEXT("%d%%"),Axis.Full),
        FString::Printf(TEXT("%.2f   %s"),Axis.Curve*.01,Axis.Curve==100 ? TEXT("Linear") :
            Axis.Curve>100 ? TEXT("Gentle") : TEXT("Quick")),TEXT(""),TEXT(""),TEXT(""),TEXT(""),TEXT(""),
        Looks[Run.BroadcastEra],Tapes[Run.TapeStrength],Run.bReduceMotion ? TEXT("Reduced") : TEXT("Full"),
        Run.bLensDrops ? TEXT("On") : TEXT("Off")};
    static_assert(UE_ARRAY_COUNT(Captions)==ReturnRow+1 && UE_ARRAY_COUNT(Values)==LensRow+1);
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
        if (I==2)
        {
            // Keep the quick arrows. Clicking the caption or title browses the full library.
            auto Zone=[&](float Start,float Width,int32 Slot)
            {
                AddHitBox({X+(U+Start)*S,Y+V*S},{Width*S,H*S},
                    FName(*FString::Printf(TEXT("Session_%d"),Slot)),true);
            };
            Zone(0,80,2*BrowseButton);
            Zone(80,42,2*I);
            Zone(122,W-164,2*BrowseButton+1);
            Zone(W-42,42,2*I+1);
        }
        else Hit(I,U,V,W,H);
    };
    if (bTow)
    {
        Row(0,21,139,334,62,true);
        Label(TEXT("Flatbed recovery paused"),188,268,22,T.Text,326,.5f,true);
        Label(TEXT("Resume to finish the return to the pits."),188,301,17,T.Muted,326,.5f);
        Row(6,21,365,334,47);
        Row(11,21,422,334,47);
        Row(8,21,546,334,44);
    }
    else if (bCamera)
    {
        Row(LookRow,21,140,334,50);
        Row(TapeRow,21,201,334,50);
        Label(Run.BroadcastEra==1 ? TEXT("Adjust the grain and colour fringing.") :
              TEXT("Tape strength applies to 80s TV only."),188,277,17,T.Muted,326,.5f);
        Row(MotionRow,21,304,334,50);
        Label(TEXT("Reduced removes motion blur in every view"),188,374,16,T.Muted,330,.5f);
        Label(TEXT("and film grain on TV cameras."),188,395,16,T.Muted,330,.5f);
        Row(LensRow,21,417,334,50);
        Label(TEXT("Rain on the lens above Low effects."),188,486,16,T.Muted,326,.5f);
        Label(bUsingPad ? TEXT("RB   Cycle views, including cockpit") : TEXT("C   Cycle views, including cockpit"),
              188,510,17,T.Text,326,.5f,true);
        Row(ReturnRow,21,535,334,51,true);
    }
    else if (bController)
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
        Row(14,21,479,162,44);
        Row(TrackLab::CameraMenu,193,479,162,44);
        Row(12,21,535,334,51,true);
    }
    else
    {
        if (!bStarted && CanChooseGrid(Run))
        {
            // Separate hit targets. Only the left tile can start the drive.
            Row(0,21,139,202,62,true);
            Tile(GridButton,235,139,120,62,false);
            const auto Ink=(!bPointer && MenuRow==0) ? T.Primary : T.Text;
            Label(Run.bRivalEnabled ? TEXT("Rival") : TEXT("Solo"),295,170,21,Ink,72,.5f,true);
            for (int D : {-1,1})
                for (int YSign : {-1,1})
                    DrawLine(X+(295+37*D)*S,Y+(170+6*YSign)*S,X+(295+43*D)*S,Y+170*S,Ink,2*S);
        }
        else Row(0,21,139,334,62,true);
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
    Label(bPausedForPad && !bMenuSettings && bStarted ? LostHelp :
        MenuRow==2 ? (bUsingPad ? TEXT("A   Browse circuits    Left / right   Cycle") :
                                  TEXT("Enter   Browse circuits    Left / right   Cycle")) : Help,188,619,16,T.Muted,335,.5f);
}

void ATrackLabHUD::ResolveRecovery(ATrackLabDrive& Run,bool bAccept)
{
    const bool bCalled=Run.DecideRecovery(bAccept);
    bRecoveryPrompt=bCallFocused=false;
    // Esc from G restores live driving. A call opened in Pause returns there.
    if (bMenu && !bCalled) return;
    if (bMenu) Run.ShowSelection(false);
    OpenSelection(Run,false);
}

void ATrackLabHUD::DrawRecoveryPrompt(ATrackLabDrive& Run)
{
    if (!bRecoveryPrompt)
    {
        bRecoveryPrompt=true;
        bCallFocused=bPointer=bPageOnRelease=false;
        Run.bControlsBlocked=true;
        PlayerOwner->bShowMouseCursor=true;
        PlayerOwner->SetInputMode(FInputModeGameAndUI().SetHideCursorDuringCapture(false)
            .SetLockMouseToViewportBehavior(EMouseLockMode::DoNotLock));
    }
    else
    {
        auto Press=[&](const FKey& K){return PlayerOwner->WasInputKeyJustPressed(K);};
        if (Press(EKeys::Escape) || Press(EKeys::Gamepad_FaceButton_Right) || Press(EKeys::Gamepad_Special_Right))
            return ResolveRecovery(Run,false);
        if (Press(EKeys::Tab)) bCallFocused=!bCallFocused;
        else if (Press(EKeys::Left) || Press(EKeys::Gamepad_DPad_Left) || PadStep==3) bCallFocused=true;
        else if (Press(EKeys::Right) || Press(EKeys::Gamepad_DPad_Right) || PadStep==4) bCallFocused=false;
        else if (Press(EKeys::Enter) || Press(EKeys::Gamepad_FaceButton_Bottom))
            return ResolveRecovery(Run,bCallFocused);
    }
    const auto& T=TrackLab::Theme(ThemeIndex);
    const float S=FMath::Min(Canvas->SizeY/720.f,Canvas->SizeX/1152.f);
    const float X=(Canvas->SizeX-536*S)*.5f,Y=(Canvas->SizeY-240*S)*.5f;
    DrawRect(FLinearColor(0,0,0,.42f),0,0,Canvas->SizeX,Canvas->SizeY);
    RoundPanel(X,Y,536*S,240*S,20*S,T.Base);
    Type(TEXT("Call a flatbed?"),X+28*S,Y+42*S,33*S,T.Text,480*S,0,true);
    Type(TEXT("This ends your current lap. The crew will stop the car"),
        X+28*S,Y+83*S,19*S,T.Text,480*S);
    Type(TEXT("and return it to the pits for repairs."),X+28*S,Y+108*S,19*S,T.Text,480*S);
    float MX=-1.f,MY=-1.f;
    PlayerOwner->GetMousePosition(MX,MY);
    const auto Button=[&](bool bCall)
    {
        const float U=X+(bCall ? 28 : 276)*S,V=Y+140*S;
        const bool bHover=bPointer && MX>=U && MX<U+232*S && MY>=V && MY<V+52*S;
        const bool bFocus=!bPointer && bCall==bCallFocused;
        if (bFocus) RoundPanel(U-3*S,V-3*S,238*S,58*S,13*S,T.Highlight);
        RoundPanel(U,V,232*S,52*S,11*S,bFocus ? T.Primary : bHover ? T.Hover : T.Surface);
        Type(bCall ? TEXT("Call flatbed") : TEXT("Cancel"),U+116*S,V+26*S,21*S,
            bFocus ? T.OnPrimary : T.Text,212*S,.5f,true);
        AddHitBox({U,V},{232*S,52*S},bCall ? TEXT("TowYes") : TEXT("TowNo"),true);
    };
    Button(true);
    Button(false);
    Type(bUsingPad ? TEXT("Stick or D-pad    Choose       A    Select       B    Cancel") :
        TEXT("Left / Right    Choose       Enter    Select       Esc    Cancel"),
        X+268*S,Y+217*S,16*S,T.Muted,480*S,.5f);
}

void ATrackLabHUD::DrawRecoveryStatus(const ATrackLabDrive& Run)
{
    using TrackLab::ERecoveryCue;
    using TrackLab::ERecoveryStage;
    const auto& T=TrackLab::Theme(ThemeIndex);
    const bool bTow=Run.Recovery.Committed();
    const TCHAR* Line=TEXT("Pull over safely");
    switch (Run.Recovery.Stage)
    {
    case ERecoveryStage::Braking: Line=TEXT("Stopping the car for recovery"); break;
    case ERecoveryStage::Approach: Line=TEXT("Flatbed approaching"); break;
    case ERecoveryStage::Lift: Line=TEXT("Loading the car"); break;
    case ERecoveryStage::Return: Line=TEXT("Returning to the pits"); break;
    case ERecoveryStage::Unload: Line=TEXT("Unloading in the pits"); break;
    default: break;
    }
    if (Run.RecoveryCueSeconds>0.)
    {
        switch (Run.RecoveryCue)
        {
        case ERecoveryCue::Park: Line=TEXT("Find a safe place and stop the car."); break;
        case ERecoveryCue::Flatbed: Line=TEXT("We've called the flatbed. It's on the way."); break;
        case ERecoveryCue::Secured: Line=TEXT("Car's strapped down. Back to the pits."); break;
        default: break;
        }
    }
    const TCHAR* Help=bTow ?
        (bUsingPad ? TEXT("A    Skip after stopping        Menu    Pause") : TEXT("Space    Skip after stopping        Esc    Pause")) :
        (bUsingPad ? TEXT("Menu    Pause and call a flatbed") : TEXT("G    Call flatbed        Esc    Pause"));
    // The driving HUD reserves the lower-left controls area for safety
    // advice. Keep the centre tachometer and both data pages unobstructed.
    const float DriveScale=FMath::Min(Canvas->SizeX/1280.f,Canvas->SizeY/800.f);
    const float S=bTow ? FMath::Clamp(DriveScale,1.f,2.f) : DriveScale;
    const float Half=(bTow ? 274 : 194)*S;
    const float X=bTow ? Canvas->SizeX*.5f : 24*S+Half,Y=Canvas->SizeY-(bTow ? 99 : 108)*S;
    RoundPanel(X-Half,Y,2*Half,76*S,14*S,T.Base.CopyWithNewOpacity(.82f));
    Type(Line,X,Y+25*S,22*S,T.Text,2*Half-32*S,.5f,true);
    Type(Help,X,Y+55*S,17*S,T.Text,2*Half-32*S,.5f);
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
        Text(FString::Printf(TEXT("%.3f"),Result.FPS),224,V,18,78,true,1.f);
        Text(FString::Printf(TEXT("%.3f ms"),Result.P95),364,V,18,126,true,1.f);
        Text(Result.GPUP95>0 ? FString::Printf(TEXT("%.3f ms"),Result.GPUP95) : FString(TEXT("N/A")),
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
