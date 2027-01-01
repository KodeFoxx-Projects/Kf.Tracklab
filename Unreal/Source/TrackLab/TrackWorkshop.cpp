#include "TrackWorkshop.h"
#include "LocalProfile.h"
#include "TrackLabGameMode.h"
#include "TrackLabAudio.h"
#include "TrackLabTheme.h"
#include "TrackLabDrive.h"
#include "WorkshopTerrain.h"
#include "Camera/CameraActor.h"
#include "Camera/CameraComponent.h"
#include "Engine/World.h"

#include "Engine/Engine.h"
#include "GameFramework/HUD.h"
#include "GameFramework/PlayerController.h"
#include "HAL/FileManager.h"
#include "InputCoreTypes.h"
#include "Misc/Paths.h"
#include <cmath>

namespace TrackLab
{
namespace Workshop
{
enum EAction : int32
{
    Point, East, South, Radius, Elevation, Banking, LocalWidth, RoadWidth, Kerbs, AutoKerbs, Closure,
    Insert, Remove, Revert, Undo, Redo, NewTrack, Open, Save, Back,
    Select, DrawRoad, PanView, KerbTool, PositionTool, RoadTool, Grid, Pins,
    PlanView, Tilt, Test, Preview, Fit, ZoomOut, ZoomIn, Count
};
constexpr int32 PageSize = 6;
const TCHAR* const Rows[] = {TEXT("Corner"),TEXT("East"),TEXT("South"),TEXT("Bend radius"),TEXT("Elevation"),
                              TEXT("Banking"),TEXT("Width at corner"),TEXT("Road width"),TEXT("Kerb side"),
                              TEXT("Auto kerbs"),TEXT("Loop")};

struct FBox2
{
    float X, Y, W, H;
    bool Has(float PX, float PY) const { return PX >= X && PY >= Y && PX < X+W && PY < Y+H; }
    float Mid() const { return Y+.5f*H; }
    float Centre() const { return X+.5f*W; }
};

// The same bounds drive pointer input, keyboard order and drawing. The
// inspector changes rows, not size, so the terrain never jumps between tools.
struct FTools
{
    FBox2 Boxes[Count]{};
    int32 Fields[5] = {Point,Radius,Elevation,Banking,LocalWidth};
    static constexpr int32 Rail[] = {Select,DrawRoad,PanView,KerbTool,PositionTool,RoadTool,Grid,Pins};

    FTools(int32 Tool,float W,float H,float Side)
    {
        if (Tool==PositionTool) { Fields[1]=East; Fields[2]=South; Fields[3]=Elevation; Fields[4]=Radius; }
        if (Tool==KerbTool) { Fields[1]=Kerbs; Fields[2]=AutoKerbs; Fields[3]=LocalWidth; Fields[4]=RoadWidth; }
        if (Tool==RoadTool) { Fields[1]=RoadWidth; Fields[2]=Closure; Fields[3]=AutoKerbs; Fields[4]=Banking; }
        Boxes[Point] = {Side+18,131,254,42};
        for (int32 I=1; I<=4; ++I) Boxes[Fields[I]] = {Side+18,206.f+(I-1)*71,254,40};
        Boxes[Insert] = {Side+18,477,123,40};
        Boxes[Remove] = {Side+149,477,123,40};
        Boxes[Revert] = {Side+18,525,254,38};
        Boxes[Back] = {W-145,H-34,126,30};
        Boxes[Open] = {179,10,250,48};
        const float Mid = W*.5f;
        Boxes[PlanView] = {Mid-169,15,106,38};
        Boxes[Tilt] = {Mid-59,15,108,38};
        Boxes[Test] = {Mid+53,15,116,38};
        Boxes[Undo] = {W-379,14,80,40};
        Boxes[Redo] = {W-295,14,80,40};
        Boxes[NewTrack] = {W-204,14,76,40};
        Boxes[Save] = {W-124,14,106,40};
        for (int32 I=0; I<8; ++I) Boxes[Rail[I]] = {24,94.f+I*46+(I>=6 ? 14.f : 0.f),94,42};
        Boxes[ZoomOut] = {24,H-99,40,40};
        Boxes[ZoomIn] = {134,H-99,40,40};
        Boxes[Fit] = {179,H-99,70,40};
        Boxes[Preview] = {Side-184,H-101,164,44};
    }

    bool OverMap(float X,float Y,float H) const
    {
        return FBox2{18,88,106,390}.Has(X,Y) || FBox2{18,H-105,238,52}.Has(X,Y) ||
               Boxes[Preview].Has(X,Y) || FBox2{269,H-102,132,46}.Has(X,Y);
    }
};

struct FPaint
{
    ATrackLabHUD& Hud;
    float S, MX, MY;
    const FTheme& T;

