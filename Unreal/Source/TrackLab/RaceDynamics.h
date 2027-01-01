#pragma once

#include "CrashZone.h"
#include "PanelHinge.h"
#include "TyrePickup.h"
#include <array>
#include <vector>

namespace TrackLab
{
// SI units. World Z is up. At zero yaw X is forward and Y is right.
enum class ERaceModel { GT, Ironvale, FunCup, Vela, Ridgeback, Clio, M2, Apex };
enum class ERaceBody { Default, Kessel, Boreal, Montier, Aster, Volante, Mirage };
enum class ERaceSurface { Asphalt, Kerb, Grass, Dirt, Gravel };

struct FRaceInput
{
    double Throttle = 0., Brake = 0., Steer = 0.; // pedals 0..1, steer -1..1
    bool bHandbrake = false, bReverse = false;

    // Direction requests first brake the current gear. Coasting and braking
    // keep the transmission, tachometer, HUD and audio in the same direction.
    static constexpr FRaceInput Driver(double Speed, double Forward, bool Reverse, double Pedal,
                                       double Steering, bool Handbrake)
    {
        const bool Opposed = (Reverse && (Speed>.4 || Forward>0.)) || (Forward>0. && Speed<-.4);
        const double BrakeDemand = Opposed ? 1. : Pedal;
        const double Drive = BrakeDemand>0. ? 0. : Reverse ? 1. : Forward;
        return {Drive,BrakeDemand,Steering,Handbrake, Drive>0. ? Reverse : Speed<-.4};
    }
};

struct FRaceBarrier
{
    int Id = 0;
    double X = 0., Y = 0., HalfLength = .45, HalfWidth = 1.5, YawRad = 0.;
    bool bJoined = false; // continuous guardrail, both end faces covered
};

struct FRaceWalls
{
    const FRaceBarrier* Data = nullptr;
    int Count = 0;
};

struct FRaceDynamics;
// Borrow a road sampler only for the duration of a call to Advance.
struct FRaceContacts
{
    const void* Source = nullptr;
    void (*Sample)(const void*, FRaceDynamics&) = nullptr;
    // Optional smooth world height for crest flight. Kerb contact is local.
    double (*RoadZ)(const void*, double, double) = nullptr;
    void operator()(FRaceDynamics& Car) const { if (Sample) Sample(Source,Car); }
};

struct FRaceSpec
{
    double MassKg = 1320., HalfLength = 2.419532, HalfWidth = 1.088664, CentreOffsetM = .070532;
    double Wheelbase = 2.76, TrackWidth = 1.68, WheelRadius = .34;
    double FrontShare = .51, CGHeightM = .41, Grip = 1.46, SagM = .045;
    double PowerW = 455000., DriveN = 11100., TopMps = 80., AeroAtTopN = 19140.;
    double IdleRpm = 950., RedlineRpm = 7500., FrontDriveShare = 0.;
    int GearCount = 6;
    // Effective ride tuning from Racing/Suspension.cs and Racing/Vehicle.cs.
    double RideHz = 3.4, Damping = .72, BumpTravelM = .065, KerbCompliance = 0.;
    static FRaceSpec For(ERaceModel Model);
};

// One coherent 120 Hz sample. Preserve the strongest loaded slip within each
// Advance without feeding that work back through temperature or wear.
struct FRaceSlip
{
    double WorkJ = 0., LoadN = 0., SpeedMps = 0., Ratio = 0., AngleRad = 0.;
    bool bLocked = false;
};

// A floor contact is separate from the missing tyre. Coordinates are metres
// relative to the axle midpoint. Energy sums cover only the latest Advance.
struct FRaceFloorContact
{
    double LocalX = 0., LocalY = 0., ClearanceM = 0.;
    double FallMps = 0., LoadN = 0., SpeedMps = 0., DragN = 0.;
    double WorkJ = 0., SparkJ = 0.; // SparkJ is the eligible fraction of WorkJ
};

// Baseline is Medium on Formula, Standard on trucks and Hard elsewhere.
enum class ERaceTyre { Baseline, Soft, FormulaHard, Intermediate, Wet };
struct FRaceRubber
{
    double Grip, Heating, Wear, OptimumC;
};

struct FRaceWheel
{
    ERaceTyre Compound = ERaceTyre::Baseline;
    FRaceRubber TyreRates() const;
    double SpinRad = 0., SteerRad = 0., TravelM = 0., LoadN = 0., SlipRatio = 0., SlipAngleRad = 0.;
    double ToeRad = 0., CamberRad = 0., RimMps = 0., DriveScale = 1., SurfaceGrip = 1.;
    double LongitudinalN = 0., LateralN = 0., DriveN = 0., BrakeN = 0.;
    ERaceSurface Surface = ERaceSurface::Asphalt;
    double Grade = 0., CrossGrade = 0., KerbHeightM = 0.; // uphill forward, uphill right, local bump
    double RideM = 0., RideMps = 0.; // sprung displacement over a kerb, independent of tyre contact height
    double LandingStopM = 0.; // total loaded compression while settling a jump
    double GapM = 0.; // clear air under the tyre, beyond the droop stop
    double Wetness = 0., TemperatureC = 89., Wear = 0., LockDamage = 0., FlatSpotRad = 0.;
    double GripN = 0., SlipWorkJ = 0., HubDragN = 0.;
    FRaceSlip PeakSlip;
    FRaceFloorContact Ground;
    FTyrePickup Pickup;
    bool bWheelReleased = false;
    FCrashParts Parts;
    FCrashZone Zone, PanelMount;

