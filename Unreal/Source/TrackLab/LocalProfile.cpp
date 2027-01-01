#include "LocalProfile.h"
#include "HAL/FileManager.h"
#include "Misc/CommandLine.h"
#include "Misc/App.h"
#include "Misc/ConfigCacheIni.h"
#include "Misc/FileHelper.h"
#include "Misc/Paths.h"
#if PLATFORM_WINDOWS
#include "Windows/WindowsHWrapper.h"
#else
#include <cstdio>
#endif

namespace TrackLab
{
namespace
{
FString Folder(int32 Slot) { return FString::Printf(TEXT("Driver-%d"),Slot); }
FString DefaultLabel(int32 Slot) { return FString::Printf(TEXT("Driver %d"),Slot); }

bool CleanLabel(FString& Name)
{
    // Reject line breaks before trimming. Count Unicode characters, including
    // supplementary characters represented by a pair of UTF-16 code units.
    for (const TCHAR Ch : Name)
        if (Ch<32 || (Ch>=127 && Ch<160) || (Ch>=0x2028 && Ch<=0x202e) ||
            (Ch>=0x2066 && Ch<=0x2069) || Ch==0xfeff) return false;
    Name.TrimStartAndEndInline();
    int32 Count = 0;
    for (int32 I=0; I<Name.Len(); ++I)
    {
        const uint32 C = Name[I];
        if (++Count>ProfileNameLimit || !StringConv::IsValidCodepoint(C) || StringConv::IsLowSurrogate(C)) return false;
        if (StringConv::IsHighSurrogate(C) && (++I>=Name.Len() || !StringConv::IsLowSurrogate(Name[I]))) return false;
    }
    return true;
}

FString ReadLabel(const FString& Dir, int32 Slot)
{
    const FString Path = Dir/TEXT("Name.txt");
    auto& Files = IFileManager::Get();
    if (Files.IsSymlink(*Dir) || Files.IsSymlink(*Path)) return DefaultLabel(Slot);
    const int64 Size = Files.FileSize(*Path);
    TArray<uint8> Bytes;
    if (Size<=0 || Size>4*ProfileNameLimit+3 || !FFileHelper::LoadFileToArray(Bytes,*Path) ||
        Bytes.Num()!=Size) return DefaultLabel(Slot);
    const int32 Skip = Size>=3 && !FMemory::Memcmp(Bytes.GetData(),"\xef\xbb\xbf",3) ? 3 : 0;
    const auto* Start = reinterpret_cast<const ANSICHAR*>(Bytes.GetData()+Skip);
    const FUTF8ToTCHAR Decoded(Start,Bytes.Num()-Skip);
    FString Name(Decoded.Length(),Decoded.Get());
    const FTCHARToUTF8 Check(*Name);
    if (Check.Length()!=Bytes.Num()-Skip || FMemory::Memcmp(Check.Get(),Start,Check.Length()) ||
        !CleanLabel(Name) || Name.IsEmpty()) return DefaultLabel(Slot);
    return Name;
}

bool SaveText(const FString& Path, const FString& Text)
{
    auto& Files = IFileManager::Get();
    if (Files.IsSymlink(*Path)) return false;
    const FString Temp = FPaths::CreateTempFilename(*FPaths::GetPath(Path),TEXT("driver"));
    if (FFileHelper::SaveStringToFile(Text,*Temp,FFileHelper::EEncodingOptions::ForceUTF8WithoutBOM))
    {
        // The generic file manager deletes the old file before replacing it.
        // Use the OS's same-directory atomic replacement operation instead.
        const FString From = FPaths::ConvertRelativePathToFull(Temp);
        const FString To = FPaths::ConvertRelativePathToFull(Path);
#if PLATFORM_WINDOWS
        if (::MoveFileExW(*From,*To,MOVEFILE_REPLACE_EXISTING | MOVEFILE_WRITE_THROUGH)) return true;
#else
        if (std::rename(TCHAR_TO_UTF8(*From),TCHAR_TO_UTF8(*To))==0) return true;
#endif
    }
    Files.Delete(*Temp);
    return false;
}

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
    FString Labels[ProfileCount];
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
        for (int32 I=1; I<=ProfileCount; ++I)
            Labels[I-1] = bWritable ? ReadLabel(Root/Folder(I),I) : DefaultLabel(I);
    }

