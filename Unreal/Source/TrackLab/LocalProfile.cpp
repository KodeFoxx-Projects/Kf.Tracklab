#include "LocalProfile.h"
#include "HAL/FileManager.h"
#include "Misc/CommandLine.h"
#include "Misc/App.h"
#include "Misc/ConfigCacheIni.h"
#include "Misc/FileHelper.h"
#include "Misc/Paths.h"

namespace TrackLab
{
namespace
{
FString Folder(int32 Slot) { return FString::Printf(TEXT("Driver-%d"),Slot); }

bool Writable(const FString& Path)
{
    IFileManager& Files = IFileManager::Get();
    if (Files.IsSymlink(*Path) || !Files.MakeDirectory(*Path,true)) return false;
    const FString Probe = FPaths::CreateTempFilename(*Path,TEXT("probe"));
    if (!FFileHelper::SaveStringToFile(TEXT("ok"),*Probe)) return false;
    return Files.Delete(*Probe);
}

// Never interpret a value from a player-controlled file as a path.
int32 ReadSlot(const FString& Root)
{
    const FString File = Root/TEXT("Active.txt");
    FString Slot;
    const int64 Size = IFileManager::Get().FileSize(*File);
    if (Size>0 && Size<=16 && FFileHelper::LoadFileToString(Slot,*File))
    {
        Slot.TrimStartAndEndInline();
        if (Slot.Len()==1 && Slot[0]>='1' && Slot[0]<'1'+ProfileCount) return Slot[0]-'0';
    }
    return 1;
}

struct FDrivers
{
    FString Root;
    int32 Slot = 1;
    bool bPortable = false, bWritable = false;

    explicit FDrivers(const FString& Saved, const FString& Portable = {})
    {
        auto TryRoot = [this](const FString& Path)
        {
            Root = Path;
            if (!Writable(Root)) return false;
            Slot = ReadSlot(Root);
            return Writable(Root/Folder(Slot));
        };
        bPortable = !Portable.IsEmpty() && TryRoot(Portable);
        bWritable = bPortable || TryRoot(Saved/TEXT("UserData"));
    }

    bool Select(int32 Next)
    {
        if (!bWritable || Next<1 || Next>ProfileCount || !Writable(Root/Folder(Next))) return false;
        const FString Temp = FPaths::CreateTempFilename(*Root,TEXT("driver"));
        IFileManager& Files = IFileManager::Get();
        if (!FFileHelper::SaveStringToFile(FString::FromInt(Next),*Temp) ||
            !Files.Move(*(Root/TEXT("Active.txt")),*Temp,true,false,false,true))
        {
            Files.Delete(*Temp);
            return false;
        }
        Slot = Next;
        return true;
    }
};

FDrivers& Drivers()
{
    // The Windows bootstrap is at the package root. The actual binary is
    // nested in TrackLab/Binaries/Win64. Never write into a Mac app bundle.
    static FDrivers State = [] {
        FString Portable, User;
#if PLATFORM_WINDOWS
        if (FPlatformProperties::RequiresCookedData() && !GIsEditor &&
            !FParse::Value(FCommandLine::Get(),TEXT("UserDir="),User) &&
            !FApp::IsUnattended())
            Portable = FPaths::ConvertRelativePathToFull(FPaths::RootDir()/TEXT("UserData"));
#endif
        return FDrivers(FPaths::ConvertRelativePathToFull(FPaths::ProjectSavedDir()),Portable);
    }();
    return State;
}
}

int32 ActiveProfile() { return Drivers().Slot; }
FString ProfileDir() { return Drivers().Root/Folder(ActiveProfile()); }
FString ProfileLocation()
{
    if (!Drivers().bWritable) return TEXT("Read only - changes may be lost");
    return FString(Drivers().bPortable ? TEXT("UserData") : TEXT("Saved/UserData"))/Folder(ActiveProfile());
}
FString ProfileLabel(int32 Slot) { return FString::Printf(TEXT("Driver %d"),Slot); }
bool SwitchProfile(int32 Slot) { return Drivers().Select(Slot); }

FString ProfileSettings()
{
    const FString Path = FConfigCacheIni::NormalizeConfigIniPath(ProfileDir()/TEXT("Preferences.ini"));
    if (!GConfig->FindConfigFile(Path))
    {
        const FConfigFile Empty;
        GConfig->LoadFile(Path,&Empty);
    }
    return Path;
}
}

#if WITH_DEV_AUTOMATION_TESTS
#include "Misc/AutomationTest.h"
#include "Misc/ScopeExit.h"
IMPLEMENT_SIMPLE_AUTOMATION_TEST(FTrackLabDriverTest,"TrackLab.Storage.Drivers",
    EAutomationTestFlags_ApplicationContextMask | EAutomationTestFlags::ProductFilter)

bool FTrackLabDriverTest::RunTest(const FString&)
{
    using namespace TrackLab;
    const FString Base = FPaths::ProjectIntermediateDir()/FGuid::NewGuid().ToString();
    ON_SCOPE_EXIT { IFileManager::Get().DeleteDirectory(*Base,false,true); };
    const FString Portable = Base/TEXT("Moved game/UserData");
    FDrivers First(Base,Portable);
    TestTrue(TEXT("Portable root"),First.bPortable);
    TestTrue(TEXT("Choose last driver"),First.Select(ProfileCount));
    TestFalse(TEXT("Reject unknown driver"),First.Select(ProfileCount+1));
    TestEqual(TEXT("Restored after restart"),FDrivers(Base,Portable).Slot,ProfileCount);
    TestTrue(TEXT("Corrupt fixture"),FFileHelper::SaveStringToFile(TEXT("../2"),*(Portable/TEXT("Active.txt"))));
    TestEqual(TEXT("Ignore invalid selection"),FDrivers(Base,Portable).Slot,1);
    const FString Blocked = Base/TEXT("Blocked");
    TestTrue(TEXT("Driver folder blocked by a regular file"),Writable(Blocked) &&
             FFileHelper::SaveStringToFile(TEXT("preserve"),*(Blocked/Folder(1))));
    TestFalse(TEXT("Writable root alone cannot qualify"),FDrivers(Base,Blocked).bPortable);
    TestTrue(TEXT("Blocking file left untouched"),IFileManager::Get().FileExists(*(Blocked/Folder(1))));
    FDrivers Fallback(Base,Portable/TEXT("Active.txt"));
    TestEqual(TEXT("Non-directory selects Saved"),Fallback.Root,Base/TEXT("UserData"));
    TestTrue(TEXT("Fallback independent"),Fallback.Select(2));
    TestEqual(TEXT("Portable identity unchanged"),FDrivers(Base,Portable).Slot,1);
    return true;
}
#endif
