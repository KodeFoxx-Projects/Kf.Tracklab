#include "TrackLabAudio.h"
#include "GlassWiper.h"
#include "LocalProfile.h"
#include "Decoders/VorbisAudioInfo.h"
#include "Interfaces/IAudioFormat.h"
#include "Misc/CommandLine.h"
#include "Misc/Parse.h"

#include "TrackLabDrive.h"
#include "WorkshopTerrain.h"
#include "Camera/CameraActor.h"
#include "TrackLabPitCrew.h"
#include "RaceSafety.h"
#include "Components/AudioComponent.h"
#include "Components/PrimitiveComponent.h"
#include "Engine/World.h"
#include "GameFramework/PlayerController.h"
#include "InputCoreTypes.h"
#include "Misc/App.h"
#include "Misc/ConfigCacheIni.h"
#include "Misc/ScopeLock.h"
#include "Misc/FileHelper.h"
#include "Misc/Paths.h"
#include <algorithm>
#include <cmath>

namespace TrackLab::MotorAudio
{
// Menu input is edge-triggered on the game thread. Coalesce simultaneous
// events and let a confirmation or a back action supersede a focus change.
void FMenuEvents::Offer(EMenuCue Cue, double Volume, double Now)
{
    if (Volume<=0.)
    {
        if (Level>0.) ++Epoch;
        Level = NextFocus = NextAction = 0.;
        Pending = EMenuCue::Silent;
        return;
    }
    Level = Volume;
    if (Cue<=Pending || Cue>=EMenuCue::Count) return;
    if (Cue==EMenuCue::Focus)
    {
        if (Now<NextFocus) return;
        NextFocus = Now+.145;
    }
    else
    {
        if (Now<NextAction && Cue==EMenuCue::Click) return;
        NextAction = Now+.063;
        NextFocus = Now+.228;
    }
    Pending = Cue;
}

void FMenuVoice::Mix(const FMenuEvents& Events, const TArray<int16>* Clips, int16* Samples, int32 Frames)
{
    // Never resume an interrupted cue after mute or focus loss, even if the
    // player returned between audio callbacks. The motor can stay paused.
    if (Epoch!=Events.Epoch || Events.Level<=0.)
    {
        *this = {};
        Epoch = Events.Epoch;
    }
    if (Events.Level<=0.) return;
    if (Events.Pending!=EMenuCue::Silent)
    {
        Active = Events.Pending;
        Tail = Last;
        Frame = 0;
    }
    if (Active==EMenuCue::Silent) return;
    const int32 Slot = int32(Active)-1;
    const auto& Clip = Clips[Slot];
    constexpr double Levels[] = {.14,.30,.29,.17};
    static_assert(UE_ARRAY_COUNT(Levels)==MenuClipCount);
    const double Scale = Events.Level*.8*Levels[Slot];
    static_assert(Rate==48000);
    for (int32 I=0; I<Frames; ++I,++Frame)
    {
        // Original mono clips are 32 kHz. Blend the previous tail out over
        // 2 ms and fit the cue into the remaining headroom of each channel.
        const int32 K = Frame*2/3;
        if (K+1>=Clip.Num()) { Active=EMenuCue::Silent; Last=0.; return; }
        const double Sample = Clip[K]+(Clip[K+1]-Clip[K])*((Frame*2)%3/3.);
        const double Fade = (std::min)(1.,(Frame+1)/96.);
        Last = Tail*(1.-Fade)+Sample*Scale*Fade;
        for (int32 S=0; S<2; ++S)
        {
            int16& Current = Samples[2*I+S];
            Current = int16(Current+Last*(1.-std::abs(int(Current))/32768.));
        }
    }
}

static double Unit(double X) { return std::clamp(X, 0., 1.); }

FControls FControls::Read(const FRaceDynamics& Car, int32 Count, bool bCabin, double Level)
{
    FControls C;
    C.Cylinders = Count;
    C.Rpm = Car.EngineRpm;
    C.Rev = Unit(C.Rpm / Car.Spec.RedlineRpm);
    C.Gear = Car.Gear;
    // Downshift envelopes from the eight FollowMotor profiles in TrackAudio.cs.
    switch (Car.Chassis)
    {
    case ERaceModel::GT:        C.Blip = {126,113}; break;
    case ERaceModel::Ironvale:  C.Blip = {195, 59}; break;
    case ERaceModel::FunCup:    C.Blip = {112, 86}; break;
    case ERaceModel::Vela:      C.Blip = { 81, 83}; break;
    case ERaceModel::Ridgeback: C.Blip = {158, 95}; break;
    case ERaceModel::Clio:      C.Blip = {144, 95}; break;
    case ERaceModel::M2:        C.Blip = { 97,104}; break;
    case ERaceModel::Apex:      C.Blip = {109,121}; break;
    }
    C.Cabin = bCabin ? 1. : 0.;
    C.Gain = Unit(Level);
    C.Speed = Unit(Car.SpeedMps / 65.);
    // The tyre and road controls saturate earlier than airflow on the straight.
    C.FlowSpeed = float(std::clamp(Car.SpeedMps/85.,0.,1.2));
    for (int32 S = 0; S < 2; ++S) C.Scrape[S] = std::sqrt(Unit(Car.ScrapeW[S] / 70000.));
    const double Rolling = Unit(Car.SpeedMps / 12.);
    // Match TrackAudio.SprayLevel. Loose surfaces have their own contact noise.
    const double Pace = Unit((Car.SpeedMps-3.)/53.);
    const double Spray = Pace*Pace*(3.-2.*Pace);
    double Effort = 0.;
    double ScrubLevel[2]{}, ScrubTone[2]{};
    for (int32 I = 0; I < 4; ++I)
    {
        const auto& W = Car.Wheels[I];
        // Follow the current fade-in and the dry Workshop override. Falling
        // rain can stop before the tyres dry, so Tick gates the patter separately.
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
        if (Weight>.01)
        {
            C.Supported |= uint8(1u<<I);
            if (W.Surface==ERaceSurface::Gravel) C.GravelLoad[I] = uint8(255.*Weight+.5);
        }
        const double Slip = std::hypot(W.SlipAngleRad, W.SlipRatio);
        const double Sliding = Unit((Slip - .065) * 5.) * Unit(std::max(Car.SpeedMps, std::abs(W.RimMps)) / 6.);
        const double Scrub = Weight * Sliding * (bPaved ? 1. : .14) * (1. - .6 * W.Wetness);
        // Check the brake and rim too, so wheelspin cannot trigger a lock.
        // Slip changes sign when reversing.
        const auto& Peak = W.PeakSlip;
        const bool bPeakLock = Peak.bLocked && Peak.LoadN > 0. && Peak.SpeedMps > 2.;
        // The rotor can bind without brake input after a suspension failure.
        const bool bLocked = bPeakLock || ((W.BrakeN > 0. || W.HubDragN > 0.) && Car.SpeedMps > 2. &&
            std::abs(W.SlipRatio) > .92 && std::abs(W.RimMps) < .08 * Car.SpeedMps);
        if (bLocked)
        {
            // A 120 Hz lock may end before the last substep in this frame.
            const double Rasp = bPeakLock ? Weight * Unit(Peak.SpeedMps / 6.) *
                (bPaved ? 1. : .14) * (1. - .6 * W.Wetness) : Scrub;
            C.Locked[S] = std::max(C.Locked[S], Rasp);
        }
        else if (Scrub>0. && W.GripN>0.)
        {
            // The tyres share a stereo side. Weight the pitch by loaded
            // contact so an unloaded inside wheel cannot voice the axle.
            const double Use = Unit(std::hypot(W.LongitudinalN,W.LateralN)/W.GripN);
            const double Ring = Scrub * Unit((Use-.50)*2.5);
            const double LongSlip = W.SlipRatio*(W.RimMps<0. ? -1. : 1.);
            const double Spin = Unit((LongSlip-.16)/.70);
            const double Brake = Unit((-LongSlip-.26)/.70);
            const double Corner = Unit((std::abs(W.SlipAngleRad)-.035)/.165);
            const double Tone = (I<2 ? 1.06 : .93) + .10*Spin + .06*Corner - .16*Brake - .09*W.Wetness;
            ScrubLevel[S] += Ring;
            ScrubTone[S] += Ring * Tone * (bPaved ? 1. : .78);
            C.Skid[S] = std::max(C.Skid[S], Ring);
        }
        const double Roll = bLocked ? 0. : Weight * Rolling * Unit(std::abs(W.RimMps) / 5.);
        // Only a retained, turning hub dissipates rotor power. Use the
        // stronger corner on each side so one rub never doubles in level.
        if (!bLocked && W.HubDragN > 0.)
        {
            const double Power = W.HubDragN * std::abs(W.RimMps);
            const double Bind = std::sqrt(Unit(Power / 4800.));
            if (Bind > C.Hub[S])
            {
                C.Hub[S] = Bind;
                C.HubStep[S] = std::abs(W.RimMps) / (6.283185307179586 * Car.Spec.WheelRadius * Rate);
            }
        }
        if (Roll > 0. && W.LockDamage > 0.)
        {
            // Signed spin relative to the worn patch, in the direction of travel.
            constexpr double Cycle = 6.283185307179586;
            const double Turns = (W.SpinRad - W.FlatSpotRad) * std::copysign(1.,W.RimMps) / Cycle;
            C.Flats[I] = {Turns, std::abs(W.RimMps)/(Cycle * Car.Spec.WheelRadius * Rate),
                          Roll * std::sqrt(Unit(W.LockDamage)) * (bPaved ? 1. : .35)};
        }
        // Off-road contact already has a surface sound. On hard ground,
        // use the actual retained coverage as wet and dry tread clean up.
        if (bPaved && Roll > 0. && W.Pickup.Total() > 0.f)
        {
            const double Soil = Roll * W.Pickup.Dirt;
            C.Leaves[S] = Unit(std::hypot(C.Leaves[S],Roll * W.Pickup.Grass));
            C.Mud[S] = Unit(std::hypot(C.Mud[S],Soil * W.Wetness));
            C.Grit[S] = Unit(std::hypot(C.Grit[S],Soil * (1. - W.Wetness)));
        }
        const double Contact = .5 * Weight * Rolling;
        if (bPaved) C.Water[S] += .5 * Weight * Spray * Unit(W.Wetness);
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
    const double Size = Car.Chassis==ERaceModel::Ridgeback ? .68 : Car.Chassis==ERaceModel::Ironvale ? .78 :
                        Car.Chassis==ERaceModel::Apex ? .89 : Car.Chassis==ERaceModel::Clio ? 1.10 :
                        Car.Chassis==ERaceModel::Vela ? 1.05 : 1.;
    for (int32 S=0; S<2; ++S)
        if (ScrubLevel[S]>0.) C.ScrubPitch[S] = float(Size*ScrubTone[S]/ScrubLevel[S]);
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
    if (bRail) RailMask |= uint8(1u<<S);
    const double Body = bTyres ? .70 : bRail ? .82 : Impact.bVehicle ? .90 : 1.;
    const double Thud = Strength * Body * (1. - .66 * Glancing);
    const double Edge = std::sqrt(Unit(Impact.PeakLoadN / 180000.)) * Strength;
    Attack[S] = Unit(Attack[S] + Edge * (bTyres ? .14 : Impact.bVehicle ? .60 : 1.));
    Metal[S] = Unit(Metal[S] + Strength * (bRail ? 1. : Impact.bVehicle ? .42 : 0.));
    Hit[S] = Unit(Hit[S] + Thud);
    Hit[1-S] = Unit(Hit[1-S] + .42 * Thud);
    Graze[S] = Unit(Graze[S] + Strength * Glancing);
    // A surviving hinge creases the seam. Only a spawned part can tear free.
    Tear[S] = std::max(Tear[S], .43 * std::sqrt(Unit(Impact.HingeJ / 5.)));
}

void FStrikes::MergeContact(const FStrikes& Other)
{
    // One callback may span multiple captured frames. Preserve simultaneous
    // contacts on both sides without copying the live radio cue.
    RailMask |= Other.RailMask;
    for (int32 S=0; S<2; ++S)
    {
        Hit[S] = std::max(Hit[S],Other.Hit[S]);
        Tear[S] = std::max(Tear[S],Other.Tear[S]);
        Graze[S] = std::max(Graze[S],Other.Graze[S]);
        Attack[S] = std::max(Attack[S],Other.Attack[S]);
        Metal[S] = std::max(Metal[S],Other.Metal[S]);
        Knock[S] = std::max(Knock[S],Other.Knock[S]);
        Clink[S] = std::max(Clink[S],Other.Clink[S]);
        Flap[S] = std::max(Flap[S],Other.Flap[S]);
        Sheet[S] = std::max(Sheet[S],Other.Sheet[S]);
        Shards[S] = std::max(Shards[S],Other.Shards[S]);
    }
}

void FStrikes::Separate(EDebris Part, const FRaceImpact& Impact)
{
    const int32 S = Impact.Corner & 1;
    const double Strength = std::sqrt(Unit(Impact.LostJ / 48000.));
    switch (Part)
    {
    case EDebris::Panel: Tear[S] = std::max(Tear[S], Strength); break;
    case EDebris::Lens: Shards[S] = std::max(Shards[S], Strength); break;
    case EDebris::Composite: Flap[S] = std::max(Flap[S], Strength); break;
    case EDebris::Wheel:
        Knock[S] = std::max(Knock[S], Strength);
        Sheet[S] = std::max(Sheet[S], .45 * Strength);
        break;
    }
}

void FStrikes::Bounce(EDebris Part, bool bRight, double ImpulseNs, double MassKg, double DistanceM)
{
    // Coalesce contact points per voice and side. A bounce never replays
    // the tearing or glass break, even if the body hits another barrier.
    if (!(MassKg > 0.) || !(ImpulseNs > .65 * MassKg)) return;
    const double Strength = Unit(ImpulseNs / std::sqrt(120. * MassKg)) / (1. + DistanceM*DistanceM / 196.);
    const int32 S = bRight ? 1 : 0;
    switch (Part)
    {
    case EDebris::Panel: Sheet[S] = std::max(Sheet[S], Strength); break;
    case EDebris::Lens: Clink[S] = std::max(Clink[S], Strength); break;
    case EDebris::Composite: Flap[S] = std::max(Flap[S], Strength); break;
    case EDebris::Wheel: Knock[S] = std::max(Knock[S], Strength); break;
    }
}

double FGenerator::FResonance::Step(double Excitation, double Pitch, double Damping)
{
    Velocity += Pitch * (Excitation - Displacement - Damping * Velocity);
    Displacement += Pitch * Velocity;
    return Displacement;
}

void FGenerator::FMetalRing::Strike(double Strength, bool bSteel)
{
    if (Strength<=0.) return;
    if (!Left || bRail!=bSteel) *this = {};
    bRail = bSteel;
    Left = Rate*2;
    // Keep repeated contacts on one rail in phase. Bound the kick when
    // adjoining barrier sections take load in quick succession.
    Bass.Velocity = std::min(.14,Bass.Velocity + .088*Strength);
    Mid.Velocity = std::min(.11,Mid.Velocity + .071*Strength);
    High.Velocity = std::min(.08,High.Velocity + .045*Strength);
}

double FGenerator::FMetalRing::Step()
{
    if (!Left) return 0.;
    --Left;
    // CollisionSynth.Strike: 184/327/963 Hz on the rail, 211/577/1011 Hz
    // with shorter decay on a vehicle. Pitch is 2*sin(pi*Hz/48000).
    return bRail ?
        Bass.Step(0.,.024085,.0094) + Mid.Step(0.,.042801,.0053) + High.Step(0.,.125974,.0018) :
        Bass.Step(0.,.027619,.0302) + Mid.Step(0.,.075512,.0110) + High.Step(0.,.13224,.0063);
}

void FGenerator::FDebrisSound::Trigger(const FStrikes& Events, int32 S)
{
    if (Events.Tear[S] + Events.Sheet[S] + Events.Shards[S] + Events.Clink[S] +
        Events.Flap[S] + Events.Knock[S] <= 0.) return;
    FramesLeft = Rate * 2;
    Tear = std::max(Tear, Events.Tear[S]);
    Rip = std::max(Rip, Events.Tear[S]);
    Flap = std::max(Flap, Events.Flap[S]);
    Sheet = std::max(Sheet, Events.Sheet[S]);
    Shards = std::max(Shards, Events.Shards[S]);
    Knock = std::max(Knock, Events.Knock[S]);
    Clink = std::max(Clink, Events.Clink[S]);
}

double FGenerator::FDebrisSound::Step(double Noise, double Low, double Mid, int32 S)
{
    if (!FramesLeft) return 0.;
    // Rivets give way in uneven bursts as the sheet relaxes. The
    // resulting low ring is also excited by a panel striking the road.
    if (std::abs(Noise) > .9991) Rip = Tear;
    const double Tin = TinMode.Step((Rip + Sheet) * Noise, .047 + .026 * Tear, .038);
    // Two inharmonic glass modes catch sparse, fading splinters.
    const double Tick = std::abs(Noise) > .9984 ? Shards * Noise : 0.;
    const double Glass = Lens.Step(Tick + .12 * Clink * Noise, .408 + .03 * S, .006)
                       + Splinter.Step(.74 * Tick + .09 * Clink * Noise, .739 + .02 * S, .008);
    const double Shell = ShellMode.Step(Flap * Noise, .104, .098);
    const double Rubber = RubberMode.Step(Knock * Noise, .013, .106);
    const double Sample = .31 * Tin + Rip * (.30 * Noise + .32 * Mid)
                         + Sheet * (.27 * Mid + .09 * Noise)
                         + .32 * Glass + (.20 * Clink + .14 * Shards) * (Noise - Mid)
                         + .46 * Shell + Flap * (.38 * Mid + .12 * Noise)
                         + .93 * Rubber + Knock * (1.8 * Low + .37 * Mid);
    Clink *= .9993;
    Tear *= .99986;
    Rip *= .9968;
    Sheet *= .99942;
    Flap *= .99949;
    Shards *= .99984;
    Knock *= .99945;
    // All envelopes are below the PCM16 noise floor by two seconds.
    if (--FramesLeft == 0) *this = {};
    return Sample;
}

void FGenerator::FRotation::Align(const FControls::FFlatSpot& Patch)
{
    if (Patch.Level <= 0.) { *this = {}; return; }
    if (!bActive) Phase = Patch.Turns - std::floor(Patch.Turns);
    else if (LastTurns != Patch.Turns) Error = std::remainder(Patch.Turns - Phase,1.);
    LastTurns = Patch.Turns;
    bActive = true;
}

double FGenerator::FRotation::Cross(const FControls::FFlatSpot& Patch)
{
    if (!bActive) return 0.;
    // Steer gently toward each new physics snapshot. Jumping straight to
    // its angle could count the same crossing twice at a buffer boundary.
    const double Limit = Patch.Step * .2;
    const double Correction = std::clamp(Error * .0005,-Limit,Limit);
    Error -= Correction;
    Phase += Patch.Step + Correction;
    if (Phase < 1.) return 0.;
    Phase -= 1.;
    return Patch.Level;
}

void FGenerator::FBladeFlex::Follow(const FControls& T)
{
    // One flex per half-stroke. Wait for a crossing of the middle of
    // the screen so opening a camera or seeking at an end cannot click.
    if (T.Cabin<=0. || T.Gain<=0.)
    {
        bArmed=false;
        if (Left>=Duration) Left=0;
    }
    else if (T.Sweep>.18f && T.Sweep<.82f) bArmed=true;
    else if (bArmed && (T.Sweep<.08f || T.Sweep>.92f))
    {
        bArmed=false;
        bFar=T.Sweep>.5f;
        // Invert the crank motion near its stop. Schedule inside the audio
        // buffer instead of waiting for a frame at exactly zero blade speed.
        const double Edge = bFar ? 1.-T.Sweep : T.Sweep;
        const double Seconds = Glass::FWiper::Period*std::asin(std::sqrt(Edge))/3.141592653589793;
        Left=Duration+int32(Seconds*Rate+.5);
        Lip={0.,bFar ? -.84 : 1.};
    }
}

// GravelAudio.cs: a short arch strike on entry, smaller stones as
// loaded tyres cover ground and a quieter last scatter on exit.
void FGenerator::FScatter::Follow(const FControls& T, int32 S)
{
    const double SpeedMps = 85.*T.FlowSpeed;
    if (T.Gain<=0. || SpeedMps<1.)
    {
        LastWheels = LastSupport = 0;
        GapM = 3.;
        Exit = StepM = Texture = TravelM = 0.;
        NextTexture = 0;
        return;
    }
    const uint8 Wheels = uint8((T.GravelLoad[S] ? 1u<<S : 0u) | (T.GravelLoad[S+2] ? 4u<<S : 0u));
    const double Fraction = (T.GravelLoad[S]+T.GravelLoad[S+2])/510.;
    // A cold start or seek has no previous support. A wheel must stay
    // loaded across the boundary, so lift-off and part loss stay silent.
    if (!Wheels && (LastWheels & T.Supported)) Exit = .50*Strength;
    Strength = (.42+.58*Unit(SpeedMps/38.))*std::sqrt(Fraction);
    if (!LastWheels && (Wheels & LastSupport)) Throw(Strength);
    if (!Wheels) { GapM = 3.; Texture = 0.; NextTexture = 0; }
    else Exit = 0.;
    StepM = SpeedMps*Fraction/Rate;
    LastWheels = Wheels;
    LastSupport = T.Supported;
}

void FGenerator::FScatter::Throw(double Force)
{
    if (Left>0) return;
    ++Sequence;
    const double Variety = ((Sequence*59u)%97u)/96.;
    GapM = 2.6+.073*((Sequence*43u)%67u);
    Pitch = .105+.13*Variety;
    Level = Force*(.85+.25*Variety);
    Left = Rate*77/1000;
    Liner = {};
}

double FGenerator::FScatter::Step(double Noise, double Grit)
{
    if (StepM>0.)
    {
        GapM -= StepM;
        TravelM += StepM;
        // GravelAudio.cs varies the rolling bed with distance, independent
        // of the separate stone strikes. Update this slow envelope at 1 kHz.
        if (--NextTexture<=0)
        {
            NextTexture = Rate/1000;
            Texture = .15*(std::sin(1.32*TravelM)+.6*std::sin(3.93*TravelM));
        }
    }
    if (Left<=0 && Exit>0.) { Throw(Exit); Exit = 0.; }
    if (Left<=0 && StepM>0. && GapM<=0.) Throw(.48*Strength);
    if (Left<=0) return 0.;
    constexpr int32 Duration = Rate*77/1000;
    const double Tail = double(Left)/Duration;
    // A hard knock followed by smaller stones rattling against the liner.
    const int32 Age = Duration-Left--;
    const double Knock = Age==0 ? 3.1 : Age==int32(3200.*Pitch) ? 1.35 : 0.;
    const double Arch = Liner.Step(Knock+.53*Grit,Pitch,.085);
    return Level*Tail*Tail*(1.12*Arch+.32*Grit+.031*Noise);
}

double FGenerator::FPitTools::Step(const FControls& T, int32 S, double Noise, double Low, double Mid)
{
    // Continuous controls follow the current pose. No queued gun burst
    // can fire after a cancelled stop or on return from the Workshop.
    Cloth += (T.Cloth[S] > 0. ? .0016 : .005) * (T.Cloth[S] - Cloth);
    Wrench += (T.Wrench[S] > 0. ? .003 : .005) * (T.Wrench[S] - Wrench);
    double Sample = Cloth * (.38 * Low + .16 * Mid + .057 * (Noise - Mid));
    if (Wrench > .00001)
    {
        Hammer += (19. + 16. * Wrench + 2. * S) / Rate;
        if (Hammer >= 1.) Hammer -= 1.;
        const double Pulse = std::max(0.,1. - 6. * Hammer);
        const double Whirr = Air.Step(Noise,.154 + .104 * Wrench + .013 * S,.052);
        Sample += Wrench * (.092 * Whirr + .064 * (Noise - Mid) + Pulse * (.72 * Mid + .24 * Noise));
    }
    else if (Wrench > 0.) { Wrench = Hammer = 0.; Air = {}; }
    if (Cloth < .00001) Cloth = 0.;
    return Sample;
}

FPassBy FPassBy::Read(const FControls& Mix, const FRaceDynamics& Player,
                       const FRaceDynamics& Other, double X, double Y, double Z)
{
    const double RangeSq = X*X+Y*Y+Z*Z;
    if (RangeSq>=90.*90. || Other.EngineRpm<=0.) return {};
    const double Range = std::sqrt(RangeSq);
    const double C = std::cos(Other.YawRad), S = std::sin(Other.YawRad);
    const double VX = Other.ForwardMps*C-Other.RightMps*S;
    const double VY = Other.ForwardMps*S+Other.RightMps*C;
    const double A = std::cos(Player.YawRad), B = std::sin(Player.YawRad);
    const double Right = Y*A-X*B, Forward = X*A+Y*B;
    const double Source = (X*VX+Y*VY)/std::max(1.,Range);
    const double Listener = Mix.Tripod.bFixed ? 0. :
        (Forward*Player.ForwardMps + Right*Player.RightMps)/std::max(1.,Range);
    const double Speed = std::sqrt(std::max(100.,VX*VX+VY*VY));
    const double Pan = Mix.Tripod.bFixed ?
        -.43*Source/Speed*std::clamp((Y*VX-X*VY)/(4.*Speed),-1.,1.) :
        .68*Right/std::max(2.,Range);
    const double Distance = Mix.Tripod.bFixed ? 14. : 6.;
    // Equal-power stereo, with enough range to hear the next TV approach.
    const double Level = (.11-.065*Mix.Cabin)*Unit((90.-Range)/30.)*Distance /
                         std::sqrt((Distance*Distance+RangeSq)*(1.+Pan*Pan));
    FPassBy Result;
    Result.Hertz = Other.EngineRpm*Mix.Cylinders/120. *
                   (343.+std::clamp(Listener,-85.,105.))/(343.+std::clamp(Source,-85.,105.));
    Result.Level[0] = Level*(1.-Pan);
    Result.Level[1] = Level*(1.+Pan);
    double Effort = 0.;
    for (const auto& W : Other.Wheels) Effort += std::abs(W.DriveN);
    Result.Load = Unit(Effort/std::min(Other.Spec.DriveN,Other.Spec.PowerW/std::max(1.,Other.SpeedMps)));
    return Result;
}

double FGenerator::FRivalMotor::Step(const FPassBy& Target, int32 Cylinders)
{
    if (Hertz==0.) Hertz = Target.Hertz;
    Hertz += .001*(Target.Hertz-Hertz);
    Load += .0008*(Target.Load-Load);
    for (int32 S=0; S<2; ++S) Level[S] += .001*(Target.Level[S]-Level[S]);
    Seed = Seed*1664525u+1013904223u;
    const double Air = (Seed>>16)/32768.-1.;
    Breath += .078*(Air-Breath);
    Phase += Timing*Hertz/Rate;
    if (Phase>=1.)
    {
        Phase -= 1.;
        if (++Cylinder>=Cylinders) Cylinder = 0;
        Pressure = (1.+.27*Air)*((Cylinder&1) ? 1.24 : .76)*(Cylinder==0 ? 1.25 : 1.);
        Timing = 1.+.026*Air;
    }
    // A soft-edged pulse once per firing. Vary pressure at the zero crossing
    // and feed the same tuned intake and exhaust bands as the player.
    const double X = Phase-.5;
    const double Pulse = Pressure*X*(1.-4.*X*X)/(.016+(4.+Load)*X*X);
    Pipe.Step(Pulse,Cylinders==4 ? .038 : Cylinders==6 ? .019 : .029,.68);
    Intake.Step(.34*Pulse+1.6*Breath,Cylinders==4 ? .138 : Cylinders==6 ? .076 : .109,.29);
    return (.36+.62*Load)*(.71*Pulse+.39*Pipe.Velocity+.24*Intake.Velocity+1.07*Breath);
}

void FGenerator::Render(const FControls& T, const FStrikes& Events, int16* Out, int32 Frames, const uint8* Speech, const int16* Idle,
                        const FPassBy* Nearby)
{
    if (T.Gain <= 0. && Gain < .00001)
    {
        *this = FGenerator{};
        std::fill_n(Out, Frames * 2, int16(0));
        return;
    }
    Radio.Start(T.Gain>0. && Speech ? Events.Cue : ERecoveryCue::Cancel);
    if (Rpm == 0.)
    {
        Rpm = T.Rpm;
        Manifold = T.Load;
        Doppler = T.Tripod.Pitch;
        for (int32 S=0; S<2; ++S)
        {
            Reception[S] = T.Tripod.Level[S];
            // Starting or seeking on wet tarmac is not a splash.
            Side[S].Water = Side[S].Wake = T.Water[S];
        }
    }
    if (Gear != 0 && Gear != T.Gear)
    {
        Shift = 1.;
        BlipLeft = 0;
        // A shorter ratio under braking raises crank speed. Keep forward
        // changes distinct from reverse, a rolling start and a stalled shaft.
        if (T.Gain>0. && Gear>T.Gear && T.Gear>0 && T.Rpm>Rpm && T.Rev>0. && T.Speed>4./65. && T.Blip.Milliseconds)
        {
            const double Pace = Unit((65.*T.Speed-4.)/13.);
            const double Match = Pace*Pace*(3.-2.*Pace);
            BlipHeight = Match*T.Blip.PerMille*.001;
            BlipLeft = T.Blip.Milliseconds*(Rate/1000);
            BlipRate = 1./BlipLeft;
            Shift -= .56 * Match;
        }
    }
    Gear = T.Gear;
    Flex.Follow(T);
    const double Redline = BlipLeft && T.Rev>0. ? T.Rpm/T.Rev : 0.;
    // Keep the crank model in front. The recorded exhaust texture belongs
    // only to the exterior GT near its 950 rpm idle, including recorded views.
    if (!T.bGT && T.Gain>0.) IdleLevel = IdlePosition = 0.;
    const double Low = T.bGT && T.Cabin==0. && T.Rpm>0. ? Unit((1800.-T.Rpm)/800.) : 0.;
    const double Bed = Low*Low*(3.-2.*Low) * (1.-.85*T.Load) * Unit(1.-6.5*T.Speed);
    const double IdleRate = std::clamp(T.Rpm/950.,.88,1.30);
    // A trackside microphone hears the shower independent of the passing
    // vehicle's roof and speed. Keep the tyres with the moving source.
    const double RoofRain = T.Tripod.bFixed ? 0. : T.Rain;
    const double FixedRain = T.Tripod.bFixed && T.Rain>0. ? 1. : 0.;
    const bool bRival = Nearby && Nearby->Hertz>0. && T.Gain>0.;
    if (!bRival && Rival.Hertz>0.) Rival = {};
    const bool bIdle = Idle && (Bed>0. || IdleLevel>1.e-6);
    for (int32 I=0; I<4; ++I) Rotation[I].Align(T.Flats[I]);
    for (int32 S = 0; S < 2; ++S)
    {
        auto& C = Side[S];
        C.Scatter.Follow(T,S);
        if (T.Gain <= 0.) continue;
        C.Hit = Unit(C.Hit + Events.Hit[S]);
        C.Pieces.Trigger(Events, S);
        C.Graze = Unit(C.Graze + Events.Graze[S]);
        C.Attack = Unit(C.Attack + Events.Attack[S]);
        C.Metal = Unit(C.Metal + Events.Metal[S]);
        C.MetalRing.Strike(Events.Metal[S], (Events.RailMask & (1u<<S))!=0);
    }
    constexpr double Cycle = 6.283185307179586;
    for (int32 I = 0; I < Frames; ++I)
    {
        Gain += .004 * (T.Gain - Gain);
        // The pedal touch peaks one third of the way through the shift.
        // Only the sound follows this transient. Never reset crank phase.
        double Lift = 0.;
        if (BlipLeft>0)
        {
            const double Remaining = BlipLeft-- * BlipRate;
            Lift = BlipHeight*6.75*(1.-Remaining)*Remaining*Remaining;
        }
        Rpm += .0013 * (T.Rpm + (Lift>0. ? Redline*std::min(Lift,1.-T.Rev) : 0.) - Rpm);
        Load += .001 * (T.Load - Load);
        Speed += .001 * (T.Speed - Speed);
        FlowSpeed += .0004 * (T.FlowSpeed - FlowSpeed);
        const double WindLevel = FlowSpeed*(.07+.315*FlowSpeed);
        Cabin += .001 * (T.Cabin - Cabin);
        Rain += .0002 * (RoofRain - Rain);
        MicRain += .0002 * (FixedRain - MicRain);
        Shift *= .9994;
        // A fixed microphone hears the engine, squeal and kerb ribs pass
        // together. Keep the unshifted wheel, crank and contact controls.
        Doppler += .001 * (T.Tripod.Pitch - Doppler);
        KerbPhase += 130. * Speed * Doppler / Rate;
        if (KerbPhase >= 1.) KerbPhase -= 1.;
        const double Rib = std::max(0., 1. - 6. * std::abs(KerbPhase - .5));
        // A four-stroke cycle takes two crank revolutions. Keep phase continuous across shifts.
        Phase += Cycle * Rpm * Doppler / (120. * Rate);
        if (Phase >= Cycle) Phase -= Cycle;
        const double Passing = bRival ? Rival.Step(*Nearby,T.Cylinders) : 0.;
        const double Engineer = Radio.Step(Speech);
        // Brief, soft rubber release and a lower thud against the park stop.
        double Thud=0., Rubber=0.;
        if (Flex.Left>0 && --Flex.Left<Flex.Duration)
        {
            const double Tail=double(Flex.Left)/Flex.Duration;
            Thud=.058*Cabin*Tail*Flex.Lip.Step(0.,Flex.bFar ? .027 : .019,.13);
            Rubber=Cabin*Tail*Tail*std::min(1.,(1.-Tail)*15.);
        }
        // One pressure pulse per firing event. Let each cylinder breathe
        // differently and vary the pressure with an independent noise stream.
        MotorSeed = 1664525u * MotorSeed + 1013904223u;
        const double Air = MotorSeed / 2147483648. - 1.;
        Breath += .083 * (Air - Breath);
        Flutter += .003 * (Air - Flutter);
        const bool bSix = T.Cylinders == 6;
        const bool bFour = T.Cylinders == 4;
        const double Bank = std::sin(.5 * T.Cylinders * Phase);
        const double Crank = std::sin(2. * Phase);
        // Pick the next charge between firing peaks. Sample the engine
        // stream once per event so callback size cannot change the rhythm.
        const double Angle = Phase * T.Cylinders;
        const int32 Slot = int32(Angle/Cycle+.5);
        const int32 NextSlot = Slot==T.Cylinders ? 0 : Slot;
        if (NextSlot!=FiringSlot)
        {
            FiringSlot = NextSlot;
            PressureTarget = Air;
        }
        Charge += .12 * (PressureTarget - Charge);
        Manifold += .00014 * (T.Load - Manifold);
        const double Running = Unit((Rpm-1050.)/850.);
        const double Opening = Running * std::max(0.,Load-Manifold);
        const double Coast = Running * (1.-Unit(3.*Load)) * Unit(4.*Speed);
        const double Variation = Running * Charge;
        const double HalfOrder = std::sin(Phase);
        const double Fire = Angle + .13 * HalfOrder + (.26+.09*Coast)*Variation
                          + (bFour ? .05 : .33) * Bank + .16 * Crank + 1.8 * Flutter;
        // The closed throttle softens the note and lets the uneven pulses through.
        const double Overrun = (1. - Load) * Speed;
        const double Pressure = 1. + .22 * Bank + .16 * Crank + .65 * Breath
                              + (1.8 + 5. * Overrun) * Flutter
                              + (.53+.33*Coast)*Variation - .17*Running;
        // A steep leading edge excites the exhaust and intake chambers.
        // Narrower pulses sharpen under load. Limit bandwidth at high revs.
        const double Shape = 4. + 5. * Load - 2. * T.Rev;
        const double Wave = std::sin(Fire);
        const double Combustion = std::max(.0,Pressure) * (3.35 + Load) * Wave / (1. + Shape * (1. - std::cos(Fire)));
        Pipe.Step(Combustion, bFour ? .038 : bSix ? .019 : .029, .58);
        // An opening throttle briefly brings out the intake before revs rise.
        Intake.Step(Combustion + Breath * (1.1 + Load + 3. * Overrun + 1.15*Running + 4.*Opening),
                    bFour ? .138 : bSix ? .076 : .109, .26);
        const double Exhaust = (.69-.15*Running)*Combustion + (.44+.17*Running)*Pipe.Velocity
                             + (.25+.29*Opening)*Intake.Velocity
                             + Running*(.22*HalfOrder + .10*Crank)
                             + .23 * Crank + .17 * Bank + .36 * Flutter;
        double Engine = Exhaust * (.109 + .18 * Load + .058 * T.Rev - .044 * Overrun + .48 * Lift) * (1. - .68 * Shift)
                            + .015 * T.Rev * std::sin(22. * Phase);
        if (bIdle)
        {
            IdleLevel += .001 * (Bed - IdleLevel);
            IdlePitch += .001 * (IdleRate - IdlePitch);
            const int32 At = int32(IdlePosition);
            const int32 Next = At+1<GTIdleFrames ? At+1 : 0;
            const double Sample = Idle[At] + (IdlePosition-At)*(Idle[Next]-Idle[At]);
            Engine += (.125/32768.) * IdleLevel * Sample;
            IdlePosition += IdlePitch * Doppler;
            if (IdlePosition>=GTIdleFrames) IdlePosition -= GTIdleFrames;
        }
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
            // A shallow, irregular pitch drift on sustained slides. Use the
            // existing stereo noise to keep the cue independent of buffer size.
            C.TyrePitch += .0008 * (T.ScrubPitch[S] - C.TyrePitch);
            const double Drift = C.Skid * std::clamp(2.4*C.Gust,-.05,.05);
            const double Freq = (.104 + .039 * C.Skid + .011 * C.Low + .004 * S) * (C.TyrePitch+Drift) * Doppler;
            C.Band += Freq * (Noise - C.Squeal - .115 * C.Band);
            C.Squeal += Freq * C.Band;
            // Sparse grit against the wheel well, broad grass rustle, and a
            // lower rubber rasp under braking than the resonant slide above.
            const double Grit = std::abs(Noise) > .994 - .009 * Speed ? Noise : 0.;
            C.Stone += .41 * (Grit - C.Stone);
            C.Leaves += .002 * (T.Leaves[S] - C.Leaves);
            C.Mud += .002 * (T.Mud[S] - C.Mud);
            C.Grit += .002 * (T.Grit[S] - C.Grit);
            const double Pulse = std::max(Rotation[S].Cross(T.Flats[S]), Rotation[S+2].Cross(T.Flats[S+2]));
            const double Tread = C.Tread.Step(24. * Pulse,.016,.155)
                               + C.Leaves * (.30 * C.Low + .083 * C.Mid)
                               + C.Mud * (.38 * C.Low + .06 * C.Mid + .26 * C.Stone)
                               + C.Grit * (.08 * C.Mid + .96 * C.Stone);
            // Entering deeper film throws a short, lower splash into the arch.
            // Track each side separately. Only the rising edge adds energy.
            C.Wake += .00015 * (C.Water - C.Wake);
            const double Splash = std::max(0., C.Water - C.Wake);
            // TrackAudio.Wind used a short loop. Shape the existing stereo
            // noise instead, with slow fluctuations and a rising cutoff.
            C.Gust += .00036 * (C.Low - C.Gust);
            C.AirBand += (.039+.038*FlowSpeed) * (Noise - C.AirBand);
            const double Wind = WindLevel * std::clamp(.84+11.*C.Gust,.55,1.15) *
                (1.14*(C.AirBand-C.Low)+.20*(C.Mid-C.AirBand));
            const double Road = .165 * C.Skid * C.Band + C.Locked * (.73 * C.Low + .32 * C.Mid + .036 * C.Band)
                              + C.Grass * (.75 * C.Low + .21 * C.Mid + .028 * Noise)
                              + C.Gravel * (1.+C.Scatter.Texture) * (.68 * C.Low + .19 * C.Mid + 1.3 * C.Stone)
                              + C.Kerb * (.78 * C.Low + .32 * (Rib - 1./6.) + .16 * Rib * C.Mid)
                              + C.Water * (.049 * (Noise - C.Mid) + .103 * (C.Mid - C.Low))
                              + Splash * (.20 * C.Mid + .25 * C.Low) + .25 * Speed * C.Low;
            // Sparse drops excite two slightly different damped body resonances.
            // Airflow masks the patter at speed while tyre spray rises.
            const double Drop = std::copysign(std::max(0., std::abs(Noise)-.997)*333., Noise);
            const double Tone = .175 + .038 * S;
            C.RoofVelocity += Tone * (Drop - C.Roof - .064 * C.RoofVelocity);
            C.Roof += Tone * C.RoofVelocity;
            const double Patter = Rain * (1. - .68 * Unit(1.6 * Speed)) *
                (.27 * C.Roof + .036 * (C.Mid - C.Low) + .009 * (Noise - C.Mid));
            // A short ramp smooths game-thread updates and cabin camera cuts.
            C.Wipe += .0013 * (T.Wipe[S] - C.Wipe);
            double Blade = C.Wipe * (.087 * C.Low + .037 * (C.Mid - C.Low));
            if (Rubber>0.)
                Blade += ((S==0)==Flex.bFar ? 1. : .64) * (Thud + Rubber*(.21*C.Low + .076*(C.Mid-C.Low)));
            C.Scrape += (T.Scrape[S] > C.Scrape ? .002 : .00035) * (T.Scrape[S] - C.Scrape);
            const double Rasp = std::max(C.Graze, C.Scrape);
            C.Grind += .002 * (T.Grind[S] - C.Grind);
            C.Plough += .002 * (T.Plough[S] - C.Plough);
            // A scraping chassis and the rail do not follow the pitch of
            // a sliding tyre, even on the same side of the car.
            if (Rasp>.00001 || C.Grind>.00001) C.Friction.Step(Noise,.104+.004*S,.115);
            else C.Friction = {};
            // Dry pavement throws short, bright ticks over a continuous rasp.
            // Soft ground displaces grit without exciting the metal resonance.
            const double Spark = std::abs(Noise) > .99975 ? T.Sparks[S] * Noise : 0.;
            const double Pitch = .49 + .045 * S;
            C.RingVelocity += Pitch * (Spark - C.Ring - .035 * C.RingVelocity);
            C.Ring += Pitch * C.RingVelocity;
            const double Floor = C.Grind * (.46 * C.Low + .16 * C.Mid + .08 * (Noise - C.Mid) + .09 * C.Friction.Velocity)
                               + .42 * C.Ring + C.Plough * (.77 * C.Low + .13 * C.Mid + .32 * C.Stone);
            // Eccentric rotor contact sweeps past the pad once per turn.
            // Independent of the tyre patch, floor scrape and one-shot debris.
            double Rub = 0.;
            if (T.Hub[S] > 0. || C.Hub > 0.)
            {
                C.Hub += .0015 * (T.Hub[S] - C.Hub);
                C.HubPhase += T.HubStep[S];
                if (C.HubPhase >= 1.) C.HubPhase -= 1.;
                const double Pass = std::max(0., 1. - 6. * std::abs(C.HubPhase - .5));
                const double ContactLevel = C.Hub * (.48 + .91 * Pass);
                Rub = ContactLevel * (.095 * (Noise - C.Mid) + .088 * C.Mid)
                    + .15 * C.Rotor.Step(ContactLevel * Noise, .193, .098);
                if (T.Hub[S] <= 0. && C.Hub < .00001)
                {
                    C.Hub = C.HubPhase = 0.;
                    C.Rotor = {};
                }
            }
            const double Contact = Rub + C.Hit * (4.1 * C.Low + .48 * C.Mid)
                                 + Rasp * (.18 * (Noise - C.Mid) + .27 * (C.Mid - C.Low) + .13 * C.Friction.Displacement)
                                 + C.Attack * (.38 * Noise + .32 * C.Mid)
                                 + C.MetalRing.Step() + .31 * C.Metal * (C.Mid - C.Low)
                                 + C.Pieces.Step(Noise, C.Low, C.Mid, S);
            C.Attack *= .9987;
            C.Metal *= .99986;
            C.Hit *= .99979;
            C.Graze *= .99991;
            const double Mix = Engine + (.21 * Load + .05 * Speed) * C.Mid + .97 * Shift * C.Low + Road + Tread
                             + C.Scatter.Step(Noise,Grit) + Wind + Patter + Blade + Contact + Floor + C.Tools.Step(T,S,Noise,C.Low,C.Mid);
            C.Cabin += .16 * (Mix - C.Cabin);
            const double Vehicle = Mix + Cabin * (.81 * C.Cabin - Mix);
            // Rain at the microphone and the engineer stay close as the car recedes.
            Reception[S] += .001 * (T.Tripod.Level[S] - Reception[S]);
            const double LocalRain = MicRain * (.029 * (C.Mid - C.Low) + .004 * (Noise - C.Mid) + .08 * Drop);
            const double Heard = Vehicle + (Vehicle - Patter) * (Reception[S] - 1.) + LocalRain
                               + Passing * Rival.Level[S];
            const double Sample = Gain * (Heard * (1.-.72*Radio.Duck) + 1.15*Engineer);
            *Out++ = static_cast<int16>(29600. * std::tanh(Sample));
        }
    }
}
}

