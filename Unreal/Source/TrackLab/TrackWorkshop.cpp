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
    Insert, Remove, Revert, Undo, Redo, NewTrack, Open, Save, Back, Select, DrawRoad, PlanView, Tilt, Fit, ZoomOut, ZoomIn, More, Test, Count
};
constexpr int32 PageSize = 6;
const TCHAR* const Rows[] = {TEXT("Corner"),TEXT("East"),TEXT("South"),TEXT("Bend radius"),TEXT("Raise road"),
                              TEXT("Bank angle"),TEXT("Width here"),TEXT("Road width"),TEXT("Kerb side"),
                              TEXT("Auto kerbs"),TEXT("Loop")};

struct FBox2
{
    float X, Y, W, H;
    bool Has(float PX, float PY) const { return PX >= X && PY >= Y && PX < X+W && PY < Y+H; }
    float Mid() const { return Y+.5f*H; }
};

struct FPaint
{
    ATrackLabHUD& Hud;
    float S, MX, MY;
    const FTheme& T;

    void Rect(FBox2 R, FLinearColor C) const { Hud.RoundPanel(S*R.X,S*R.Y,S*R.W,S*R.H,R.H>14 && R.W>12 ? 8*S : 0,C); }
    void Line(FVector2D A, FVector2D B, FLinearColor C, float Thickness = 1.f) const
    {
        Hud.DrawLine(float(A.X)*S,float(A.Y)*S,float(B.X)*S,float(B.Y)*S,C,FMath::Max(1.f,Thickness*S));
    }
    void Label(const FString& Text, float X, float Y, float Size, FLinearColor C,
               float Limit, float Anchor = 0.f) const
    {
        Hud.Type(Text,X*S,Y*S,Size*S,C,S*Limit,Anchor,Size>=19);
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
    bPan = bTesting = false;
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
    bDraw = Document.Get().Points.IsEmpty();
    Selected = Focus = 0;
}

void FTrackWorkshop::Apply(int32 Action, int32 Direction, bool bFine)
{
    using namespace Workshop;
    const FTrackDesign& D = Document.Get();
    const int32 N = D.Points.Num();
    if (Action == More) { bMore = !bMore; return; }
    if (Action == Test) { TestDrive(true); return; }
    if (Action == Select || Action == DrawRoad) { bDraw = Action == DrawRoad; Report(true); return; }
    if (Action == Tilt || Action == PlanView) { bTilt = Action == Tilt; return; }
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
        if (bChanged) bDraw = !D.bClosed;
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
        if (bAdded) Selected = I;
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
        case Point: Selected = (Selected+N+Direction)%N; Report(true); return;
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
        Camera->GetCameraComponent()->SetFieldOfView(39.f);
        Controller.SetViewTarget(Camera.Get());
        bTilt = FParse::Param(FCommandLine::Get(),TEXT("TrackLabTerrainView"));
        bCursor = Controller.bShowMouseCursor;
        Controller.bShowMouseCursor = true;
        Controller.SetInputMode(FInputModeGameAndUI().SetHideCursorDuringCapture(false)
                                .SetLockMouseToViewportBehavior(EMouseLockMode::DoNotLock));
    }
    const float S = FMath::Min(Width/1160.f,Height/720.f);
    const float W = Width/S, H = Height/S, Side = W-260.f;
    auto& Shell = *CastChecked<ATrackLabHUD>(&HUD);
    const bool bPad = Shell.UsingPad();
    float MX = -1.f, MY = -1.f;
    const bool bMouse = !bPad && Controller.GetMousePosition(MX,MY);
    MX = bMouse ? MX/S : -1.f;
    MY = bMouse ? MY/S : -1.f;
    const bool bLost = Run.bPadLost;
    Run.bPadLost = false;
    const auto& T = Theme(Shell.ThemeIndex);
    const FPaint Paint{Shell,S,MX,MY,T};
    const FBox2 Map{0,62,Side,H-113};
    const FTrackDesign& D = Document.Get();
    const double At = FPlatformTime::Seconds();
    if (!bDragging || At>=NextRebuild)
    {
        bPlayable = Venue->Build(D);
        NextRebuild = At+.067;
    }
    const bool bValid = bPlayable;
    FBox2 Boxes[Count]{};
    const int32 Fields[] = {Point,Radius,Elevation,Banking,LocalWidth,Kerbs,RoadWidth,AutoKerbs,Closure,East,South};
    const int32 Visible = bMore ? UE_ARRAY_COUNT(Fields) : UE_ARRAY_COUNT(Fields)-2;
    for (int32 I=0; I<Visible; ++I) Boxes[Fields[I]] = {Side+12,125.f+I*36,236,33};
    const float Foot = 128.f+Visible*36;
    Boxes[More] = {Side+12,Foot,236,34};
    Boxes[Insert] = {Side+12,Foot+41,116,39};
    Boxes[Remove] = {Side+134,Foot+41,114,39};
    Boxes[Revert] = {Side+12,Foot+86,236,37};
    Boxes[Back] = {W-83,11,71,40};
    Boxes[Save] = {W-195,11,103,40};
    Boxes[Open] = {W-281,11,78,40};
    Boxes[NewTrack] = {W-365,11,77,40};
    Boxes[Redo] = {W-457,11,72,40};
    Boxes[Undo] = {W-535,11,72,40};
    Boxes[PlanView] = {302,11,90,40};
    Boxes[Tilt] = {396,11,100,40};
    Boxes[Select] = {18,82,92,42};
    Boxes[DrawRoad] = {18,128,92,42};
    Boxes[ZoomOut] = {18,H-111,46,41};
    Boxes[ZoomIn] = {130,H-111,46,41};
    Boxes[Fit] = {181,H-111,69,41};
    Boxes[Test] = {Side-180,H-115,164,45};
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
    const bool bOverTools = Boxes[Select].Has(MX,MY) || Boxes[DrawRoad].Has(MX,MY) ||
        (MY>=H-116 && (MX<251 || MX>=Side-181));
    const bool bOnMap = bMouse && Map.Has(MX,MY) && !bOverTools;
    if (bPan)
    {
        if (!Down(EKeys::RightMouseButton) || !bMouse) bPan = false;
        else Centre += PanAnchor-Ground(0.);
    }
    else if (!bModal && !bDragging && bOnMap && Press(EKeys::RightMouseButton))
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
        if (bClick && bOnMap)
        {
            double Best = 18.*18.;
            for (int32 I=0; I<D.Points.Num(); ++I)
            {
                const double Delta = FVector2D::DistSquared(Mark(D.Points[I]),{MX,MY});
                if (Delta < Best) { Best = Delta; Selected = I; bDragging = true; }
            }
            if (bDragging && bDraw && Selected == 0 && !D.bClosed && D.Points.Num()>=3)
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
                else if (bClick && MX >= R.X+R.W-40) Apply(I,1,bFine);
                else if (bClick && MX >= R.X+R.W-82) Apply(I,-1,bFine);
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
        else if (Press(EKeys::P)) Apply(bDraw ? Select : DrawRoad,1,false);
        else if (bEnter && bDraw && !D.bClosed && Focus == Point) Apply(Closure,1,false);
        else if (Vertical || (Horizontal && Focus>Closure))
        {
            const int32 Order[] = {Point,Radius,Elevation,Banking,LocalWidth,Kerbs,RoadWidth,AutoKerbs,Closure,East,South,
                More,Insert,Remove,Revert,Select,DrawRoad,PlanView,Tilt,ZoomOut,ZoomIn,Fit,Test,Undo,Redo,NewTrack,Open,Save,Back};
            static_assert(UE_ARRAY_COUNT(Order)==Count);
            int32 Current = 0;
            while (Current<Count-1 && Order[Current]!=Focus) ++Current;
            do Current = (Current+Count+(Vertical ? Vertical : Horizontal))%Count;
            while (!Boxes[Order[Current]].W);
            Focus = Order[Current];
            Report(true);
        }
        else if (Horizontal && Focus<=Closure && ((Focus!=Closure && Focus!=AutoKerbs && Focus!=Kerbs) || bPressed))
            Apply(Focus,Horizontal,bFine);
        else if (bEnter) Apply(Focus,Focus == LocalWidth ? 0 : 1,bFine);
        if (!bOpen || bTesting) return;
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
        ViewWidth = D.Points.Num()>1 ? FMath::Max((High.X-Low.X+52.)*W/(Side-178.),
            (High.Y-Low.Y+62.)*W/(Map.H-132.)) : 720.;
        Zoom = 1.;
        bFit = false;
    }
    const double Span = ViewWidth/Zoom;
    const FRotator Rotation(bTilt ? -51. : -90.,-90.,0.);
    const FVector Aim = Origin+FVector(Centre.X+Span*80./W,Centre.Y+Span*24./W,WorkshopHeight(Centre.X,Centre.Y))*100.;
    Camera->SetActorLocationAndRotation(Aim-Rotation.Vector()*(Span*50./FMath::Tan(FMath::DegreesToRadians(19.5))),Rotation);

