#if WITH_DEV_AUTOMATION_TESTS

#include "TrackDocument.h"
#include "VenueCatalogue.inl"
#include "HAL/FileManager.h"
#include "Misc/AutomationTest.h"
#include "Misc/FileHelper.h"
#include "Misc/Paths.h"
#include "Misc/ScopeExit.h"

IMPLEMENT_SIMPLE_AUTOMATION_TEST(FTrackLabDocumentTest, "TrackLab.Editor.Document",
    EAutomationTestFlags_ApplicationContextMask | EAutomationTestFlags::ProductFilter)

bool FTrackLabDocumentTest::RunTest(const FString&)
{
    using namespace TrackLab;
    for (const auto& Route : Venues::Routes)
    {
        FTrackDocument Scratch;
        const bool bKnown = FTrackDocument::HasStock(Route.Id);
        if (Route.bFreeDrive)
        {
            TestTrue(Route.Name,!bKnown && !Scratch.OpenStock(Route.Id));
            continue;
        }
        if (!TestTrue(Route.Name,bKnown && Scratch.OpenStock(Route.Id) &&
            Scratch.Get().Name==Route.Name && !Scratch.Dirty() && !Scratch.CanUndo() && Scratch.Get().Points.Num()>=3)) continue;
        const auto Original = Scratch.Get();
        TestTrue(Route.Name,Scratch.SetWidth(Original.Width+.1) && Scratch.Dirty() && !Scratch.OpenStock(Route.Id) &&
                            Scratch.Undo() && !Scratch.Dirty() && Scratch.Get()==Original);
    }
    FTrackDocument Colours;
    TestTrue(TEXT("Kerb paint follows the selected venue without inheriting the last palette"),
        Colours.OpenStock(TEXT("HeathrowClub")) && Colours.Get().KerbPaint.Pattern==EKerbPattern::Grouped &&
        Colours.Get().KerbPaint.bEmblem && Colours.Get().KerbPaint.Stripe==0x1464da &&
        Colours.OpenStock(TEXT("MonzaGP")) && Colours.Get().KerbPaint.Pattern==EKerbPattern::Tricolour &&
        !Colours.Get().KerbPaint.bEmblem && Colours.Get().KerbPaint.Accent==0x00875c &&
        Colours.OpenStock(TEXT("SilverBasin")) && Colours.Get().KerbPaint==FKerbPaint{});
    FTrackDocument Lakes;
    for (const TCHAR* Id : {TEXT("KestrelRidgeGP"),TEXT("KestrelRidgeClub"),TEXT("BriarfallPark"),TEXT("SilverBasin")})
    {
        if (!TestTrue(Id,Lakes.OpenStock(Id) && Lakes.Get().Basins.Num()==1)) return false;
        const auto& B = Lakes.Get().Basins[0];
        const double Level = B.bDecorative ? 16.74 : B.Centre.X<0. ? 21.05 : 20.30;
        TestTrue(TEXT("Anchored to the original shelf"),FMath::Abs(B.Surface-Level)<.001 &&
            FMath::Abs(B.Ratio(B.Centre+B.Rim(.87))-1.)<1.e-6);
    }
    FTrackDocument Doc;
    const FTrackDesign Initial = Doc.Get();
    FTrackKnot P = Initial.Points[0];
    Doc.BeginEdit();
    P.X += 5.;
    Doc.SetPoint(0,P);
    P.Y -= 3.;
    Doc.SetPoint(0,P);
    Doc.CancelEdit();
    TestTrue(TEXT("Cancelled drag has no history"), Doc.Get() == Initial && !Doc.CanUndo() && !Doc.Dirty());
    Doc.BeginEdit();
    Doc.SetPoint(0,P);
    P.Elevation = 4.;
    Doc.SetPoint(0,P);
    Doc.CommitEdit();
    TestTrue(TEXT("One drag is one undo"), Doc.Undo() && !Doc.CanUndo() && !Doc.Dirty());
    TestTrue(TEXT("Redo restores height"), Doc.Redo() && Doc.Get().Points[0].Elevation == 4.);
    Doc.Cancel();
    TestTrue(TEXT("Cancel restores baseline"), !Doc.Dirty() && !Doc.CanUndo() && !Doc.CanRedo());
    P.Banking = 32.;
    TestTrue(TEXT("Invalid angle and width leave the document intact"),
             !Doc.SetPoint(0,P) && !Doc.SetWidth(.5) && !Doc.Dirty());

    const FString Key = FGuid::NewGuid().ToString();
    const FString Profile = FPaths::ConvertRelativePathToFull(FPaths::AutomationTransientDir() / Key);
    const FString Dir = Profile / TEXT("Tracks");
    if (!TestTrue(TEXT("Create isolated track folder"),IFileManager::Get().MakeDirectory(*Dir,true))) return false;
    const FString Input = Dir / TEXT("source.tracklab");
    const FString Output = Dir / TEXT("copy.tracklab");
    const FString Other = Dir / TEXT("unrelated.json");
    ON_SCOPE_EXIT
    {
        IFileManager::Get().Delete(*Input);
        IFileManager::Get().Delete(*Output);
        IFileManager::Get().Delete(*Other);
        IFileManager::Get().DeleteDirectory(*Dir,false,false);
        IFileManager::Get().DeleteDirectory(*Profile,false,false);
    };
    // Export edited public geometry into the same disposable folder. The
    // generated Silver Basin decoration must never become an authored prop.
    for (const TCHAR* Id : {TEXT("KestrelRidgeClub"),TEXT("SilverBasin")})
    {
        FTrackDocument Copy,Loaded;
        if (!TestTrue(Id,Copy.OpenStock(Id))) return false;
        const auto Original = Copy.Get().Basins;
        FString Encoded;
        if (!TestTrue(TEXT("Pond survives width edit, undo, redo and reload"),
            Copy.Rename(TEXT("Test lake copy")) && Copy.SetWidth(17.) &&
            Copy.Undo() && Copy.Redo() && Copy.Get().Basins==Original &&
            Copy.ExportNew(Output) && Loaded.Import(Output) && Loaded.Get().Basins==Original &&
            FFileHelper::LoadFileToString(Encoded,*Output))) return false;
        TestTrue(TEXT("Only authored lakes enter the file"),
            Encoded.Contains(TEXT("\"props\""))!=Original[0].bDecorative);
        IFileManager::Get().Delete(*Output);
    }
    for (const TCHAR* Id : {TEXT("DaytonaSpeedway"),TEXT("DaytonaSportsCar"),TEXT("DaytonaNASCARRoad2021")})
    {
        FTrackDocument Copy,Loaded;
        if (!TestTrue(Id,Copy.OpenStock(Id) && Copy.Get().Pit.IsSet())) return false;
        auto Ends=*Copy.Get().Pit;
        const double Lap=Ends.Entry+245.;
        Ends.Entry+=10.;
        Ends.Exit-=1.;
        auto First=Copy.Get().Points[0];
        First.Banking=-17.9;
        FString Encoded;
        const auto* Identity=FCString::Strcmp(Id,TEXT("DaytonaSpeedway"))==0 ? TEXT("daytonaOval") :
            FCString::Strcmp(Id,TEXT("DaytonaSportsCar"))==0 ? TEXT("daytonaSportsCar") : TEXT("daytonaNascar2021");
        if (!TestTrue(Id,Copy.SetPoint(0,First) && Copy.SetWidth(12.292) && Copy.SetTimingLine(45.,Lap) &&
            Copy.SetPit(-1,Ends,Lap) && Copy.ExportNew(Output) && Loaded.Import(Output) &&
            Loaded.Get()==Copy.Get() && FFileHelper::LoadFileToString(Encoded,*Output) &&
            Encoded.Contains(Identity) && Encoded.Contains(TEXT("\"rivers\"")))) return false;
        IFileManager::Get().Delete(*Output);
        auto Spike=Loaded.Get().Points[1];
        Spike.Width=100.;
        TestTrue(TEXT("Unsafe taper cannot leave a partial save"),Loaded.SetPoint(1,Spike) &&
            !Loaded.ExportNew(Output) && !IFileManager::Get().FileExists(*Output) && Loaded.Undo() && !Loaded.Dirty());
    }
    const FString Fixture = TEXT(R"json({"version":1,"circuit":{"name":"Circuit Å","width":12,"closed":true,"autoKerbs":true,"pitEnabled":true,"pitSide":1,"pitSegment":2,"forest":true,"woodlandStyle":2,"kerbAccent":1193046,"props":[{"kind":"tree","x":55,"y":88,"angle":20,"treeVariant":4}],"rivers":[[{"x":5,"y":80,"width":5},{"x":40,"y":90,"width":7}]],"land":{"version":1,"preset":"rolling","seed":77,"hills":1,"trees":1,"lakes":0,"size":1},"points":[{"x":-200,"y":-120,"radius":44,"kerb":"auto","paving":"worn","strip":"left","runoff":"gravel","leftBarrier":"steelRail"},{"x":200,"y":-120,"radius":42,"kerb":"both","leftBarrier":"steelRail","strip":"left","paving":"worn"},{"x":200,"y":120,"radius":47,"kerb":"none"},{"x":-200,"y":120,"radius":44,"kerb":"auto"}]}})json");
    const auto Write = [&](const FString& Text)
    {
        return FFileHelper::SaveStringToFile(Text,*Input,FFileHelper::EEncodingOptions::ForceUTF8WithoutBOM);
    };
    const FString Namesake = TEXT(R"json({"version":1,"circuit":{"name":"Silver Basin","width":14,"closed":true,"autoKerbs":true,"pitEnabled":true,"pitSide":1,"pitSegment":-1,"points":[{"x":-200,"y":-120,"radius":40,"kerb":"auto"},{"x":200,"y":-120,"radius":40,"kerb":"auto"},{"x":200,"y":120,"radius":40,"kerb":"auto"},{"x":-200,"y":120,"radius":40,"kerb":"auto"}]}})json");
    const auto Legacy=Namesake.Replace(TEXT("\"points\""),
        TEXT(R"json("venueId":"daytona","venueName":"Daytona International Speedway","points")json"));
    FTrackDocument Old;
    if (!TestTrue(TEXT("Load a pre-ID oval"),Write(Legacy) && Old.Import(Input))) return false;
    auto Moved=Old.Get().Points[0];
    Moved.X=-120.;
    FString OldText;
    TestTrue(TEXT("An infield move cannot silently reassign a legacy layout"),
        Old.SetPoint(0,Moved) && Old.Rename(TEXT("Practice")) && Old.ExportNew(Output) && FFileHelper::LoadFileToString(OldText,*Output) &&
        OldText.Contains(TEXT("daytonaOval")));
    IFileManager::Get().Delete(*Output);
    TestTrue(TEXT("Reject a foreign speedway identifier"),
        Write(Legacy.Replace(TEXT("\"points\""),TEXT("\"speedway\":\"indyOval\",\"points\""))) && !Old.Import(Input));
    TestTrue(TEXT("Reject a mismatched venue without renaming the open layout"),
        Write(Legacy.Replace(TEXT("Daytona International Speedway"),TEXT("Indianapolis Motor Speedway"))) &&
        !Old.Import(Input) && Old.Get().Name==TEXT("Practice"));
    FTrackDocument Named;
    if (!TestTrue(TEXT("A matching title cannot generate scenery"),
        Write(Namesake) && Named.Import(Input) && Named.Get().Basins.IsEmpty())) return false;
    const auto WithPond = Namesake.Replace(TEXT("\"points\""),
        TEXT(R"json("props":[{"kind":"pond","angle":0,"x":55,"y":88,"width":null,"length":null}],"points")json"));
    const auto BeforePond = Named.Get();
    TestTrue(TEXT("Same road with a new pond invalidates cached geometry and uses default dimensions"),
        Write(WithPond) && Named.Import(Input) && Named.Get()!=BeforePond && Named.Get().Basins.Num()==1 &&
        Named.Get().Basins[0].Half==FVector2D(23.,16.));
    if (!TestTrue(TEXT("Read synthetic v1 fixture"),Write(Fixture) && Doc.Import(Input))) return false;
    auto Surface = Doc.Get();
    Surface.Paving=ERoadFinish::Fresh;
    Surface.PatchSeed=255;
    Surface.DressingSeed=23;
    Surface.Points[2].Paving=ERoadFinish::Concrete;
    Surface.Points[2].Strip=ERoadStrip::Right;
    Surface.Points[2].Runoff=ETrackRunoff::Paved;
    TestTrue(TEXT("One paving edit, one undo and no change to imported geometry"),
             Doc.SetPaving(Surface) && Doc.Dirty() && Doc.Undo() && !Doc.Dirty() && Doc.Redo() && Doc.Get()==Surface);
    auto Protection = Doc.Get();
    Protection.Points[0].RightBarrier=ETrackBarrier::Modular;
    Protection.Points[2].LeftBarrier=ETrackBarrier::Open;
    TestTrue(TEXT("Side choices share one undo and preserve the imported rail"),
        Doc.SetBarriers(Protection) && Doc.Get()==Protection && Doc.Undo() && Doc.Get()==Surface && Doc.Redo());
    if (!TestTrue(TEXT("Insert before pit keeps original point identity"),
        Doc.InsertPoint(1,{0.,-120.,0.}) && Doc.Get().PitSegment == 3 && Doc.Get().Points.Num() == 5)) return false;
    P = Doc.Get().Points[2];
    TestTrue(TEXT("Manual kerbs follow their point through an insertion"),
             Doc.Get().bAutoKerbs && P.Kerb==ETrackKerb::Both && Doc.Get().Points[3].Kerb==ETrackKerb::None);
    P.Kerb = ETrackKerb::Left;
    P.Elevation = 6.;
    P.Banking = 3.;
    P.Width = 14.;
    TestTrue(TEXT("Change corner profile"),Doc.SetPoint(2,P) && Doc.Dirty());
    TestTrue(TEXT("Auto placement toggles independently of the manual side"),
             Doc.SetAutoKerbs(false) && Doc.Undo() && Doc.Get().bAutoKerbs &&
             Doc.Redo() && !Doc.Get().bAutoKerbs && Doc.Get().Points[2].Kerb==ETrackKerb::Left);
    TestTrue(TEXT("Moving the stripe never moves the pinned pit or loses the Auto setting"),
             Doc.SetTimingLine(0.,900.) && Doc.Get().StartDistance.IsSet() && !Doc.SetClosed(false) &&
             Doc.Undo() && !Doc.Get().StartDistance.IsSet() && !Doc.SetTimingLine(900.,900.) &&
             Doc.SetTimingLine(152.25,900.) && Doc.Get().PitSegment==3);
    TestTrue(TEXT("Pit stations wrap independently of timing, survive undo and stay paired"),
             !Doc.SetPit(1,FPitAnchors{4.,75.},900.) && Doc.SetPit(-1,FPitAnchors{850.,200.},900.) &&
             Doc.Get().StartDistance.Get(-1.)==152.25 && Doc.Undo() && !Doc.Get().Pit.IsSet() && Doc.Redo());
    auto Paint=Doc.Get().KerbPaint;
    Paint.Stripe=Paint.Band;
    TestFalse(TEXT("Reject indistinguishable colours"),Doc.SetKerbPaint(Paint));
    Paint.Stripe=0x1464da;
    Paint.Pattern=EKerbPattern::Grouped;
    Paint.bEmblem=true;
    Paint.Mark=EKerbMark::Ring;
    TestTrue(TEXT("A paint change is one edit and preserves the imported accent"),
        Doc.SetKerbPaint(Paint) && Doc.Undo() && !Doc.Get().KerbPaint.bEmblem &&
        Doc.Redo() && Doc.Get().KerbPaint==Paint && Paint.Accent==0x123456);
    TestTrue(TEXT("Refuse to replace source"),!Doc.ExportNew(Input) && Doc.Dirty());
    FString Text;
    TestTrue(TEXT("Source bytes preserved"),FFileHelper::LoadFileToString(Text,*Input) && Text.Equals(Fixture,ESearchCase::CaseSensitive));
    if (!TestTrue(TEXT("Write a separate design"), Doc.ExportNew(Output) && !Doc.Dirty())) return false;
    TArray<FString> Files;
    TestTrue(TEXT("Only circuit names in this profile, in descending order"),
             FFileHelper::SaveStringToFile(TEXT("{}"),*Other) && Doc.ListFiles(Dir,Files) &&
             Files.Num()==2 && Files[0]==TEXT("source.tracklab") && Files[1]==TEXT("copy.tracklab"));
    TestTrue(TEXT("Unavailable profile never falls back to relative paths or stale entries"),
             !Doc.ListFiles(FString(),Files) && Files.IsEmpty());
    TestTrue(TEXT("Retain material and scenery"),FFileHelper::LoadFileToString(Text,*Output) &&
             Text.Contains(TEXT("steelRail")) && Text.Contains(TEXT("treeVariant")) &&
             Text.Contains(TEXT("rolling")) && Text.Contains(TEXT("rivers")));
    TArray<FString> Matches;
    Text.ParseIntoArray(Matches,TEXT("worn"),false);
    TestEqual(TEXT("Split the first of two paved spans into two halves"),Matches.Num()-1,3);
    Text.ParseIntoArray(Matches,TEXT("steelRail"),false);
    TestEqual(TEXT("A split must not duplicate track furniture"),Matches.Num()-1,2);
    FTrackDocument Reopened;
    TestTrue(TEXT("Reopen path and banked corner"),Reopened.Import(Output) && Reopened.Get().KerbPaint==Paint && Reopened.Get().Points.Num() == 5 &&
             Reopened.Get().StartDistance.Get(-1.)==152.25 && Reopened.Get().PitSegment==3 &&
             !Reopened.Get().bAutoKerbs && Reopened.Get().Points[2].Kerb==ETrackKerb::Left &&
             Reopened.Get().Points[3].Kerb==ETrackKerb::None &&
             Reopened.Get().Points[2].Width == 14. && Reopened.Get().Points[2].Banking == 3. &&
             Reopened.Get().Points[2].Elevation == 6. && Reopened.Get().Name == TEXT("Circuit Å"));
    TestTrue(TEXT("Reopened pit keeps its side and accepts a paired reset"),
             Reopened.Get().PitSide==-1 && Reopened.Get().Pit.IsSet() && Reopened.Get().Pit->Entry==850. &&
             Reopened.Get().Pit->Exit==200. && Reopened.SetPit(-1,{},900.) && !Reopened.Get().Pit.IsSet() &&
             Reopened.Undo() && !Reopened.Dirty());
    const auto& R = Reopened.Get();
    if (!TestTrue(TEXT("Seeds and both strip overrides survive save, split and reopen"),
        R.Points.Num()==5 && R.PatchSeed==255 && R.DressingSeed==23 &&
        R.Points[0].Runoff==ETrackRunoff::Gravel && R.Points[1].Runoff==ETrackRunoff::Gravel &&
        R.Points[0].LeftBarrier==ETrackBarrier::SteelRail && R.Points[1].LeftBarrier==ETrackBarrier::Auto &&
        R.Points[0].RightBarrier==ETrackBarrier::Modular && R.Points[1].RightBarrier==ETrackBarrier::Auto &&
        R.Points[3].LeftBarrier==ETrackBarrier::Open &&
        R.Points[2].Runoff==ETrackRunoff::Auto && R.Points[3].Runoff==ETrackRunoff::Paved &&
        R.Finish(1,0.,0.,6.,-.7)==ERoadFinish::Worn && R.Finish(1,0.,0.,6.,.7)==ERoadFinish::Fresh &&
        R.Finish(3,0.,0.,6.,.7)==ERoadFinish::Concrete && R.Finish(3,0.,0.,6.,0.)==ERoadFinish::Fresh)) return false;
    TestTrue(TEXT("Only concrete joints pulse and the repair and look seeds are independent"),
        Paving::Joint(ERoadFinish::Concrete,6.,20.)==1. && !Paving::Joint(ERoadFinish::Fresh,6.,20.) &&
        !Paving::Joint(ERoadFinish::Concrete,9.,20.) && Paving::Retention(ERoadFinish::Fresh)<1. &&
        Paving::Retention(ERoadFinish::Worn)>1.);
    const FTrackDesign Saved = Doc.Get();
    for (const TCHAR* Replacement : {TEXT("\"version\":2"),TEXT("\"version\":1,\"version\":1"),
                                     TEXT("\"version\":1,\"profile\":{}")})
    {
        const FString Bad = Fixture.Replace(TEXT("\"version\":1"), Replacement);
        TestTrue(TEXT("Invalid import leaves live state alone"),Write(Bad) && !Doc.Import(Input) && Doc.Get() == Saved);
    }
    TestTrue(TEXT("Oversized copy leaves draft and undo history intact"),
             Doc.Rename(TEXT("Unsaved edit")) && Write(FString::ChrN(1024*1024+1,TEXT(' '))) &&
             !Doc.Import(Input) && Doc.Dirty() && Doc.Get().Name==TEXT("Unsaved edit") &&
             Doc.Undo() && Doc.Get()==Saved);
    FTrackLoad Load;
    TestFalse(TEXT("Small circuits open inline"),Load.StartLarge(Output,1));
    if (!TestTrue(TEXT("Generate a large copy"),Write(Fixture+FString::ChrN(32768,TEXT(' '))))) return false;
    FString Error;
    using ELoad = FTrackLoad::EResult;
    const auto ReadCopy = [&]()
    {
        if (!Load.StartLarge(Input,1)) return false;
        const double Deadline = FPlatformTime::Seconds()+5.;
        while (!Load.IsReady() && FPlatformTime::Seconds()<Deadline) FPlatformProcess::SleepNoStats(.001f);
        return Load.IsReady();
    };
    TestTrue(TEXT("Accept only the completed validated copy"),ReadCopy() && Doc.Get()==Saved &&
             Load.Poll(1,Doc,Error)==ELoad::Opened && !Doc.Dirty() &&
             Doc.Get().Name==TEXT("Circuit Å") && Doc.Get().Points.Num()==4);
    TestTrue(TEXT("A driver change drops the pending load and preserves the draft"),
             Doc.Rename(TEXT("Next draft")) && ReadCopy() &&
             Load.Poll(2,Doc,Error)==ELoad::Cancelled && Load.Poll(1,Doc,Error)==ELoad::Cancelled &&
             Doc.Get().Name==TEXT("Next draft") && Doc.Undo());
    return !HasAnyErrors();
}
#endif
