#include "TrackLabGameMode.h"
#include "TrackLabDrive.h"
#include "TrackLabTheme.h"
#include "Engine/Canvas.h"
#include "GameFramework/PlayerController.h"
#include "InputCoreTypes.h"
#include "Misc/App.h"

void ATrackLabHUD::ReadDiagnosticInput(bool bHasCar)
{
    if (bOptionsVisible || (!FApp::HasFocus() && !FApp::IsUnattended()))
    {
        bPageOnRelease=false;
        return;
    }
    const auto Press = [this](const FKey& Key) { return PlayerOwner->WasInputKeyJustPressed(Key); };
    const FKey& Left=EKeys::Gamepad_LeftThumbstick;
    const FKey& Right=EKeys::Gamepad_RightThumbstick;
    const bool bLeft=PlayerOwner->IsInputKeyDown(Left), bRight=PlayerOwner->IsInputKeyDown(Right);
    if (Press(EKeys::F6) || (bLeft && Press(Right)) || (bRight && Press(Left)))
    {
        bDiagnosticsVisible=!bDiagnosticsVisible;
        bImpactView=bPageOnRelease=false;
        return;
    }
    if (!bHasCar || !bDiagnosticsVisible) return;
    // R3 can be the first half of the two-stick shortcut. Wait for a
    // solitary release before changing pages, regardless of press order.
    if (Press(Right)) bPageOnRelease=true;
    if (bLeft || Press(Left)) bPageOnRelease=false;
    if (Press(EKeys::I) || (bPageOnRelease && PlayerOwner->WasInputKeyJustReleased(Right)))
        bImpactView=!bImpactView;
    if (!bRight) bPageOnRelease=false;
}

void ATrackLabHUD::DrawImpactDiagnostics(const ATrackLabDrive& Run)
{
    using namespace TrackLab;
    const auto& T=Theme(ThemeIndex);
    // Match the overview. Keep the timing tower and the road centre clear.
    const float S=FMath::Min3(Canvas->SizeX/1160.f,Canvas->SizeY/590.f,2.f);
    const float X=Canvas->SizeX-494*S, Y=70*FMath::Max(1.f,S);
    const FLinearColor Detail=FMath::Lerp(T.Muted,T.Text,.78f);
    const auto Text=[&](const FString& Value,float U,float V,float Width,bool bStrong=false,float Align=0.f)
    {
        Type(Value,X+U*S,Y+V*S,16*S,bStrong ? T.Text : Detail,Width*S,Align,bStrong);
    };
    RoundPanel(X,Y,474*S,374*S,14*S,T.Base.CopyWithNewOpacity(.8f));
    Text(TEXT("Impact and suspension"),14,21,199,true);
    Text(bUsingPad ? TEXT("R3  Overview    L3 + R3  Close") : TEXT("I  Overview    F6  Close"),460,21,238,false,1.f);
    const auto& Car=Run.Car;
    const bool bWing=Car.Chassis==ERaceModel::Vela;
    const TCHAR* Axles[]={TEXT("Front L"),TEXT("Front R"),TEXT("Rear L"),TEXT("Rear R")};
    const TCHAR* Labels[]={TEXT("Suspension"),TEXT("Travel mm"),TEXT("Rim rpm"),TEXT("Load kN"),
        TEXT("Drag N"),TEXT("Crush mm"),TEXT("Panel"),bWing ? TEXT("Wing") : TEXT("Lamp")};
    for (int32 J=0; J<8; ++J)
    {
        const float V=74.f+24.f*J;
        if (J%2==0) RoundPanel(X+8*S,Y+(V-12)*S,458*S,24*S,6*S,T.Surface.CopyWithNewOpacity(.23f));
        Text(Labels[J],14,V,108);
    }
    bool bLost=false;
    for (int32 I=0; I<4; ++I)
    {
        const auto& W=Car.Wheels[I];
        const bool bOff=W.bWheelReleased;
        bLost |= bOff;
        const float U=168.f+82.f*I;
        const auto Cell=[&](int32 J,const FString& Value)
        {
            Text(Value,U,74.f+24.f*J,78,true,.5f);
        };
        Text(Axles[I],U,49,78,false,.5f);
        Cell(0,W.Parts.Suspension==ESuspensionStage::Broken ? TEXT("Broken") :
               W.Parts.Suspension==ESuspensionStage::Bent ? TEXT("Bent") : TEXT("OK"));
        Cell(1,bOff ? TEXT("-") : FString::Printf(TEXT("%+.0f"),W.TravelM*1000.));
        Cell(2,bOff ? TEXT("Lost") : FString::Printf(TEXT("%.0f"),W.RimMps*30./(UE_DOUBLE_PI*Car.Spec.WheelRadius)));
        Cell(3,FString::Printf(TEXT("%.2f"),(bOff ? W.Ground.LoadN : W.LoadN)*.001));
        Cell(4,FString::Printf(TEXT("%.0f"),bOff ? W.Ground.DragN : W.HubDragN));
        Cell(5,FString::Printf(TEXT("%.0f"),W.Zone.CrushM*1000.));
        Cell(6,W.Parts.Panel==EPanelStage::Detached ? TEXT("Lost") :
               W.Parts.Panel==EPanelStage::Hanging ? TEXT("Hanging") : TEXT("Seated"));
        Cell(7,W.Parts.Lamp==ELampStage::Detached ? TEXT("Lost") :
               W.Parts.Lamp==ELampStage::Failed ? (bWing ? TEXT("Bent") : TEXT("Failed")) : TEXT("OK"));
    }
    Text(bLost ? TEXT("Lost wheel columns show floor load and drag.") :
                 TEXT("Load at tyre contact. Drag at the hub."),14,268,446);
    RoundPanel(X+8*S,Y+286*S,458*S,80*S,8*S,T.Well.CopyWithNewOpacity(.3f));
    const auto& Hit=Run.LastImpact;
    if (Hit.Time<0.)
    {
        Text(TEXT("No impact recorded"),237,326,430,false,.5f);
        return;
    }
    Text(FString::Printf(TEXT("Hit frame   %.1f s ago"),Run.Elapsed-Hit.Time),16,302,188,true);
    Text(TEXT("Normal"),266,302,112,false,.5f);
    Text(TEXT("Friction"),396,302,112,false,.5f);
    Text(TEXT("Impulse N s"),16,326,188);
    Text(TEXT("Loss kJ"),16,350,188);
    Text(FString::Printf(TEXT("%.0f"),Hit.NormalNs),266,326,112,true,.5f);
    Text(FString::Printf(TEXT("%.0f"),Hit.FrictionNs),396,326,112,true,.5f);
    Text(FString::Printf(TEXT("%.2f"),Hit.NormalJ*.001),266,350,112,true,.5f);
    Text(FString::Printf(TEXT("%.2f"),Hit.FrictionJ*.001),396,350,112,true,.5f);
}
