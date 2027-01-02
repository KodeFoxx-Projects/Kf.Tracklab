#pragma once

#include "CoreMinimal.h"
#include "GameFramework/Actor.h"
#include "Sound/SoundWaveProcedural.h"
#include "RecoveryVoice.h"
#include "TrackLabAudio.generated.h"

class ATrackLabDrive;
class UAudioComponent;
class UPrimitiveComponent;

namespace TrackLab
{
struct FRaceDynamics;
struct FRaceImpact;

enum class EMenuCue : uint8 { Silent, Focus, Click, Back, Confirm, Count };
inline constexpr int32 MenuClipCount = int32(EMenuCue::Count)-1;

namespace MotorAudio
{
struct FMenuEvents
{
    EMenuCue Pending = EMenuCue::Silent;
    double Level = 0., NextFocus = 0., NextAction = 0.;
    uint32 Epoch = 0;
    void Offer(EMenuCue Cue, double Volume, double Now);
};

struct FMenuVoice
{
    EMenuCue Active = EMenuCue::Silent;
    uint32 Epoch = 0;
    int32 Frame = 0;
    double Tail = 0., Last = 0.;
    void Mix(const FMenuEvents& Events, const TArray<int16>* Clips, int16* Samples, int32 Frames);
};

constexpr int32 Rate = 48000;
constexpr int32 GTIdleFrames = 316663;

struct FControls
{
    struct FFlatSpot { double Turns = 0., Step = 0., Level = 0.; };
    FFlatSpot Flats[4];
    double Leaves[2]{}, Mud[2]{}, Grit[2]{};
    double Wrench[2]{}, Cloth[2]{}, Wipe[2]{};
    double Rpm = 0., Rev = 0., Load = 0., Speed = 0., Gain = 0., Cabin = 0., Rain = 0.;
    double Skid[2]{}, Locked[2]{}, Water[2]{}, Grass[2]{}, Gravel[2]{}, Kerb[2]{};
    double Hub[2]{}, HubStep[2]{};
    double Scrape[2]{}, Grind[2]{}, Sparks[2]{}, Plough[2]{};
    int32 Cylinders = 8, Gear = 1;
    bool bGT = false;
    struct FRevMatch { uint8 Milliseconds = 126, PerMille = 113; } Blip;
    float Sweep = 0.f, FlowSpeed = 0.f;
    uint8 Supported = 0, GravelLoad[4]{};
    float ScrubPitch[2] = {1.f,1.f};
    struct FTripod { float Pitch=1.f, Level[2]={1.f,1.f}; bool bFixed = false; } Tripod;
    static FControls Read(const FRaceDynamics& Car, int32 Cylinders, bool bCabin, double Gain);
};

// Only published alongside live controls. Never stored in the Review ring.
struct FPassBy
{
    double Hertz = 0., Level[2]{}, Load = 0.;
    static FPassBy Read(const FControls& Mix, const FRaceDynamics& Player,
                        const FRaceDynamics& Other, double X, double Y, double Z);
};

enum class EDebris { Panel, Lens, Composite, Wheel };

struct FStrikes
{
    ERecoveryCue Cue = ERecoveryCue::Silent;
    uint8 RailMask = 0;
    double Hit[2]{}, Tear[2]{}, Graze[2]{};
    double Attack[2]{}, Metal[2]{}, Knock[2]{}, Clink[2]{};
    double Flap[2]{}, Sheet[2]{}, Shards[2]{};
    void Add(const FRaceImpact& Impact);
    void MergeContact(const FStrikes& Other);
    void Separate(EDebris Part, const FRaceImpact& Impact);
    void Bounce(EDebris Part, bool bRight, double ImpulseNs, double MassKg, double DistanceM);
};

// Only the audio render thread advances the mechanical cycle, filters and envelopes.
struct FGenerator
{
    struct FResonance
    {
        double Displacement = 0., Velocity = 0.;
        double Step(double Excitation, double Pitch, double Damping);
    };
    struct FRivalMotor
    {
        FResonance Pipe, Intake;
        double Phase = .31, Hertz = 0., Pressure = 1., Load = 0., Level[2]{};
        double Breath = 0., Timing = 1.;
        uint32 Seed = 24173;
        int32 Cylinder = 0;
        double Step(const FPassBy& Target, int32 Cylinders);
    } Rival;
    struct FDebrisSound
    {
        FResonance TinMode, Lens, Splinter, ShellMode, RubberMode;
        double Tear = 0., Rip = 0., Sheet = 0., Shards = 0., Clink = 0., Flap = 0., Knock = 0.;
        int32 FramesLeft = 0;
        void Trigger(const FStrikes& Events, int32 S);
        double Step(double Noise, double Low, double Mid, int32 S);
    };
    struct FRotation
    {
        double Phase = 0., LastTurns = 0., Error = 0.;
        bool bActive = false;
        void Align(const FControls::FFlatSpot& Patch);
        double Cross(const FControls::FFlatSpot& Patch);
    };
    FRotation Rotation[4];
    struct FBladeFlex
    {
        static constexpr int32 Duration = 3120; // 65 ms at 48 kHz
        bool bArmed = false, bFar = false;
        int32 Left = 0;
        FResonance Lip;
        void Follow(const FControls& T);
    } Flex;
    struct FPitTools
    {
        double Wrench = 0., Cloth = 0., Hammer = 0.;
        FResonance Air;
        double Step(const FControls& Target, int32 S, double Noise, double Low, double Mid);
    };
    struct FScatter
    {
        FResonance Liner;
        uint8 LastWheels = 0, LastSupport = 0;
        uint32 Sequence = 0;
        int32 Left = 0;
        double TravelM = 0., Texture = 0.;
        int32 NextTexture = 0;
        double GapM = 3., StepM = 0., Strength = 0., Level = 0., Pitch = 0., Exit = 0.;
        void Follow(const FControls& Target, int32 Side);
        void Throw(double Force);
        double Step(double Noise, double Grit);
    };
    struct FMetalRing
    {
        FResonance Bass, Mid, High;
        int32 Left = 0;
        bool bRail = false;
        void Strike(double Strength, bool bSteel);
        double Step();
    };
    struct FChannel
    {
        double Low = 0., Mid = 0., Squeal = 0., Band = 0., Cabin = 0.;
        double Skid = 0., Locked = 0., Water = 0., Wake = 0., Grass = 0., Gravel = 0., Kerb = 0.;
        double Hit = 0., Graze = 0., Stone = 0.;
        double TyrePitch = 1.;
        double Gust = 0., AirBand = 0.;
        double Roof = 0., RoofVelocity = 0., Wipe = 0.;
        double Scrape = 0., Attack = 0., Metal = 0.;
        double Grind = 0., Plough = 0., Ring = 0., RingVelocity = 0.;
        FDebrisSound Pieces;
        FScatter Scatter;
        FPitTools Tools;
        FMetalRing MetalRing;
        FResonance Tread, Rotor, Friction;
        double Hub = 0., HubPhase = 0.;
        double Leaves = 0., Mud = 0., Grit = 0.;
    };
    FChannel Side[2];
    uint32 Seed = 830119;
    double Phase = 0., Rpm = 0., Load = 0., Speed = 0., Gain = 0., Cabin = 0., Shift = 0., Rain = 0., MicRain = 0.;
    uint32 MotorSeed = 250633u;
    double Breath = 0., Flutter = 0.;
    double Manifold = 0., Charge = 0., PressureTarget = 0.;
    int32 FiringSlot = 0;
    FResonance Pipe, Intake;
    double IdlePosition = 0., IdleLevel = 0., IdlePitch = 1.;
    double Doppler = 1., Reception[2] = {1.,1.};
    double FlowSpeed = 0., KerbPhase = 0.;
    int32 Gear = 0, BlipLeft = 0;
    double BlipHeight = 0., BlipRate = 0.;
    FRecoveryVoice Radio;
    void Render(const FControls& Target, const FStrikes& Events, int16* Out, int32 Frames,
                const uint8* Speech = nullptr, const int16* Idle = nullptr,
                const FPassBy* Nearby = nullptr);
};
}
}

