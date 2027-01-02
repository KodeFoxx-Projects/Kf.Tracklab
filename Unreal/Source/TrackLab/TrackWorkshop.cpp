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
#include "Engine/Texture2D.h"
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
    Point, East, South, Radius, Elevation, Banking, LocalWidth, RoadWidth, Kerbs, AutoKerbs, TimingLine, Closure,
    Insert, Remove, Revert, Undo, Redo, NewTrack, Open, Save, Back,
    Select, DrawRoad, PanView, KerbTool, PositionTool, RoadTool, Grid, Pins,
    PlanView, Tilt, Test, Preview, Fit, ZoomOut, ZoomIn, FinishTool, PitTool, BarrierTool, PaintTool, Count
};
constexpr int32 PageSize = 6;
constexpr const TCHAR* FinishLabels[]={TEXT("Auto"),TEXT("Asphalt"),TEXT("Fresh"),TEXT("Worn"),TEXT("Patched"),TEXT("Concrete")};
const TCHAR* const Rows[] = {TEXT("Corner"),TEXT("East"),TEXT("South"),TEXT("Bend radius"),TEXT("Elevation"),
                              TEXT("Banking"),TEXT("Width at corner"),TEXT("Road width"),TEXT("Kerb side"),
                              TEXT("Auto kerbs"),TEXT("Timing line"),TEXT("Loop")};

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
    TArray<int32,TInlineAllocator<6>> Fields = {Point,Radius,Elevation,Banking,LocalWidth};
    static constexpr int32 Rail[] = {Select,DrawRoad,PanView,KerbTool,PositionTool,RoadTool,Grid,Pins};

    FTools(int32 Tool,float W,float H,float Side)
    {
        if (Tool==PositionTool) Fields = {Point,East,South,Elevation,Radius};
        if (Tool==KerbTool) Fields = {Point,Kerbs,AutoKerbs,LocalWidth,RoadWidth};
        if (Tool==RoadTool) Fields = {Point,RoadWidth,LocalWidth,TimingLine,Banking,Closure};
        Boxes[Point] = {Side+18,131,254,42};
        for (int32 I=1; I<Fields.Num(); ++I)
            Boxes[Fields[I]] = Tool==RoadTool ? FBox2{Side+18,200.f+(I-1)*57,254,32} :
                                               FBox2{Side+18,206.f+(I-1)*71,254,40};
        Boxes[Insert] = {Side+18,477,123,40};
        Boxes[Remove] = {Side+149,477,123,40};
        Boxes[Revert] = {Side+18,525,123,38};
        Boxes[FinishTool] = {Side+149,525,123,38};
        Boxes[Back] = {W-145,H-34,126,30};
        if (Tool==RoadTool)
        {
            Boxes[PitTool] = {Side+18,H-92,123,40};
            Boxes[BarrierTool] = {Side+149,H-92,123,40};
        }
        if (Tool==KerbTool) Boxes[PaintTool]={Side+18,H-92,254,40};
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
        const bool bTextOnly = Id==Revert || Id==FinishTool || Id==PitTool || Id==BarrierTool || Id==PaintTool;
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
void InheritRoad(const AWorkshopTerrain& Venue, const FTrackDesign& D, FTrackKnot& P)
{
    if (Venue.Path.Num()<2) return;
    const auto Road = Venue.Sample(Venue.Project(P.X,P.Y).DistanceM);
    const double Rise = Road.Z-D.TerrainBase(Road.X,Road.Y);
    // Linear interpolation of a sampled hill can differ by a millimetre.
    P.Elevation = std::abs(Rise)<.002 ? 0. : FMath::Clamp(Rise,-10000.,10000.);
    P.Banking = FMath::Clamp(FMath::RadiansToDegrees(Road.BankRad),-31.,31.);
    P.Width = FMath::IsNearlyEqual(2.*Road.HalfWidth,D.Width) ? 0. : FMath::Clamp(2.*Road.HalfWidth,1.,100.);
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
    if (bStart && Vehicle->Audio) Vehicle->Audio->MenuCue(EMenuCue::Confirm);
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
    SurfaceImage.Reset();
    PitAlternate.Reset();
    Draft = {};
    Starts.Reset();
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
    if (Vehicle.IsValid() && Vehicle->Audio) Vehicle->Audio->MenuCue(EMenuCue::Confirm);
    ResetView();
}

void FTrackWorkshop::OpenStock(const TCHAR* RouteId)
{
    if (bOpen || Active.IsValid() || Dialog!=EDialog::None) return;
    bOpen = true;
    if (!Document.OpenStock(RouteId)) { Report(false); return; }
    ResetView();
    Report(true, TEXT("Road copy. Save keeps the original scenery data."));
}

void FTrackWorkshop::ResetView()
{
    bFit = true;
    Tool = Document.Get().Points.IsEmpty() ? Workshop::DrawRoad : Workshop::Select;
    bPins = true;
    Selected = Focus = 0;
}

void FTrackWorkshop::UpdatePitPreview()
{
    const TCHAR* Problem=Venue->PreviewPit(Draft,PitPreview,PitAlternate.Get());
    PitIssue=Problem ? Problem : TEXT("");
}

void FTrackWorkshop::Apply(int32 Action, int32 Direction, bool bFine)
{
    using namespace Workshop;
    const FTrackDesign& D = Document.Get();
    const int32 N = D.Points.Num();
    const auto Cue=[&](EMenuCue Signal) { if (Vehicle.IsValid() && Vehicle->Audio) Vehicle->Audio->MenuCue(Signal); };
    if (Action == Test) { TestDrive(true); return; }
    const auto Edited = [&](bool bOK, const FString& Advice = FString())
    {
        Report(bOK,Advice);
        if (bOK) Cue(Action==Undo ? EMenuCue::Back : EMenuCue::Click);
    };
    const bool bEdit = (Action>=East && Action<=Remove) || Action==Undo || Action==Redo;
    if (!bEdit && Action!=Preview && Action!=Save && Action!=NewTrack && Action!=Revert)
        Cue(Action==Back ? EMenuCue::Back : EMenuCue::Click);
    if (Action==PaintTool)
    {
        Draft.KerbPaint=D.KerbPaint;
        SurfaceRow=0;
        SurfaceAction=2;
        Dialog=EDialog::KerbPaint;
        return;
    }
    if (Action == PitTool)
    {
        if (!D.bClosed || !Venue.IsValid() || Venue->LengthM()<=0. ||
            (!D.Pit.IsSet() && Venue->LengthM()<72.) || Venue->Path.Num()<3)
        {
            Report(true,TEXT("Close the road and choose a longer lap to place pits."));
            return;
        }
        Draft=D;
        if (!D.Pit.IsSet() && Venue->Pit.Length>0.) Draft.PitSide=Venue->Pit.Side;
        PitPoint=Selected;
        PitEnd=PitRow=0;
        PitAction=3;
        PitAlternate=Venue->AlternatePit();
        UpdatePitPreview();
        Dialog=EDialog::Pits;
        return;
    }
    if (Action == FinishTool || Action==BarrierTool)
    {
        if (!Venue.IsValid() || Venue->Sections.Num()<2)
        {
            Report(true,TEXT("Place two points to edit a road section."));
            return;
        }
        Draft = D;
        Starts.Reset();
        Section = SurfaceRow = 0;
        SurfaceAction = 3;
        const auto& Spans = Venue->Sections;
        for (int32 I=0; I<Spans.Num()-1; ++I)
            if (!I || Spans[I]!=Spans[I-1])
            {
                if (Spans[I]==Selected) Section=Starts.Num();
                Starts.Add(I);
            }
        Starts.Add(Spans.Num()-1);
        SurfaceImage.Reset();
        Dialog = Action==BarrierTool ? EDialog::Barriers : EDialog::Paving;
        return;
    }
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
        Cue(EMenuCue::Confirm);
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
        Edited(Action == Undo ? Document.Undo() : Document.Redo());
        return;
    }
    if (Action == Save)
    {
        if (D.Pit.IsSet() && (!Venue.IsValid() || !Venue->Build(D) || !Venue->Pit.Length))
        {
            Report(true,TEXT("Fix the pit lane or reset both ends before saving."));
            return;
        }
        if (D.StartDistance.IsSet() && (!Venue.IsValid() || !Venue->Build(D) || !Venue->bGridPlaced))
        {
            Report(true,TEXT("Reset the timing line or choose a valid station before saving."));
            return;
        }
        FString Dir;
        if (!TrackDirectory(Dir)) return;
        const FString File = FString::Printf(TEXT("Circuit-%s-%s.tracklab"),
            *FDateTime::Now().ToString(TEXT("%Y%m%d-%H%M%S-%s")), *FGuid::NewGuid().ToString().Left(4));
        const bool bSaved = Document.ExportNew(Dir/File);
        Report(bSaved,TEXT("Saved ")+File);
        if (bSaved) Cue(EMenuCue::Confirm);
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
        else Cue(EMenuCue::Click);
        return;
    }
    if (Action == TimingLine)
    {
        if (!Venue.IsValid() || !Venue->bGridPlaced)
        {
            Report(true,TEXT("Use a closed road with a start grid, or reset the line."));
            return;
        }
        const double Length=Venue->LengthM();
        const double M=Venue->StartDistanceM+Direction*(bFine ? 1. : 10.);
        Edited(Document.SetTimingLine(std::fmod(M+Length,Length),Length));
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
        Edited(bChanged);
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
                if (Venue.IsValid()) InheritRoad(*Venue.Get(),D,P);
            }
            else P.X += 80.;
        }
        const bool bAdded = Document.InsertPoint(I,P);
        if (bAdded) { Selected = I; bPins = true; }
        Edited(bAdded,TEXT("Point inserted. Drag it or use the position controls."));
        return;
    }
    if (Action == Remove) { Edited(Document.RemovePoint(Selected)); return; }
    const double Step = Direction*(bFine ? .1 : 1.);
    if (Action == RoadWidth) { Edited(Document.SetWidth(D.Width+Step*.1)); return; }
    if (Action == AutoKerbs) { Edited(Document.SetAutoKerbs(!D.bAutoKerbs)); return; }
    if (!D.Points.IsValidIndex(Selected)) { Report(true,TEXT("Insert a point to start drawing.")); return; }
    FTrackKnot P = D.Points[Selected];
    switch (Action)
    {
        case Point:
            Selected = (Selected+N+Direction)%N;
            bPins = true;
            if (Zoom>1.)
            {
                const auto* Apex=Venue.IsValid() ? Venue->Apex(Selected) : nullptr;
                Centre=Apex ? FVector2D(Apex->X,Apex->Y) : XY(D.Points[Selected]);
            }
            Report(true);
            return;
        case East: P.X += Step; break;
        case South: P.Y += Step; break;
        case Radius: P.Radius += Step; break;
        case Elevation: P.Elevation += Direction*(bFine ? .1 : .5); break;
        case Banking: P.Banking = Direction ? P.Banking+Direction*(bFine ? .1 : .5) : 0.; break;
        case Kerbs:
        {
            constexpr int32 Modes = UE_ARRAY_COUNT(KerbNames);
            P.Kerb = ETrackKerb((int32(P.Kerb)+Modes+(Direction<0 ? -1 : 1))%Modes);
            break;
        }
        case LocalWidth:
        {
            const double Width = P.Width > 0. ? P.Width : D.Width;
            P.Width = Direction ? FMath::Clamp(std::round((Width+Step*.1)*100.)/100.,1.,100.) : 0.;
            break;
        }
        default: return;
    }
    Edited(Document.SetPoint(Selected,P));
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
        // Preview the draft with the same geometry and collision used in F5.
        // Build reuses the cached result until an actual choice changes.
        bPlayable = Venue->Build(Dialog==EDialog::Barriers ? Draft : D);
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
            else if (Run.Audio) Run.Audio->MenuCue(EMenuCue::Back);
            return;
        }
        Paint.Rect({12,H-59,438,49},T.Base.CopyWithNewOpacity(.74f));
        Paint.Label(FString::Printf(TEXT("%s   %s"),bPad ? TEXT("D-up") : TEXT("V"),
            Venue->TestWater>0.f ? TEXT("WET") : TEXT("DRY")),24,H-45,17,T.Text,122);
        auto Contact=[&](int32 I)
        {
            const auto F=Venue->Finishes[I];
            return F==ERoadFinish::Auto ? TEXT("Edge") : FinishLabels[int(F)];
        };
        Paint.Label(FString::Printf(TEXT("%s / %s"),Contact(0),Contact(1)),24,H-24,15,T.Text,122);
        Paint.Rect({154,H-53,36,37},T.Primary);
        Paint.Label(Run.Car.Gear<0 ? FString(TEXT("R")) : FString::FromInt(Run.Car.Gear),
                    172,H-34,23,T.OnPrimary,30,.5f);
        Paint.Label(FString::Printf(TEXT("%.0f km/h"),Run.Car.SpeedMps*3.6),203,H-34,22,T.Text,112);
        const FString Level = !Run.Audio || Run.Audio->IsMuted() ? FString(TEXT("Muted")) :
            Run.Audio->VolumePercent()==0 ? FString(TEXT("Silent")) :
            FString::Printf(TEXT("Sound %d%%"),Run.Audio->VolumePercent());
        Paint.Label(FString::Printf(TEXT("%s   %s"),bPad ? TEXT("D-down") : TEXT("N"),
            Run.RainOnVehicle() ? TEXT("Rain on") : TEXT("Rain off")),325,H-45,15,T.Text,112);
        Paint.Label(bPad ? Level : TEXT("M   ")+Level,325,H-24,15,T.Text,112);
        const auto& Clock = Venue->TestClock;
        if (Clock.Enabled())
        {
            const float X = W*.5f;
            Paint.Rect({X-180,H-59,360,49},T.Base.CopyWithNewOpacity(.74f));
            const FString Phase = Clock.bFlying ?
                FString::Printf(TEXT("LAP %d    S%d    %.3f s"),Clock.Laps+1,Clock.Sector+1,Clock.Live) :
                Clock.bInvalid ? TEXT("LAP INVALID") : TEXT("WARM-UP");
            Paint.Label(Phase,X,H-45,18,T.Text,338,.5f);
            const FString History = Clock.Laps ?
                FString::Printf(TEXT("Last  %.3f s      Best  %.3f s"),Clock.Last,Clock.Best) :
                Clock.bFlying ? TEXT("Stay on the road to set a time") : TEXT("Cross the stripe on a clean approach");
            Paint.Label(History,X,H-24,16,T.Text,338,.5f);
        }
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
            else if (Run.Audio) Run.Audio->MenuCue(EMenuCue::Back);
        }
        else
        {
            const double Length = Venue->LengthM();
            if (Length<=0.) { bPreview=false; return; }
            if (Press(EKeys::SpaceBar) || bEnter || (bClick && Toggle.Has(MX,MY)))
            {
                if (PreviewM>=Length) { PreviewM=0.; bPaused=false; }
                else bPaused = !bPaused;
                if (Run.Audio) Run.Audio->MenuCue(EMenuCue::Click);
            }
            const bool bScrub = bClick && Timeline.Has(MX,MY);
            if (bScrub || Horizontal)
            {
                const double Target = bScrub ? Length*(MX-Timeline.X)/Timeline.W : PreviewM+Horizontal*50.;
                const double Next = FMath::Clamp(Target,0.,Length);
                if (Next!=PreviewM && (bScrub || bPressed) && Run.Audio) Run.Audio->MenuCue(EMenuCue::Focus);
                PreviewM = Next;
            }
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

    const auto Mark = [&](const FVector& P)
    {
        FVector2D Pixel;
        if (!Controller.ProjectWorldLocationToScreen(Origin+P*100.,Pixel,true))
            return FVector2D(-1.e6,-1.e6);
        return Pixel/double(S);
    };
    // Display and hit-test the same fitted point, retaining the document knot
    // for edits. An unbuilt road and the final open endpoint use the knot.
    const auto Handle = [&](int32 I)
    {
        if (Venue->Handles.Num()==D.Points.Num())
            if (const auto* P=Venue->Apex(I)) return FVector(P->X,P->Y,P->Z);
        const auto& K=D.Points[I];
        return FVector(K.X,K.Y,D.TerrainBase(K.X,K.Y)+K.Elevation);
    };
    const auto TurnAt = [&](int32 I)
    {
        return bValid && D.bClosed && Venue->Handles.Num()==D.Points.Num() &&
            Venue->Handles.IsValidIndex(I) ? Venue->Handles[I].Turn : 0;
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
            GroundZ = D.TerrainBase(P.X,P.Y)+Rise;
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
            if (bMouse && !bLost && Run.Audio) Run.Audio->MenuCue(EMenuCue::Back);
        }
        else if (!Down(EKeys::LeftMouseButton))
        {
            // One click per completed move. A pick, blocked drag or return
            // to the original position leaves history and audio untouched.
            const bool bChanged = Document.CommitEdit();
            if (bChanged && !bLost && Run.Audio) Run.Audio->MenuCue(EMenuCue::Click);
            bDragging = false;
        }
        else if (bDragMoved || FVector2D::DistSquared(DragGrab,{MX,MY})>=4.)
        {
            bDragMoved = true;
            FTrackKnot P = D.Points[Selected];
            FVector2D Target = Ground(P.Elevation)+DragOffset;
            if (bShift || (bGrid && !bTilt))
                Target = {std::nearbyint(Target.X*.1)*10.,std::nearbyint(Target.Y*.1)*10.};
            const bool bCrowded=D.Points.ContainsByPredicate([&](const FTrackKnot& Other) {
                return &Other!=&D.Points[Selected] && FVector2D::DistSquared(XY(Other),Target)<36.;
            });
            if (!bCrowded && FVector2D::DistSquared(Target,XY(P)) > 1.e-10)
            {
                P.X = Target.X;
                P.Y = Target.Y;
                Report(Document.SetPoint(Selected,P));
            }
        }
    }
    else if (!bModal)
    {
        // B backs out of Road before leaving the workshop, as in the original editor.
        const bool bRoad = Tool==RoadTool;
        const bool bRoadBack = bRoad && !bToggle && !Press(EKeys::Escape) && Press(EKeys::Gamepad_FaceButton_Right);
        if (bBack && !bRoadBack) { Apply(Back,0,false); return; }
        const bool bLine = bRoad && Focus==TimingLine;
        const auto MapEdit = [&](bool bOK)
        {
            Report(bOK);
            if (bOK && !bLost && Run.Audio) Run.Audio->MenuCue(EMenuCue::Click);
        };
        const auto LineChoice = [&](bool bReset)
        {
            const auto* Apex=Venue->Apex(Selected);
            if (!bReset && (!Apex || !Venue->bGridPlaced))
            {
                Report(true,TEXT("Use a point on a closed road with a start grid."));
                return;
            }
            TOptional<double> Target;
            if (!bReset) Target=Apex->DistanceM;
            MapEdit(Document.SetTimingLine(Target,Venue->LengthM()));
        };
        if (bRoadBack) Apply(Select,1,false);
        else if (bClick && DriveBox.Has(MX,MY)) { Focus=Test; Apply(Test,1,false); }
        else if (bClick && bOnMap)
        {
            double Best = 18.*18.;
            for (int32 I=0; !bLine && bPins && I<D.Points.Num(); ++I)
            {
                const double Delta = FVector2D::DistSquared(Mark(Handle(I)),{MX,MY});
                if (Delta < Best) { Best = Delta; Selected = I; bDragging = true; }
            }
            // v0.7 Interaction.PickRoad uses the sampled centreline, including
            // both halves of a bend. Reproject for the tilted editor camera.
            const int32 N = D.Points.Num();
            FVector2D Spot = Ground(0.);
            FRacePoint Hit;
            int32 Pick = INDEX_NONE;
            if (Venue->Sections.Num()>1)
            {
                for (int Pass=0; Pass<3; ++Pass)
                {
                    Hit = Venue->Project(Spot.X,Spot.Y);
                    if (Pass<2) Spot=Ground(Hit.Z-D.TerrainBase(Spot.X,Spot.Y));
                }
                // Distance to the fitted road, never its tangent extended past a bend.
                const auto Mid=Venue->Sample(Hit.DistanceM);
                const double Reach=bLine ? Mid.HalfWidth : FMath::Max(15.*ViewWidth/(W*Zoom),Mid.HalfWidth+3.);
                if (FVector2D::DistSquared(Spot,{Mid.X,Mid.Y})<=Reach*Reach)
                    Pick = Venue->SectionAt(Hit.DistanceM);
            }
            if (!bLine && !bDragging && Pick!=INDEX_NONE && !bDraw)
            {
                const int32 Next=(Pick+1)%N;
                Selected=FVector2D::DistSquared(Spot,FVector2D(Handle(Pick)))<=
                         FVector2D::DistSquared(Spot,FVector2D(Handle(Next))) ? Pick : Next;
                bPins=true;
                Focus=Point;
            }
            if (bLine)
            {
                if (Pick==INDEX_NONE || !Venue->bGridPlaced)
                    Report(true,TEXT("Pick the timing line on the closed road."));
                else MapEdit(Document.SetTimingLine(Hit.DistanceM,Venue->LengthM()));
                ClickTime=-1.;
            }
            else if (!bPins) Report(true,TEXT("Press I or choose Pins to show the corner markers."));
            else if (Tool==KerbTool)
            {
                if (Pick!=INDEX_NONE || (bShift && bDragging))
                {
                    auto P=D.Points[Selected];
                    const auto SideMode=Hit.OffsetM>0. ? ETrackKerb::Right : ETrackKerb::Left;
                    P.Kerb=bShift ? ETrackKerb::Auto : P.Kerb==SideMode ? ETrackKerb::None : SideMode;
                    Focus=Kerbs;
                    MapEdit(Document.SetPoint(Selected,P));
                }
                else if (bDragging) { Focus=Kerbs; Apply(Kerbs,1,false); }
                else Report(true,TEXT("Click a road edge near a corner."));
                bDragging=false;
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
                // Preserve the grab offset even when the knot is well outside its arc.
                DragGrab = {MX,MY};
                bDragMoved = false;
                DragOffset = XY(D.Points[Selected])-Ground(D.Points[Selected].Elevation);
            }
            else if (bDraw || (Now-ClickTime<.37 && FVector2D::DistSquared(LastClick,{MX,MY})<100.))
            {
                const bool bSplit = D.bClosed || !bDraw;
                if (bSplit && Pick==INDEX_NONE)
                {
                    Report(true,TEXT("Click on the road to insert a corner."));
                    ClickTime=-1.;
                }
                else
                {
                    const int32 After=bSplit ? Pick+1 : N;
                    FTrackKnot Added;
                    Added.Radius=35.;
                    if (bSplit)
                    {
                        const auto Mid=Venue->Sample(Hit.DistanceM);
                        Added.X=Mid.X;
                        Added.Y=Mid.Y;
                        InheritRoad(*Venue.Get(),D,Added);
                    }
                    else
                    {
                        if (N) Added.Elevation=D.Points.Last().Elevation;
                        const auto Place=Ground(Added.Elevation);
                        Added.X=Place.X;
                        Added.Y=Place.Y;
                    }
                    const bool bAdded = Document.InsertPoint(After,Added);
                    if (bAdded) Selected = After;
                    MapEdit(bAdded);
                    ClickTime = -1.;
                }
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
                if (bLine && bClick && (I==Insert || I==Remove))
                {
                    LineChoice(I==Remove);
                    break;
                }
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
        else if (Press(EKeys::S)) Apply(FinishTool,1,false);
        else if (Press(EKeys::J)) Apply(bRoad ? PitTool : BarrierTool,1,false);
        else if (Press(EKeys::B)) Apply(BarrierTool,1,false);
        else if (bCtrl && Press(EKeys::O)) Apply(Open,0,bFine);
        else if (bCtrl && Press(EKeys::N)) Apply(NewTrack,0,bFine);
        else if (bLine && (Press(EKeys::SpaceBar) || Press(EKeys::Gamepad_FaceButton_Left))) LineChoice(false);
        else if (bLine && (Press(EKeys::Delete) || Press(EKeys::Gamepad_FaceButton_Top))) LineChoice(true);
        else if (bRoad && (Focus==LocalWidth || Focus==Banking) &&
                 (Press(EKeys::Delete) || Press(EKeys::Gamepad_FaceButton_Top))) Apply(Focus,0,false);
        else if (bRoad && Press(EKeys::PageUp)) Apply(Point,-1,false);
        else if (bRoad && Press(EKeys::PageDown)) Apply(Point,1,false);
        else if (Press(EKeys::Q) || Press(EKeys::Gamepad_LeftShoulder)) Apply(Point,-1,bFine);
        else if (Press(EKeys::E) || Press(EKeys::Gamepad_RightShoulder)) Apply(Point,1,bFine);
        else if ((bShift && Press(EKeys::K)) || (!bRoad && bFine && Press(EKeys::Gamepad_FaceButton_Top)))
            Apply(PaintTool,1,false);
        else if (Press(EKeys::Insert) || (!bRoad && Press(EKeys::Gamepad_FaceButton_Top))) Apply(Insert,0,bFine);
        else if (Press(EKeys::Delete) || (!bRoad && Press(EKeys::Gamepad_FaceButton_Left))) Apply(Remove,0,bFine);
        else if (Press(EKeys::F5) || Press(EKeys::Gamepad_Special_Right)) Apply(Test,1,false);
        else if (Press(EKeys::Home)) Apply(Fit,1,false);
        else if (Press(EKeys::V)) Apply(bTilt ? PlanView : Tilt,1,false);
        else if (Press(EKeys::P) || Press(EKeys::D)) Apply(bDraw ? Select : DrawRoad,1,false);
        else if (Press(EKeys::H)) Apply(Tool==PanView ? Select : PanView,1,false);
        else if (Press(EKeys::K)) Apply(Tool==KerbTool ? Select : KerbTool,1,false);
        else if (Press(EKeys::R) || Press(EKeys::Gamepad_RightThumbstick))
            Apply(Tool==RoadTool ? Select : RoadTool,1,false);
        else if (Press(EKeys::G)) Apply(Grid,1,false);
        else if (Press(EKeys::I)) Apply(Pins,1,false);
        else if (Press(EKeys::L)) Apply(Preview,1,false);
        else if (bEnter && bDraw && !D.bClosed && Focus == Point) Apply(Closure,1,false);
        else if (Vertical || (Horizontal && Focus>Closure))
        {
            TArray<int32,TInlineAllocator<32>> Order;
            Order.Append(Tools.Fields);
            if (bRoad && D.bClosed) Order.Add(PitTool);
            if (bRoad) Order.Add(BarrierTool);
            if (Tool==KerbTool) Order.Add(PaintTool);
            Order.Append({Insert,Remove,Revert,FinishTool,ZoomOut,ZoomIn,Fit,Preview,Undo,Redo,NewTrack,Open,Save,Back,
                          Test,Tilt,PlanView,Pins,Grid,RoadTool,PositionTool,KerbTool,PanView,DrawRoad,Select});
            const int32 Total = Order.Num();
            int32 Current = 0;
            while (Current<Total-1 && Order[Current]!=Focus) ++Current;
            Focus = Order[(Current+Total+(Vertical ? Vertical : Horizontal))%Total];
            if (Run.Audio) Run.Audio->MenuCue(EMenuCue::Focus);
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
    const FVector Aim = Origin+FVector(Centre.X+Span*87./W,Centre.Y+Span*12./W,D.TerrainBase(Centre.X,Centre.Y))*100.;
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
        const FVector2D Zero = Mark({Anchor.X,Anchor.Y,D.TerrainBase(Anchor.X,Anchor.Y)});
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
        for (int32 I=0; I<D.Points.Num(); ++I) Occupied.Add(Mark(Handle(I)));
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
        const FVector2D PinXY = Mark(Handle(I));
        if (!Map.Has(float(PinXY.X),float(PinXY.Y)) || Tools.OverMap(float(PinXY.X),float(PinXY.Y),H) || DriveBox.Has(float(PinXY.X),float(PinXY.Y))) continue;
        const bool bHere = I==Selected;
        const bool bHot = FVector2D::DistSquared(PinXY,{MX,MY})<256.;
        if (bHere && D.Points.Num()>=2)
        {
            for (const int32 Sign : {-1,1})
            {
                const int32 J = I+Sign, N = D.Points.Num();
                if (!D.bClosed && !D.Points.IsValidIndex(J)) continue;
                const FVector2D Delta = Mark(Handle((J+N)%N))-PinXY;
                Paint.Line(PinXY,PinXY+Delta.GetSafeNormal()*FMath::Min(Delta.Size()*.46,68.),T.Text,1.3f);
            }
        }
        const float Size = bHere || bHot ? 16.f : D.Points.Num()>60 ? 4.f : 11.f;
        Pin(Paint,PinXY,Size+2,bHere ? T.OnPrimary : T.Text);
        Pin(Paint,PinXY,Size,bHere ? T.Primary : bHot ? T.Text : T.Surface);
        if (Size>5.f)
        {
            const int32 Turn = TurnAt(I);
            const FString Marker = Turn ? FString::Printf(TEXT("T%d"),Turn) :
                bValid && D.bClosed && !bHere && !bHot ? FString(TEXT("·")) : FString::FromInt(I+1);
            Paint.Label(Marker,float(PinXY.X),float(PinXY.Y),bHere ? 17 : 14,
                        bHere ? T.OnPrimary : bHot ? T.Base : T.Text,2*Size-3,.5f);
        }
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
            const TCHAR* Label = Tool==RoadTool && I==RoadWidth ? TEXT("Default width") :
                                 Tool==RoadTool && I==LocalWidth ? TEXT("Width at point") : Rows[I];
            Shell.Type(Label,(R.X+1)*S,(R.Y-14)*S,16*S,bHere ? T.Highlight : T.Text,178*S,0.f,true);
            if (I==TimingLine)
                Paint.Label(D.StartDistance.IsSet() ? TEXT("Custom") : TEXT("Auto"),R.X+R.W-2,R.Y-14,15,T.Muted,63,1.f);
            if (I==LocalWidth && D.Points.IsValidIndex(Selected))
                Paint.Label(D.Points[Selected].Width>0. ? TEXT("Custom") : TEXT("Auto"),R.X+R.W-2,R.Y-14,15,T.Muted,63,1.f);
        }
        const FBox2 Well{R.X+45,R.Y,R.W-90,R.H};
        Paint.Rect(Well,bHere ? T.Active : bHot ? T.Hover : T.Base);
        const FString Item = I==TimingLine ? (Venue->bGridPlaced ?
            FString::Printf(TEXT("%.1f m"),Venue->StartDistanceM) : FString(TEXT("No grid"))) :
            I==Point && D.Points.IsValidIndex(Selected) ?
            (TurnAt(Selected) ? FString::Printf(TEXT("T%d   /   Point %d"),TurnAt(Selected),Selected+1) :
             FString::Printf(TEXT("Point   %02d / %02d"),Selected+1,D.Points.Num())) :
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
        TEXT("New"),TEXT("Open"),TEXT("Save copy"),!bPad ? TEXT("Esc   Back") : Tool==RoadTool ? TEXT("Exit design") : TEXT("B   Back"),
        TEXT("Move"),TEXT("Draw"),TEXT("Pan"),TEXT("Kerbs"),TEXT("Position"),TEXT("Road"),TEXT("Grid"),TEXT("Pins"),
        TEXT("Design"),TEXT("3D view"),TEXT("Drive"),TEXT("Preview lap"),TEXT("Fit"),TEXT(""),TEXT(""),bPad ? TEXT("Surface") : TEXT("Surface   S"),
        bPad ? TEXT("Pit lane") : TEXT("Pit lane   J"),bPad ? TEXT("Barriers") : TEXT("Barriers   B"),
        bPad ? TEXT("Kerb paint    LT + Y") : TEXT("Kerb paint    Shift + K")};
    static_assert(UE_ARRAY_COUNT(Actions)==Count-Insert);
    for (int32 I=Insert; I<Count; ++I)
    {
        if (I==Open || (I==PaintTool && Tool!=KerbTool) || ((I==PitTool || I==BarrierTool) && Tool!=RoadTool)) continue;
        if (Focus==TimingLine && (I==Insert || I==Remove))
        {
            Paint.Button(Boxes[I],I==Insert ? TEXT("Use point") : TEXT("Reset"),false);
            continue;
        }
        const bool bEnabled = I==PitTool ? D.bClosed : I==Undo ? Document.CanUndo() : I==Redo ? Document.CanRedo() :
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
    if (Tool!=RoadTool && Tool!=KerbTool) Paint.Label(bValid ? D.bClosed ? TEXT("Closed loop") : TEXT("Open road") : TEXT("Check length and tight turns"),
                Side+18,H-70,16,bValid ? T.Text : T.Highlight,254);
    const TCHAR* Help = bDragging ? TEXT("Release to move    /    Shift  10 m snap    /    Esc  Cancel") :
        Focus==TimingLine ? (bPad ? TEXT("LB / RB   Choose point     X   Use     Y   Reset") :
            TEXT("Click road   /   Space   Use point   /   Delete   Reset")) :
        Tool==RoadTool && Focus==RoadWidth ? TEXT("Applies to all points set to Auto.") :
        Tool==RoadTool && Focus==LocalWidth ? (bPad ? TEXT("LT   0.01 m steps     Y   Use default width") :
            TEXT("Shift   0.01 m steps     Delete   Use default width")) :
        Tool==RoadTool && Focus==Banking ? (bPad ? TEXT("Y   Level the selected corner") :
            TEXT("Delete   Level the selected corner")) :
        !bPins && !bPad ? TEXT("Press I to show corner pins.") :
        Tool==KerbTool && !bPad ? TEXT("Click a road edge to toggle its kerb. Shift resets.") :
        Focus==Kerbs ? TEXT("Kerb side follows the driving direction.") :
        Focus==AutoKerbs ? TEXT("Only corners set to auto follow this switch.") :
        Focus==LocalWidth ? (bPad ? TEXT("A   Use the road width") : TEXT("Click the value to use the road width.")) :
        bPad ? TEXT("Stick   Choose     A   Select     LT   Fine steps") :
        Tool==PanView ? TEXT("Drag the map to pan. H returns to Move.") :
        Tool==DrawRoad && !D.bClosed ? D.Points.Num()<3 ? TEXT("Click to place a point. Add at least three.") :
            TEXT("Click the first point to finish the loop.") :
        Tool==DrawRoad ? TEXT("Click the road to insert a bend.") :
        Focus==Radius ? TEXT("A larger radius makes a gentler turn.") :
        Focus==Banking ? TEXT("Tilt the road through this turn.") :
        TEXT("Drag    Move corner      Double-click    Add point");
    Paint.Label(Message.IsEmpty() || bDragging ? Help : Message,20,H-19,16,bError ? T.Highlight : T.Text,W-763);
    Paint.Label(Focus==TimingLine ? (bPad ? TEXT("D-pad    10 m      LT    1 m      B    Close road tools") :
        TEXT("Arrows    10 m      Shift    1 m      PgUp / PgDn    Point      R    Close road tools")) :
        bPad && Tool==RoadTool ? TEXT("D-pad    Adjust      LB / RB    Point      B    Close road tools") :
        bPad ? TEXT("D-pad    Adjust      LB / RB    Point      Y / X    Add / remove      Right stick    Pan") :
        TEXT("Right-drag    Pan      Scroll    Zoom      Q / E    Corner      Tab    Tools      V    View"),
        W-166,H-19,15,T.Muted,575,1.f);

    if (Dialog == EDialog::None) return;
    if (Dialog==EDialog::KerbPaint)
    {
        auto& Ink=Draft.KerbPaint;
        const auto Before=Ink;
        const bool Click=bModal && bClick, Enter=bModal && bEnter;
        const auto Cue=[&](EMenuCue Sound){ if (!bLost && Run.Audio) Run.Audio->MenuCue(Sound); };
        const auto Dismiss=[&]()
        {
            Venue->PreviewKerbs(D.KerbPaint);
            Dialog=EDialog::None;
            Draft={};
            if (Tool==KerbTool) Focus=PaintTool;
        };
        if (bModal && (bLost || bBack)) { Cue(EMenuCue::Back); Dismiss(); return; }

        const float X=W-706, Y=.5f*H-284;
        Paint.Rect({X-2,Y-2,684,572},T.Divider);
        Paint.Rect({X,Y,680,568},T.Base);
        Paint.Label(TEXT("Kerb paint"),X+24,Y+34,24,T.Text,240);
        Paint.Label(bPad ? TEXT("D-pad    Choose     A    Next     B    Cancel") :
                           TEXT("Arrows    Choose     Enter    Next     Esc    Cancel"),X+656,Y+34,16,T.Muted,395,1.f);
        const int32 OldRow=SurfaceRow, OldAction=SurfaceAction;
        const int32 Step=bModal ? Horizontal : 0;
        if (bModal && Vertical)
        {
            SurfaceRow=(SurfaceRow+Vertical+6)%6;
            if (SurfaceRow==3 && Ink.Pattern==EKerbPattern::Classic) SurfaceRow+=Vertical;
        }
        // Clicks and directional steps share a single selection per row.
        auto Choice=[&](int32 Row,int32 N,int32 Pick,float Top,float Pitch,const TCHAR* const* Names)
        {
            if (Row==SurfaceRow && Step) Pick=(Pick+Step+N)%N;
            for (int32 I=0; I<N; ++I)
            {
                const FBox2 B{X+24+I*Pitch,Top,Pitch-5,42};
                if (Click && B.Has(MX,MY)) { SurfaceRow=Row; Pick=I; }
                Paint.Button(B,Names[I],SurfaceRow==Row && I==Pick,I==Pick);
            }
            return Pick;
        };
        const TCHAR* Patterns[]={TEXT("Classic"),TEXT("Tricolour"),TEXT("Grouped  4 + 1")};
        const TCHAR* Marks[]={TEXT("Off"),TEXT("Slashes"),TEXT("Chevron"),TEXT("Diamond"),TEXT("Bolt"),TEXT("Chequer"),TEXT("Ring")};
        Ink.Pattern=EKerbPattern(Choice(0,3,int32(Ink.Pattern),Y+62,212,Patterns));
        Paint.Label(TEXT("Emblem"),X+24,Y+373,17,SurfaceRow==4 ? T.Highlight : T.Text,140);
        const int32 EmblemPick=Choice(4,7,Ink.bEmblem ? int32(Ink.Mark)+1 : 0,Y+390,91,Marks);
        Ink.bEmblem=EmblemPick!=0;
        if (EmblemPick) Ink.Mark=EKerbMark(EmblemPick-1);

        constexpr uint32 RGB[]={0xf03029,0x1464da,0x161b22,0xfcf7eb,0xffd833,0xff8126,
                                0x17865e,0x00bfb6,0x6ac9ff,0x793acf,0xf34691,0xa9b8c2};
        const TCHAR* Names[]={TEXT("Red"),TEXT("Blue"),TEXT("Black"),TEXT("White"),TEXT("Yellow"),TEXT("Orange"),
                              TEXT("Green"),TEXT("Teal"),TEXT("Sky"),TEXT("Purple"),TEXT("Pink"),TEXT("Silver")};
        auto Colour=[](uint32 V){ return FLinearColor::FromSRGBColor(FColor(uint8(V>>16),uint8(V>>8),uint8(V))); };
        auto Swatches=[&](int32 Row,const TCHAR* Name,uint32& Value)
        {
            constexpr int32 N=UE_ARRAY_COUNT(RGB);
            const float Top=Y+136+Row*58;
            int32 Pick=INDEX_NONE;
            for (int32 I=0; I<N; ++I) if (RGB[I]==Value) Pick=I;
            if (Row==SurfaceRow && Step)
                Pick=Pick<0 ? (Step<0 ? N-1 : 0) : (Pick+Step+N)%N;
            for (int32 I=0; I<N; ++I)
            {
                const FBox2 B{X+128+44.f*I,Top,41,43};
                if (Click && B.Has(MX,MY)) { SurfaceRow=Row; Pick=I; }
                Paint.Rect(B,I==Pick ? T.Text : B.Has(MX,MY) ? T.Highlight : T.Surface);
                Paint.Rect({B.X+3,B.Y+3,B.W-6,B.H-6},Colour(RGB[I]));
                if (I==Pick && Row==SurfaceRow) Paint.Flat({B.X,Top+46,B.W,3},T.Highlight);
            }
            if (Pick>=0) Value=RGB[Pick];
            Paint.Label(Name,X+24,Top+11,17,Row==SurfaceRow ? T.Highlight : T.Text,99);
            Paint.Label(Pick>=0 ? FString(Names[Pick]) : FString::Printf(TEXT("#%06X"),Value),X+24,Top+33,15,T.Muted,99);
        };
        Swatches(1,TEXT("Stripe"),Ink.Stripe);
        Swatches(2,TEXT("Band"),Ink.Band);
        if (Ink.Pattern!=EKerbPattern::Classic) Swatches(3,TEXT("Accent"),Ink.Accent);
        else Paint.Label(TEXT("Tricolour and Grouped use a third colour."),X+24,Y+332,16,T.Muted,632);

        // Three complete repeats, with the same metre intervals as the road.
        const auto Stripe=Colour(Ink.Stripe), Band=Colour(Ink.Band), Accent=Colour(Ink.Accent);
        const float Metre=210.f/(Ink.Pattern==EKerbPattern::Classic ? 8.f : 12.f);
        Paint.Flat({X+24,Y+121,630,56},Band);
        for (int32 I=0; I<3; ++I)
        {
            const float Left=X+24+210*I;
            auto Bar=[&](float From,float Length,FLinearColor C){ Paint.Flat({Left+From*Metre,Y+121,Length*Metre,56},C); };
            if (Ink.Pattern==EKerbPattern::Classic) Bar(4,4,Stripe);
            else if (Ink.Pattern==EKerbPattern::Tricolour) { Bar(0,4,Stripe); Bar(8,4,Accent); }
            else { for (int32 J=0; J<4; ++J) Bar(1.5f*J,.85f,Stripe); Bar(7,3,Accent); }
            if (!Ink.bEmblem) continue;
            const bool Classic=Ink.Pattern==EKerbPattern::Classic;
            const float CX=Left+Metre*(Classic ? 2.f : Ink.Pattern==EKerbPattern::Tricolour ? 10.f : 8.5f), CY=Y+149;
            const auto C=(Classic ? Band : Accent).GetLuminance()>.55f ? FLinearColor::Black : FLinearColor::White;
            auto Stroke=[&](double A,double B,double U,double V){ Paint.Line({CX+A,CY+B},{CX+U,CY+V},C,4); };
            switch (Ink.Mark)
            {
                case EKerbMark::Chevron: Stroke(-7,-12,6,0); Stroke(6,0,-7,12); break;
                case EKerbMark::Diamond:
                    Stroke(-10,0,0,-11); Stroke(0,-11,10,0); Stroke(10,0,0,11); Stroke(0,11,-10,0); break;
                case EKerbMark::Bolt: Stroke(9,-12,-6,0); Stroke(-6,0,6,0); Stroke(6,0,-9,12); break;
                case EKerbMark::Chequer: Paint.Flat({CX-10,CY-10,10,10},C); Paint.Flat({CX,CY,10,10},C); break;
                case EKerbMark::Ring:
                    for (int32 J=0; J<16; ++J)
                    {
                        const double A=J*UE_DOUBLE_PI/8., B=(J+1)*UE_DOUBLE_PI/8.;
                        Stroke(9*std::cos(A),9*std::sin(A),9*std::cos(B),9*std::sin(B));
                    }
                    break;
                case EKerbMark::Slashes: Stroke(-11,12,0,-12); Stroke(0,12,11,-12); break;
            }
        }
        const bool Valid=Ink.Stripe!=Ink.Band;
        const bool LowContrast=FMath::Abs(Stripe.GetLuminance()-Band.GetLuminance())<.2f;
        Paint.Label(!Valid ? TEXT("Choose different colours for the stripe and band.") :
                    LowContrast ? TEXT("Low contrast. Try a lighter stripe or band.") :
                    TEXT("Paint leaves the track limit and grip unchanged."),X+24,Y+461,17,LowContrast ? T.Highlight : T.Text,632);
        if (SurfaceRow==5 && Step) SurfaceAction=(SurfaceAction+Step+3)%3;
        const TCHAR* Options[]={TEXT("Reset paint"),TEXT("Cancel"),TEXT("Apply to circuit")};
        for (int32 I=0; I<3; ++I)
        {
            const FBox2 B{X+24+212.f*I,Y+496,207,48};
            const bool Focused=SurfaceRow==5 && SurfaceAction==I;
            Paint.Button(B,Options[I],Focused,I==2 && Valid,I!=2 || Valid);
            if (!(Click && B.Has(MX,MY)) && !(Enter && Focused)) continue;
            if (I==0)
            {
                Ink={};
                Ink.bDaytona=D.KerbPaint.bDaytona;
                SurfaceRow=0;
                SurfaceAction=2;
                break;
            }
            if (I==2 && !Valid) return;
            if (I==2 && !Document.SetKerbPaint(Ink)) { Report(false); return; }
            Cue(I==2 ? EMenuCue::Confirm : EMenuCue::Back);
            Dismiss();
            return;
        }
        if (Enter && SurfaceRow==OldRow && OldRow<5)
        {
            ++SurfaceRow;
            if (SurfaceRow==3 && Ink.Pattern==EKerbPattern::Classic) ++SurfaceRow;
        }
        if (Ink!=Before) Venue->PreviewKerbs(Ink);
        if (OldRow!=SurfaceRow || OldAction!=SurfaceAction || Ink!=Before) Cue(EMenuCue::Focus);
        return;
    }
    if (Dialog==EDialog::Pits)
    {
        const float X=W*.5f-440, Y=H*.5f-226;
        const FBox2 Course{X+24,Y+75,451,222}, Prev{X+493,Y+16,79,38}, Next{X+775,Y+16,79,38};
        const bool Click=bModal && bClick;
        const auto Play = [&](EMenuCue Cue) { if (!bLost && Run.Audio) Run.Audio->MenuCue(Cue); };
        const auto ClosePit = [&]()
        {
            PitAlternate.Reset();
            Draft = {};
            Dialog = EDialog::None;
            Focus = PitTool;
        };
        if (bModal && (bLost || bBack)) { Play(EMenuCue::Back); ClosePit(); return; }
        const int32 Count = D.Points.Num();
        const int32 OldRow=PitRow, OldAction=PitAction, OldPoint=PitPoint;
        const auto Pair=Draft.Pit;
        const int32 SideBefore=Draft.PitSide;
        if (bModal)
        {
            if (Press(EKeys::PageUp) || Press(EKeys::Gamepad_LeftShoulder) || (Click && Prev.Has(MX,MY)))
                PitPoint=(PitPoint+Count-1)%Count;
            if (Press(EKeys::PageDown) || Press(EKeys::Gamepad_RightShoulder) || (Click && Next.Has(MX,MY)))
                PitPoint=(PitPoint+1)%Count;
            if (Vertical) PitRow=(PitRow+Vertical+4)%4;
        }
        Paint.Flat({0,0,W,H},FLinearColor(0,0,0,.62f));
        Paint.Rect({X,Y,880,452},T.Base);
        Paint.Label(TEXT("Pit lane"),X+24,Y+35,26,T.Text,220);
        Paint.Button(Prev,TEXT("Prev"),false);
        Paint.Button(Next,TEXT("Next"),false);
        Paint.Label(FString::Printf(TEXT("Point %d / %d"),PitPoint+1,Count),X+674,Y+35,17,T.Text,188,.5f);
        Paint.Rect(Course,T.Well);
        // Layout changes only when switching between compact auto and manual.
        const auto Alternative=[&](bool bManual){ return PitAlternate && D.Pit.IsSet()!=bManual; };
        const auto& Manual=Alternative(true) ? PitAlternate->Path : Venue->Path;
        const auto Point=[&](bool bManual) -> const FRacePoint*
        {
            if (!Alternative(bManual)) return Venue->Apex(PitPoint);
            const auto& A=*PitAlternate;
            if (!A.Handles.IsValidIndex(PitPoint)) return nullptr;
            const int32 I=A.Handles[PitPoint].Sample;
            return A.Path.IsValidIndex(I) ? &A.Path[I] : nullptr;
        };
        FBox2D Bounds(ForceInit);
        for (const auto& P : Venue->Path) Bounds+=FVector2D(P.X,P.Y);
        if (PitAlternate) for (const auto& P : PitAlternate->Path) Bounds+=FVector2D(P.X,P.Y);
        const auto Size=Bounds.GetSize();
        const double Scale=FMath::Min((Course.W-34.)/(Size.X+70.),(Course.H-34.)/(Size.Y+70.));
        auto MapPoint = [&](const FRacePoint& P)
        {
            return FVector2D(Course.Centre(),Course.Mid())+
                (FVector2D(P.X,P.Y)-Bounds.GetCenter())*Scale;
        };
        const double Lap=Manual.Last().DistanceM;
        const auto SetEnd = [&](int32 Which,double M)
        {
            auto Ends=PitPreview.Ends;
            (Which ? Ends.Exit : Ends.Entry)=std::fmod(M+Lap,Lap);
            // The opposite anchor might now fall beyond the shorter seam.
            double& Peer=Which ? Ends.Entry : Ends.Exit;
            if (Peer>=Lap && !Draft.Pit.IsSet()) Peer=std::fmod(Peer,Lap);
            Draft.Pit=Ends;
        };
        if (Click && PitRow<2 && Course.Has(MX,MY))
        {
            // Hit the displayed road first. Releasing the automatic end
            // fillets can move the closest manual apex outside the pick radius.
            const auto ClosestPoint=[&](const TArray<FRacePoint>& Curve,double Best)
            {
                const FRacePoint* Nearest=nullptr;
                for (const auto& P : Curve)
                {
                    const double Delta=FVector2D::DistSquared(MapPoint(P),{MX,MY});
                    if (Delta<Best) { Best=Delta; Nearest=&P; }
                }
                return Nearest;
            };
            const auto& Displayed=Alternative(Draft.Pit.IsSet()) ? PitAlternate->Path : Venue->Path;
            const auto* Hit=ClosestPoint(Displayed,16.*16.);
            if (Hit && &Displayed!=&Manual) Hit=ClosestPoint(Manual,TNumericLimits<double>::Max());
            if (Hit) SetEnd(PitRow,Hit->DistanceM);
        }
        for (int32 I=0; I<3; ++I)
        {
            const float Top=Y+92+I*73;
            const FBox2 Less{X+496,Top,45,38}, More{X+807,Top,45,38};
            int32 Change=bModal && PitRow==I ? Horizontal : 0;
            if (Click && Less.Has(MX,MY)) Change=-1;
            if (Click && More.Has(MX,MY)) Change=1;
            if (Click && FBox2{X+496,Top,356,38}.Has(MX,MY)) PitRow=I;
            if (!Change) continue;
            if (I==2) Draft.PitSide=Change;
            else SetEnd(I,(I ? PitPreview.Ends.Exit : PitPreview.Ends.Entry)+Change*(bFine ? 1. : 10.));
        }
        if (PitRow<2) PitEnd=PitRow;
        if (bModal && PitRow==3) PitAction=(PitAction+Horizontal+4)%4;
        // An edited road may have lost its only viable straight. Still let
        // the driver remove the manual pair before opening or repairing it.
        const auto CanClear=[&](){ return D.Pit.IsSet() && !Draft.Pit.IsSet(); };
        const auto CanApply=[&](){ return PitIssue.IsEmpty() || CanClear(); };
        const TCHAR* Buttons[]={TEXT("Use point"),TEXT("Reset pits"),TEXT("Cancel"),TEXT("Apply")};
        int32 Pick = INDEX_NONE;
        for (int32 I=0; I<4; ++I)
        {
            const FBox2 R{X+26+I*210,Y+386,196,44};
            const bool Focused=PitRow==3 && PitAction==I;
            Paint.Button(R,Buttons[I],Focused,I==3 && CanApply(),I!=3 || CanApply());
            if ((Click && R.Has(MX,MY)) || (bModal && bEnter && Focused)) Pick=I;
        }
        if (bModal && (Press(EKeys::Delete) || Press(EKeys::Gamepad_FaceButton_Top))) Pick=1;
        if (bModal && PitRow<2 && (Press(EKeys::SpaceBar) || Press(EKeys::Gamepad_FaceButton_Left))) Pick=0;
        if (const auto* K=Point(true); Pick==0 && K) { PitRow=PitEnd; SetEnd(PitEnd,K->DistanceM); }
        // Advance only after resolving button input, so arriving on Apply cannot accept it.
        if (bModal && bEnter && PitRow<3 && Pick==INDEX_NONE) ++PitRow;
        if (Pick==1) Draft.Pit.Reset();
        if (Pick==2) { Play(EMenuCue::Back); ClosePit(); return; }
        if (Draft.Pit!=Pair || Draft.PitSide!=SideBefore)
        {
            UpdatePitPreview();
            Play(EMenuCue::Click);
        }
        else if (OldPoint!=PitPoint || OldRow!=PitRow || OldAction!=PitAction) Play(EMenuCue::Focus);
        if (Pick==3 && CanApply())
        {
            const bool Applied=Document.SetPit(Draft.PitSide,Draft.Pit,Lap);
            if (Applied) { Selected=PitPoint; Play(EMenuCue::Confirm); }
            Report(Applied,TEXT("Pit lane applied."));
            ClosePit();
            return;
        }
        const bool bManual=Draft.Pit.IsSet();
        Paint.Label(bManual ? TEXT("Custom") : TEXT("Automatic"),X+184,Y+35,17,T.Muted,180);
        const auto& Path=Alternative(bManual) ? PitAlternate->Path : Venue->Path;
        const auto DiagramPoint=[&](double M,double Shift=0.){ return WorkshopRoad::SampleRoad(Path,true,M,Shift); };
        const int32 End=Path.Num()-1, Skip=FMath::Max(1,End/360);
        for (int32 I=0; I<End; I+=Skip)
            Paint.Line(MapPoint(Path[I]),MapPoint(Path[FMath::Min(End,I+Skip)]),T.Muted,2.f);
        if (PitPreview.Length>0. && PitPreview.Length<Path.Last().DistanceM)
        {
            FVector2D Last(0.,0.);
            for (int32 I=0; I<=120; ++I)
            {
                const double M=PitPreview.Ends.Entry+PitPreview.Length*I/120.;
                const auto P=DiagramPoint(M);
                const auto Q=MapPoint(DiagramPoint(M,PitPreview.Side*PitPreview.Offset(P.DistanceM,P.HalfWidth)));
                if (I) Paint.Line(Last,Q,PitIssue.IsEmpty() ? T.Primary : T.Highlight,3.f);
                Last=Q;
            }
        }
        if (const auto* K=Point(bManual)) Pin(Paint,MapPoint(*K),7.f,T.Text);
        for (int32 I=0; I<3; ++I)
        {
            const float Top=Y+92+I*73;
            const double M=I ? PitPreview.Ends.Exit : PitPreview.Ends.Entry;
            if (I<2) Pin(Paint,MapPoint(DiagramPoint(M)),I==PitEnd ? 6.f : 4.f,I==PitEnd ? T.Highlight : T.Primary);
            const TCHAR* Names[]={TEXT("Entry"),TEXT("Exit"),TEXT("Side")};
            Paint.Label(Names[I],X+496,Top-13,17,PitRow==I ? T.Highlight : T.Text,310);
            const FString Value=I==2 ? FString(Draft.PitSide<0 ? TEXT("Left") : TEXT("Right")) :
                FString::Printf(TEXT("%.1f m"),M);
            Paint.Button({X+546,Top,256,38},Value,PitRow==I);
            Paint.Button({X+496,Top,45,38},I==2 ? TEXT("<") : TEXT("-"),false);
            Paint.Button({X+807,Top,45,38},I==2 ? TEXT(">") : TEXT("+"),false);
        }
        Paint.Label(PitIssue.IsEmpty() ? FString::Printf(TEXT("From point 1    /    %.1f m along the road"),PitPreview.Length) :
                    CanClear() ? FString(TEXT("No clear straight. Apply to remove the manual pit lane.")) : PitIssue,
                    X+26,Y+325,17,PitIssue.IsEmpty() ? T.Text : T.Highlight,828);
        Paint.Label(bPad ? TEXT("D-pad  10 m    LT  1 m    LB / RB  Point    X  Use point    Y  Reset    A  Select    B  Cancel") :
            TEXT("Arrows  10 m   Shift  1 m   PgUp/PgDn  Point   Space  Use point   Del  Reset   Enter  Select   Esc  Cancel"),
            X+26,Y+355,16,T.Muted,828);
        return;
    }
    const bool bBarriers=Dialog==EDialog::Barriers;
    if (Dialog==EDialog::Paving || bBarriers)
    {
        const float X = W*.5f-440, Y = H*.5f-307;
        const FBox2 Prev{X+515,Y+15,84,38}, Next{X+768,Y+15,84,38};
        const FBox2 Course{X+28,Y+68,436,201}, Sample{X+480,Y+68,372,201};
        const auto& Path = Venue->Path;
        const int32 Count = Starts.Num()-1;
        auto ClosePaving = [&]()
        {
            Dialog = EDialog::None;
            Focus = bBarriers ? (Tool==RoadTool ? BarrierTool : Point) : FinishTool;
            SurfaceImage.Reset();
            Draft = {};
            Starts.Reset();
        };
        const auto Play = [&](EMenuCue Cue) { if (!bLost && Run.Audio) Run.Audio->MenuCue(Cue); };
        if (bModal && (bLost || bBack)) { Play(EMenuCue::Back); ClosePaving(); return; }
        const int32 OldSection=Section, OldRow=SurfaceRow, OldAction=SurfaceAction;
        const bool Click = bModal && bClick;
        bool Refresh = !SurfaceImage.IsValid();
        if (bModal && (Press(EKeys::PageUp) || Press(EKeys::Gamepad_LeftShoulder) || (Click && Prev.Has(MX,MY))))
        {
            Section=(Section+Count-1)%Count;
            Refresh=true;
        }
        if (bModal && (Press(EKeys::PageDown) || Press(EKeys::Gamepad_RightShoulder) || (Click && Next.Has(MX,MY))))
        {
            Section=(Section+1)%Count;
            Refresh=true;
        }
        Paint.Flat({0,0,W,H},FLinearColor(0,0,0,.62f));
        Paint.Rect({X,Y,880,614},T.Base);
        Paint.Label(bBarriers ? TEXT("Track barriers") : TEXT("Road surface"),X+28,Y+34,26,T.Text,420);
        Paint.Button(Prev,TEXT("Prev"),false);
        Paint.Button(Next,TEXT("Next"),false);
        Paint.Rect(Course,T.Well);
        FBox2D Bounds(ForceInit);
        for (const auto& P : Path) Bounds+=FVector2D(P.X,P.Y);
        const auto Extent=Bounds.GetSize();
        const double Scale=FMath::Min((Course.W-34.)/FMath::Max(1.,Extent.X),(Course.H-34.)/FMath::Max(1.,Extent.Y));
        auto AtPoint=[&](int32 I)
        {
            return FVector2D(Course.Centre(),Course.Mid())+
                (FVector2D(Path[I].X,Path[I].Y)-Bounds.GetCenter())*Scale;
        };
        const int32 End=Path.Num()-1, Skip=FMath::Max(1,End/350);
        auto Underpass=[&](int32 Span) { return Venue->RunoffSections.Contains(Venue->Sections[Starts[Span]]); };
        const bool bWasUnderpass=Underpass(OldSection);
        for (int32 I=0; I<End; I+=Skip)
        {
            const bool bMarked=!bBarriers && Venue->RunoffSections.Contains(Venue->Sections[I]);
            Paint.Line(AtPoint(I),AtPoint(FMath::Min(End,I+Skip)),bMarked ? T.Highlight : T.Muted,bMarked ? 4.f : 2.f);
        }
        if (Click && Course.Has(MX,MY))
        {
            double Best=1.e30;
            for (int32 I=0,J=0; I<End; ++I)
            {
                if (I==Starts[J+1]) ++J;
                const double Delta=FVector2D::DistSquared(AtPoint(I),{MX,MY});
                if (Delta<Best) { Best=Delta; Section=J; }
            }
            Refresh=true;
        }
        const int32 First=Starts[Section], Stop=Starts[Section+1], Index=Venue->Sections[First];
        auto& Knot=Draft.Points[Index];
        const int32 Step=FMath::Max(1,(Stop-First)/250);
        for (int32 I=First; I<Stop; I+=Step) Paint.Line(AtPoint(I),AtPoint(FMath::Min(Stop,I+Step)),T.Primary,5.f);
        Pin(Paint,AtPoint(First),5.f,T.Highlight);
        Paint.Label(FString::Printf(TEXT("Point %d / %d"),Index+1,Draft.Points.Num()),X+684,Y+34,17,T.Text,160,.5f);
        const double Length=Path[Stop].DistanceM-Path[First].DistanceM;
        Paint.Label(FString::Printf(TEXT("%.0f m    /    %s    Change section"),Length,bPad ? TEXT("LB / RB") : TEXT("PgUp / PgDn")),
                    Course.Centre(),Y+289,16,T.Muted,Course.W,.5f);
        if (bBarriers)
        {
            // Plot the actual contact intervals, including every reserved gap.
            // Horizontal position represents distance along the highlighted road.
            Paint.Rect(Sample,T.Well);
            Paint.Label(TEXT("Protection along the section"),Sample.Centre(),Y+92,18,T.Text,338,.5f);
            double WallMetres[2]={};
            for (int32 I=0; I<2; ++I) Paint.Flat({Sample.X+18,Y+145+I*66.f,336,12},T.Divider);
            const auto AtWall=[&](int32 I)
            {
                return float((Path[I].DistanceM-Path[First].DistanceM)*336./FMath::Max(.001,Length));
            };
            for (const auto& Wall : Venue->BendWalls())
            {
                const int32 I=(Wall.Id-2)/2, Row=Wall.Id%2;
                if (I<First || I>=Stop) continue;
                WallMetres[Row]+=2.*Wall.HalfLength;
                Paint.Flat({Sample.X+18+AtWall(I),Y+145+Row*66.f,AtWall(I+1)-AtWall(I),12},Row ? T.Highlight : T.Primary);
            }
            Paint.Label(TEXT("Start"),Sample.X+18,Y+246,15,T.Muted,100);
            Paint.Label(TEXT("End"),Sample.X+354,Y+246,15,T.Muted,100,1.f);
            Paint.Label(TEXT("Clear gaps keep roads and pits accessible"),Sample.Centre(),Y+289,16,T.Muted,Sample.W,.5f);
            if (bModal && Vertical) SurfaceRow=(SurfaceRow+Vertical+3)%3;
            const int32 Turn=bModal && bPressed ? Horizontal : 0;
            const auto& Original=D.Points[Index];
            bool bStored=false;
            for (int32 Row=0; Row<2; ++Row)
            {
                const TCHAR* Label=Row ? TEXT("Right") : TEXT("Left");
                const auto Tint=Row ? T.Highlight : T.Primary;
                Paint.Label(Label,Sample.X+18,Y+126+Row*66.f,17,Tint,85);
                Paint.Label(WallMetres[Row]>0. ? FString::Printf(TEXT("%.1f m of wall"),WallMetres[Row]) : FString(TEXT("No wall")),
                            Sample.X+354,Y+126+Row*66.f,17,T.Text,225,1.f);
                const float Top=Y+324+Row*72.f;
                Paint.Label(Label,X+28,Top+22,18,SurfaceRow==Row ? Tint : T.Text,86);
                auto& Kind=Row ? Knot.RightBarrier : Knot.LeftBarrier;
                const auto Saved=Row ? Original.RightBarrier : Original.LeftBarrier;
                // Unsupported imported types remain selectable until explicitly replaced.
                using E=ETrackBarrier;
                constexpr const TCHAR* Names[]={TEXT("Open"),TEXT("Concrete"),TEXT("Rail"),TEXT("Tyres"),
                                               TEXT("Modular"),TEXT("Foam"),TEXT("End pack"),TEXT("Auto")};
                const E Options[]={E::Auto,E::Open,E::Belted,E::Modular,Saved};
                const bool bImported=Saved==E::Concrete || Saved==E::SteelRail || Saved==E::SteelFoam || Saved==E::PitEnd;
                bStored|=bImported;
                const int32 N=bImported ? 5 : 4;
                int32 Pick=0;
                for (int32 I=0; I<N; ++I) if (Kind==Options[I]) Pick=I;
                if (SurfaceRow==Row) Pick=(Pick+Turn+N)%N;
                for (int32 I=0; I<N; ++I)
                {
                    const FBox2 Button{X+120+I*(740.f/N),Top,740.f/N-8,44};
                    if (Click && Button.Has(MX,MY)) { SurfaceRow=Row; Pick=I; }
                    Paint.Button(Button,Names[int32(Options[I])],SurfaceRow==Row && I==Pick,I==Pick);
                }
                if (Kind!=Options[Pick]) { Kind=Options[Pick]; Play(EMenuCue::Click); }
            }
            Paint.Label((D.Venue==2 ? TEXT("Tyres and modules sit 6 m from the street edge. Auto leaves the verge open.") :
                         TEXT("Walls sit 8 m from the road or behind the gravel. Auto uses the wet braking distance.")),
                        X+28,Y+479,17,T.Text,824);
            Paint.Label(bStored ? TEXT("Imported rail, concrete, foam or end packs stay on file unless replaced. They are hidden here.") :
                        TEXT("Gaps keep water, tight turns, bridge approaches and pit access clear."),X+28,Y+510,16,T.Muted,824);
            if (SurfaceRow==2 && Turn) SurfaceAction=5-SurfaceAction;
            const TCHAR* ActionLabel=SurfaceRow!=2 ? TEXT("Next") : SurfaceAction==3 ? TEXT("Apply") : TEXT("Cancel");
            Paint.Label(bPad ? FString::Printf(TEXT("D-pad    Choose      A    %s      B    Cancel"),ActionLabel) :
                        FString::Printf(TEXT("Arrows    Choose      Enter    %s      Esc    Cancel"),ActionLabel),X+28,Y+569,16,T.Muted,478);
            for (int32 I=2; I<4; ++I)
            {
                const FBox2 Button{X+540+(I-2)*160.f,Y+549,152,44};
                const bool Focused=SurfaceRow==2 && SurfaceAction==I;
                Paint.Button(Button,I==3 ? TEXT("Apply") : TEXT("Cancel"),Focused,I==3);
                if (!(Click && Button.Has(MX,MY)) && !(bModal && bEnter && Focused)) continue;
                if (I==3)
                {
                    const bool Ok=Document.SetBarriers(Draft);
                    if (Ok) { Selected=Index; Play(EMenuCue::Confirm); }
                    Report(Ok,TEXT("Barrier choices applied."));
                }
                else Play(EMenuCue::Back);
                ClosePaving();
                return;
            }
            if (bModal && bEnter && SurfaceRow<2) ++SurfaceRow;
            if (Section!=OldSection || SurfaceRow!=OldRow || SurfaceAction!=OldAction) Play(EMenuCue::Focus);
            return;
        }

        Paint.Label(TEXT("Travel up    /    Left     Centre     Right"),Sample.Centre(),Y+289,16,T.Muted,Sample.W,.5f);

        const bool Override = Knot.Paving!=ERoadFinish::Auto;
        const bool bUnderpass=Underpass(Section);
        const int32 ApplyRow=bUnderpass ? 4 : 3;
        // Changing sections never converts a focused setting into an Apply action.
        if (Section!=OldSection)
        {
            if (OldRow==(bWasUnderpass ? 4 : 3)) SurfaceRow=ApplyRow;
            else if ((OldRow==3 && !bUnderpass) || (OldRow==2 && !Override)) SurfaceRow=1;
        }
        if (bModal && Vertical)
        {
            SurfaceRow=(SurfaceRow+Vertical+ApplyRow+1)%(ApplyRow+1);
            if (!Override && SurfaceRow==2) SurfaceRow=Vertical>0 ? 3 : 1;
        }
        const int32 Nav=bModal ? Horizontal : 0;
        const bool Choose=bModal && bEnter;
        if (Click && Sample.Has(MX,MY) && Override)
        {
            const auto Strip=ERoadStrip(1+FMath::Clamp(int32(3*(MX-Sample.X)/Sample.W),0,2));
            if (Knot.Strip!=Strip) Play(EMenuCue::Click);
            Knot.Strip=Strip;
            SurfaceRow=2;
            Refresh=true;
        }
        for (int32 Row=0; Row<ApplyRow; ++Row)
        {
            const float Top=Y+(bUnderpass ? 307+Row*49 : 315+Row*62);
            Paint.Label(Row==0 ? TEXT("Whole circuit") : Row==1 ? TEXT("This section") : Row==2 ? TEXT("Strip") : TEXT("Runoff"),
                        X+28,Top+21,18,SurfaceRow==Row ? T.Highlight : T.Text,143);
            if (Row==2 && Knot.Paving==ERoadFinish::Auto)
            {
                Paint.Label(TEXT("Choose a section finish to apply a strip."),X+180,Top+21,17,T.Muted,640);
                continue;
            }
            const int32 N=Row==2 ? 4 : Row==3 ? 3 : 6;
            const int32 Current=Row==0 ? int32(Draft.Paving) : Row==1 ? int32(Knot.Paving) :
                Row==2 ? int32(Knot.Strip) : int32(Knot.Runoff);
            const float Cell=678.f/N;
            int32 New=Current;
            if (SurfaceRow==Row && Nav) New=(Current+Nav+N)%N;
            for (int32 I=0; I<N; ++I)
            {
                const FBox2 R{X+180+I*Cell,Top,Cell-6,42};
                if (Click && R.Has(MX,MY)) { SurfaceRow=Row; New=I; }
                const TCHAR* Strips[]={TEXT("Full width"),TEXT("Left"),TEXT("Centre"),TEXT("Right")};
                const TCHAR* Runoff[]={TEXT("Auto"),TEXT("Paved"),TEXT("Gravel")};
                const TCHAR* Title=Row==3 ? Runoff[I] : Row==2 ? Strips[I] :
                    Row==1 && !I ? TEXT("Inherit") : FinishLabels[I];
                Paint.Button(R,Title,SurfaceRow==Row && New==I,New==I);
            }
            if (Current!=New)
            {
                Play(EMenuCue::Click);
                if (Row==0) Draft.Paving=ERoadFinish(New);
                else if (Row==2) Knot.Strip=ERoadStrip(New);
                else if (Row==3) Knot.Runoff=ETrackRunoff(New);
                else
                {
                    Knot.Paving=ERoadFinish(New);
                    if (!New) Knot.Strip=ERoadStrip::Full;
                }
                if (Row!=3) Refresh=true;
            }
        }
        if (SurfaceRow==ApplyRow) SurfaceAction=(SurfaceAction+Nav+4)%4;
        const TCHAR* Buttons[]={TEXT("Shuffle repairs"),TEXT("Shuffle look"),TEXT("Cancel"),TEXT("Apply")};
        Paint.Flat({X+28,Y+502,824,1},T.Divider);
        const TCHAR* Hint=bUnderpass ? TEXT("Underpass runoff affects both sides. Gravel tapers to pavement under the bridge.") :
            !Venue->RunoffSections.IsEmpty() ? TEXT("Select a highlighted approach to edit underpass runoff. Other bends use Auto.") :
            TEXT("Repairs move wet-grip patches. Look only changes the finish.");
        Paint.Label(Hint,X+28,Y+527,16,T.Muted,820);
        for (int32 I=0; I<4; ++I)
        {
            const FBox2 R{X+28+I*210,Y+549,194,44};
            const bool Focused=SurfaceRow==ApplyRow && SurfaceAction==I;
            Paint.Button(R,Buttons[I],Focused,I==3);
            if (!(Click && R.Has(MX,MY)) && !(Choose && Focused)) continue;
            SurfaceRow=ApplyRow;
            SurfaceAction=I;
            if (I==0) ++Draft.PatchSeed;
            if (I==1) ++Draft.DressingSeed;
            if (I>=2)
            {
                if (I==3)
                {
                    const bool Changed=Document.SetPaving(Draft);
                    if (Changed) { Selected=Index; Play(EMenuCue::Confirm); }
                    Report(Changed,TEXT("Surface applied."));
                }
                else Play(EMenuCue::Back);
                ClosePaving();
                return;
            }
            Play(EMenuCue::Click);
            Refresh=true;
        }
        if (Choose && SurfaceRow!=ApplyRow)
        {
            ++SurfaceRow;
            if (SurfaceRow==2 && Knot.Paving==ERoadFinish::Auto) ++SurfaceRow;
        }
        if (Section!=OldSection || SurfaceRow!=OldRow || SurfaceAction!=OldAction) Play(EMenuCue::Focus);
        if (Refresh)
        {
            // Match the tagged swatch dimensions and bottom-to-top orientation.
            constexpr int32 Across=120, Along=160;
            TArray<FColor> Pixels;
            Pixels.SetNumUninitialized(Across*Along);
            for (int32 J=0; J<Along; ++J)
            {
                const auto P=Venue->Sample(Path[First].DistanceM+(J+.5)*Length/Along);
                for (int32 I=0; I<Across; ++I)
                {
                    const auto Finish=Draft.Finish(Index,P.Y,FMath::RadiansToDegrees(P.BankRad),P.DistanceM,2.*(I+.5)/Across-1.);
                    const double Tone[]={.34,.34,.21,.48,.17,.70};
                    double Grey=Tone[int32(Finish)];
                    if (Finish==ERoadFinish::Concrete && (I==Across/2 ||
                        std::abs(std::remainder(P.DistanceM,6.))<FMath::Min(.5,.5*Length/Along))) Grey-=.24;
                    Grey+=((I*73+J*47+I*J*31+Draft.Dressing())%17-8)*.003;
                    const uint8 V=uint8(255.*Grey);
                    Pixels[(Along-J-1)*Across+I]=FColor(V,V,V+4);
                }
            }
            SurfaceImage.Reset(UTexture2D::CreateTransient(Across,Along,PF_B8G8R8A8,NAME_None,
                TConstArrayView64<uint8>(reinterpret_cast<const uint8*>(Pixels.GetData()),Pixels.Num()*4)));
            if (SurfaceImage.IsValid()) SurfaceImage->UpdateResource();
        }
        if (SurfaceImage.IsValid()) HUD.DrawTexture(SurfaceImage.Get(),Sample.X*S,Sample.Y*S,Sample.W*S,Sample.H*S,0,0,1,1);
        for (int32 I=1; I<=2; ++I)
            Paint.Flat({Sample.X+I*Sample.W/3,Sample.Y,1,Sample.H},FLinearColor(1.f,1.f,1.f,.4f));
        const int32 Strip=Knot.Paving==ERoadFinish::Auto ? 0 : int32(Knot.Strip);
        const float Left=Sample.X+(Strip ? (Strip-1)*Sample.W/3 : 0), WidthPx=Strip ? Sample.W/3 : Sample.W;
        for (float L : {Left,Left+WidthPx-3}) Paint.Flat({L,Sample.Y,3,Sample.H},T.Primary);
        for (float Top : {Sample.Y,Sample.Y+Sample.H-3}) Paint.Flat({Left,Top,WidthPx,3},T.Primary);
        return;
    }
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
            if (Run.Audio) Run.Audio->MenuCue(EMenuCue::Confirm);
            Report(true,TEXT("Opened ")+Files[FileIndex]);
            ResetView();
        }
        return;
    }
    Paint.Label(bLibrary ? TEXT("Open a saved circuit") : TEXT("Discard unsaved changes?"),X+24,Y+35,24,T.Text,460);
    if (bModal && bBack)
    {
        if (Run.Audio) Run.Audio->MenuCue(EMenuCue::Back);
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
            const int32 NextFile = FMath::Clamp(FileIndex+Vertical+Wheel+Page*PageSize,0,Files.Num()-1);
            if (NextFile!=FileIndex && Run.Audio) Run.Audio->MenuCue(EMenuCue::Focus);
            FileIndex = NextFile;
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
        if (bModal && bClick && Cancel.Has(MX,MY))
        {
            if (Run.Audio) Run.Audio->MenuCue(EMenuCue::Back);
            Dialog = EDialog::None;
        }
        if (bPick)
        {
            Dialog = EDialog::Open;
            bAccept = false;
            if (!Document.Dirty()) Confirm();
            else if (Run.Audio) Run.Audio->MenuCue(EMenuCue::Click);
        }
    }
    else
    {
        Paint.Label(TEXT("Saved copies stay unchanged."),X+24,Y+83,18,T.Muted,460);
        const FBox2 Keep{X+24,Y+133,217,46}, Discard{X+254,Y+133,230,46};
        if (bModal && (Vertical || Horizontal))
        {
            bAccept = !bAccept;
            if (Run.Audio) Run.Audio->MenuCue(EMenuCue::Focus);
        }
        Paint.Button(Keep,TEXT("Keep editing"),!bAccept);
        Paint.Button(Discard,TEXT("Discard changes"),bAccept);
        if (bModal && (bEnter || (bClick && (Keep.Has(MX,MY) || Discard.Has(MX,MY)))))
        {
            if (bEnter ? bAccept : Discard.Has(MX,MY)) Confirm();
            else
            {
                if (Run.Audio) Run.Audio->MenuCue(EMenuCue::Back);
                Dialog = EDialog::None;
            }
        }
    }
}
}