void UTrackLabMotorWave::LoadRadio()
{
    // Called once, before Play. No file reads or allocations from the render callback.
    const FString File = FPaths::ProjectContentDir() / TEXT("Inspection/Radio/Recovery.pcm");
    if (!FFileHelper::LoadFileToArray(Speech,*File) ||
        Speech.Num() != TrackLab::MotorAudio::FRecoveryVoice::Bytes)
    {
        Speech.Reset();
        UE_LOG(LogTemp, Warning, TEXT("Recovery radio unavailable. Prepare the engineer clips."));
    }
}

// Predecode only reviewed, bounded mono clips. Never read or allocate in the audio callback.
static void LoadMonoEffect(const FString& File, TArray<int16>& Out, int32 RateHz, int32 MaxFrames, int32 MaxBytes)
{
    TArray<uint8> Data;
    if (!FFileHelper::LoadFileToArray(Data,*File) || Data.IsEmpty() || Data.Num()>MaxBytes) return;
    FVorbisAudioInfo Decoder;
    FSoundQualityInfo Info{};
    if (!Decoder.ReadCompressedInfo(Data.GetData(),Data.Num(),&Info) ||
        int32(Info.SampleRate)!=RateHz || Info.NumChannels!=1 || Info.SampleDataSize<4 ||
        Info.SampleDataSize%2 || uint32(Info.SampleDataSize)>uint32(2*MaxFrames)) return;
    Out.SetNumZeroed(Info.SampleDataSize/2);
    Decoder.ReadCompressedData(reinterpret_cast<uint8*>(Out.GetData()),false,Info.SampleDataSize);
}