UCLASS()
class UTrackLabMotorWave : public USoundWaveProcedural
{
    GENERATED_BODY()

public:
    virtual int32 OnGeneratePCMAudio(TArray<uint8>& OutAudio, int32 NumSamples) override;
    void Update(const TrackLab::MotorAudio::FControls& Input,
                const TrackLab::MotorAudio::FStrikes* ReviewHits = nullptr,
                const TrackLab::MotorAudio::FPassBy* LiveRival = nullptr);
    void LoadRadio();
    void LoadEngine();
    void LoadMenuCues();
    void SetMenu(TrackLab::EMenuCue Cue, double Level);
    void Announce(TrackLab::ERecoveryCue Cue);
    void ClearImpacts();
    void Strike(const TrackLab::FRaceImpact& Impact);
    void Separate(TrackLab::MotorAudio::EDebris Part, const TrackLab::FRaceImpact& Impact);
    void Bounce(TrackLab::MotorAudio::EDebris Part, bool bRight, double ImpulseNs, double MassKg, double DistanceM);

private:
    TArray<uint8> Speech;
    TArray<int16> GTIdle;
    TArray<int16> MenuClips[TrackLab::MenuClipCount];
    TrackLab::MotorAudio::FMenuEvents MenuEvents;
    TrackLab::MotorAudio::FMenuVoice MenuVoices[TrackLab::MenuClipCount];
    FCriticalSection Guard;
    TrackLab::MotorAudio::FControls Target;
    TrackLab::MotorAudio::FPassBy Nearby;
    TrackLab::MotorAudio::FStrikes Pending;
    bool bReview = false, bRestart = false, bClearImpacts = false;
    TrackLab::MotorAudio::FGenerator Generator;
};

UCLASS()
class ATrackLabAudio : public AActor
{
    GENERATED_BODY()

public:
    ATrackLabAudio();
    void Follow(ATrackLabDrive* Source);
    static TrackLab::MotorAudio::FControls DrivingMix(const ATrackLabDrive* Source, double Gain);
    void Announce(TrackLab::ERecoveryCue Cue);
    void ClearImpacts();
    void Contact(const TrackLab::FRaceImpact& Hit);
    void WatchDebris(AActor* Piece, const TrackLab::FRaceImpact& Hit);
    virtual void Tick(float DeltaSeconds) override;
    virtual void EndPlay(const EEndPlayReason::Type Reason) override;
    bool IsMuted() const { return bMuted; }
    int32 VolumePercent() const { return Volume; }
    void LoadPreferences();
    void AdjustVolume(int32 DeltaPercent);
    void SilenceReview();
    void ToggleMute();
    void MenuCue(TrackLab::EMenuCue Cue);

private:
    UPROPERTY() TObjectPtr<UAudioComponent> Speaker;
    UPROPERTY() TObjectPtr<UTrackLabMotorWave> Wave;
    TWeakObjectPtr<ATrackLabDrive> Vehicle;
    int32 Volume = 65;
    bool bMuted = false, bMenuEnabled = false;
    double MenuLevel = -1.;
    void SaveLevels() const;
    UFUNCTION()
    void OnDebrisHit(UPrimitiveComponent* Piece, AActor* Other, UPrimitiveComponent* OtherComponent,
                     FVector NormalImpulse, const FHitResult& Hit);
};