    // Keep the landscape visible under the same pins in plan and perspective.
    for (int32 I=0; I<D.Points.Num(); ++I)
    {
        const auto& K = D.Points[I];
        const FVector2D PinXY = Mark(K);
        if (!Map.Has(float(PinXY.X),float(PinXY.Y))) continue;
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
        Pin(Paint,PinXY,Size+2,T.Base);
        Pin(Paint,PinXY,Size,bHere ? T.Primary : bHot ? T.Text : T.Surface);
        if (Size>5.f)
            Paint.Label(FString::FromInt(I+1),float(PinXY.X),float(PinXY.Y),bHere ? 17 : 14,
                        bHere ? T.OnPrimary : bHot ? T.Base : T.Text,2*Size-3,.5f);
    }

    Paint.Rect({0,0,W,62},T.Base);
    Paint.Rect({0,0,W,3},T.Primary);
    for (int32 I=0; I<3; ++I) Paint.Line({21.+9.*I,44.},{35.+9.*I,18.},I==2 ? T.Text : T.Primary,6);
    Paint.Label(D.Name,68,24,21,T.Text,222);
    Paint.Label(FString::Printf(TEXT("%.2f km    /    %d corners%s"),Venue->LengthM()*.001,D.Points.Num(),
        Document.Dirty() ? TEXT("    /    Edited") : TEXT("")),68,45,14,Document.Dirty() ? T.Highlight : T.Muted,222);
    Paint.Rect({Side,62,W-Side,H-113},T.Base);
    Paint.Label(TEXT("Shape the road"),Side+15,89,23,T.Text,228);
    Paint.Label(bFine ? TEXT("Fine adjustments") : TEXT("Select a bend to tune it"),Side+15,111,15,T.Muted,228);
    for (int32 J=0; J<Visible; ++J)
    {
        const int32 I = Fields[J];
        const FBox2 R = Boxes[I];
        const bool bHere = Focus == I;
        Paint.Rect(R,bHere ? T.Active : R.Has(MX,MY) ? T.Divider : T.Surface);
        if (bHere) Paint.Rect({R.X,R.Y,3,R.H},T.Primary);
        Paint.Label(Rows[I],R.X+9,R.Mid(),16,bHere ? T.Text : T.Muted,85);
        Paint.Label(Value(D,Selected,I),R.X+150,R.Mid(),16,T.Text,68,1.f);
        for (int32 K=0; K<2; ++K)
        {
            const FBox2 Hit{R.X+154+42.f*K,R.Y,40,R.H};
            Paint.Rect(Hit,Hit.Has(MX,MY) ? T.Primary : bHere ? T.Divider : T.Hover);
            Paint.Label(K ? TEXT("+") : TEXT("-"),Hit.X+20,R.Mid(),21,Hit.Has(MX,MY) ? T.OnPrimary : T.Text,25,.5f);
        }
    }
    if (!bMore)
    {
        Paint.Label(TEXT("ELEVATION"),Side+14,H-118,14,T.Muted,115);
        double Low = 1.e8, High = -1.e8;
        for (const auto& P : Venue->Path) { Low = FMath::Min(Low,P.Z); High = FMath::Max(High,P.Z); }
        if (Venue->Path.Num()>1)
        {
            Paint.Label(FString::Printf(TEXT("%.1f m rise"),High-Low),W-15,H-118,15,T.Text,114,1.f);
            FVector2D Last(0.,0.);
            const int32 Steps = FMath::Min(220,Venue->Path.Num()-1);
            for (int32 J=0; J<=Steps; ++J)
            {
                const double Z = Venue->Path[J*(Venue->Path.Num()-1)/Steps].Z;
                const FVector2D End(Side+15.+230.*J/Steps,H-67.-34.*(Z-Low)/FMath::Max(1.,High-Low));
                if (J) Paint.Line(Last,End,T.Primary,2.f);
                Last = End;
            }
        }
    }
    Paint.Rect({64,H-111,66,41},T.Base);
    Paint.Label(FString::Printf(TEXT("%.0f%%"),100.*Zoom),97,H-90,16,T.Text,60,.5f);
    const TCHAR* const Actions[] = {TEXT("+ Corner"),TEXT("Remove"),TEXT("Revert edits"),TEXT("Undo"),TEXT("Redo"),
        TEXT("New"),TEXT("Open"),TEXT("Save copy"),TEXT("Back"),TEXT("Move"),TEXT("Draw"),TEXT("Design"),TEXT("3D view"),
        TEXT("Fit"),TEXT("-"),TEXT("+"),bMore ? TEXT("Hide coordinates") : TEXT("Exact position"),
        bPad ? TEXT("Test drive    Menu") : TEXT("Test drive    F5")};
    static_assert(UE_ARRAY_COUNT(Actions)==Count-Insert);
    for (int32 I=Insert; I<Count; ++I)
    {
        const bool bEnabled = I==Undo ? Document.CanUndo() : I==Redo ? Document.CanRedo() :
            I==Revert ? Document.Dirty() : I==Test ? bValid : true;
        const bool bChosen = I==Save || (I==Test && bValid) || (I==(bDraw ? DrawRoad : Select)) ||
            (I==(bTilt ? Tilt : PlanView));
        Paint.Button(Boxes[I],Actions[I-Insert],Focus==I,bChosen,bEnabled);
    }
    Paint.Rect({0,H-51,W,51},T.Base);
    const TCHAR* Help = bDragging ? TEXT("Release to move    /    Esc to cancel") :
        Focus == Kerbs ? TEXT("Choose a side for this corner, facing the driving direction.") :
        Focus == AutoKerbs ? TEXT("Only corners set to auto follow this switch.") :
        bPad ? (Focus == LocalWidth ? TEXT("Press A to use the width of the whole road.") :
            TEXT("Stick   Choose     A   Select     LT   Fine steps")) :
        bDraw && !D.bClosed ? D.Points.Num()<3 ? TEXT("Click on the grass to place a corner. Add at least three.") :
            TEXT("Keep drawing or select the first point to finish your loop.") :
        bDraw ? TEXT("Click beside a straight to add a bend.") :
        Focus == Radius ? TEXT("A larger radius makes a gentler turn.") :
        Focus == Banking ? TEXT("Tilt the road through this turn.") :
        Focus == LocalWidth ? TEXT("Click the value to use the width of the whole road.") :
        TEXT("Drag a corner to move it. Double-click to add a bend.");
    Paint.Label(Message.IsEmpty() || bDragging ? Help : Message,19,H-26,17,bError ? T.Highlight : T.Text,W-565);
    Paint.Label(bPad ? TEXT("D-pad    Adjust      LB / RB    Corner      Y    Add      X    Remove      B    Back") :
        TEXT("Right-drag    Pan      Scroll    Zoom      Q / E    Corner      Tab    Tools      Esc    Back"),
        W-18,H-26,15,T.Muted,516,1.f);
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
