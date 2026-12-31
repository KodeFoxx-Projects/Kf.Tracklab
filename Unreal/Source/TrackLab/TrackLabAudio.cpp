#include "TrackLabAudio.h"

#include "TrackLabDrive.h"
#include "RaceSafety.h"
#include "Components/AudioComponent.h"
#include "Components/PrimitiveComponent.h"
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
    for (int32 S = 0; S < 2; ++S) C.Scrape[S] = std::sqrt(Unit(Car.ScrapeW[S] / 70000.));
    const double Rolling = Unit(Car.SpeedMps / 12.);
    double Effort = 0.;
    for (int32 I = 0; I < 4; ++I)
    {
        const auto& W = Car.Wheels[I];
        // All four wetness values track the visible rain, even when parked.
        // The dry Workshop overrides these independently of the main circuit.
        C.Rain += .25 * Unit(W.Wetness);
        const int32 S = I % 2;
        const bool bPaved = W.Surface == ERaceSurface::Asphalt || W.Surface == ERaceSurface::Kerb;
        if (W.bWheelReleased)
        {
            const auto& G = W.Ground;
            if (G.LoadN <= 0. || G.SpeedMps <= 0. || G.DragN <= 0.) continue;
            // Friction power on the exposed chassis, independent of display rate.
            // Combine corners by power. Wheel separation already has a strike.
            const double Power = G.DragN * G.SpeedMps;
            const double DragLevel = std::sqrt(Unit(Power / 48000.));
            if (bPaved)
            {
                const double Dry = 1. - Unit(W.Wetness);
                C.Grind[S] = Unit(std::hypot(C.Grind[S], DragLevel * (.65 + .35 * Dry)));
                if (G.SpeedMps > 3.) C.Sparks[S] = Unit(std::hypot(C.Sparks[S], DragLevel * std::sqrt(Dry)));
            }
            else C.Plough[S] = Unit(std::hypot(C.Plough[S], DragLevel));
            continue;
        }
        if (W.LoadN <= 0.) continue;
        Effort += std::abs(W.DriveN);
        const double Weight = Unit(4. * W.LoadN / (Car.Spec.MassKg * 9.81));
        const double Slip = std::hypot(W.SlipAngleRad, W.SlipRatio);
        const double Sliding = Unit((Slip - .065) * 5.) * Unit(std::max(Car.SpeedMps, std::abs(W.RimMps)) / 6.);
        const double Scrub = Weight * Sliding * (bPaved ? 1. : .14) * (1. - .6 * W.Wetness);
        // Check the brake and rim too, so wheelspin cannot trigger a lock.
        // Slip changes sign when reversing.
        const bool bLocked = W.BrakeN > 0. && Car.SpeedMps > 2. && std::abs(W.SlipRatio) > .92 &&
                             std::abs(W.RimMps) < .08 * Car.SpeedMps;
        if (bLocked) C.Locked[S] = std::max(C.Locked[S], Scrub);
        else C.Skid[S] = std::max(C.Skid[S], Scrub);
        const double Contact = .5 * Weight * Rolling;
        C.Water[S] += Contact * W.Wetness;
        switch (W.Surface)
        {
        case ERaceSurface::Grass: C.Grass[S] += Contact; break;
        case ERaceSurface::Gravel: C.Gravel[S] += Contact; break;
        case ERaceSurface::Dirt:
            C.Grass[S] += .48 * Contact;
            C.Gravel[S] += .28 * Contact;
            break;
        case ERaceSurface::Kerb:
            C.Kerb[S] += Contact * (.6 + .4 * Unit(W.KerbHeightM / .035));
            break;
        case ERaceSurface::Asphalt: break;
        }
    }
    C.Load = Unit(Effort / std::min(Car.Spec.DriveN, Car.Spec.PowerW / std::max(Car.SpeedMps, 1.)));
    return C;
}

void FStrikes::Add(const FRaceImpact& Impact)
{
    if (Impact.LostJ <= 0.) return;
    const int32 S = Impact.Corner & 1;
    const double Strength = Unit(std::sqrt(Impact.LostJ / 85000.));
    // At a fixed wall the attachment's tangential speed approximates the
    // sliding speed. Moving opponents have no relative tangent in this event.
    const double Along = std::abs(Impact.VelocityX * Impact.NormalY - Impact.VelocityY * Impact.NormalX);
    const double Glancing = !Impact.bVehicle && Impact.ClosingMps > 0. ?
        Unit((Along / Impact.ClosingMps - 1.6) / 1.8) : 0.;
    // The range's offset stack is rubber, the circuit's outer rails are
    // rolled steel. Pit wall and range perimeter use the hard wall response.
    const bool bTyres = !Impact.bVehicle && Impact.BarrierId == 1;
    const bool bRail = !Impact.bVehicle && Impact.BarrierId >= 1000 && Impact.BarrierId < FRaceSafety::PitWall;
    const double Body = bTyres ? .70 : bRail ? .82 : Impact.bVehicle ? .90 : 1.;
    const double Thud = Strength * Body * (1. - .66 * Glancing);
    const double Edge = std::sqrt(Unit(Impact.PeakLoadN / 180000.)) * Strength;
    Attack[S] = Unit(Attack[S] + Edge * (bTyres ? .14 : Impact.bVehicle ? .60 : 1.));
    Metal[S] = Unit(Metal[S] + Strength * (bRail ? 1. : Impact.bVehicle ? .42 : 0.));
    Hit[S] = Unit(Hit[S] + Thud);
    Hit[1-S] = Unit(Hit[1-S] + .42 * Thud);
    Graze[S] = Unit(Graze[S] + Strength * Glancing);
    if (Impact.bPanelReleased || Impact.bWheelReleased || Impact.bLampReleased || Impact.bGrilleReleased)
        Loose[S] = Unit(Loose[S] + Strength);
}

