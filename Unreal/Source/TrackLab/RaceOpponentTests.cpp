#if WITH_DEV_AUTOMATION_TESTS
#include "Misc/AutomationTest.h"
#include "RaceOpponent.h"
#include "RaceSafety.h"

IMPLEMENT_SIMPLE_AUTOMATION_TEST(FTrackLabRivalContact, "TrackLab.Driving.RivalTraffic",
    EAutomationTestFlags_ApplicationContextMask | EAutomationTestFlags::ProductFilter)

bool FTrackLabRivalContact::RunTest(const FString&)
{
    using namespace TrackLab;
    // Two staggered grid starts and an overtake straddling the timing seam.
    for (const bool bGP : {false,true})
    {
        const FRaceRoute Track{bGP};
        FRaceProgress Player, Rival;
        Player.Anchor(Track,Track.Sample(-12.),-1);
        Rival.Anchor(Track,Track.Sample(-4.),-1);
        TestTrue(TEXT("Grid order"),Player.LeadM(Rival)==-8.);
        Rival.Anchor(Track,Track.Sample(1.),0);
        Player.Advance(11.);
        TestTrue(TEXT("Leader crossed first"),Player.LeadM(Rival)==-2.);
        Player.Anchor(Track,Track.Sample(1.),0);
        TestTrue(TEXT("Level at passing point"),Player.LeadM(Rival)==0.);
        Player.Advance(3.);
        TestTrue(TEXT("Order reversed"),Player.LeadM(Rival)==3. && Rival.LeadM(Player)==-3.);
        Rival.Anchor(Track,Track.Sample(1.),1);
        TestTrue(TEXT("One lap cannot wrap to a false lead"),Player.LeadM(Rival)==3.-Track.LengthM());
        Player = {};
        TestTrue(TEXT("Untimed lap has no classification"),!Player.LeadM(Rival));
    }

    FRaceDynamics A, B;
    // Both body orders must detect the second strike against a static rail.
    const FRaceBarrier Rail{88,0.,0.,.20,7.,0.};
    for (bool bSwap : {false,true})
    {
        A.Reset(ERaceModel::GT,-9.);
        B.Reset(ERaceModel::GT,-2.8);
        A.SetSpeed(22.);
        bool bPair = false, bRail = false;
        const FRaceWalls Walls{&Rail,1};
        for (int I=0; I<30; ++I)
        {
            if (bSwap) FRaceDynamics::AdvancePair(1./30.,B,{},A,{},Walls,{});
            else FRaceDynamics::AdvancePair(1./30.,A,{},B,{},{},Walls);
            for (const auto& Hit : B.Impacts)
            {
                bPair |= Hit.bVehicle;
                bRail |= !Hit.bVehicle && Hit.BarrierId==Rail.Id;
            }
        }
        TestTrue(TEXT("Car pushed into rail retains both contacts"),
                 bPair && bRail && B.X < -2.68 && A.X < B.X-4.8);
    }

    // Wet standing obstruction across the timing line and a moving vehicle.
    // A wide pair must wait where a cup car can overtake.
    const FRaceRoute Route{};
    FRaceSafety Safety;
    Safety.Build();
    std::vector<FRaceBarrier> Left, Right;
    for (auto Model : {ERaceModel::FunCup,ERaceModel::Ironvale,ERaceModel::Ridgeback})
    for (bool bMoving : {false,true})
    {
        auto Self = Route.Sample(bMoving ? -75. : -79.);
        auto Traffic = Route.Sample(bMoving ? -25. : 4.);
        A.Reset(Model,Self.X,Self.Y,Self.YawRad);
        B.Reset(Model,Traffic.X,Traffic.Y,Traffic.YawRad);
        A.SetSpeed(22.);
        B.SetSpeed(bMoving ? 10. : 0.);
        for (auto* C : {&A,&B}) for (auto& W : C->Wheels) W.Wetness = 1.;
        FRaceOpponent Brain;
        bool bClear = true;
        for (int I=0; I<15*(bMoving ? 20 : 12); ++I)
        {
            Self = Route.ApplySurface(A);
            Traffic = Route.ApplySurface(B);
            Left.clear();
            Right.clear();
            Safety.Nearby(A,[&](const auto& W){Left.push_back(W);});
            Safety.Nearby(B,[&](const auto& W){Right.push_back(W);});
            const auto Driver = Brain.Controls(Route,A,Self,B,Traffic,1./15.);
            const auto Lead = bMoving ? Route.Guide(B,10.) : FRaceInput{0.,1.,0.};
            FRaceDynamics::AdvancePair(1./15.,A,Driver,B,Lead,
                {Left.data(),int(Left.size())},{Right.data(),int(Right.size())});
            bClear &= A.Impacts.empty() && B.Impacts.empty() &&
                      std::abs(Self.OffsetM)+A.Spec.HalfWidth < Self.HalfWidth;
        }
        TestTrue(FString::Printf(TEXT("Wet traffic clearance model %d moving %d"),int(Model),int(bMoving)),
                 bClear && (Model==ERaceModel::Ridgeback ? Brain.GapM > 5.7 : Brain.GapM < -8.));
    }
    return !HasAnyErrors();
}
#endif