    FString Label(int32 Index) const
    {
        return Index>=1 && Index<=ProfileCount ? Labels[Index-1] : FString();
    }

    bool Rename(int32 Index, FString Name)
    {
        if (!bWritable || Index<1 || Index>ProfileCount || !CleanLabel(Name)) return false;
        const FString Dir = Root/Folder(Index);
        if (!Writable(Dir) || !SaveText(Dir/TEXT("Name.txt"),Name)) return false;
        Labels[Index-1] = Name.IsEmpty() ? DefaultLabel(Index) : MoveTemp(Name);
        return true;
    }

    bool Select(int32 Next)
    {
        if (!bWritable || Next<1 || Next>ProfileCount || !Writable(Root/Folder(Next))) return false;
        if (!SaveText(Root/TEXT("Active.txt"),FString::FromInt(Next))) return false;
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
FString ProfileLabel(int32 Slot) { return Drivers().Label(Slot); }
bool RenameProfile(int32 Slot, const FString& Name) { return Drivers().Rename(Slot,Name); }
bool SwitchProfile(int32 Slot) { return Drivers().Select(Slot); }

static int32 ReadBest(const FString& File)
{
    auto& Files = IFileManager::Get();
    const int64 Size = Files.FileSize(*File);
    FString Value;
    if (Size<=0 || Size>8 || Files.IsSymlink(*File) ||
        !FFileHelper::LoadFileToString(Value,*File) || Value.Len()!=Size) return 0;
    for (const TCHAR Ch : Value) if (Ch<'0' || Ch>'9') return 0;
    return FCString::Atoi(*Value);
}

void FDriverBests::Bind(const FString& DriverDir, const FString& Car, bool bGP, uint64 Layout, bool bTraffic)
{
    Flush();
    Interrupt();
    // Model IDs come from the roster. Never use a driver label in a file name.
    if (DriverDir.IsEmpty() || Car.IsEmpty() || Car.Len()>32) { *this = {}; return; }
    for (const TCHAR Ch : Car) if (!FChar::IsAlnum(Ch)) { *this = {}; return; }
    const FString Key = DriverDir/FString::Printf(TEXT("Best-v1-%s-%s-%016llx-%s-"),
        *Car,bGP ? TEXT("GP") : TEXT("Indy"),static_cast<unsigned long long>(Layout),
        bTraffic ? TEXT("Traffic") : TEXT("Solo"));
    if (Key==Prefix) return;
    *this = {};
    if (IFileManager::Get().IsSymlink(*DriverDir)) return;
    Prefix = Key;
    Times[0] = ReadBest(Prefix+TEXT("Dry.txt"));
    Times[1] = ReadBest(Prefix+TEXT("Rain.txt"));
}

void FDriverBests::Observe(bool bManual, bool bRain, float Film, bool bCrossing, int64 LapMs)
{
    if (Prefix.IsEmpty()) return;
    const int32 Current = bManual && Film==(bRain ? 1.f : 0.f) ? int32(bRain) : -1;
    // Once disqualified, a lap stays disqualified until the next start line.
    if (Candidate!=Current) Interrupt();
    if (!bCrossing) return;
    if (Candidate>=0 && LapMs>0 && LapMs<100000000 && (!Times[Candidate] || LapMs<Times[Candidate]))
    {
        Times[Candidate] = int32(LapMs);
        Dirty[Candidate] = true;
    }
    Candidate = Current;
}

// Only called on menu/garage transitions, reset or shutdown. No disk I/O at the beam.
void FDriverBests::Flush()
{
    for (int32 I=0; I<2; ++I)
    {
        if (!Dirty[I]) continue;
        const FString File = Prefix+(I ? TEXT("Rain.txt") : TEXT("Dry.txt"));
        if (IFileManager::Get().IsSymlink(*FPaths::GetPath(File))) continue;
        const int32 Stored = ReadBest(File);
        if (Stored>0 && Stored<=Times[I]) Times[I] = Stored;
        else if (!SaveText(File,FString::FromInt(Times[I]))) continue;
        Dirty[I] = false;
    }
}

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
IMPLEMENT_SIMPLE_AUTOMATION_TEST(FTrackLabDriverBestTest,"TrackLab.Storage.DriverBests",
    EAutomationTestFlags_ApplicationContextMask | EAutomationTestFlags::ProductFilter)

bool FTrackLabDriverBestTest::RunTest(const FString&)
{
    using namespace TrackLab;
    const FString Root = FPaths::ProjectIntermediateDir()/FGuid::NewGuid().ToString();
    auto& Files = IFileManager::Get();
    if (Files.DirectoryExists(*Root) || !Files.MakeDirectory(*Root,true)) return false;
    ON_SCOPE_EXIT { Files.DeleteDirectory(*Root,false,true); };
    const FString First = Root/Folder(1), Other = Root/Folder(2);
    if (!Writable(First) || !Writable(Other)) return false;
    auto Open = [](const FString& Dir, uint64 Layout=1, bool bTraffic=false)
    {
        FDriverBests Book;
        Book.Bind(Dir,TEXT("GT"),false,Layout,bTraffic);
        return Book;
    };
    auto Book = Open(First);
    Book.Observe(true,false,0.f,true,0); // start line
    Book.Observe(false,false,0.f,false,0); // guide takes over, then hands back
    Book.Observe(true,false,0.f,true,87000);
    Book.Observe(true,true,.5f,false,0); // changing weather, then dry again
    Book.Observe(true,false,0.f,true,88000);
    Book.Interrupt(); // service or invalid lap
    Book.Observe(true,false,0.f,true,89000);
    TestEqual(TEXT("Shared, mixed and interrupted laps do not qualify"),Book.TimeMs(false),0);
    Book.Observe(true,false,0.f,true,94142);
    Book.Observe(true,false,0.f,true,96000);
    TestTrue(TEXT("Best buffered until pause"),Book.Unsaved(false) && Open(First).TimeMs(false)==0);
    Book.Flush();
    TestTrue(TEXT("Best restored after restart"),!Book.Unsaved(false) && Open(First).TimeMs(false)==94142);
    TestTrue(TEXT("Driver, weather, circuit geometry and traffic are independent"),
        Open(Other).TimeMs(false)==0 && Open(First).TimeMs(true)==0 &&
        Open(First,2).TimeMs(false)==0 && Open(First,1,true).TimeMs(false)==0);
    return true;
}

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
    TestTrue(TEXT("Trimmed UTF-8 labels stay independent of the selected slot"),
             First.Rename(1,TEXT("  Zoë  ")) && First.Rename(2,TEXT("Félix")) &&
             First.Label(1)==TEXT("Zoë") && First.Slot==ProfileCount);
    TestTrue(TEXT("Reject invalid names without changing the saved label"),
             !First.Rename(0,TEXT("N")) && !First.Rename(1,TEXT("Zoë\r\n")) &&
             !First.Rename(1,FString::ChrN(ProfileNameLimit+1,TEXT('A'))) &&
             FDrivers(Base,Portable).Label(1)==TEXT("Zoë"));
    TestTrue(TEXT("Empty reset persists and does not change the other driver"),
             First.Rename(1,TEXT("  ")) && First.Label(1)==TEXT("Driver 1") &&
             FDrivers(Base,Portable).Label(2)==TEXT("Félix") && FDrivers(Base,Portable).Label(1)==TEXT("Driver 1"));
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
