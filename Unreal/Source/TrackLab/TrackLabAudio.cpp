#include "TrackLabAudio.h"

#include "TrackLabDrive.h"
#include "Components/AudioComponent.h"
#include "Engine/World.h"
#include "GameFramework/PlayerController.h"
#include "InputCoreTypes.h"
#include "Misc/App.h"
#include "Misc/ConfigCacheIni.h"
#include "Misc/ScopeLock.h"
#include <algorithm>
#include <cmath>

namespace TrackLab::MotorAudio
{
static double Unit(double X) { return std::clamp(X, 0., 1.); }

FControls FControls::Read(const FRaceDynamics& Car, int32 Count, bool bCabin, double Level)
{
    FControls C;
    C.Cylinders = Count;
    C.Rpm = Car.EngineRpm;
    C.Rev = Unit(C.Rpm / Car.Spec.RedlineRpm);
    C.Gear = Car.Gear;
    C.Cabin = bCabin ? 1. : 0.;
    C.Gain = Unit(Level);
    C.Speed = Unit(Car.SpeedMps / 65.);
    const double Rolling = Unit(Car.SpeedMps / 12.);
    double Effort = 0.;
    for (int32 I = 0; I < 4; ++I)
    {
        const auto& W = Car.Wheels[I];
        if (W.bWheelReleased || W.LoadN <= 0.) continue;
        Effort += std::abs(W.DriveN);
        const int32 S = I % 2;
        const double Weight = Unit(4. * W.LoadN / (Car.Spec.MassKg * 9.81));
        const double Slip = std::hypot(W.SlipAngleRad, W.SlipRatio);
        const double Sliding = Unit((Slip - .065) * 5.) * Unit(std::max(Car.SpeedMps, std::abs(W.RimMps)) / 6.);
        const bool bPaved = W.Surface == ERaceSurface::Asphalt || W.Surface == ERaceSurface::Kerb;
        const double Texture = W.Surface == ERaceSurface::Kerb ? .7 : (bPaved ? 0. : 1.);
        C.Skid[S] = std::max(C.Skid[S], Weight * Sliding * (bPaved ? 1. : .14) * (1. - .6 * W.Wetness));
        C.Rough[S] += .5 * Weight * Texture * Rolling;
        C.Water[S] += .5 * Weight * W.Wetness * Rolling;
    }
    C.Load = Unit(Effort / std::min(Car.Spec.DriveN, Car.Spec.PowerW / std::max(Car.SpeedMps, 1.)));
    return C;
}

void FStrikes::Add(const FRaceImpact& Impact)
{
    if (Impact.LostJ <= 0.) return;
    const int32 S = Impact.Corner & 1;
    const double Strength = Unit(std::sqrt(Impact.LostJ / 85000.));
    Hit[S] = Unit(Hit[S] + Strength);
    Hit[1-S] = Unit(Hit[1-S] + .42 * Strength);
    if (Impact.bPanelReleased || Impact.bWheelReleased || Impact.bLampReleased || Impact.bGrilleReleased)
        Loose[S] = Unit(Loose[S] + Strength);
}

void FGenerator::Render(const FControls& T, const FStrikes& Events, int16* Out, int32 Frames)
{
    if (T.Gain <= 0. && Gain < .00001)
    {
        *this = FGenerator{};
        std::fill_n(Out, Frames * 2, int16(0));
        return;
    }
    if (Rpm == 0.) Rpm = T.Rpm;
    if (Gear != 0 && Gear != T.Gear) Shift = 1.;
    Gear = T.Gear;
    for (int32 S = 0; S < 2; ++S)
    {
        Side[S].Hit = Unit(Side[S].Hit + Events.Hit[S]);
        Side[S].Loose = Unit(Side[S].Loose + Events.Loose[S]);
        if (T.Gain <= 0.) Side[S].Hit = Side[S].Loose = 0.;
    }
    constexpr double Cycle = 6.283185307179586;
    for (int32 I = 0; I < Frames; ++I)
    {
        Gain += .004 * (T.Gain - Gain);
        Rpm += .0013 * (T.Rpm - Rpm);
        Load += .001 * (T.Load - Load);
        Speed += .001 * (T.Speed - Speed);
        Cabin += .001 * (T.Cabin - Cabin);
        Shift *= .9994;
        // A four-stroke cycle takes two crank revolutions. Keep phase continuous across shifts.
        Phase += Cycle * Rpm / (120. * Rate);
        if (Phase >= Cycle) Phase -= Cycle;
        const double Fire = Phase * T.Cylinders + .13 * std::sin(Phase);
        const double Exhaust = std::sin(Fire) + (.27 + .21 * Load) * std::sin(2. * Fire)
                             + .17 * std::sin(3. * Fire) + .21 * std::sin(2. * Phase);
        const double Engine = Exhaust * (.109 + .16 * Load + .074 * T.Rev) * (1. - .68 * Shift)
                            + .042 * T.Rev * std::sin(22. * Phase);
        for (int32 S = 0; S < 2; ++S)
        {
            auto& C = Side[S];
            C.Skid += .002 * (T.Skid[S] - C.Skid);
            C.Rough += .002 * (T.Rough[S] - C.Rough);
            C.Water += .002 * (T.Water[S] - C.Water);
            Seed = 1664525u * Seed + 1013904223u;
            const double Noise = Seed / 2147483648. - 1.;
            C.Low += .014 * (Noise - C.Low);
            C.Mid += .21 * (Noise - C.Mid);
            // Noise through a moving bandpass, excited by sliding tyres on this side.
            const double Freq = .104 + .039 * C.Skid + .011 * C.Low + .004 * S;
            C.Band += Freq * (Noise - C.Squeal - .115 * C.Band);
            C.Squeal += Freq * C.Band;
            const double Road = .165 * C.Skid * C.Band + C.Rough * (.83 * C.Low + .15 * C.Mid)
                              + .085 * C.Water * (Noise - C.Mid) + .25 * Speed * C.Low;
            const double Contact = C.Hit * (4.1 * C.Low + .48 * C.Mid) + .23 * C.Loose * (Noise - C.Mid);
            C.Hit *= .99979;
            C.Loose *= .999875;
            const double Mix = Engine + (.21 * Load + .05 * Speed) * C.Mid + .97 * Shift * C.Low + Road + Contact;
            C.Cabin += .16 * (Mix - C.Cabin);
            const double Sample = Gain * (Mix + Cabin * (.81 * C.Cabin - Mix));
            *Out++ = static_cast<int16>(29600. * std::tanh(Sample));
        }
    }
}
}

