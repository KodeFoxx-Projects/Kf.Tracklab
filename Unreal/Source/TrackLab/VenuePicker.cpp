#include "TrackLabGameMode.h"
#include "TrackLabDrive.h"
#include "TrackLabAudio.h"
#include "TrackLabTheme.h"
#include "CanvasStroke.h"
#include "VenueCatalogue.inl"
#include "CanvasItem.h"
#include "Engine/Canvas.h"
#include "Engine/Texture2D.h"
#include "GameFramework/PlayerController.h"
#include "GlobalRenderResources.h"
#include "ImageUtils.h"
#include "InputCoreTypes.h"
#include "Misc/Paths.h"

namespace
{
using namespace TrackLab::Venues;
constexpr int32 VenueColumns=7;
constexpr int32 LayoutColumns=3;
constexpr int32 SiteCount=UE_ARRAY_COUNT(Sites);
constexpr int32 CardAction=4;
constexpr int32 WorkshopAction=CardAction+SiteCount;

int32 Playable(const FRoute& Route)
{
    if (FCString::Strcmp(Route.Id,TEXT("Indy"))==0) return 0;
    if (FCString::Strcmp(Route.Id,TEXT("GP"))==0) return 1;
    return INDEX_NONE;
}

FString Numbers(const FRoute& Route)
{
    if (Route.bFreeDrive) return Route.Caption;
    return FString::Printf(TEXT("%.3f km   ·   %d turns   ·   %.1f m"),Route.LengthM*.001,Route.Turns,Route.WidthM);
}

FString ShortName(const FVenue& Site)
{
    if (FCString::Strcmp(Site.Key,TEXT("daytona"))==0) return TEXT("Daytona");
    if (FCString::Strcmp(Site.Key,TEXT("indianapolis"))==0) return TEXT("Indianapolis");
    return Site.Name;
}
}

// Slot 0 opens, 1 backs out, 2/3 turn pages, 4 and up select visible cards.
// Keyboard, controller and the regular Session_ mouse hit boxes enter here.
void ATrackLabHUD::VenueAction(ATrackLabDrive& Run,int32 Slot)
{
    using namespace TrackLab::Venues;
    const auto Cue=[&](TrackLab::EMenuCue Signal) { if (Run.Audio) Run.Audio->MenuCue(Signal); };
    MenuRow=2;
    if (Slot==0)
    {
        Cue(TrackLab::EMenuCue::Click);
        VenueIndex=0;
        VenueLayout=INDEX_NONE;
        bVenueDetail=false;
        if (Run.bCircuit)
            for (int32 I=0; I<SiteCount; ++I)
                if (Playable(Routes[Sites[I].First])==0) { VenueIndex=I; break; }
        return;
    }
    if (VenueIndex==INDEX_NONE) return;
    if (Slot==1)
    {
        Cue(TrackLab::EMenuCue::Back);
        if (bVenueDetail) bVenueDetail=false;
        else if (VenueLayout!=INDEX_NONE) VenueLayout=INDEX_NONE;
        else VenueIndex=INDEX_NONE;
        return;
    }
    if (VenueLayout==INDEX_NONE)
    {
        if (Slot<CardAction || Slot-CardAction>=SiteCount) return;
        Cue(TrackLab::EMenuCue::Click);
        VenueIndex=Slot-CardAction;
        VenueLayout=Run.bCircuit && Run.Route.bGP && Playable(Routes[Sites[VenueIndex].First])==0 ? 1 : 0;
        return;
    }
    const auto& Site=Sites[VenueIndex];
    if (Slot==WorkshopAction)
    {
        if (!bVenueDetail) return;
        const auto& Route=Routes[Site.First+VenueLayout];
        if (TrackLab::FTrackDocument::StockMode(Route.Id)==TrackLab::FTrackDocument::EStock::None) return;
        Cue(TrackLab::EMenuCue::Click);
        if (Workshop.HasUnsavedChanges()) Workshop.bOpen=true;
        else Workshop.OpenStock(Route.Id);
        return;
    }
    if (Slot<CardAction)
    {
        Cue(TrackLab::EMenuCue::Focus);
        // Keep the new route visibly focused while the pointer rests on Next or Previous.
        bPointer=false;
        const int32 Step=Slot==2 ? -1 : 1;
        if (!bVenueDetail && Site.Count>LayoutColumns)
        {
            const int32 Pages=(Site.Count+LayoutColumns-1)/LayoutColumns;
            VenueLayout=((VenueLayout/LayoutColumns+Step+Pages)%Pages)*LayoutColumns;
        }
        else VenueLayout=(VenueLayout+Step+Site.Count)%Site.Count;
        return;
    }
    if (Slot-CardAction>=Site.Count) return;
    VenueLayout=Slot-CardAction;
    const int32 Wanted=Playable(Routes[Site.First+VenueLayout]);
    Cue(Wanted==INDEX_NONE ? TrackLab::EMenuCue::Click : TrackLab::EMenuCue::Confirm);
    if (Wanted==INDEX_NONE)
    {
        bVenueDetail=!bVenueDetail;
        return;
    }
    const int32 Current=Run.bCircuit ? (Run.Route.bGP ? 1 : 0) : 2;
    VenueIndex=VenueLayout=INDEX_NONE;
    bVenueDetail=false;
    if (Current!=Wanted)
    {
        bStarted=false;
        Run.SelectLayout((Current+1)%3==Wanted ? 1 : -1);
    }
}

