#pragma once

#include "RaceRecovery.h"
#include <cstdint>

namespace TrackLab::MotorAudio
{
// Recovery.pcm contains park, flatbed, secured. One 16 kHz mono voice read by
// the 48 kHz stereo motor mixer. The wave owns the immutable bytes throughout.
struct FRecoveryVoice
{
    static constexpr int Bytes = 2*(34000 + 35120 + 37520);
    int Frame = 0, End = 0;
    double Duck = 0.;

    void Start(ERecoveryCue Cue)
    {
        switch (Cue)
        {
        case ERecoveryCue::Park: Frame = 0; End = 34000*3; break;
        case ERecoveryCue::Flatbed: Frame = 34000*3; End = 69120*3; break;
        case ERecoveryCue::Secured: Frame = 69120*3; End = Bytes/2*3; break;
        case ERecoveryCue::Cancel: Frame = End = 0; break;
        default: break;
        }
    }

    double Step(const std::uint8_t* Pcm)
    {
        if (Frame>=End || !Pcm)
        {
            Duck = Duck<.00001 ? 0. : Duck*.9997;
            return 0.;
        }
        Duck += .003*(1.-Duck);
        auto Read = [Pcm](int Index)
        {
            const int Sample = Pcm[Index*2] + 256*Pcm[Index*2+1];
            return (Sample>=32768 ? Sample-65536 : Sample)/32768.;
        };
        const int Index = Frame/3;
        const double A = Read(Index);
        const double B = Index+1 < End/3 ? Read(Index+1) : 0.;
        return A + (B-A)*((Frame++%3)/3.);
    }
};
}