    void Rect(FBox2 R, FLinearColor C) const { Hud.RoundPanel(S*R.X,S*R.Y,S*R.W,S*R.H,R.H>14 && R.W>12 ? 8*S : 0,C); }
    void Flat(FBox2 R, FLinearColor C) const { Hud.DrawRect(C,S*R.X,S*R.Y,S*R.W,S*R.H); }
    void Line(FVector2D A, FVector2D B, FLinearColor C, float Thickness = 1.f) const
    {
        Hud.DrawLine(float(A.X)*S,float(A.Y)*S,float(B.X)*S,float(B.Y)*S,C,FMath::Max(1.f,Thickness*S));
    }
    void Label(const FString& Text, float X, float Y, float Size, FLinearColor C,
               float Limit, float Anchor = 0.f) const
    {
        Hud.Type(Text,X*S,Y*S,Size*S,C,S*Limit,Anchor,Size>=19);
    }
    // Twenty-unit line glyphs scale with the canvas and require no font icons.
    void Icon(int32 Id, float X, float Y, FLinearColor Ink) const
    {
        const auto Stroke = [&](double A,double B,double C,double D)
        {
            Line({X+A,Y+B},{X+C,Y+D},Ink,1.9f);
        };
        const auto Box = [&](double L,double Top,double R,double Bottom)
        {
            Stroke(L,Top,R,Top); Stroke(R,Top,R,Bottom); Stroke(R,Bottom,L,Bottom); Stroke(L,Bottom,L,Top);
        };
        switch (Id)
        {
            case Select:
                Stroke(-7,-8,-3,8); Stroke(-3,8,0,2); Stroke(0,2,7,-1); Stroke(7,-1,-7,-8); Stroke(0,2,5,8); break;
            case DrawRoad:
                Stroke(-8,8,-7,3); Stroke(-7,3,4,-8); Stroke(4,-8,8,-4); Stroke(8,-4,-3,7);
                Stroke(-3,7,-8,8); Stroke(1,-5,5,-1); break;
            case PanView:
                for (int I : {-1,1})
                {
                    Stroke(0,0,I*9,0); Stroke(I*5,-4,I*9,0); Stroke(I*5,4,I*9,0);
                    Stroke(0,0,0,I*9); Stroke(-4,I*5,0,I*9); Stroke(4,I*5,0,I*9);
                }
                break;
            case KerbTool:
                Stroke(-9,6,3,6); Stroke(-3,-6,9,-6);
                for (int I=0; I<=12; I+=4) Stroke(-9+I,6,-3+I,-6);
                break;
            case PositionTool:
                Box(-5,-5,5,5); Stroke(-9,0,9,0); Stroke(0,-9,0,9); break;
            case RoadTool:
                Stroke(-9,8,-4,-8); Stroke(9,8,4,-8); Stroke(0,-8,0,-2); Stroke(0,2,0,8); break;
            case Grid:
                for (int I : {-4,4}) { Stroke(-9,I,9,I); Stroke(I,-9,I,9); }
                break;
            case Pins:
                for (int I : {-1,1}) { Stroke(-9,0,0,6*I); Stroke(0,6*I,9,0); }
                Box(-1.5,-1.5,1.5,1.5); break;
            case PlanView:
                Box(-8,-7,8,7); Stroke(-8,-2,8,-2); Stroke(-2,-2,-2,7); break;
            case Tilt:
                for (int I : {-1,1})
                {
                    Stroke(0,-8,8*I,-4); Stroke(0,0,8*I,-4); Stroke(8*I,-4,8*I,5); Stroke(8*I,5,0,9);
                }
                Stroke(0,0,0,9); break;
            case Test:
                Stroke(-7,-8,-7,9);
                for (int I=0; I<4; ++I) for (int J=0; J<3; ++J)
                    if ((I+J)%2==0) Flat({X-7+I*3.5f,Y-8+J*3.5f,3.55f,3.55f},Ink);
                break;
            case Preview:
                Stroke(-5,-8,8,0); Stroke(8,0,-5,8); Stroke(-5,8,-5,-8); break;
            case Open:
                Stroke(-9,7,-9,-6); Stroke(-9,-6,-2,-6); Stroke(-2,-6,1,-3); Stroke(1,-3,7,-3);
                Stroke(-9,7,-5,-1); Stroke(-5,-1,9,-1); Stroke(9,-1,6,7); Stroke(6,7,-9,7); break;
            case Undo: case Redo: case Back:
            {
                const int Sign=Id==Redo ? -1 : 1;
                Stroke(-8*Sign,-2,-2*Sign,-8); Stroke(-8*Sign,-2,-2*Sign,4);
                Stroke(-8*Sign,-2,4*Sign,-2); Stroke(4*Sign,-2,8*Sign,2); Stroke(8*Sign,2,8*Sign,7); break;
            }
            case NewTrack: case Insert: case ZoomIn: Stroke(0,-7,0,7); Stroke(-7,0,7,0); break;
            case Remove: case ZoomOut: Stroke(-7,0,7,0); break;
            case Fit:
                for (int I : {-1,1}) for (int J : {-1,1})
                { Stroke(I*8,J*3,I*8,J*8); Stroke(I*3,J*8,I*8,J*8); }
                break;
            case Save: Box(-7,-8,7,8); Box(-4,1,4,8); Box(-4,-8,3,-4); break;
            default: break;
        }
    }
    void ToolButton(int32 Id,FBox2 R,const TCHAR* Caption,bool bFocus,bool bChosen,bool bEnabled=true) const
    {
        const bool bHot = R.Has(MX,MY);
        const bool bPrimary = bEnabled && (Id==Save || (bChosen && Id>=Select && Id<=RoadTool));
        const FLinearColor Ink = !bEnabled ? T.Muted : bPrimary ? T.OnPrimary : T.Text;
        if (bPrimary || bHot || bFocus || bChosen || Id==Preview || Id==Insert || Id==Remove || Id==Revert || Id==Back)
            Rect(R,bPrimary ? T.Primary : bFocus ? T.Active : bHot ? T.Divider :
                 bChosen || Id==Insert || Id==Remove || Id==Revert ? T.Hover : T.Surface);
        if (bFocus) Flat({R.X+7,R.Y+R.H-4,R.W-14,2},bPrimary ? T.OnPrimary : T.Highlight);
        const bool bTextOnly = Id==Revert;
        if (!bTextOnly) Icon(Id,*Caption ? R.X+18 : R.Centre(),R.Mid(),bChosen && !bPrimary ? T.Highlight : Ink);
        if (*Caption) Hud.Type(Caption,(bTextOnly ? R.Centre() : R.X+33)*S,R.Mid()*S,16*S,Ink,
                               (R.W-(bTextOnly ? 12 : 39))*S,bTextOnly ? .5f : 0.f,true);
    }
    void Button(FBox2 R, const FString& Text, bool bFocus, bool bPrimary = false, bool bEnabled = true) const
    {
        const bool bHot = R.Has(MX,MY);
        Rect(R,bPrimary ? T.Primary : bFocus ? T.Active : bHot ? T.Hover : T.Surface);
        if (bFocus) Rect({R.X+6,R.Y+R.H-5,R.W-12,3},bPrimary ? T.OnPrimary : T.Highlight);
        Label(Text,R.X+.5f*R.W,R.Mid(),17,!bEnabled ? T.Muted : bPrimary ? T.OnPrimary : T.Text,R.W-12,.5f);
    }
};

FVector2D XY(const FTrackKnot& P) { return {P.X,P.Y}; }

// A clicked shoulder includes crossfall and kerb height. Read the centre
// of that station instead, then remove the Workshop's terrain datum.
void InheritRoad(const AWorkshopTerrain& Venue, double Width, FTrackKnot& P)
{
    if (Venue.Path.Num()<2) return;
    const auto Road = Venue.Sample(Venue.Project(P.X,P.Y).DistanceM);
    const double Rise = Road.Z-WorkshopHeight(Road.X,Road.Y);
    // Linear interpolation of a sampled hill can differ by a millimetre.
    P.Elevation = std::abs(Rise)<.002 ? 0. : FMath::Clamp(Rise,-10000.,10000.);
    P.Banking = FMath::Clamp(FMath::RadiansToDegrees(Road.BankRad),-31.,31.);
    P.Width = FMath::IsNearlyEqual(2.*Road.HalfWidth,Width) ? 0. : FMath::Clamp(2.*Road.HalfWidth,1.,100.);
}

void Pin(const FPaint& Paint, FVector2D P, float Radius, FLinearColor Colour)
{
    for (int32 J=-int32(Radius); J<=int32(Radius); ++J)
    {
        const float Half = FMath::Sqrt(FMath::Max(0.f,Radius*Radius-J*J));
        Paint.Rect({float(P.X)-Half,float(P.Y)+J,2*Half,1.3f},Colour);
    }
}

FString Value(const FTrackDesign& D, int32 Selected, int32 Row)
{
    if (Row == Closure) return D.bClosed ? TEXT("Closed") : TEXT("Open");
    if (Row == AutoKerbs) return D.bAutoKerbs ? TEXT("On") : TEXT("Off");
    if (Row == RoadWidth) return FString::Printf(TEXT("%.2f m"),D.Width);
    if (!D.Points.IsValidIndex(Selected)) return TEXT("No points");
    const auto& P = D.Points[Selected];
    switch (Row)
    {
        case Point: return FString::Printf(TEXT("%02d / %02d"),Selected+1,D.Points.Num());
        case Kerbs: return KerbNames[int32(P.Kerb)];
        case East: return FString::Printf(TEXT("%.1f m"),P.X);
        case South: return FString::Printf(TEXT("%.1f m"),P.Y);
        case Radius: return FString::Printf(TEXT("%.1f m"),P.Radius);
        case Elevation: return FString::Printf(TEXT("%+.1f m"),P.Elevation);
        case Banking: return FString::Printf(TEXT("%+.1f deg"),P.Banking);
        default: return P.Width > 0. ? FString::Printf(TEXT("%.2f m"),P.Width) : FString(TEXT("Inherit"));
    }
}

}

void FTrackWorkshop::TestDrive(bool bStart)
{
    if (!Vehicle.IsValid() || !Active.IsValid() || !Camera.IsValid() || !Venue.IsValid()) return;
    if (bStart && (!Vehicle->bReady || !Venue->Build(Document.Get())))
    {
        bError = true;
        Message = TEXT("Give the road a little more room before testing. Check short straights and tight turns.");
        return;
    }
    Vehicle->WorkshopDrive(bStart ? Venue.Get() : nullptr);
    bTesting = bStart;
    Active->SetViewTarget(bStart ? Previous.Get() : Camera.Get());
    Active->bShowMouseCursor = !bStart;
    if (bStart)
    {
        Active->SetInputMode(FInputModeGameOnly());
        Vehicle->ArmControls();
    }
    else Active->SetInputMode(FInputModeGameAndUI().SetHideCursorDuringCapture(false)
                              .SetLockMouseToViewportBehavior(EMouseLockMode::DoNotLock));
}

void FTrackWorkshop::Close()
{
    Load.Cancel();
    if (bTesting) TestDrive(false);
    if (Active.IsValid() && Previous.IsValid()) Active->SetViewTarget(Previous.Get());
    if (Camera.IsValid()) Camera->Destroy();
    if (Venue.IsValid()) Venue->Destroy();
    bPreview = bPan = bTesting = false;
    if (bDragging) Document.CancelEdit();
    if (APlayerController* Owner = Active.Get())
    {
        Owner->bShowMouseCursor = bCursor;
        if (!bCursor) Owner->SetInputMode(FInputModeGameOnly());
    }
    Active.Reset();
    Dialog = EDialog::None;
    bDragging = bOpen = false;
    RepeatKey = 0;
}

void FTrackWorkshop::Report(bool bSuccess, const FString& Success)
{
    bError = !bSuccess;
    Message = bSuccess ? Success : Document.Error();
    Selected = FMath::Clamp(Selected,0,FMath::Max(0,Document.Get().Points.Num()-1));
}

bool FTrackWorkshop::TrackDirectory(FString& Directory)
{
    const FString Root = ProfileDir();
    if (!Root.IsEmpty() && !FPaths::IsRelative(Root))
    {
        Directory = Root / TEXT("Tracks");
        auto& Filesystem = IFileManager::Get();
        if (!Filesystem.IsSymlink(*Directory) &&
            (Filesystem.DirectoryExists(*Directory) || Filesystem.MakeDirectory(*Directory,true))) return true;
    }
    bError = true;
    Message = TEXT("Can't access this profile's Tracks folder. Your edit is still open.");
    return false;
}

void FTrackWorkshop::Confirm()
{
    using namespace Workshop;
    const EDialog Choice = Dialog;
    Dialog = EDialog::None;
    if (Choice == EDialog::Open)
    {
        FString Dir;
        if (!Files.IsValidIndex(FileIndex) || !TrackDirectory(Dir)) return;
        const FString Path = Dir/Files[FileIndex];
        if (Load.StartLarge(Path,ActiveProfile())) { Dialog = EDialog::Loading; return; }
        if (!Document.Import(Path)) { Report(false); return; }
        Report(true,TEXT("Opened ")+Files[FileIndex]);
    }
    else if (Choice == EDialog::New)
    {
        Document.New(false);
        Report(true,TEXT("New working copy"));
    }
    else
    {
        Document.Cancel();
        Report(true,TEXT("Working copy restored"));
    }
    ResetView();
}

void FTrackWorkshop::ResetView()
{
    bFit = true;
    Tool = Document.Get().Points.IsEmpty() ? Workshop::DrawRoad : Workshop::Select;
    bPins = true;
    Selected = Focus = 0;
}

void FTrackWorkshop::Apply(int32 Action, int32 Direction, bool bFine)
{
    using namespace Workshop;
    const FTrackDesign& D = Document.Get();
    const int32 N = D.Points.Num();
    if (Action == Test) { TestDrive(true); return; }
    if (Action == Preview)
    {
        if (!Venue.IsValid() || !Venue->Build(D))
        {
            bError = true;
            Message = TEXT("Make a driveable road before previewing it. Check tight turns and short straights.");
            return;
        }
        PreviewM = 0.;
        bPreview = true;
        bPaused = false;
        Focus = Preview;
        Report(true);
        return;
    }
    if (Action >= Select && Action <= RoadTool)
    {
        Tool = Action;
        Focus = Tool==KerbTool ? Kerbs : Tool==PositionTool ? East : Tool==RoadTool ? RoadWidth : Point;
        bPins = true;
        Report(true);
        return;
    }
    if (Action == Grid)
    {
        Report(true);
        if (bTilt) { bTilt = false; bGrid = true; }
        else bGrid = !bGrid;
        return;
    }
    if (Action == Pins)
    {
        Report(true);
        bPins = !bPins;
        return;
    }
    if (Action == Tilt || Action == PlanView) { bTilt = Action == Tilt; Report(true); return; }
    if (Action == Fit) { bFit = true; return; }
    if (Action == ZoomIn || Action == ZoomOut)
    {
        Zoom = FMath::Clamp(Zoom*(Action == ZoomIn ? 1.25 : .8),.75,16.);
        return;
    }
    if (Action == Back) { Close(); return; }
    if (Action == Undo || Action == Redo)
    {
        Report(Action == Undo ? Document.Undo() : Document.Redo());
        return;
    }
    if (Action == Save)
    {
        FString Dir;
        if (!TrackDirectory(Dir)) return;
        const FString File = FString::Printf(TEXT("Circuit-%s-%s.tracklab"),
            *FDateTime::Now().ToString(TEXT("%Y%m%d-%H%M%S-%s")), *FGuid::NewGuid().ToString().Left(4));
        Report(Document.ExportNew(Dir/File),TEXT("Saved ")+File);
        return;
    }
    if (Action == Open)
    {
        FString Dir;
        if (!TrackDirectory(Dir)) return;
        if (!Document.ListFiles(Dir,Files)) { Report(false); return; }
        if (Files.IsEmpty()) { Report(true,TEXT("No saved circuits yet. Choose Save copy first.")); return; }
        Dialog = EDialog::Files;
        FileIndex = 0;
        return;
    }
    if (Action == NewTrack || Action == Revert)
    {
        if (Action == Revert && !Document.Dirty()) return;
        Dialog = Action == NewTrack ? EDialog::New : EDialog::Revert;
        bAccept = false;
        if (!Document.Dirty()) Confirm();
        return;
    }
    if (Action == Closure)
    {
        const bool bChanged = Document.SetClosed(!D.bClosed);
        if (bChanged && Tool!=RoadTool)
        {
            Tool = D.bClosed ? Select : DrawRoad;
            bPins = true;
        }
        Report(bChanged);
        return;
    }
    if (Action == Insert)
    {
        FTrackKnot P;
        const int32 I = N ? Selected+1 : 0;
        if (N)
        {
            const auto& A = D.Points[Selected];
            P = A;
            if (I < N || (D.bClosed && N > 1))
            {
                const auto& B = D.Points[I%N];
                P.X = (A.X+B.X)*.5;
                P.Y = (A.Y+B.Y)*.5;
                P.Elevation = (A.Elevation+B.Elevation)*.5;
                P.Banking = (A.Banking+B.Banking)*.5;
                P.Radius = 0.;
                P.Kerb = ETrackKerb::Auto;
                if (Venue.IsValid()) InheritRoad(*Venue.Get(),D.Width,P);
            }
            else P.X += 80.;
        }
        const bool bAdded = Document.InsertPoint(I,P);
        if (bAdded) { Selected = I; bPins = true; }
        Report(bAdded,TEXT("Point inserted. Drag it or use the position controls."));
        return;
    }
    if (Action == Remove) { Report(Document.RemovePoint(Selected)); return; }
    const double Step = Direction*(bFine ? .1 : 1.);
    if (Action == RoadWidth) { Report(Document.SetWidth(D.Width+Step*.1)); return; }
    if (Action == AutoKerbs) { Report(Document.SetAutoKerbs(!D.bAutoKerbs)); return; }
    if (!D.Points.IsValidIndex(Selected)) { Report(true,TEXT("Insert a point to start drawing.")); return; }
    FTrackKnot P = D.Points[Selected];
    switch (Action)
    {
        case Point:
            Selected = (Selected+N+Direction)%N;
            bPins = true;
            if (Zoom>1.) Centre=XY(D.Points[Selected]);
            Report(true);
            return;
        case East: P.X += Step; break;
        case South: P.Y += Step; break;
        case Radius: P.Radius += Step; break;
        case Elevation: P.Elevation += Direction*(bFine ? .1 : .5); break;
        case Banking: P.Banking += Direction*(bFine ? .1 : .5); break;
        case Kerbs:
        {
            constexpr int32 Modes = UE_ARRAY_COUNT(KerbNames);
            P.Kerb = ETrackKerb((int32(P.Kerb)+Modes+(Direction<0 ? -1 : 1))%Modes);
            break;
        }
        case LocalWidth:
            P.Width = Direction ? (P.Width > 0. ? P.Width : D.Width)+Step*.1 : 0.;
            break;
        default: return;
    }
    Report(Document.SetPoint(Selected,P));
}

void FTrackWorkshop::Draw(AHUD& HUD, APlayerController& Controller, ATrackLabDrive& Run, float Width, float Height)
{
    using namespace Workshop;
    if (!bOpen || Width <= 0.f || Height <= 0.f) { Close(); return; }
    const bool bOpening = Active.Get() != &Controller;
    if (bOpening)
    {
        ClickTime = -1.;
        Active = &Controller;
        Vehicle = &Run;
        Previous = Controller.GetViewTarget();
        UWorld* World = Controller.GetWorld();
        Venue = World->SpawnActor<AWorkshopTerrain>(FVector(2000000.,0.,0.),FRotator::ZeroRotator);
        Camera = World->SpawnActor<ACameraActor>();
        if (!Camera.IsValid() || !Venue.IsValid()) { Close(); return; }
        Camera->GetCameraComponent()->bConstrainAspectRatio = false;
        auto* Lens = Camera->GetCameraComponent();
        Lens->SetFieldOfView(39.f);
        Lens->PostProcessSettings.bOverride_AutoExposureBias = true;
        Lens->PostProcessSettings.AutoExposureBias = .15f;
        if (Tool==INDEX_NONE) Tool = Select;
        Controller.SetViewTarget(Camera.Get());
        bTilt = FParse::Param(FCommandLine::Get(),TEXT("TrackLabTerrainView"));
        bCursor = Controller.bShowMouseCursor;
        Controller.bShowMouseCursor = true;
        Controller.SetInputMode(FInputModeGameAndUI().SetHideCursorDuringCapture(false)
                                .SetLockMouseToViewportBehavior(EMouseLockMode::DoNotLock));
    }
    const float S = FMath::Min(Width/1280.f,Height/800.f);
    const float W = Width/S, H = Height/S, Side = W-290.f;
    auto& Shell = *CastChecked<ATrackLabHUD>(&HUD);
    const FVector2D PanAxis(Controller.GetInputAnalogKeyState(EKeys::Gamepad_RightX),
                           -Controller.GetInputAnalogKeyState(EKeys::Gamepad_RightY));
    const bool bStickPan = !bOpening && !bTesting && !bPreview && !bDragging && Dialog==EDialog::None &&
        PanAxis.SizeSquared()>.09 && !Controller.WasInputKeyJustPressed(EKeys::LeftMouseButton);
    const bool bPad = Shell.UsingPad() || bStickPan;
    float MX = -1.f, MY = -1.f;
    const bool bMouse = !bPad && Controller.GetMousePosition(MX,MY);
    MX = bMouse ? MX/S : -1.f;
    MY = bMouse ? MY/S : -1.f;
    const bool bLost = Run.bPadLost;
    Run.bPadLost = false;
    const auto& T = Theme(Shell.ThemeIndex);
    const FPaint Paint{Shell,S,MX,MY,T};
    const FBox2 Map{0,68,Side,H-106};
    const FTrackDesign& D = Document.Get();
    const double At = FPlatformTime::Seconds();
    if (!bDragging || At>=NextRebuild)
    {
        bPlayable = Venue->Build(D);
        NextRebuild = At+.067;
    }
    const bool bValid = bPlayable;
    FTools Tools(Tool,W,H,Side);
    const auto& Boxes = Tools.Boxes;
    const FBox2 DriveBox{Side-353,H-101,157,44};
    const bool bDraw = Tool==DrawRoad;
    // The opening click, Enter or A belongs to the previous screen. Draw
    // this frame, then accept the next action on the workshop's controls.
    const auto Press = [&](const FKey& Key) { return !bOpening && Controller.WasInputKeyJustPressed(Key); };
    const auto Down = [&](const FKey& Key) { return !bOpening && Controller.IsInputKeyDown(Key); };
    const bool bClick = bMouse && Press(EKeys::LeftMouseButton);
    const bool bCtrl = Down(EKeys::LeftControl) || Down(EKeys::RightControl) ||
                       Down(EKeys::LeftCommand) || Down(EKeys::RightCommand);
    const bool bShift = Down(EKeys::LeftShift) || Down(EKeys::RightShift);
    const bool bFine = bShift || Controller.GetInputAnalogKeyState(EKeys::Gamepad_LeftTriggerAxis)>.5f;
    const bool bEnter = Press(EKeys::Enter) || Press(EKeys::Gamepad_FaceButton_Bottom);
    const bool bToggle = Press(EKeys::F4) || Press(EKeys::Gamepad_Special_Left);
    const bool bBack = bToggle || Press(EKeys::Escape) || Press(EKeys::Gamepad_FaceButton_Right);
    const int32 Wheel = Press(EKeys::MouseScrollDown) ? 1 : Press(EKeys::MouseScrollUp) ? -1 : 0;
    const bool bModal = Dialog != EDialog::None;
    int32 Direction = 0;
    const FKey Directions[][2] = {
        {EKeys::Up,EKeys::Gamepad_DPad_Up}, {EKeys::Down,EKeys::Gamepad_DPad_Down},
        {EKeys::Left,EKeys::Gamepad_DPad_Left}, {EKeys::Right,EKeys::Gamepad_DPad_Right}
    };
    bool bPressed = false;
    for (int32 I=0; I<4; ++I)
    for (int32 J=0; J<2; ++J)
    {
        const FKey& Key = Directions[I][J];
        if (Down(Key) || Press(Key)) { Direction = I+1; bPressed = Press(Key); }
    }
    if (!bOpening && Shell.StickStep()) { Direction = Shell.StickStep(); bPressed = true; }
    const double Now = FPlatformTime::Seconds();
    if (Direction != RepeatKey || bPressed) { RepeatKey = Direction; RepeatAt = Now+.34; }
    else if (Now >= RepeatAt) RepeatAt = Now+.082;
    else Direction = 0;
    const int32 Vertical = Press(EKeys::Tab) ? (bShift ? -1 : 1) : Direction == 1 ? -1 : Direction == 2 ? 1 : 0;
    const int32 Horizontal = Direction == 3 ? -1 : Direction == 4 ? 1 : 0;

    if (bTesting)
    {
        // B is reverse for the entire test drive, including its first frame.
        if (bLost || bToggle || Press(EKeys::Escape) || Press(EKeys::F5) || Press(EKeys::Gamepad_Special_Right))
        {
            TestDrive(false);
            if (bLost) Report(true,TEXT("Controller disconnected. Returned to design."));
            return;
        }
        Paint.Rect({12,H-59,438,49},T.Base.CopyWithNewOpacity(.74f));
        Paint.Label(TEXT("TEST DRIVE"),24,H-34,21,T.Text,122);
        Paint.Rect({154,H-53,36,37},T.Primary);
        Paint.Label(Run.Car.Gear<0 ? FString(TEXT("R")) : FString::FromInt(Run.Car.Gear),
                    172,H-34,23,T.OnPrimary,30,.5f);
        Paint.Label(FString::Printf(TEXT("%.0f km/h"),Run.Car.SpeedMps*3.6),203,H-34,22,T.Text,112);
        const FString Level = !Run.Audio || Run.Audio->IsMuted() ? FString(TEXT("Muted")) :
            Run.Audio->VolumePercent()==0 ? FString(TEXT("Silent")) :
            FString::Printf(TEXT("Sound %d%%"),Run.Audio->VolumePercent());
        Paint.Label(bPad ? Level : TEXT("M   ")+Level,325,H-34,16,T.Text,112);
        Paint.Rect({W-450,H-59,438,49},T.Base.CopyWithNewOpacity(.66f));
        Paint.Label(bPad ? TEXT("RT / LT   Drive / brake     B   Reverse     A   Handbrake") :
            TEXT("WASD   Drive     S   Reverse     Space   Handbrake"),W-26,H-45,17,T.Text,410,1.f);
        Paint.Label(bPad ? TEXT("Y   Restart     RB   Camera     Menu   Design") :
            TEXT("R   Restart     C   Camera     Esc   Return to design"),W-26,H-24,17,T.Text,410,1.f);
        return;
    }
    const FVector Origin = Venue->GetActorLocation();
    if (bPreview)
    {
        auto* Lens = Camera->GetCameraComponent();
        Lens->SetFieldOfView(58.f);
        Lens->PostProcessSettings.AutoExposureBias = .15f;
        Lens->PostProcessSettings.bOverride_ColorContrast = false;
        Lens->PostProcessSettings.bOverride_ColorSaturation = false;
        Lens->PostProcessSettings.bOverride_AmbientOcclusionFadeDistance = false;
        Lens->PostProcessSettings.bOverride_AmbientOcclusionRadiusInWS = false;
        Lens->PostProcessSettings.bOverride_AmbientOcclusionRadius = false;
        const FBox2 BackBox{W-189,H-68,167,46}, Toggle{22,H-68,161,46};
        const FBox2 Timeline{206,H-68,W-419,46};
        if (bLost || bBack || Press(EKeys::L) || (bClick && BackBox.Has(MX,MY)))
        {
            bPreview = false;
            if (bLost) Report(true,TEXT("Controller disconnected. Returned to design."));
        }
        else
        {
            const double Length = Venue->LengthM();
            if (Length<=0.) { bPreview=false; return; }
            if (Press(EKeys::SpaceBar) || bEnter || (bClick && Toggle.Has(MX,MY)))
            {
                if (PreviewM>=Length) { PreviewM=0.; bPaused=false; }
                else bPaused = !bPaused;
            }
            if (bClick && Timeline.Has(MX,MY)) PreviewM=Length*(MX-Timeline.X)/Timeline.W;
            else if (Horizontal) PreviewM=FMath::Clamp(PreviewM+Horizontal*50.,0.,Length);
            else if (!bPaused) PreviewM=FMath::Min(Length,PreviewM+FMath::Min(.1,double(Controller.GetWorld()->GetDeltaSeconds()))*25.);
            if (PreviewM>=Length) bPaused=true;
            // Start the tour at the timing line on a loop. The open-road
            // preview still starts at the first editable point.
            const double Start = D.bClosed && Venue->bGridPlaced ? Venue->StartDistanceM : 0.;
            const auto Road = Venue->Sample(Start+PreviewM);
            const FVector Track(Road.X,Road.Y,Road.Z);
            const FVector Axis(std::cos(Road.YawRad),std::sin(Road.YawRad),0.);
            const FVector Eye = Track-23.*Axis+FVector(0,0,14.);
            Camera->SetActorLocationAndRotation(Origin+Eye*100.,(Track+Axis*14.-Eye).Rotation());
            Paint.Rect({10,H-80,W-20,70},T.Base.CopyWithNewOpacity(.95f));
            Paint.Button(BackBox,bPad ? TEXT("B   Editor") : TEXT("Esc   Editor"),false);
            const TCHAR* State = PreviewM>=Length ? TEXT("Restart") : bPaused ? TEXT("Play") : TEXT("Pause");
            Paint.Button(Toggle,FString(bPad ? TEXT("A   ") : TEXT("Space   "))+State,true,true);
            Paint.Label(FString::Printf(TEXT("ROAD PREVIEW    %.0f / %.0f m"),PreviewM,Length),Timeline.X,H-56,17,T.Text,Timeline.W*.6f);
            Paint.Label(bPad ? TEXT("D-pad left / right    50 m") : TEXT("Left / right    50 m"),Timeline.X+Timeline.W,H-56,16,T.Muted,Timeline.W*.4f,1.f);
            Paint.Rect({Timeline.X,H-35,Timeline.W,5},T.Divider);
            Paint.Rect({Timeline.X,H-35,float(PreviewM/Length)*Timeline.W,5},T.Primary);
            return;
        }
        return;
    }

    const auto Mark = [&](const FTrackKnot& P)
    {
        const double Z = WorkshopHeight(P.X,P.Y)+P.Elevation;
        FVector2D Pixel;
        if (!Controller.ProjectWorldLocationToScreen(Origin+FVector(P.X,P.Y,Z)*100.,Pixel,true))
            return FVector2D(-1.e6,-1.e6);
        return Pixel/double(S);
    };
    const auto Ground = [&](double Rise)
    {
        FVector Ray, Axis;
        if (!Controller.DeprojectScreenPositionToWorld(MX*S,MY*S,Ray,Axis) || Axis.Z>-.1) return Centre;
        Ray = (Ray-Origin)*.01;
        double GroundZ = 15.+Rise;
        FVector2D P;
        for (int32 J=0; J<5; ++J)
        {
            const FVector Hit = Ray + Axis*((GroundZ-Ray.Z)/Axis.Z);
            P = FVector2D(Hit.X,Hit.Y);
            GroundZ = WorkshopHeight(P.X,P.Y)+Rise;
        }
        return P;
    };
    const FBox2 GridLabel{18,486,106,32};
    const bool bOnMap = bMouse && Map.Has(MX,MY) && !Tools.OverMap(MX,MY,H) && !DriveBox.Has(MX,MY) &&
        !(bGrid && !bTilt && GridLabel.Has(MX,MY));
    if (bPan)
    {
        if (!(Down(EKeys::RightMouseButton) || (Tool==PanView && Down(EKeys::LeftMouseButton))) || !bMouse || bBack) bPan = false;
        else Centre += PanAnchor-Ground(0.);
    }
    else if (!bModal && !bDragging && bOnMap && (Press(EKeys::RightMouseButton) || (Tool==PanView && bClick)))
    {
        bPan = true;
        PanAnchor = Ground(0.);
    }
    else if (bDragging)
    {
        if (bBack || Press(EKeys::RightMouseButton) || !bMouse)
        {
            Document.CancelEdit();
            bDragging = false;
            Report(true,TEXT("Move cancelled"));
        }
        else if (!Down(EKeys::LeftMouseButton))
        {
            Document.CommitEdit();
            bDragging = false;
        }
        else
        {
            FTrackKnot P = D.Points[Selected];
            const FVector2D Target = Ground(P.Elevation)+DragOffset;
            if (FVector2D::DistSquared(Target,XY(P)) > 1.e-10)
            {
                P.X = Target.X;
                P.Y = Target.Y;
                Report(Document.SetPoint(Selected,P));
            }
        }
    }
    else if (!bModal)
    {
        if (bBack) { Close(); return; }
        if (bClick && DriveBox.Has(MX,MY)) { Focus=Test; Apply(Test,1,false); }
        else if (bClick && bOnMap)
        {
            double Best = 18.*18.;
            for (int32 I=0; bPins && I<D.Points.Num(); ++I)
            {
                const double Delta = FVector2D::DistSquared(Mark(D.Points[I]),{MX,MY});
                if (Delta < Best) { Best = Delta; Selected = I; bDragging = true; }
            }
            if (!bPins) Report(true,TEXT("Press I or choose Pins to show the corner markers."));
            else if (Tool==KerbTool)
            {
                if (bDragging) { bDragging=false; Focus=Kerbs; Apply(Kerbs,bShift ? -1 : 1,false); }
                else Report(true,TEXT("Click a corner marker to cycle its kerbs."));
            }
            else if (bDragging && bDraw && Selected == 0 && !D.bClosed && D.Points.Num()>=3)
            {
                bDragging = false;
                Apply(Closure,1,false);
            }
            else if (bDragging)
            {
                Focus = Point;
                Document.BeginEdit();
                DragOffset = XY(D.Points[Selected])-Ground(D.Points[Selected].Elevation);
            }
            else if (bDraw || (Now-ClickTime<.37 && FVector2D::DistSquared(LastClick,{MX,MY})<100.))
            {
                const int32 N = D.Points.Num();
                int32 After = N;
                FTrackKnot Added;
                Added.Radius = 35.;
                const bool bSplit = D.bClosed || !bDraw;
                if (!bSplit && N) Added.Elevation = D.Points.Last().Elevation;
                // Reproject at the road's elevation, especially in the tilted view.
                for (int32 Pass=0; Pass<(bSplit ? 3 : 1); ++Pass)
                {
                    const FVector2D AtRoad = Ground(Added.Elevation);
                    Added.X = AtRoad.X;
                    Added.Y = AtRoad.Y;
                    if (bSplit) InheritRoad(*Venue.Get(),D.Width,Added);
                }
                if (bSplit)
                {
                    const FVector2D Spot = XY(Added);
                    double Nearest = 1.e30;
                    for (int32 I=0; I<(D.bClosed ? N : N-1); ++I)
                    {
                        const FVector2D A = XY(D.Points[I]), Delta = XY(D.Points[(I+1)%N])-A;
                        const double Along = FMath::Clamp(FVector2D::DotProduct(Spot-A,Delta)/FMath::Max(.001,Delta.SizeSquared()),0.,1.);
                        const double Distance = FVector2D::DistSquared(Spot,A+Along*Delta);
                        if (Distance<Nearest) { After = I+1; Nearest = Distance; }
                    }
                }
                const bool bAdded = Document.InsertPoint(After,Added);
                if (bAdded) Selected = After;
                Report(bAdded);
                ClickTime = -1.;
            }
            else { LastClick = {MX,MY}; ClickTime = Now; }
        }
        else if (bClick || Wheel)
        {
            if (Wheel && bOnMap)
            {
                const double Old = Zoom;
                Apply(Wheel < 0 ? ZoomIn : ZoomOut,0,bFine);
                Centre += (Ground(0.)-Centre)*(1.-Old/Zoom);
            }
            for (int32 I=0; I<Count; ++I)
            {
                const FBox2 R = Boxes[I];
                if (!R.Has(MX,MY)) continue;
                Focus = I;
                if (Wheel && I<=Closure) Apply(I,-Wheel,bFine);
                else if (bClick && I>Closure) Apply(I,1,bFine);
                else if (bClick && MX >= R.X+R.W-44) Apply(I,1,bFine);
                else if (bClick && MX < R.X+44) Apply(I,-1,bFine);
                else if (bClick && (I==Closure || I==LocalWidth || I==Kerbs || I==AutoKerbs)) Apply(I,0,bFine);
                break;
            }
        }
        else if (bCtrl && Press(EKeys::Z)) Apply(bShift ? Redo : Undo,0,bFine);
        else if (bCtrl && Press(EKeys::Y)) Apply(Redo,0,bFine);
        else if (bCtrl && Press(EKeys::S)) Apply(Save,0,bFine);
        else if (bCtrl && Press(EKeys::O)) Apply(Open,0,bFine);
        else if (bCtrl && Press(EKeys::N)) Apply(NewTrack,0,bFine);
        else if (Press(EKeys::Q) || Press(EKeys::Gamepad_LeftShoulder)) Apply(Point,-1,bFine);
        else if (Press(EKeys::E) || Press(EKeys::Gamepad_RightShoulder)) Apply(Point,1,bFine);
        else if (Press(EKeys::Insert) || Press(EKeys::Gamepad_FaceButton_Top)) Apply(Insert,0,bFine);
        else if (Press(EKeys::Delete) || Press(EKeys::Gamepad_FaceButton_Left)) Apply(Remove,0,bFine);
        else if (Press(EKeys::F5) || Press(EKeys::Gamepad_Special_Right)) Apply(Test,1,false);
        else if (Press(EKeys::Home)) Apply(Fit,1,false);
        else if (Press(EKeys::V)) Apply(bTilt ? PlanView : Tilt,1,false);
        else if (Press(EKeys::P) || Press(EKeys::D)) Apply(bDraw ? Select : DrawRoad,1,false);
        else if (Press(EKeys::H)) Apply(Tool==PanView ? Select : PanView,1,false);
        else if (Press(EKeys::K)) Apply(Tool==KerbTool ? Select : KerbTool,1,false);
        else if (Press(EKeys::R)) Apply(Tool==RoadTool ? Select : RoadTool,1,false);
        else if (Press(EKeys::G)) Apply(Grid,1,false);
        else if (Press(EKeys::I)) Apply(Pins,1,false);
        else if (Press(EKeys::L)) Apply(Preview,1,false);
        else if (bEnter && bDraw && !D.bClosed && Focus == Point) Apply(Closure,1,false);
        else if (Vertical || (Horizontal && Focus>Closure))
        {
            const int32 Order[] = {Point,Tools.Fields[1],Tools.Fields[2],Tools.Fields[3],Tools.Fields[4],
                Insert,Remove,Revert,ZoomOut,ZoomIn,Fit,Preview,Undo,Redo,NewTrack,Open,Save,Back,Test,Tilt,PlanView,
                Pins,Grid,RoadTool,PositionTool,KerbTool,PanView,DrawRoad,Select};
            constexpr int32 Total = UE_ARRAY_COUNT(Order);
            int32 Current = 0;
            while (Current<Total-1 && Order[Current]!=Focus) ++Current;
            Focus = Order[(Current+Total+(Vertical ? Vertical : Horizontal))%Total];
            Report(true);
        }
        else if (Horizontal && Focus<=Closure && ((Focus!=Closure && Focus!=AutoKerbs && Focus!=Kerbs) || bPressed))
            Apply(Focus,Horizontal,bFine);
        else if (bEnter) Apply(Focus,Focus == LocalWidth ? 0 : 1,bFine);
        if (!bOpen || bTesting || bPreview) return;
        Tools = FTools(Tool,W,H,Side);
        if (!Boxes[Focus].W) Focus = Point;
        if (bStickPan && !bLost && Dialog==EDialog::None)
            Centre += PanAxis*(ViewWidth*.57*FMath::Min(.1,double(Controller.GetWorld()->GetDeltaSeconds()))/Zoom);
    }
    if (bFit)
    {
        FVector2D Low(0.,0.), High(0.,0.);
        if (D.Points.Num()) Low = High = XY(D.Points[0]);
        for (const auto& K : D.Points)
        {
            Low.X = FMath::Min(Low.X,K.X);
            Low.Y = FMath::Min(Low.Y,K.Y);
            High.X = FMath::Max(High.X,K.X);
            High.Y = FMath::Max(High.Y,K.Y);
        }
        Centre = (Low+High)*.5;
        ViewWidth = D.Points.Num()>1 ? FMath::Max((High.X-Low.X+52.)*W/(Side-214.),
            (High.Y-Low.Y+62.)*W/(Map.H-132.)) : 720.;
        Zoom = 1.;
        bFit = false;
    }
    const double Span = ViewWidth/Zoom;
    const FRotator Rotation(bTilt ? -51. : -90.,-90.,0.);
    const FVector Aim = Origin+FVector(Centre.X+Span*87./W,Centre.Y+Span*12./W,WorkshopHeight(Centre.X,Centre.Y))*100.;
    // The tight flyover lens used to put the plan camera over a kilometre
    // above a short loop. Keep the same ground span with less air in view.
    auto* MapLens = Camera->GetCameraComponent();
    const float Angle = bTilt ? 49.f : 74.f;
    MapLens->SetFieldOfView(Angle);
    Camera->SetActorLocationAndRotation(Aim-Rotation.Vector()*(Span*50./FMath::Tan(FMath::DegreesToRadians(.5*Angle))),Rotation);
    auto& Post = MapLens->PostProcessSettings;
    const float PlanAmount = float(FMath::SmoothStep(85.,420.,Span));
    Post.AutoExposureBias = .15f-.42f*PlanAmount;
    Post.bOverride_ColorContrast = Post.bOverride_ColorSaturation = true;
    Post.ColorContrast = FVector4(1.,1.,1.,1.+.12*PlanAmount);
    Post.ColorSaturation = FVector4(1.,1.,1.,1.+.10*PlanAmount);
    // Keep tree roots and equipment grounded on the plan camera too. Respect
    // the quality preset's ambient occlusion setting and leave other cameras alone.
    Post.bOverride_AmbientOcclusionFadeDistance = true;
    Post.AmbientOcclusionFadeDistance = 150000.f;
    Post.bOverride_AmbientOcclusionRadiusInWS = true;
    Post.AmbientOcclusionRadiusInWS = true;
    Post.bOverride_AmbientOcclusionRadius = true;
    Post.AmbientOcclusionRadius = 100.f+290.f*PlanAmount;

    // A ground-referenced grid in plan view. Never draw the orthogonal
    // overlay on a perspective camera or in the inspector.
    if (bGrid && !bTilt)
    {
        const double Step = std::pow(10.,std::floor(std::log10(Span*106./W)));
        const double Pixels = Step*W/Span;
        const double Pitch = Pixels<21. ? Step*5 : Pixels<45. ? Step*2 : Step;
        FTrackKnot Anchor;
        Anchor.X=std::round(Centre.X/Pitch)*Pitch;
        Anchor.Y=std::round(Centre.Y/Pitch)*Pitch;
        const FVector2D Zero = Mark(Anchor);
        const double Spacing = Pitch*W/Span;
        // The canvas line primitive ignores opacity. Translucent strips keep
        // road markings visible through the grid at every viewport scale.
        const FLinearColor Ink = T.Text.CopyWithNewOpacity(.22f);
        const float Thin = FMath::Max(1.f,1.f/S);
        for (double X=std::fmod(Zero.X,Spacing); X<Side; X+=Spacing)
            if (X>0.) Paint.Flat({float(X),68,Thin,H-106},Ink);
        for (double Y=68.+std::fmod(Zero.Y-68.,Spacing); Y<H-38.; Y+=Spacing)
            if (Y>68.) Paint.Flat({0,float(Y),Side,Thin},Ink);
        Paint.Rect(GridLabel,T.Base);
        Paint.Label(FString::Printf(TEXT("%.1f m grid"),Pitch),71,502,15,T.Text,92,.5f);
    }

    // Use the physical sign locations. Keep labels away from handles and the
    // left rail, and hide them with Pins to leave a clear view of the road.
    if (bValid && bPins && !bTilt && !bDragging && Venue->bGridPlaced)
    {
        TArray<FVector2D,TInlineAllocator<48>> Occupied;
        for (const auto& K : D.Points) Occupied.Add(Mark(K));
        const auto Tag = [&](const FRacePoint& P,int32 Edge,int32 Metres)
        {
            FVector2D Pixel;
            if (!Controller.ProjectWorldLocationToScreen(Origin+FVector(P.X,P.Y,P.Z)*100.,Pixel,true)) return;
            const FVector2D Base=Pixel/double(S);
            if (!Map.Has(Base.X,Base.Y) || Tools.OverMap(Base.X,Base.Y,H)) return;
            const FVector2D Offset(-FMath::Sin(P.YawRad)*Edge,FMath::Cos(P.YawRad)*Edge);
            const FLinearColor Black(.008f,.009f,.018f);
            for (float Gap : {26.f,41.f})
            {
                const FVector2D Anchor=Base+Offset*Gap;
                const float PX=Anchor.X, PY=Anchor.Y;
                if (PX<22 || PX>Side-22 || PY<83 || PY>H-123 || (PX<145 && PY<532)) continue;
                if (Occupied.ContainsByPredicate([&](FVector2D Q) {
                    return FMath::Abs(PX-Q.X)<39 && FMath::Abs(PY-Q.Y)<27;
                })) continue;
                Occupied.Add(Anchor);
                Paint.Line(Base,Anchor,Black,1.3f);
                Pin(Paint,Base,3.3f,Black);
                Pin(Paint,Base,1.8f,FLinearColor::White);
                Paint.Rect({PX-18,PY-11,36,22},Black);
                if (Metres)
                {
                    Paint.Rect({PX-16,PY-9,32,18},FLinearColor::White);
                    Paint.Label(FString::FromInt(Metres),PX,PY,15,Black,30,.5f);
                }
                else Paint.Icon(Test,PX,PY,FLinearColor::White);
                return;
            }
        };
        Tag(Venue->Sample(Venue->StartDistanceM),1,0);
        for (const auto& Board : Venue->BrakeBoards) Tag(Board.Road,Board.Side,Board.Metres);
    }

    // Keep the landscape visible under the same pins in plan and perspective.
    for (int32 I=0; bPins && I<D.Points.Num(); ++I)
    {
        const auto& K = D.Points[I];
        const FVector2D PinXY = Mark(K);
        if (!Map.Has(float(PinXY.X),float(PinXY.Y)) || Tools.OverMap(float(PinXY.X),float(PinXY.Y),H) || DriveBox.Has(float(PinXY.X),float(PinXY.Y))) continue;
        const bool bHere = I==Selected;
        const bool bHot = FVector2D::DistSquared(PinXY,{MX,MY})<256.;
        if (bHere && D.Points.Num()>=2)
        {
            for (const int32 Sign : {-1,1})
            {
                const int32 J = I+Sign, N = D.Points.Num();
                if (!D.bClosed && !D.Points.IsValidIndex(J)) continue;
                const FVector2D Delta = Mark(D.Points[(J+N)%N])-PinXY;
                Paint.Line(PinXY,PinXY+Delta.GetSafeNormal()*FMath::Min(Delta.Size()*.46,68.),T.Text,1.3f);
            }
        }
        const float Size = bHere || bHot ? 16.f : D.Points.Num()>60 ? 4.f : 11.f;
        Pin(Paint,PinXY,Size+2,bHere ? T.OnPrimary : T.Text);
        Pin(Paint,PinXY,Size,bHere ? T.Primary : bHot ? T.Text : T.Surface);
        if (Size>5.f)
            Paint.Label(FString::Printf(TEXT("T%d"),I+1),float(PinXY.X),float(PinXY.Y),bHere ? 17 : 14,
                        bHere ? T.OnPrimary : bHot ? T.Base : T.Text,2*Size-3,.5f);
    }

    // Track, camera and file controls share the header. Keep the centre
    // of the map clear for terrain, the pit straight and distance boards.
    Paint.Flat({0,0,W,68},T.Base);
    Paint.Flat({0,0,W,3},T.Primary);
    Paint.Flat({0,67,W,1},T.Divider);
    Paint.Flat({Side,68,W-Side,H-106},T.Surface);
    Paint.Flat({Side,68,1,H-106},T.Divider);
    Paint.Flat({0,H-38,W,38},T.Base);
    Paint.Flat({0,H-38,W,1},T.Divider);
    for (int32 I=0; I<2; ++I) Paint.Line({23.+10.*I,47.},{37.+10.*I,21.},T.Primary,6);
    Paint.Line({25.,22.},{53.,22.},T.Primary,5);
    Paint.Line({33.,46.},{48.,46.},T.Primary,5);
    Shell.RaceType(TEXT("TRACKLAB"),62*S,34*S,28*S,T.Text,101*S);
    Paint.Flat({173,18,1,32},T.Divider);
    const auto File = Boxes[Open];
    if (Focus==Open || File.Has(MX,MY)) Paint.Rect(File,Focus==Open ? T.Active : T.Hover);
    Paint.Icon(Open,File.X+20,File.Mid(),Focus==Open ? T.Highlight : T.Muted);
    Paint.Label(D.Name,File.X+40,24,19,T.Text,File.W-52);
    Paint.Label(FString::Printf(TEXT("Open    /    %.2f km%s"),Venue->LengthM()*.001,
        Document.Dirty() ? TEXT("    /    Edited") : TEXT("")),File.X+40,45,15,Document.Dirty() ? T.Highlight : T.Muted,File.W-52);
    Paint.Rect({W*.5f-173,11,346,46},T.Well);
    Paint.Flat({W-209,18,1,32},T.Divider);
    Paint.Rect({18,88,106,390},T.Base.CopyWithNewOpacity(.97f));
    Paint.Flat({30,370,82,1},T.Divider);
    Paint.Rect({18,H-105,238,52},T.Base.CopyWithNewOpacity(.97f));
    Paint.Flat({176,H-94,1,30},T.Divider);
    Paint.Label(FString::Printf(TEXT("%.0f%%"),100.*Zoom),99,H-79,16,T.Text,61,.5f);
    const double Nominal = Span*110./W;
    const double Unit = std::pow(10.,std::floor(std::log10(Nominal)));
    const double Metres = Unit*(Nominal>=Unit*5 ? 5 : Nominal>=Unit*2 ? 2 : 1);
    const float Distance = float(W*Metres/Span);
    Paint.Rect({269,H-102,132,46},T.Base.CopyWithNewOpacity(.76f));
    Paint.Label(FString::Printf(TEXT("%.0f m"),Metres),335,H-88,15,T.Text,108,.5f);
    Paint.Flat({335-Distance*.5f,H-69,Distance,2},T.Text);
    for (float Sign : {-1.f,1.f}) Paint.Flat({334+Sign*Distance*.5f,H-74,2,7},T.Text);

    const TCHAR* Heading = Tool==RoadTool ? TEXT("Road settings") : Tool==KerbTool ? TEXT("Kerb tools") :
        Tool==PositionTool ? TEXT("Exact position") : Tool==DrawRoad ? TEXT("Draw road") : TEXT("Corner tools");
    Paint.Label(Heading,Side+18,100,23,T.Text,174);
    Paint.Label(bFine ? TEXT("Fine") : FString::Printf(TEXT("%d points"),D.Points.Num()),W-19,100,15,T.Muted,78,1.f);
    Paint.Flat({Side+18,120,254,1},T.Divider);
    for (int32 I : Tools.Fields)
    {
        const FBox2 R = Boxes[I];
        const bool bHere = Focus==I, bHot = R.Has(MX,MY);
        if (I!=Point)
        {
            Shell.Type(Rows[I],(R.X+1)*S,(R.Y-14)*S,16*S,bHere ? T.Highlight : T.Text,178*S,0.f,true);
            if (I==LocalWidth && D.Points.IsValidIndex(Selected))
                Paint.Label(D.Points[Selected].Width>0. ? TEXT("Custom") : TEXT("Auto"),R.X+R.W-2,R.Y-14,15,T.Muted,63,1.f);
        }
        const FBox2 Well{R.X+45,R.Y,R.W-90,R.H};
        Paint.Rect(Well,bHere ? T.Active : bHot ? T.Hover : T.Base);
        const FString Item = I==Point && D.Points.Num()>0 ? FString::Printf(TEXT("Corner   %02d / %02d"),Selected+1,D.Points.Num()) :
            I==LocalWidth && D.Points.IsValidIndex(Selected) && D.Points[Selected].Width==0. ?
                FString::Printf(TEXT("%.2f m"),D.Width) : Value(D,Selected,I);
        Paint.Label(Item,R.Centre(),R.Mid(),17,T.Text,Well.W-10,.5f);
        if (bHere) Paint.Flat({Well.X+9,R.Y+R.H-4,Well.W-18,2},T.Highlight);
        for (int32 K=0; K<2; ++K)
        {
            const FBox2 Hit{K ? R.X+R.W-44 : R.X,R.Y,44,R.H};
            if (Hit.Has(MX,MY)) Paint.Rect(Hit,T.Hover);
            Paint.Icon(K ? ZoomIn : ZoomOut,Hit.Centre(),R.Mid(),Hit.Has(MX,MY) ? T.Highlight : T.Text);
        }
    }

    const TCHAR* const Actions[] = {TEXT("Add point"),TEXT("Remove"),TEXT("Revert edits"),TEXT("Undo"),TEXT("Redo"),
        TEXT("New"),TEXT("Open"),TEXT("Save copy"),bPad ? TEXT("B   Back") : TEXT("Esc   Back"),
        TEXT("Move"),TEXT("Draw"),TEXT("Pan"),TEXT("Kerbs"),TEXT("Position"),TEXT("Road"),TEXT("Grid"),TEXT("Pins"),
        TEXT("Design"),TEXT("3D view"),TEXT("Drive"),TEXT("Preview lap"),TEXT("Fit"),TEXT(""),TEXT("")};
    static_assert(UE_ARRAY_COUNT(Actions)==Count-Insert);
    for (int32 I=Insert; I<Count; ++I)
    {
        if (I==Open) continue;
        const bool bEnabled = I==Undo ? Document.CanUndo() : I==Redo ? Document.CanRedo() :
            I==Revert ? Document.Dirty() : I==Test || I==Preview ? bValid : I!=Remove || !D.Points.IsEmpty();
        const bool bChosen = I==Tool || I==(bTilt ? Tilt : PlanView) || (I==Grid && bGrid && !bTilt) || (I==Pins && bPins);
        Paint.ToolButton(I,Boxes[I],Actions[I-Insert],Focus==I,bChosen,bEnabled);
    }
    Paint.Rect(DriveBox,bValid ? T.Primary : T.Base);
    Paint.Icon(Test,DriveBox.X+20,DriveBox.Mid(),bValid ? T.OnPrimary : T.Muted);
    Shell.Type(bPad ? TEXT("Test    Menu") : TEXT("Test drive    F5"),(DriveBox.X+38)*S,DriveBox.Mid()*S,16*S,
               bValid ? T.OnPrimary : T.Muted,(DriveBox.W-46)*S,0.f,true);
    if (Focus==Test || DriveBox.Has(MX,MY)) Paint.Flat({DriveBox.X+10,DriveBox.Y+DriveBox.H-5,DriveBox.W-20,2},bValid ? T.OnPrimary : T.Text);

    Paint.Flat({Side+18,583,254,1},T.Divider);
    Paint.Label(TEXT("Elevation"),Side+18,609,17,T.Text,113);
    double Low = 1.e8, High = -1.e8;
    for (const auto& P : Venue->Path) { Low = FMath::Min(Low,P.Z); High = FMath::Max(High,P.Z); }
    if (Venue->Path.Num()>1)
    {
        Paint.Label(FString::Printf(TEXT("%.1f m range"),High-Low),W-18,609,16,T.Muted,136,1.f);
        FVector2D Last(0.,0.);
        const int32 Steps = FMath::Min(220,Venue->Path.Num()-1);
        Paint.Rect({Side+18,632,254,62},T.Base);
        for (int32 J=0; J<=Steps; ++J)
        {
            const double Z = Venue->Path[J*(Venue->Path.Num()-1)/Steps].Z;
            const FVector2D End(Side+26.+238.*J/Steps,686.-46.*(Z-Low)/FMath::Max(1.,High-Low));
            if (J) Paint.Line(Last,End,T.Primary,2.f);
            Last = End;
        }
    }
    Paint.Label(bValid ? D.bClosed ? TEXT("Closed loop") : TEXT("Open road") : TEXT("Check length and tight turns"),
                Side+18,H-70,16,bValid ? T.Text : T.Highlight,254);
    const TCHAR* Help = bDragging ? TEXT("Release to move    /    Esc to cancel") :
        !bPins && !bPad ? TEXT("Press I to show corner pins.") :
        Tool==KerbTool && !bPad ? TEXT("Click a corner to cycle its kerbs. Shift reverses.") :
        Focus==Kerbs ? TEXT("Kerb side follows the driving direction.") :
        Focus==AutoKerbs ? TEXT("Only corners set to auto follow this switch.") :
        Focus==LocalWidth ? (bPad ? TEXT("A   Use the road width") : TEXT("Click the value to use the road width.")) :
        bPad ? TEXT("Stick   Choose     A   Select     LT   Fine steps") :
        Tool==PanView ? TEXT("Drag the map to pan. H returns to Move.") :
        Tool==DrawRoad && !D.bClosed ? D.Points.Num()<3 ? TEXT("Click to place a point. Add at least three.") :
            TEXT("Click the first point to finish the loop.") :
        Tool==DrawRoad ? TEXT("Click beside a straight to add a bend.") :
        Focus==Radius ? TEXT("A larger radius makes a gentler turn.") :
        Focus==Banking ? TEXT("Tilt the road through this turn.") :
        TEXT("Drag    Move corner      Double-click    Add point");
    Paint.Label(Message.IsEmpty() || bDragging ? Help : Message,20,H-19,16,bError ? T.Highlight : T.Text,W-763);
    Paint.Label(bPad ? TEXT("D-pad    Adjust      LB / RB    Point      Y / X    Add / remove      Right stick    Pan") :
        TEXT("Right-drag    Pan      Scroll    Zoom      Q / E    Corner      Tab    Tools      V    View"),
        W-166,H-19,15,T.Muted,575,1.f);

    if (Dialog == EDialog::None) return;
    Paint.Rect({0,0,W,H},FLinearColor(.001f,.003f,.006f,.86f));
    const float X = W*.5f-254, Y = H*.5f-(Dialog==EDialog::Files ? 208.f : 102.f);
    const bool bLibrary = Dialog == EDialog::Files;
    Paint.Rect({X,Y,508,bLibrary ? 416.f : 204.f},T.Base);
    Paint.Rect({X,Y,508,3},T.Primary);
    if (Dialog == EDialog::Loading)
    {
        Paint.Label(TEXT("Opening circuit"),X+24,Y+35,24,T.Text,460);
        Paint.Label(FPaths::GetBaseFilename(Files[FileIndex]),X+24,Y+78,17,T.Muted,460);
        Paint.Rect({X+24,Y+104,460,4},T.Divider);
        Paint.Rect({X+24+188.f*(1.f-float(std::cos(Now*6.))),Y+104,84,4},T.Primary);
        const FBox2 Cancel{X+314,Y+133,170,46};
        Paint.Button(Cancel,bPad ? TEXT("B   Cancel") : TEXT("Esc   Cancel"),true);
        if (bBack || bEnter || (bClick && Cancel.Has(MX,MY))) Load.Cancel();
        const auto Result = Load.Poll(ActiveProfile(),Document,Message);
        if (Result == FTrackLoad::EResult::Waiting) return;
        Dialog = EDialog::None;
        if (Result == FTrackLoad::EResult::Cancelled) Report(true,TEXT("Opening cancelled"));
        else if (Result == FTrackLoad::EResult::Failed) bError = true;
        else
        {
            Report(true,TEXT("Opened ")+Files[FileIndex]);
            ResetView();
        }
        return;
    }
    Paint.Label(bLibrary ? TEXT("Open a saved circuit") : TEXT("Discard unsaved changes?"),X+24,Y+35,24,T.Text,460);
    if (bModal && bBack)
    {
        Dialog = Dialog == EDialog::Open ? EDialog::Files : EDialog::None;
        return;
    }
    if (bLibrary)
    {
        const FBox2 Prev{X+24,Y+354,112,40}, Next{X+144,Y+354,112,40}, Cancel{X+372,Y+354,112,40};
        if (bModal)
        {
            const bool bPreviousPage = (bClick && Prev.Has(MX,MY)) || Press(EKeys::PageUp) || Press(EKeys::Gamepad_LeftShoulder);
            const bool bNextPage = (bClick && Next.Has(MX,MY)) || Press(EKeys::PageDown) || Press(EKeys::Gamepad_RightShoulder);
            const int32 Page = bPreviousPage ? -1 : bNextPage ? 1 : Horizontal;
            FileIndex = FMath::Clamp(FileIndex+Vertical+Wheel+Page*PageSize,0,Files.Num()-1);
        }
        const int32 Start = FileIndex/PageSize*PageSize;
        bool bPick = bModal && bEnter;
        for (int32 I=Start; I<FMath::Min(Files.Num(),Start+PageSize); ++I)
        {
            const FBox2 R{X+24,Y+62+(I-Start)*46.f,460,42};
            if (bModal && bClick && R.Has(MX,MY)) { FileIndex = I; bPick = true; }
            Paint.Button(R,FPaths::GetBaseFilename(Files[I]),I==FileIndex);
        }
        Paint.Button(Prev,bPad ? TEXT("LB  Previous") : TEXT("Previous"),false,false,Start>0);
        Paint.Button(Next,bPad ? TEXT("RB  Next") : TEXT("Next"),false,false,Start+PageSize<Files.Num());
        Paint.Button(Cancel,bPad ? TEXT("B  Cancel") : TEXT("Cancel"),false);
        Paint.Label(FString::Printf(TEXT("%d / %d"),FileIndex+1,Files.Num()),X+314,Y+374,15,T.Muted,98,.5f);
        if (bModal && bClick && Cancel.Has(MX,MY)) Dialog = EDialog::None;
        if (bPick)
        {
            Dialog = EDialog::Open;
            bAccept = false;
            if (!Document.Dirty()) Confirm();
        }
    }
    else
    {
        Paint.Label(TEXT("Saved copies stay unchanged."),X+24,Y+83,18,T.Muted,460);
        const FBox2 Keep{X+24,Y+133,217,46}, Discard{X+254,Y+133,230,46};
        if (bModal && (Vertical || Horizontal)) bAccept = !bAccept;
        Paint.Button(Keep,TEXT("Keep editing"),!bAccept);
        Paint.Button(Discard,TEXT("Discard changes"),bAccept);
        if (bModal && (bEnter || (bClick && (Keep.Has(MX,MY) || Discard.Has(MX,MY)))))
        {
            if (bEnter ? bAccept : Discard.Has(MX,MY)) Confirm();
            else Dialog = EDialog::None;
        }
    }
}
}