void ATrackLabHUD::DrawVenues(ATrackLabDrive& Run,int32 SlotBase)
{
    using namespace TrackLab::Venues;
    const auto Press=[&](const FKey& Key) { return PlayerOwner->WasInputKeyJustPressed(Key); };
    if (!bOptionsVisible)
    {
        if (Press(EKeys::Escape) || Press(EKeys::Gamepad_FaceButton_Right) ||
            Press(EKeys::Gamepad_Special_Right) || Press(EKeys::RightMouseButton))
        {
            VenueAction(Run,1);
            if (VenueIndex==INDEX_NONE) return;
        }
        else if (bVenueDetail && (Press(EKeys::E) || Press(EKeys::Gamepad_FaceButton_Left)))
            VenueAction(Run,WorkshopAction);
        else if (Press(EKeys::Enter) || Press(EKeys::Gamepad_FaceButton_Bottom))
        {
            VenueAction(Run,CardAction+(VenueLayout==INDEX_NONE ? VenueIndex : VenueLayout));
            if (VenueIndex==INDEX_NONE) return;
        }
        else
        {
            const bool bBackTab=PlayerOwner->IsInputKeyDown(EKeys::LeftShift) || PlayerOwner->IsInputKeyDown(EKeys::RightShift);
            const bool bNext=Press(EKeys::PageDown) || Press(EKeys::Gamepad_RightShoulder) || Press(EKeys::MouseScrollDown);
            const bool bPrev=Press(EKeys::PageUp) || Press(EKeys::Gamepad_LeftShoulder) || Press(EKeys::MouseScrollUp);
            const bool bGrid=VenueLayout==INDEX_NONE;
            const int32 Count=bGrid ? SiteCount : Sites[VenueIndex].Count;
            int32& Focus=bGrid ? VenueIndex : VenueLayout;
            const int32 Previous=Focus;
            int32 Step=0;
            if (Press(EKeys::Left) || Press(EKeys::Gamepad_DPad_Left) || PadStep==3) Step=-1;
            else if (Press(EKeys::Right) || Press(EKeys::Gamepad_DPad_Right) || PadStep==4) Step=1;
            else if (Press(EKeys::Up) || Press(EKeys::Gamepad_DPad_Up) || PadStep==1) Step=bGrid ? -VenueColumns : -1;
            else if (Press(EKeys::Down) || Press(EKeys::Gamepad_DPad_Down) || PadStep==2) Step=bGrid ? VenueColumns : 1;
            else if (Press(EKeys::Tab)) Step=bBackTab ? -1 : 1;
            if (Press(EKeys::Home)) Focus=0;
            else if (Press(EKeys::End)) Focus=Count-1;
            else if (bNext || bPrev)
            {
                if (bGrid) Focus=(Focus+Count+(bNext ? VenueColumns : -VenueColumns))%Count;
                else VenueAction(Run,bNext ? 3 : 2);
                bPointer=false;
            }
            else if (Step)
            {
                Focus=(Focus+Step+Count)%Count;
                if (!bGrid && Playable(Routes[Sites[VenueIndex].First+Focus])!=INDEX_NONE) bVenueDetail=false;
            }
            if (Focus!=Previous && Run.Audio) Run.Audio->MenuCue(TrackLab::EMenuCue::Focus);
        }
    }

    const auto& T=TrackLab::Theme(ThemeIndex);
    const auto& Site=Sites[VenueIndex];
    const bool bGrid=VenueLayout==INDEX_NONE;
    const float S=FMath::Min(Canvas->SizeX/1180.f,Canvas->SizeY/738.f);
    const float X=(Canvas->SizeX-1144*S)*.5f,Y=(Canvas->SizeY-614*S)*.5f+20*S;
    float MX=-1.f,MY=-1.f;
    const bool bMouse=!bOptionsVisible && bPointer && PlayerOwner->GetMousePosition(MX,MY);
    MX=(MX-X)/S; MY=(MY-Y)/S;
    auto Box=[&](float U,float V,float W,float H,float R,FLinearColor C)
    {
        RoundPanel(X+U*S,Y+V*S,W*S,H*S,R*S,C);
    };
    auto Label=[&](const FString& Text,float U,float V,float Px,FLinearColor Ink,float Width,float Align=0.f,bool Bold=false)
    {
        Type(Text,X+U*S,Y+V*S,Px*S,Ink,Width*S,Align,Bold);
    };
    auto Hit=[&](int32 Action,float U,float V,float W,float H)
    {
        if (!bOptionsVisible)
            AddHitBox({X+U*S,Y+V*S},{W*S,H*S},FName(*FString::Printf(TEXT("Session_%d"),2*(SlotBase+Action))),true);
        return bMouse && MX>=U && MX<U+W && MY>=V && MY<V+H;
    };
    auto Button=[&](int32 Action,float U,float V,float W,const TCHAR* Caption)
    {
        const bool bHot=Hit(Action,U,V,W,40);
        Box(U,V,W,40,9,bHot ? T.Active : T.Hover);
        Label(Caption,U+W*.5f,V+20,17,T.Text,W-12,.5f,true);
    };
    const auto Tint=[](const FRoute& R){ return FLinearColor::FromSRGBColor(FColor(0xff000000u|R.Tint)); };
    // Two decodes at most on a cold frame. The vector route is always available.
    // Indexes come from the compiled public table, never from a profile or save.
    int32 Budget=2;
    auto Art=[&](int32 Index,float U,float V,float W,float H,bool bFocus,bool bSmall)
    {
        const auto& R=Routes[Index];
        const float CX=X+(U+W*.5f)*S,CY=Y+(V+H*.5f)*S;
        const auto Ink=Tint(R);
        if (R.bFreeDrive)
        {
            Box(U,V,W,H,0,FLinearColor(.019f,.04f,.068f));
            const float Radius=H*.37f;
            for (float D : {0.f,3.f,.32f*Radius,.32f*Radius+2.f})
                Box(U+W*.5f-Radius+D,V+H*.5f-Radius+D,2*(Radius-D),2*(Radius-D),Radius-D,
                    D==0.f || D==.32f*Radius ? Ink : T.Well);
            Label(TEXT("FREE DRIVE"),U+W*.5f,V+H*.5f,15,FLinearColor::White,Radius*1.1f,.5f,true);
            return;
        }
        if (Budget && !VenueCards.Contains(Index))
        {
            const FString Folder=FPlatformProperties::RequiresCookedData() ?
                FPaths::ProjectContentDir()/TEXT("CircuitCards") : FPaths::ProjectDir()/TEXT("../Assets/CircuitCards");
            UTexture2D* Image=FImageUtils::ImportFileAsTexture2D(Folder/R.Card);
            VenueCards.Add(Index,Image);
            --Budget;
        }
        if (UTexture2D* Texture=VenueCards.FindRef(Index))
        {
            const float Fill=FMath::Max(W*.5f,H)*(bFocus ? 1.04f : 1.f);
            const float DU=W/(2*Fill),DV=H/Fill;
            DrawTexture(Texture,X+U*S,Y+V*S,W*S,H*S,(1-DU)*.5f,(1-DV)*.5f,DU,DV);
        }
        else Box(U,V,W,H,0,FLinearColor(.019f,.04f,.068f));
        if (R.Count<3) return;
        const auto* P=Points+R.First;
        auto Pos=[&](int32 J){return FVector2D(P[J].X,P[J].Y);};
        FBox2D Bounds(ForceInit);
        for (int32 J=0;J<R.Count;++J) Bounds+=Pos(J);
        const FVector2D Size=Bounds.GetSize();
        const float Border=bSmall ? 7.f : 14.f, Cap=bSmall ? 0.f : 22.f;
        const double Scale=S*FMath::Min((W-2*Border)/FMath::Max(1.,Size.X),(H-2*Border-Cap)/FMath::Max(1.,Size.Y));
        const FVector2D Start=FVector2D(CX,CY+Cap*S*.5f)-Bounds.GetCenter()*Scale;
        const float Thick=bSmall ? 2.5f : 4.f;
        const FLinearColor Dark(.002f,.006f,.020f);
        const FLinearColor Trace=bFocus ? Ink : FLinearColor::White;
        FCanvasTriangleItem Lines(FCanvasUVTri{},GWhiteTexture);
        Lines.BlendMode=SE_BLEND_Translucent;
        Lines.TriangleList.Reset(2);
        auto Tri=[&](FVector2D A,FVector2D B,FVector2D C,FLinearColor CA,FLinearColor CB,FLinearColor CC)
        {
            auto& L=Lines.TriangleList.AddDefaulted_GetRef();
            L.V0_Pos=A; L.V1_Pos=B; L.V2_Pos=C;
            L.V0_Color=CA; L.V1_Color=CB; L.V2_Color=CC;
        };
        const FVector2D TL(X+U*S,Y+V*S),BR(X+(U+W)*S,Y+(V+H)*S);
        const auto Top=Dark.CopyWithNewOpacity(.09f),Bottom=Dark.CopyWithNewOpacity(.67f);
        Tri(TL,FVector2D(BR.X,TL.Y),BR,Top,Top,Bottom);
        Tri(TL,BR,FVector2D(TL.X,BR.Y),Top,Bottom,Bottom);
        Canvas->DrawItem(Lines);
        auto At=[&](int32 J){ return Start+Pos(J)*Scale; };
        TrackLab::StrokeLoop(Canvas->Canvas,R.Count-1,(Thick+(bSmall ? 2.6f : 4.f))*S,At,[&](int32){ return Dark; });
        TrackLab::StrokeLoop(Canvas->Canvas,R.Count-1,Thick*S,At,[&](int32){ return Trace; });
        const FVector2D Pin=Start+Pos(0)*Scale;
        for (int32 Pass=0; Pass<2; ++Pass)
        {
            const float Rad=S*(Thick+(Pass ? .4f : 1.8f));
            RoundPanel(Pin.X-Rad,Pin.Y-Rad,2*Rad,2*Rad,Rad,Pass ? (bFocus ? FLinearColor::White : Ink) : Dark);
        }
        if (bFocus) Box(U,V+H-3,W,3,0,Ink);
    };

    DrawRect(FLinearColor(0,0,0,.59f),0,0,Canvas->SizeX,Canvas->SizeY);
    Box(0,7,1144,614,23,FLinearColor(0,0,0,.24f));
    Box(0,0,1144,614,23,T.Base);
    Button(1,24,17,93,TEXT("Back"));
    RaceType(bGrid ? TEXT("CIRCUITS") : Site.Name, X+142*S,Y+36*S,34*S,T.Text,625*S);
    Label(bGrid ? FString::Printf(TEXT("%d venues   /   %d layouts"),SiteCount,int32(UE_ARRAY_COUNT(Routes))) :
        FString(Site.Location),1119,37,17,T.Highlight,350,1,true);
    Box(24,70,1096,1,0,T.Divider);
    if (bGrid)
    {
        int32 Hot=VenueIndex;
        for (int32 I=0;I<SiteCount;++I)
        {
            const auto& V=Sites[I];
            const auto& Main=Routes[V.First];
            const float U=24+158*(I%VenueColumns),Top=88+134*(I/VenueColumns);
            const bool Hover=Hit(CardAction+I,U,Top,148,123);
            if (Hover) Hot=I;
            const bool Focus=Hover || (!bMouse && I==VenueIndex);
            if (Focus) Box(U-3,Top-3,154,129,12,T.Highlight);
            Box(U,Top,148,123,10,Focus ? T.Active : T.Surface);
            Art(V.First,U+4,Top+4,140,70,Focus,true);
            Label(ShortName(V),U+9,Top+89,17,T.Text,130,0,true);
            const bool bPlay=Playable(Main)!=INDEX_NONE;
            const FString Info=bPlay ? TEXT("2 playable") : V.Count==1 ? FString::Printf(TEXT("%.3f km"),Main.LengthM*.001) :
                FString::Printf(TEXT("%d layouts"),V.Count);
            Label(Info,U+9,Top+109,15,bPlay ? T.Highlight : T.Muted,130,0,bPlay);
        }
        const auto& Chosen=Sites[Hot];
        Label(Chosen.Name,25,515,23,T.Text,658,0,true);
        Label(Chosen.Location,1119,515,16,T.Muted,390,1,true);
        Label(Playable(Routes[Chosen.First])==INDEX_NONE ? TEXT("Preview only") :
              TEXT("Brands Hatch Indy and GP are playable."),25,544,17,T.Muted,1060);
    }
    else
    {
        const int32 Page=VenueLayout/LayoutColumns, Begin=bVenueDetail ? VenueLayout : Page*LayoutColumns;
        const int32 Count=bVenueDetail ? 1 : FMath::Min(LayoutColumns,Site.Count-Begin);
        const float W=bVenueDetail ? 740.f : 352.f;
        const float H=bVenueDetail ? 315.f : 166.f;
        Label(Site.Count==1 ? Routes[Site.First].Caption : Site.Note,24,97,18,T.Muted,1096);
        for (int32 I=0;I<Count;++I)
        {
            const int32 Id=Begin+I,Index=Site.First+Id;
            const auto& R=Routes[Index];
            const float U=(1144-(W+18)*Count+18)*.5f+I*(W+18),Top=126;
            const bool Hover=Hit(CardAction+Id,U,Top,W,362);
            const bool Focus=Hover || (!bMouse && Id==VenueLayout);
            if (Focus) Box(U-3,Top-3,W+6,368,15,T.Highlight);
            Box(U,Top,W,362,13,Focus ? T.Active : T.Surface);
            Art(Index,U+5,Top+5,W-10,H,Focus,false);
            const int32 Choice=Playable(R);
            const bool bPlay=Choice!=INDEX_NONE;
            const bool bSelected=bPlay && Run.bCircuit && (Choice==int32(Run.Route.bGP));
            const auto Banner=FLinearColor(.004f,.008f,.025f,.92f);
            Box(U+5,Top+5,143,25,0,Banner);
            Label(FString::Printf(TEXT("%02d   %s"),Id+1,bPlay ? TEXT("PLAYABLE") : TEXT("PREVIEW ONLY")),
                U+14,Top+17,14,FLinearColor::White,127,0,true);
            FString Name=R.Name;
            Name.RemoveFromStart(TEXT("Indianapolis "));
            if (bVenueDetail)
            {
                Label(Name,U+16,Top+340,19,T.Text,350,0,true);
                Label(Numbers(R),U+W-16,Top+340,17,T.Muted,350,1);
            }
            else
            {
                Label(Name,U+17,Top+205,22,T.Text,W-34,0,true);
                Label(Numbers(R),U+17,Top+235,17,T.Muted,W-34);
                if (Site.Count>1 && !R.bFreeDrive) Label(R.Caption,U+17,Top+265,17,T.Muted,W-34);
                Box(U+16,Top+298,W-32,47,9,bPlay ? T.Primary : T.Hover);
                Label(bPlay ? (bSelected ? TEXT("Selected") : TEXT("Use layout")) : TEXT("View layout"),
                      U+W*.5f,Top+322,18,bPlay ? T.OnPrimary : T.Text,W-40,.5f,true);
            }
        }
        if (Site.Count>1)
        {
            const bool bPages=!bVenueDetail && Site.Count>LayoutColumns;
            const int32 Step=bPages ? Page+1 : VenueLayout+1;
            const int32 Total=bPages ? (Site.Count+LayoutColumns-1)/LayoutColumns : Site.Count;
            Button(2,788,508,109,TEXT("Previous"));
            Label(FString::Printf(TEXT("%d / %d"),Step,Total),953,528,17,T.Text,95,.5f,true);
            Button(3,1009,508,111,TEXT("Next"));
        }
        using EStock=TrackLab::FTrackDocument::EStock;
        const auto Mode=bVenueDetail ? TrackLab::FTrackDocument::StockMode(Routes[Site.First+VenueLayout].Id) : EStock::None;
        if (Mode!=EStock::None)
        {
            const bool bDirty=Workshop.HasUnsavedChanges();
            const bool bLocked=Mode==EStock::Inspect;
            const TCHAR* Action=bDirty ? TEXT("Resume draft") : bLocked ? TEXT("Inspect copy") : TEXT("Edit copy");
            const FString Title=FString(bUsingPad ? TEXT("X    ") : TEXT("E    "))+Action;
            Button(WorkshopAction,24,508,190,*Title);
            Label(bDirty ? TEXT("Save or revert your Workshop draft before opening this road.") :
                bLocked ? TEXT("Custom pit lane protects this road from geometry edits.") :
                TEXT("Workshop copy with original road data. Scenery is simplified."),
                230,528,17,T.Muted,536);
        }
        else if (bVenueDetail && Site.Count>1) Label(Routes[Site.First+VenueLayout].Caption,25,528,17,T.Text,740);
        else if (Playable(Routes[Site.First])==INDEX_NONE)
            Label(TEXT("Preview only    /    Driving is available at Brands Hatch."),25,528,17,T.Muted,740);
        else Label(TEXT("Choose a layout, then start from the main menu."),25,528,17,T.Muted,740);
    }
    Box(24,564,1096,1,0,T.Divider);
    Label(bUsingPad ? TEXT("Stick or D-pad    Choose       A    Select       B    Back       LB / RB    Browse") :
          TEXT("Arrows    Choose       Enter    Select       Esc    Back       PgUp / PgDn    Browse"),
          25,590,16,T.Muted,686);
    if (bGrid || FCString::Strcmp(Site.Key,TEXT("brands-hatch"))==0 || FCString::Strcmp(Site.Key,TEXT("donington"))==0)
        Label(TEXT("© OpenStreetMap contributors   ·   openstreetmap.org/copyright"),1119,590,14,T.Muted,405,1);
}