    double WaterDragMps2(double AlongMps) const;
    double TreadFactor() const;
    double WaterFactor() const;
};

struct FRaceImpact
{
    int BarrierId = 0, Corner = 0;
    bool bVehicle = false;
    double X = 0., Y = 0., NormalX = 0., NormalY = 0.;
    double ClosingMps = 0., ImpulseNs = 0., AbsorbedJ = 0., CrushM = 0., LostJ = 0., PeakLoadN = 0.;
    bool bPanelReleased = false, bLampReleased = false, bGrilleReleased = false, bWheelReleased = false;
    double VelocityX = 0., VelocityY = 0., VelocityZ = 0., AngularX = 0., AngularY = 0., AngularZ = 0.;
    double AttachmentYawRate = 0.;
    double HingeJ = 0.; // share of LostJ, excluding plastic work
    double NormalJ = 0.; // share of LostJ available to the crush paths after sliding loss
    double FrictionNs = 0.; // absolute tangential impulse, with the same corner share as ImpulseNs
};

// Cosmetic observation of solved friction. Local position uses the axle
// midpoint in metres. Dir is the other surface's motion across this body.
struct FRaceRub
{
    double LocalX=0., LocalY=0., OutX=0., OutY=0., DirX=0., DirY=0.;
    double WorkJ=0., SlipMps=0., ClosingMps=0., ExitMps=0., HalfSpanM=0.;
    int BarrierId=0;
    bool bVehicle=false;
};

struct FRaceDynamics
{
    static constexpr double StepSeconds = 1. / 120.;
    FRaceSpec Spec;
    ERaceModel Chassis = ERaceModel::GT;
    ERaceBody BodyVariant = ERaceBody::Default;
    double X = 0., Y = 0., YawRad = 0., ForwardMps = 0., RightMps = 0., YawRate = 0.;
    double SpeedMps = 0., DistanceM = 0., SteeringRad = 0., EngineRpm = 950.;
    double HeaveM = 0., PitchRad = 0., RollRad = 0.; // nose up, right down
    double LiftM = 0., VerticalMps = 0., LandingMps = 0.; // peak touchdown speed this Advance
    int Gear = 1;
    bool bFixedConsumables = false;
    std::array<FRaceWheel, 4> Wheels{}; // FL, FR, RL, RR
    std::array<FPanelHinge, 2> FrontPanels{};
    std::vector<FRaceImpact> Impacts; // events since start of latest Advance
    std::array<double,2> ScrapeW{}; // peak tangential contact power this frame, left/right
    std::array<FRaceRub,8> Rubs{};
    int RubCount=0; // valid prefix for this Advance only
    bool bBarrierContact = false; // includes closing contacts below the damage threshold

    // Filtered body-axis accelerations already used for load transfer.
    double LateralG() const { return LatAccel/9.80665; }
    double LongitudinalG() const { return LongAccel/9.80665; }

    bool HasUnsafeWheel() const
    {
        for (const auto& W : Wheels)
            if (W.bWheelReleased || W.Parts.Suspension==ESuspensionStage::Broken) return true;
        return false;
    }

    void Reset(ERaceModel Model = ERaceModel::GT, double StartX = 0., double StartY = 0., double HeadingRad = 0.,
               ERaceBody Body = ERaceBody::Default);
    void SetSpeed(double Mps);
    void Repair();
    ERaceTyre NextTyre(ERaceTyre Current) const;
    ERaceTyre RecommendedTyre(double TrackWater) const;
    bool ServiceTyres(ERaceTyre Set);
    double SteeringLimitRad() const;
    void Advance(double FrameSeconds, const FRaceInput& Input, const FRaceBarrier* Barriers = nullptr, int Count = 0,
                 FRaceContacts Contacts = {});
    // Alternate two-body mode. Step both cars together, once per frame.
    static void AdvancePair(double FrameSeconds, FRaceDynamics& A, const FRaceInput& InputA,
                            FRaceDynamics& B, const FRaceInput& InputB,
                            FRaceWalls WallsA = {}, FRaceWalls WallsB = {}, FRaceContacts Contacts = {});

private:
    double PendingSeconds = 0., LongAccel = 0., LatAccel = 0.;
    void BeginFrame();
    bool bAwaitSupport = false;
    double FlightZ = 0., FlightSeconds = 0., ExtensionM = 0.;
    void Fly(FRaceContacts Contacts, double Accel, double Droop);
    void IntegrateForces(const FRaceInput& Input, FRaceContacts Contacts);
};
}