void UTrackLabMotorWave::Update(const TrackLab::MotorAudio::FControls& Input)
{
    FScopeLock Lock(&Guard);
    Target = Input;
    if (Input.Gain <= 0.) Pending = {};
}

void UTrackLabMotorWave::Strike(const TrackLab::FRaceImpact& Impact)
{
    FScopeLock Lock(&Guard);
    if (Target.Gain > 0.) Pending.Add(Impact);
}

int32 UTrackLabMotorWave::OnGeneratePCMAudio(TArray<uint8>& OutAudio, int32 NumSamples)
{
    // Nothing below reads live actor or physics state on the audio thread.
    TrackLab::MotorAudio::FControls Snapshot;
    TrackLab::MotorAudio::FStrikes Events;
    {
        FScopeLock Lock(&Guard);
        Snapshot = Target;
        Events = Pending;
        Pending = {};
    }
    OutAudio.SetNumUninitialized(NumSamples * int32(sizeof(int16)));
    int16* Samples = reinterpret_cast<int16*>(OutAudio.GetData());
    Generator.Render(Snapshot, Events, Samples, NumSamples / 2);
    if (NumSamples % 2) Samples[NumSamples - 1] = 0;
    return NumSamples;
}

ATrackLabAudio::ATrackLabAudio()
{
    PrimaryActorTick.bCanEverTick = true;
    Speaker = CreateDefaultSubobject<UAudioComponent>(TEXT("Motor"));
    SetRootComponent(Speaker);
    Speaker->SetAutoActivate(false);
    Speaker->bAllowSpatialization = false;
}

void ATrackLabAudio::Follow(ATrackLabDrive* Source)
{
    Vehicle = Source;
    AddTickPrerequisiteActor(Source);
    GConfig->GetBool(TEXT("TrackLab.Audio"), TEXT("Muted"), bMuted, GGameUserSettingsIni);
    GConfig->GetInt(TEXT("TrackLab.Audio"), TEXT("Volume"), Volume, GGameUserSettingsIni);
    Volume = FMath::Clamp(Volume, 0, 100);
    if (!GetWorld()->AllowAudioPlayback()) return;
    Wave = NewObject<UTrackLabMotorWave>(this);
    Wave->NumChannels = 2;
    Wave->SetSampleRate(TrackLab::MotorAudio::Rate);
    Wave->Duration = INDEFINITELY_LOOPING_DURATION;
    Speaker->SetSound(Wave);
    Speaker->Play();
}

void ATrackLabAudio::Tick(float DeltaSeconds)
{
    Super::Tick(DeltaSeconds);
    const ATrackLabDrive* Source = Vehicle.Get();
    const bool bActive = Source && Source->bReady && !Source->bControlsBlocked && FApp::HasFocus();
    APlayerController* PC = GetWorld()->GetFirstPlayerController();
    if (bActive && PC)
    {
        if (PC->WasInputKeyJustPressed(EKeys::M)) ToggleMute();
        if (PC->WasInputKeyJustPressed(EKeys::LeftBracket)) AdjustVolume(-5);
        if (PC->WasInputKeyJustPressed(EKeys::RightBracket)) AdjustVolume(5);
    }
    if (!Wave) return;
    if (!bActive || bMuted || Volume == 0)
    {
        Wave->Update({});
        return;
    }
    const FString& Id = Source->CarId;
    const bool bSix = Id == TEXT("Vela") || Id == TEXT("Ironvale") || Id == TEXT("M2") ||
                      Id == TEXT("Kessel") || Id == TEXT("Boreal") || Id == TEXT("Montier") || Id == TEXT("Aster");
    const int32 Cylinders = (Id == TEXT("FunCup") || Id == TEXT("Clio")) ? 4 : bSix ? 6 : 8;
    Wave->Update(TrackLab::MotorAudio::FControls::Read(Source->Car, Cylinders, Source->CameraMode == 3, Volume * .01));
}

void ATrackLabAudio::Contact(const TrackLab::FRaceImpact& Hit)
{
    if (Wave && !bMuted && Volume > 0 && FApp::HasFocus()) Wave->Strike(Hit);
}

void ATrackLabAudio::AdjustVolume(int32 DeltaPercent)
{
    Volume = FMath::Clamp(Volume + DeltaPercent, 0, 100);
    SaveLevels();
}

void ATrackLabAudio::ToggleMute()
{
    bMuted = !bMuted;
    SaveLevels();
}

void ATrackLabAudio::SaveLevels() const
{
    GConfig->SetBool(TEXT("TrackLab.Audio"), TEXT("Muted"), bMuted, GGameUserSettingsIni);
    GConfig->SetInt(TEXT("TrackLab.Audio"), TEXT("Volume"), Volume, GGameUserSettingsIni);
    GConfig->Flush(false, GGameUserSettingsIni);
}

void ATrackLabAudio::EndPlay(const EEndPlayReason::Type Reason)
{
    Speaker->Stop();
    Super::EndPlay(Reason);
}
