#pragma once

#include "RaceDynamics.h"

namespace TrackLab
{
// Mesh order in the player manifest. A detached housing is independent of
// panel release, and the splitter is one physical part across the front.
enum class EBodySkin { Clean, Dented, Torn };

struct FDamagePose
{
    std::array<EBodySkin,4> Body{};
    std::array<bool,4> Affected{};
    int PrimaryFront = 0, LipSide = 0;
    EGrilleStage Lip = EGrilleStage::Intact;

    explicit FDamagePose(const FRaceDynamics& Car)
    {
        for (int I=0; I<4; ++I)
        {
            const auto& W = Car.Wheels[I];
            const auto& Parts = W.Parts;
            const bool bLamp = Parts.Lamp!=ELampStage::Lit;
            // Rear optics are embedded in the rear body sections.
            if (Parts.Panel==EPanelStage::Detached) Body[I] = EBodySkin::Torn;
            else if (W.Zone.CrushM>.025 || Parts.Panel==EPanelStage::Hanging || (I>=2 && bLamp))
                Body[I] = EBodySkin::Dented;
            Affected[I] = W.Zone.CrushM>.001 || Body[I]!=EBodySkin::Clean || bLamp || W.bWheelReleased ||
                Parts.Suspension!=ESuspensionStage::Intact || Parts.Grille!=EGrilleStage::Intact;
        }
        // Legacy imports have a single whole-body deformation. A torn mount
        // outranks a deeper dent, regardless of which impact arrived last.
        const auto& L = Car.Wheels[0];
        const auto& R = Car.Wheels[1];
        if (Body[1]>Body[0] || (Body[1]==Body[0] && R.Zone.CrushM>L.Zone.CrushM)) PrimaryFront = 1;
        LipSide = R.Parts.Grille==L.Parts.Grille ? PrimaryFront : int(R.Parts.Grille>L.Parts.Grille);
        Lip = Car.Wheels[LipSide].Parts.Grille;
    }
};
}
