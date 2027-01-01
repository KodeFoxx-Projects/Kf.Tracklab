#include "CoreMinimal.h"
#include "Modules/ModuleManager.h"
#include "TrackLabLoadingScreen.h"

class FTrackLabModule final : public FDefaultGameModuleImpl
{
public:
    virtual void StartupModule() override
    {
        FDefaultGameModuleImpl::StartupModule();
#if PLATFORM_WINDOWS && !UE_SERVER
        TrackLab::ShowStartupScreen();
#endif
    }
};

IMPLEMENT_PRIMARY_GAME_MODULE(FTrackLabModule, TrackLab, "TrackLab");
