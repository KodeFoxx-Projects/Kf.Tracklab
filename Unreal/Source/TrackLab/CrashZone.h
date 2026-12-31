#pragma once

#include <algorithm>
#include <cmath>
#include <limits>

namespace TrackLab
{
// One axial load path. Keep its specification fixed until replacement.
struct FCrashZoneSpec
{
    double YieldN;
    double HardeningNPerM;
    double StrokeM;
    double BreakJ; // Additional work to tear the mount after the stroke is exhausted.

    double WorkJ(double ShorteningM) const
    {
        return ShorteningM * (YieldN + 0.5 * HardeningNPerM * ShorteningM);
    }

    bool IsValid() const
    {
        return YieldN > 0.0 && HardeningNPerM >= 0.0 && StrokeM > 0.0 && BreakJ >= 0.0 &&
               std::isfinite(YieldN + HardeningNPerM * StrokeM) &&
               std::isfinite(WorkJ(StrokeM) + BreakJ);
    }
};

struct FCrashZoneHit
{
    double AbsorbedJ = 0.0;
    double RemainingJ = 0.0;
    bool bSeparatedNow = false;
};

struct FCrashZone
{
    double CrushM = 0.0;
    double DissipatedJ = 0.0;
    bool bSeparated = false;

    double ResistanceN(const FCrashZoneSpec& Spec) const
    {
        return bSeparated || !Spec.IsValid() ? 0.0 : Spec.YieldN + Spec.HardeningNPerM * CrushM;
    }

    double Fraction(const FCrashZoneSpec& Spec) const
    {
        return Spec.IsValid() ? std::clamp(CrushM / Spec.StrokeM, 0.0, 1.0) : 0.0;
    }

    // Incremental compressive work only. Omit peak force only for prequalified plastic work.
    FCrashZoneHit Apply(const FCrashZoneSpec& Spec, double EnergyJ,
                        double PeakLoadN = (std::numeric_limits<double>::max)())
    {
        if (!std::isfinite(EnergyJ) || EnergyJ <= 0.0)
        {
            return {};
        }
        if (bSeparated || !Spec.IsValid() || !std::isfinite(PeakLoadN) || PeakLoadN < ResistanceN(Spec))
        {
            return {0.0, EnergyJ, false};
        }

        const double FullStrokeJ = Spec.WorkJ(Spec.StrokeM);
        const double ReleaseJ = FullStrokeJ + Spec.BreakJ;
        const double EndLoadN = Spec.YieldN + Spec.HardeningNPerM * Spec.StrokeM;
        // A weak impact cannot spend excess energy on a stiffer section or tear the mount.
        const double LimitJ = PeakLoadN < EndLoadN
            ? Spec.WorkJ((PeakLoadN - Spec.YieldN) / Spec.HardeningNPerM)
            : ReleaseJ;
        const double AvailableJ = LimitJ - DissipatedJ;
        if (AvailableJ <= 0.0)
        {
            return {0.0, EnergyJ, false};
        }
        const double UsedJ = EnergyJ >= AvailableJ ? AvailableJ : EnergyJ;
        DissipatedJ = EnergyJ >= AvailableJ ? LimitJ : DissipatedJ + UsedJ;
        // Avoid losing a release to summation roundoff across many physics substeps.
        // Preserve the actual joules spent, including at the threshold.
        bSeparated = PeakLoadN >= EndLoadN && ReleaseJ - DissipatedJ <= 1.e-12 * ReleaseJ;
        if (bSeparated || DissipatedJ >= FullStrokeJ)
        {
            CrushM = Spec.StrokeM;
        }
        else
        {
            // Invert the integral of F(x) = yield + hardening*x without subtracting
            // nearly equal roots. This also covers a constant-force crush box.
            const double LoadN = std::hypot(Spec.YieldN, std::sqrt(Spec.HardeningNPerM) *
                std::sqrt(DissipatedJ) * std::sqrt(2.0));
            CrushM = DissipatedJ / (0.5 * Spec.YieldN + 0.5 * LoadN);
        }
        return {UsedJ, EnergyJ - UsedJ, bSeparated};
    }
};

// Peak contact forces at individual parts, in newtons. A rail hit alone supplies none.
struct FCrashPartLoads
{
    double LampN = 0.0;
    double SuspensionN = 0.0;
    double GrilleN = 0.0;
    double GlazingN = 0.0;
    bool bMountAReleased = false;
    bool bMountBReleased = false;
};

struct FCrashPartSpec
{
    // Illustrative game thresholds per assembly. Use a fixed spec until repair.
    struct FLimits { double DamageN, FailureN; };
    FLimits Lamp{1500., 6500.};
    FLimits Suspension{22000., 52000.};
    FLimits Grille{4000., 18000.};
    FLimits Glazing{2500., 8500.};
    bool bLaminated = true;
};

enum class ELampStage { Lit, Failed, Detached };
enum class ESuspensionStage { Intact, Bent, Broken };
enum class EGrilleStage { Intact, Buckled, Detached };
enum class EGlazingStage { Intact, Cracked, Fragmented };
enum class EPanelStage { Attached, Hanging, Detached };

struct FCrashParts
{
    ELampStage Lamp = ELampStage::Lit;
    ESuspensionStage Suspension = ESuspensionStage::Intact;
    EGrilleStage Grille = EGrilleStage::Intact;
    EGlazingStage Glazing = EGlazingStage::Intact;
    EPanelStage Panel = EPanelStage::Attached;
    bool bMountAReleased = false;
    bool bMountBReleased = false;

    // Reports panel release once. Other parts remain independently addressable.
    bool Apply(const FCrashPartLoads& Loads, const FCrashPartSpec& Spec = {})
    {
        const auto Advance = [](auto& Stage, double ForceN, FCrashPartSpec::FLimits Limits,
                                auto Damaged, auto Failed)
        {
            if (std::isfinite(ForceN) && Limits.DamageN > 0.0 && Limits.FailureN > Limits.DamageN &&
                ForceN >= Limits.DamageN && Stage != Failed)
            {
                Stage = ForceN >= Limits.FailureN ? Failed : Damaged;
            }
        };
        Advance(Lamp, Loads.LampN, Spec.Lamp, ELampStage::Failed, ELampStage::Detached);
        Advance(Suspension, Loads.SuspensionN, Spec.Suspension, ESuspensionStage::Bent, ESuspensionStage::Broken);
        Advance(Grille, Loads.GrilleN, Spec.Grille, EGrilleStage::Buckled, EGrilleStage::Detached);
        Advance(Glazing, Loads.GlazingN, Spec.Glazing, EGlazingStage::Cracked,
                Spec.bLaminated ? EGlazingStage::Cracked : EGlazingStage::Fragmented);

        const bool bWasAttached = Panel != EPanelStage::Detached;
        bMountAReleased |= Loads.bMountAReleased;
        bMountBReleased |= Loads.bMountBReleased;
        if (bMountAReleased || bMountBReleased)
        {
            Panel = bMountAReleased && bMountBReleased ? EPanelStage::Detached : EPanelStage::Hanging;
        }
        return bWasAttached && Panel == EPanelStage::Detached;
    }
};
}