void FStrikes::Bounce(bool bRight, double ImpulseNs, double MassKg, double DistanceM)
{
    // Ignore support impulses and coalesce multiple contact points from
    // one bounce. Light lenses clink, heavier panels and wheels knock.
    if (!(MassKg > 0.) || !(ImpulseNs > .65 * MassKg)) return;
    const double Strength = Unit(ImpulseNs / std::sqrt(120. * MassKg)) / (1. + DistanceM*DistanceM / 196.);
    const double Bright = Unit((7. - MassKg) / 7.);
    const int32 S = bRight ? 1 : 0;
    Clink[S] = std::max(Clink[S], Strength * Bright);
    Knock[S] = std::max(Knock[S], Strength * (1. - .65 * Bright));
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
        auto& C = Side[S];
        if (T.Gain <= 0.) continue;
        C.Hit = Unit(C.Hit + Events.Hit[S]);
        C.Loose = Unit(C.Loose + Events.Loose[S]);
        C.Graze = Unit(C.Graze + Events.Graze[S]);
        C.Attack = Unit(C.Attack + Events.Attack[S]);
        C.Metal = Unit(C.Metal + Events.Metal[S]);
        C.Knock = std::max(C.Knock, Events.Knock[S]);
        C.Clink = std::max(C.Clink, Events.Clink[S]);
    }
    constexpr double Cycle = 6.283185307179586;
    for (int32 I = 0; I < Frames; ++I)
    {
        Gain += .004 * (T.Gain - Gain);
        Rpm += .0013 * (T.Rpm - Rpm);
        Load += .001 * (T.Load - Load);
        Speed += .001 * (T.Speed - Speed);
        Cabin += .001 * (T.Cabin - Cabin);
        Rain += .0002 * (T.Rain - Rain);
        Shift *= .9994;
        // Synthetic kerb ribs pass twice per metre up to the speed cap.
        KerbPhase += 130. * Speed / Rate;
        if (KerbPhase >= 1.) KerbPhase -= 1.;
        const double Rib = std::max(0., 1. - 6. * std::abs(KerbPhase - .5));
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
            C.Locked += .002 * (T.Locked[S] - C.Locked);
            C.Grass += .002 * (T.Grass[S] - C.Grass);
            C.Gravel += .002 * (T.Gravel[S] - C.Gravel);
            C.Kerb += .002 * (T.Kerb[S] - C.Kerb);
            C.Water += .002 * (T.Water[S] - C.Water);
            Seed = 1664525u * Seed + 1013904223u;
            const double Noise = Seed / 2147483648. - 1.;
            C.Low += .014 * (Noise - C.Low);
            C.Mid += .21 * (Noise - C.Mid);
            // Noise through a moving bandpass, excited by sliding tyres on this side.
            const double Freq = .104 + .039 * C.Skid + .011 * C.Low + .004 * S;
            C.Band += Freq * (Noise - C.Squeal - .115 * C.Band);
            C.Squeal += Freq * C.Band;
            // Sparse grit against the wheel well, broad grass rustle, and a
            // lower rubber rasp under braking than the resonant slide above.
            const double Grit = std::abs(Noise) > .994 - .009 * Speed ? Noise : 0.;
            C.Stone += .41 * (Grit - C.Stone);
            const double Road = .165 * C.Skid * C.Band + C.Locked * (.73 * C.Low + .32 * C.Mid + .036 * C.Band)
                              + C.Grass * (.75 * C.Low + .21 * C.Mid + .028 * Noise)
                              + C.Gravel * (.68 * C.Low + .19 * C.Mid + 1.3 * C.Stone)
                              + C.Kerb * (.78 * C.Low + .32 * (Rib - 1./6.) + .16 * Rib * C.Mid)
                              + .085 * C.Water * (Noise - C.Mid) + .25 * Speed * C.Low;
            // Sparse drops excite two slightly different damped body resonances.
            // Airflow masks the patter at speed while tyre spray rises.
            const double Drop = std::copysign(std::max(0., std::abs(Noise)-.997)*333., Noise);
            const double Tone = .175 + .038 * S;
            C.RoofVelocity += Tone * (Drop - C.Roof - .064 * C.RoofVelocity);
            C.Roof += Tone * C.RoofVelocity;
            const double Patter = Rain * (1. - .68 * Unit(1.6 * Speed)) *
                (.27 * C.Roof + .036 * (C.Mid - C.Low) + .009 * (Noise - C.Mid));
            C.Scrape += (T.Scrape[S] > C.Scrape ? .002 : .00035) * (T.Scrape[S] - C.Scrape);
            const double Rasp = std::max(C.Graze, C.Scrape);
            C.Grind += .002 * (T.Grind[S] - C.Grind);
            C.Plough += .002 * (T.Plough[S] - C.Plough);
            // Dry pavement throws short, bright ticks over a continuous rasp.
            // Soft ground displaces grit without exciting the metal resonance.
            const double Spark = std::abs(Noise) > .99975 ? T.Sparks[S] * Noise : 0.;
            const double Pitch = .49 + .045 * S;
            C.RingVelocity += Pitch * (Spark - C.Ring - .035 * C.RingVelocity);
            C.Ring += Pitch * C.RingVelocity;
            const double Floor = C.Grind * (.46 * C.Low + .16 * C.Mid + .08 * (Noise - C.Mid) + .09 * C.Band)
                               + .42 * C.Ring + C.Plough * (.77 * C.Low + .13 * C.Mid + .32 * C.Stone);
            const double Contact = C.Hit * (4.1 * C.Low + .48 * C.Mid) + .23 * C.Loose * (Noise - C.Mid)
                                 + Rasp * (.18 * (Noise - C.Mid) + .27 * (C.Mid - C.Low) + .13 * C.Squeal)
                                 + C.Attack * (.38 * Noise + .32 * C.Mid)
                                 + C.Metal * (.21 * C.Band + .31 * (C.Mid - C.Low))
                                 + C.Clink * (.29 * (Noise - C.Mid) + .17 * C.Squeal)
                                 + C.Knock * (1.8 * C.Low + .65 * C.Mid);
            C.Attack *= .9987;
            C.Metal *= .99986;
            C.Clink *= .9993;
            C.Hit *= .99979;
            C.Graze *= .99991;
            C.Loose *= .999875;
            C.Knock *= .99945;
            const double Mix = Engine + (.21 * Load + .05 * Speed) * C.Mid + .97 * Shift * C.Low + Road + Patter + Contact + Floor;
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
    if (Input.Gain > 0.) Target = Input;
    else
    {
        // Fade the current engine and contact tails. A default control frame
        // would switch to eight cylinders and first gear during the fade.
        Target.Gain = 0.;
        Pending = {};
    }
}