void UTrackLabMotorWave::LoadEngine()
{
    LoadVorbisLibraries();
    const FString Root = FPlatformProperties::RequiresCookedData() ?
        FPaths::ProjectContentDir()/TEXT("Inspection/Audio") : FPaths::ProjectDir()/TEXT("../Assets/Audio");
    LoadMonoEffect(Root/TEXT("GTIdle.ogg"),GTIdle,TrackLab::MotorAudio::Rate,TrackLab::MotorAudio::GTIdleFrames,128*1024);
    if (GTIdle.Num()!=TrackLab::MotorAudio::GTIdleFrames)
    {
        GTIdle.Reset();
        UE_LOG(LogTemp,Warning,TEXT("GT idle layer unavailable. Using synthesized engine only."));
    }
}

void UTrackLabMotorWave::LoadMenuCues()
{
    // Missing interface clips leave only the corresponding action silent.
    const FString Root = FPlatformProperties::RequiresCookedData() ?
        FPaths::ProjectContentDir()/TEXT("Inspection/Interface") : FPaths::ProjectDir()/TEXT("../Assets/Interface");
    const TCHAR* Names[] = {TEXT("focus.ogg"),TEXT("click.ogg"),TEXT("back.ogg"),TEXT("confirm.ogg")};
    static_assert(UE_ARRAY_COUNT(Names)==UE_ARRAY_COUNT(MenuClips));
    for (int32 I=0; I<UE_ARRAY_COUNT(Names); ++I)
        LoadMonoEffect(Root/Names[I],MenuClips[I],32000,16000,8192);
#if !UE_BUILD_SHIPPING
    for (int32 I=0; I<UE_ARRAY_COUNT(Names); ++I)
        if (!MenuClips[I].ContainsByPredicate([](int16 Value){ return Value!=0; }))
            UE_LOG(LogTemp, Warning, TEXT("Missing or silent interface cue: %s"),Names[I]);
#endif
}

