#pragma once

class APlayerController;
class ATrackLabDrive;

namespace TrackLab
{
void TickPreviewCheck(APlayerController& Controller, const ATrackLabDrive* Run, bool bMenu, bool bWorkshop);
}