void UTrackLabMotorWave::Strike(const TrackLab::FRaceImpact& Impact)
{
    FScopeLock Lock(&Guard);
    if (Target.Gain > 0.) Pending.Add(Impact);
}

void UTrackLabMotorWave::Bounce(bool bRight, double ImpulseNs, double MassKg, double DistanceM)
{
    FScopeLock Lock(&Guard);
    if (Target.Gain > 0.) Pending.Bounce(bRight, ImpulseNs, MassKg, DistanceM);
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
    const bool bActive = Source && Source->bReady && !Source->bControlsBlocked && !Source->bPadLost && FApp::HasFocus();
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
    auto Mix = TrackLab::MotorAudio::FControls::Read(Source->Car, Cylinders, Source->CameraMode == 3, Volume * .01);
    if (Id == TEXT("Vela")) Mix.Rain *= .45; // Open cockpit, no roof panel.
    Wave->Update(Mix);
}

void ATrackLabAudio::Contact(const TrackLab::FRaceImpact& Hit)
{
    if (Wave && !bMuted && Volume > 0 && FApp::HasFocus()) Wave->Strike(Hit);
}

void ATrackLabAudio::WatchDebris(AActor* Piece)
{
    if (!Wave || !IsValid(Piece)) return;
    if (auto* Body = Cast<UPrimitiveComponent>(Piece->GetRootComponent()))
    {
        Body->SetNotifyRigidBodyCollision(true);
        Body->OnComponentHit.AddDynamic(this, &ATrackLabAudio::OnDebrisHit);
    }
}

void ATrackLabAudio::OnDebrisHit(UPrimitiveComponent* Piece, AActor*, UPrimitiveComponent*,
                                 FVector NormalImpulse, const FHitResult&)
{
    const auto* Source = Vehicle.Get();
    if (!Wave || !Source || Source->bControlsBlocked || Source->bPadLost ||
        bMuted || !Volume || !FApp::HasFocus() || !IsValid(Piece)) return;
    const auto& Car = Source->Car;
    const FVector Position = Piece->GetComponentLocation() * .01;
    const double X = Position.X - Car.X, Y = Position.Y - Car.Y;
    const bool bRight = Y * std::cos(Car.YawRad) - X * std::sin(Car.YawRad) > 0.;
    Wave->Bounce(bRight, NormalImpulse.Size() * .01, Piece->GetMass(), std::hypot(X,Y));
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
