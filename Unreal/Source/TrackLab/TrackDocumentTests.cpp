#if WITH_DEV_AUTOMATION_TESTS

#include "TrackDocument.h"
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

    const FString Dir = FPaths::AutomationTransientDir();
    IFileManager::Get().MakeDirectory(*Dir,true);
    const FString Key = FGuid::NewGuid().ToString();
    const FString Input = Dir / (Key + TEXT("-source.tracklab"));
    const FString Output = Dir / (Key + TEXT("-copy.tracklab"));
    ON_SCOPE_EXIT
    {
        IFileManager::Get().Delete(*Input);
        IFileManager::Get().Delete(*Output);
    };
    const FString Fixture = TEXT(R"json({"version":1,"circuit":{"name":"Circuit Å","width":12,"closed":true,"autoKerbs":true,"pitEnabled":true,"pitSide":1,"pitSegment":2,"forest":true,"woodlandStyle":2,"kerbAccent":1193046,"props":[{"kind":"tree","x":55,"y":88,"angle":20,"treeVariant":4}],"rivers":[[{"x":5,"y":80,"width":5},{"x":40,"y":90,"width":7}]],"land":{"version":1,"preset":"rolling","seed":77,"hills":1,"trees":1,"lakes":0,"size":1},"points":[{"x":-200,"y":-120,"radius":44,"kerb":"auto"},{"x":200,"y":-120,"radius":42,"kerb":"both","leftBarrier":"steelRail","strip":"left","paving":"worn"},{"x":200,"y":120,"radius":47,"kerb":"none"},{"x":-200,"y":120,"radius":44,"kerb":"auto"}]}})json");
    const auto Write = [&](const FString& Text)
    {
        return FFileHelper::SaveStringToFile(Text,*Input,FFileHelper::EEncodingOptions::ForceUTF8WithoutBOM);
    };
    if (!TestTrue(TEXT("Read synthetic v1 fixture"),Write(Fixture) && Doc.Import(Input))) return false;
    if (!TestTrue(TEXT("Insert before pit keeps original point identity"),
        Doc.InsertPoint(1,{0.,-120.,0.}) && Doc.Get().PitSegment == 3 && Doc.Get().Points.Num() == 5)) return false;
    P = Doc.Get().Points[2];
    P.Elevation = 6.;
    P.Banking = 3.;
    P.Width = 14.;
    TestTrue(TEXT("Change corner profile"),Doc.SetPoint(2,P) && Doc.Dirty());
    TestTrue(TEXT("Refuse to replace source"),!Doc.ExportNew(Input) && Doc.Dirty());
    FString Text;
    TestTrue(TEXT("Source bytes preserved"),FFileHelper::LoadFileToString(Text,*Input) && Text.Equals(Fixture,ESearchCase::CaseSensitive));
    if (!TestTrue(TEXT("Write a separate design"), Doc.ExportNew(Output) && !Doc.Dirty())) return false;
    TestTrue(TEXT("Retain material and scenery"),FFileHelper::LoadFileToString(Text,*Output) &&
             Text.Contains(TEXT("steelRail")) && Text.Contains(TEXT("treeVariant")) &&
             Text.Contains(TEXT("rolling")) && Text.Contains(TEXT("rivers")));
    FTrackDocument Reopened;
    TestTrue(TEXT("Reopen path and banked corner"),Reopened.Import(Output) && Reopened.Get().Points.Num() == 5 &&
             Reopened.Get().Points[2].Width == 14. && Reopened.Get().Points[2].Banking == 3. &&
             Reopened.Get().Points[2].Elevation == 6. && Reopened.Get().Name == TEXT("Circuit Å"));
    const FTrackDesign Saved = Doc.Get();
    for (const TCHAR* Replacement : {TEXT("\"version\":2"),TEXT("\"version\":1,\"version\":1"),
                                     TEXT("\"version\":1,\"profile\":{}")})
    {
        const FString Bad = Fixture.Replace(TEXT("\"version\":1"), Replacement);
        TestTrue(TEXT("Invalid import leaves live state alone"),Write(Bad) && !Doc.Import(Input) && Doc.Get() == Saved);
    }
    return !HasAnyErrors();
}
#endif
