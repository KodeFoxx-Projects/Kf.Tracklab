#pragma once

#include <algorithm>
#include <cmath>

namespace TrackLab
{
enum class EPickupSurface { Pavement, Grass, Dirt, Gravel };

// One instance per tyre. Both materials share one coverage budget.
struct FTyrePickup
{
    float Grass = 0.f;
    float Dirt = 0.f;

    float Total() const { return Grass + Dirt; }

    // Pass distance travelled on the surface, even under a locked wheel.
    // Loaded rubber includes punctures with tread still present.
    void Step(EPickupSurface Surface, float DistanceMetres, float Wetness, bool bLoadedRubber)
    {
        if (!bLoadedRubber || !std::isfinite(DistanceMetres) || DistanceMetres <= 0.f ||
            !std::isfinite(Wetness))
        {
            return;
        }

        const float Water = std::clamp(Wetness, 0.f, 1.f);
        // Per-metre rates from Racing/TyreState.cs. Clean both materials proportionally.
        if (Surface == EPickupSurface::Pavement)
        {
            const float Coverage = Total();
            const float Removed = DistanceMetres * (.007f + .010f * Water);
            if (Removed >= Coverage)
            {
                *this = {};
                return;
            }
            const float Retained = 1.f - Removed / Coverage;
            Grass *= Retained;
            Dirt *= Retained;
            return;
        }

        // New material displaces older pickup only when the tread fills up.
        if (Surface == EPickupSurface::Grass)
        {
            Grass = std::clamp(Grass + DistanceMetres * .035f, 0.f, 1.f);
            Dirt = std::clamp(Dirt, 0.f, 1.f - Grass);
        }
        else
        {
            // Soil adhesion is provisional, reaching the gravel rate when saturated.
            const float Rate = Surface == EPickupSurface::Dirt ? .055f * Water : .055f;
            Dirt = std::clamp(Dirt + DistanceMetres * Rate, 0.f, 1.f);
            Grass = std::clamp(Grass, 0.f, 1.f - Dirt);
        }
    }
};
}