void UTrackLabMotorWave::SetMenu(TrackLab::EMenuCue Cue,double Level)
{
    FScopeLock Lock(&Guard);
    MenuEvents.Offer(Cue,Level,FPlatformTime::Seconds());
}

void UTrackLabMotorWave::Announce(TrackLab::ERecoveryCue Cue)
{
    FScopeLock Lock(&Guard);
    if (!bReview && (Target.Gain>0. || Cue==TrackLab::ERecoveryCue::Cancel)) Pending.Cue = Cue;
}

void UTrackLabMotorWave::Update(const TrackLab::MotorAudio::FControls& Input,
                                const TrackLab::MotorAudio::FStrikes* ReviewHits,
                                const TrackLab::MotorAudio::FPassBy* LiveRival)
{
    FScopeLock Lock(&Guard);
    Nearby = Input.Gain>0. && LiveRival && !ReviewHits ? *LiveRival : TrackLab::MotorAudio::FPassBy{};
    if (Input.Gain > 0.)
    {
        if (bReview != (ReviewHits!=nullptr))
        {
            bReview = ReviewHits!=nullptr;
            bRestart = true;
            Pending = {};
        }
        Target = Input;
        if (ReviewHits) Pending.MergeContact(*ReviewHits);
    }
    else
    {
        // Fade the current engine and contact tails. A default control frame
        // would switch to eight cylinders and first gear during the fade.
        Target.Gain = 0.;
        if (bReview) bRestart = true;
        Pending = {};
    }
}

void UTrackLabMotorWave::ClearImpacts()
{
    FScopeLock Lock(&Guard);
    const auto Cue = Pending.Cue;
    Pending = {};
    Pending.Cue = Cue;
    bClearImpacts = true;
}

void UTrackLabMotorWave::Strike(const TrackLab::FRaceImpact& Impact)
{
    FScopeLock Lock(&Guard);
    if (!bReview && Target.Gain > 0.) Pending.Add(Impact);
}

void UTrackLabMotorWave::Separate(TrackLab::MotorAudio::EDebris Part, const TrackLab::FRaceImpact& Impact)
{
    FScopeLock Lock(&Guard);
    if (!bReview && Target.Gain > 0.) Pending.Separate(Part, Impact);
}

void UTrackLabMotorWave::Bounce(TrackLab::MotorAudio::EDebris Part, bool bRight, double ImpulseNs, double MassKg, double DistanceM)
{
    FScopeLock Lock(&Guard);
    if (!bReview && Target.Gain > 0.) Pending.Bounce(Part, bRight, ImpulseNs, MassKg, DistanceM);
}

int32 UTrackLabMotorWave::OnGeneratePCMAudio(TArray<uint8>& OutAudio, int32 NumSamples)
{
    // Nothing below reads live actor or physics state on the audio thread.
    TrackLab::MotorAudio::FControls Snapshot;
    TrackLab::MotorAudio::FStrikes Events;
    TrackLab::MotorAudio::FPassBy Other;
    TrackLab::MotorAudio::FMenuEvents Menu;
    bool bResetMix, bSpeech, bDiscardImpacts;
    {
        FScopeLock Lock(&Guard);
        Snapshot = Target;
        Other = Nearby;
        bResetMix = bRestart && Snapshot.Gain>0.;
        if (bResetMix) bRestart = false;
        bSpeech = !bReview;
        bDiscardImpacts = bClearImpacts;
        bClearImpacts = false;
        Events = Pending;
        Pending = {};
        Menu = MenuEvents;
        MenuEvents.Pending = TrackLab::EMenuCue::Silent;
    }
    OutAudio.SetNumUninitialized(NumSamples * int32(sizeof(int16)));
    int16* Samples = reinterpret_cast<int16*>(OutAudio.GetData());
    // Only the audio callback owns the generator. Fading a pause never
    // carries the last collision, gear change or voice through a seek.
    if (bResetMix) Generator = {};
    else if (bDiscardImpacts)
    {
        // Only clear ringing from the old car. Keep engine, weather, speech and
        // new contacts queued after the reset, even between two audio blocks.
        for (auto& Side : Generator.Side)
        {
            Side.Hit = Side.Attack = Side.Metal = Side.Graze = 0.;
            Side.MetalRing = {};
            Side.Pieces = {};
        }
    }
    Generator.Render(Snapshot, Events, Samples, NumSamples / 2, bSpeech && Speech.Num() ? Speech.GetData() : nullptr,
                     GTIdle.Num() ? GTIdle.GetData() : nullptr, &Other);
    // One slot per clip. A focus tick must not cut off a confirmation or
    // the second impulse of a switch. Retriggering the same clip replaces it.
    for (int32 I=0; I<TrackLab::MenuClipCount; ++I)
    {
        auto Event = Menu;
        if (int32(Menu.Pending)!=I+1) Event.Pending=TrackLab::EMenuCue::Silent;
        MenuVoices[I].Mix(Event,MenuClips,Samples,NumSamples/2);
    }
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

void ATrackLabAudio::LoadPreferences()
{
    bMuted = false;
    Volume = 65;
    GConfig->GetBool(TEXT("TrackLab.Audio"), TEXT("Muted"), bMuted, TrackLab::ProfileSettings());
    GConfig->GetInt(TEXT("TrackLab.Audio"), TEXT("Volume"), Volume, TrackLab::ProfileSettings());
    Volume = FMath::Clamp(Volume, 0, 100);
    MenuCue(TrackLab::EMenuCue::Silent);
}

void ATrackLabAudio::Follow(ATrackLabDrive* Source)
{
    Vehicle = Source;
    AddTickPrerequisiteActor(Source);
    LoadPreferences();
    if (!GetWorld()->AllowAudioPlayback()) return;
    Wave = NewObject<UTrackLabMotorWave>(this);
    Wave->LoadRadio();
    Wave->LoadEngine();
    const TCHAR* Args = FCommandLine::Get();
    bMenuEnabled = !FApp::IsUnattended() && !Source->bTelemetry && !FParse::Param(Args,TEXT("NoSound")) &&
        !FParse::Param(Args,TEXT("TrackLabUITest")) && !FParse::Param(Args,TEXT("RenderOffScreen")) &&
        !FParse::Param(Args,TEXT("TrackLabBenchmark")) && !FParse::Param(Args,TEXT("TrackLabPreviewCheck"));
    if (bMenuEnabled) Wave->LoadMenuCues();
    Wave->NumChannels = 2;
    Wave->SetSampleRate(TrackLab::MotorAudio::Rate);
    Wave->Duration = INDEFINITELY_LOOPING_DURATION;
    Speaker->SetSound(Wave);
    Speaker->Play();
}

void ATrackLabAudio::MenuCue(TrackLab::EMenuCue Cue)
{
    if (!Wave || !bMenuEnabled) return;
    const double Level = !bMuted && FApp::HasFocus() && Vehicle.IsValid() && !Vehicle->bPadLost ? Volume*.01 : 0.;
    if (MenuLevel==Level && Cue==TrackLab::EMenuCue::Silent) return;
    MenuLevel = Level;
    Wave->SetMenu(Cue,Level);
}

void ATrackLabAudio::Tick(float DeltaSeconds)
{
    Super::Tick(DeltaSeconds);
    const ATrackLabDrive* Source = Vehicle.Get();
    const bool bReview = Source && Source->Review.bActive;
    const bool bActive = Source && Source->bReady && (!Source->bControlsBlocked || bReview) &&
                         !Source->bPadLost && FApp::HasFocus();
    APlayerController* PC = GetWorld()->GetFirstPlayerController();
    if (bActive && PC)
    {
        if (PC->WasInputKeyJustPressed(EKeys::M)) ToggleMute();
        if (PC->WasInputKeyJustPressed(EKeys::LeftBracket)) AdjustVolume(-5);
        if (PC->WasInputKeyJustPressed(EKeys::RightBracket)) AdjustVolume(5);
    }
    if (!Wave) return;
    MenuCue(TrackLab::EMenuCue::Silent);
    if (bReview)
    {
        TrackLab::MotorAudio::FControls Snapshot;
        TrackLab::MotorAudio::FStrikes Events;
        if (Source->Review.bPlaying) Source->ReadReviewAudio(Snapshot,Events);
        Snapshot.Gain = bActive && Source->Review.bPlaying && !bMuted ? Volume*.01 : 0.;
        Wave->Update(Snapshot,&Events);
        return;
    }
    if (!bActive || bMuted || Volume == 0)
    {
        Wave->Update({});
        return;
    }
    auto Mix = DrivingMix(Source, Volume*.01);
    if (const auto* Crew = Source->ActiveCrew(); IsValid(Crew))
    {
        for (int32 S=0; S<2; ++S)
        {
            Mix.Wrench[S] = Crew->ToolActivity().Wrench[S];
            Mix.Cloth[S] = Crew->ToolActivity().Cloth[S];
        }
    }
    // Paired Brands Hatch drives use two cars of the same model.
    TrackLab::MotorAudio::FPassBy Nearby;
    if (Source->bCircuit && Source->bRivalEnabled && !Source->Workshop && !Source->bSelecting &&
        !Source->bWatchWildlife && !Source->Recovery.Committed())
    {
        if (const auto* Other = Source->RivalDriver(); IsValid(Other) && Other->bReady)
        {
            const auto& A = Source->Car;
            const auto& B = Other->Car;
            const FVector Ear = Mix.Tripod.bFixed ? Source->Camera->GetActorLocation()*.01 :
                                FVector(A.X,A.Y,Source->Road.Z+.6);
            Nearby = TrackLab::MotorAudio::FPassBy::Read(Mix,A,B,B.X-Ear.X,B.Y-Ear.Y,Other->Road.Z+.6-Ear.Z);
        }
    }
    Wave->Update(Mix,nullptr,&Nearby);
}

TrackLab::MotorAudio::FControls ATrackLabAudio::DrivingMix(const ATrackLabDrive* Source, double Gain)
{
    const FString& Id = Source->CarId;
    const bool bSix = Id == TEXT("Vela") || Id == TEXT("Ironvale") || Id == TEXT("M2") ||
                      Id == TEXT("Kessel") || Id == TEXT("Boreal") || Id == TEXT("Montier") || Id == TEXT("Aster");
    const int32 Cylinders = (Id == TEXT("FunCup") || Id == TEXT("Clio")) ? 4 : bSix ? 6 : 8;
    // Keep the hood and open single-seaters on the exterior microphone.
    auto Mix = TrackLab::MotorAudio::FControls::Read(Source->Car, Cylinders, Source->CabinActive(), Gain);
    Mix.bGT = Id==TEXT("GT");
    if (Source->CameraMode==2 && Source->Camera && !Source->bSelecting && !Source->Workshop &&
        Source->ServiceTime<0. && !Source->Recovery.Parked() && !Source->bWatchWildlife)
    {
        // Camera cuts move the microphone instantly. Only the car's actual
        // velocity contributes to Doppler, including slides and reverse.
        const auto& Car = Source->Car;
        Mix.Tripod.bFixed = true;
        const FVector Eye = Source->Camera->GetActorLocation()*.01;
        const double X = Car.X-Eye.X, Y = Car.Y-Eye.Y, Z = Source->Road.Z+.6-Eye.Z;
        const double C = std::cos(Car.YawRad), S = std::sin(Car.YawRad);
        const double VX = Car.ForwardMps*C-Car.RightMps*S, VY = Car.ForwardMps*S+Car.RightMps*C;
        const double RangeSq = X*X+Y*Y+Z*Z;
        const double Radial = (X*VX+Y*VY)/std::sqrt(std::max(1.,RangeSq));
        Mix.Tripod.Pitch = float(343./(343.+std::clamp(Radial,-85.,105.)));
        // A fixed stereo pair faces the closest point on the pass. Narrow
        // the image at walking speed or when crossing under the microphone.
        const double Speed = std::sqrt(std::max(100.,VX*VX+VY*VY));
        const double Pan = -.43*Radial/Speed*std::clamp((Y*VX-X*VY)/(4.*Speed),-1.,1.);
        const double Level = 19./std::sqrt((19.*19.+RangeSq)*(1.+Pan*Pan));
        Mix.Tripod.Level[0] = float(Level*(1.-Pan));
        Mix.Tripod.Level[1] = float(Level*(1.+Pan));
    }
    // Falling rain follows the weather. Tyre spray follows each contact patch,
    // including the Workshop's water film and wet patches after the rain.
    if (Source->RainOnVehicle()) Mix.Rain = Source->HasScreen(Id) ? 1. : .45;
    // Crank travel is sinusoidal. Follow its speed and pan across the glass
    // through the last return stroke, even after falling rain has stopped.
    const double Sweep=Source->CabinSweep();
    Mix.Sweep=float(std::clamp(Sweep,0.,1.));
    if (Sweep>0. && Sweep<1.)
    {
        const double Motion=2.*std::sqrt(Sweep*(1.-Sweep));
        Mix.Wipe[0]=Motion*(.80+.40*Sweep);
        Mix.Wipe[1]=Motion*(1.20-.40*Sweep);
    }
    return Mix;
}

void ATrackLabAudio::Announce(TrackLab::ERecoveryCue Cue)
{
    using TrackLab::ERecoveryCue;
    if (!Wave || Cue == ERecoveryCue::Silent) return;
    const auto* Source = Vehicle.Get();
    if (Cue == ERecoveryCue::Cancel ||
        (Source && Source->bReady && !Source->bPadLost && !Source->bControlsBlocked &&
         !bMuted && Volume>0 && FApp::HasFocus()))
        Wave->Announce(Cue);
}

void ATrackLabAudio::ClearImpacts()
{
    if (Wave) Wave->ClearImpacts();
}

void ATrackLabAudio::Contact(const TrackLab::FRaceImpact& Hit)
{
    if (auto* Run = Vehicle.Get())
        if (auto* Hits = Run->CaptureReviewHits()) Hits->Add(Hit);
    if (Wave && !bMuted && Volume > 0 && FApp::HasFocus()) Wave->Strike(Hit);
}

static TrackLab::MotorAudio::EDebris DebrisMaterial(const UPrimitiveComponent& Piece)
{
    using TrackLab::MotorAudio::EDebris;
    if (Piece.ComponentHasTag(TEXT("Lens"))) return EDebris::Lens;
    if (Piece.ComponentHasTag(TEXT("Composite"))) return EDebris::Composite;
    if (Piece.ComponentHasTag(TEXT("Wheel"))) return EDebris::Wheel;
    return EDebris::Panel;
}

void ATrackLabAudio::WatchDebris(AActor* Piece, const TrackLab::FRaceImpact& Hit)
{
    if (!Wave || !IsValid(Piece)) return;
    if (auto* Body = Cast<UPrimitiveComponent>(Piece->GetRootComponent()))
    {
        const auto Part = DebrisMaterial(*Body);
        if (auto* Run = Vehicle.Get())
            if (auto* Hits = Run->CaptureReviewHits()) Hits->Separate(Part,Hit);
        if (!bMuted && Volume > 0 && FApp::HasFocus()) Wave->Separate(Part, Hit);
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
    // A parked race piece can still bounce while the Workshop owns another car.
    if (!Source->Debris.Contains(Piece->GetOwner())) return;
    const auto& Car = Source->Car;
    const FVector Origin = Source->Workshop ? Source->Workshop->GetActorLocation() : FVector::ZeroVector;
    const FVector Position = (Piece->GetComponentLocation()-Origin) * .01;
    const double X = Position.X - Car.X, Y = Position.Y - Car.Y;
    const bool bRight = Y * std::cos(Car.YawRad) - X * std::sin(Car.YawRad) > 0.;
    Wave->Bounce(DebrisMaterial(*Piece), bRight, NormalImpulse.Size() * .01, Piece->GetMass(), std::hypot(X,Y));
}

void ATrackLabAudio::AdjustVolume(int32 DeltaPercent)
{
    Volume = FMath::Clamp(Volume + DeltaPercent, 0, 100);
    SaveLevels();
    MenuCue(TrackLab::EMenuCue::Silent);
}

void ATrackLabAudio::ToggleMute()
{
    bMuted = !bMuted;
    SaveLevels();
    MenuCue(TrackLab::EMenuCue::Silent);
}

void ATrackLabAudio::SilenceReview()
{
    // A seek followed by play can land entirely between two audio callbacks.
    if (Wave) Wave->Update({});
}

void ATrackLabAudio::SaveLevels() const
{
    GConfig->SetBool(TEXT("TrackLab.Audio"), TEXT("Muted"), bMuted, TrackLab::ProfileSettings());
    GConfig->SetInt(TEXT("TrackLab.Audio"), TEXT("Volume"), Volume, TrackLab::ProfileSettings());
    GConfig->Flush(false, TrackLab::ProfileSettings());
}

void ATrackLabAudio::EndPlay(const EEndPlayReason::Type Reason)
{
    Speaker->Stop();
    Super::EndPlay(Reason);
}
