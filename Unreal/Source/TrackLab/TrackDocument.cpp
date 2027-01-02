#include "TrackDocument.h"
#include "StockRoutes.inl"

#include "Async/Async.h"
#include "Dom/JsonObject.h"
#include "HAL/FileManager.h"
#include "Misc/Paths.h"
#include "Policies/CondensedJsonPrintPolicy.h"
#include "Serialization/Archive.h"
#include "Serialization/JsonSerializer.h"
#include <cmath>
#include <cstdio>

namespace TrackLab
{
namespace Portable
{
using FObject = TSharedPtr<FJsonObject>;
using FValues = TArray<TSharedPtr<FJsonValue>>;
constexpr int32 MaxBytes = 1024 * 1024;
constexpr int32 MaxPoints = 1024;
constexpr int32 MaxHistory = 128;

bool ValidName(const FString& Name)
{
    if (Name.Len() > 128 || Name.TrimStartAndEnd().IsEmpty()) return false;
    for (const TCHAR Ch : Name)
        if (Ch < 32 || (Ch >= 127 && Ch < 160)) return false;
    return true;
}

bool In(double N, double Min, double Max) { return N >= Min && N <= Max; }

const TCHAR* Invalid(const FTrackDesign& D)
{
    if (!ValidName(D.Name)) return TEXT("Choose a name of 1–128 printable characters.");
    if (!In(D.Width,1.,100.)) return TEXT("Road width must be 1–100 m.");
    if (D.Paving>ERoadFinish::Concrete) return TEXT("Choose a road finish.");
    if (D.Points.Num() > MaxPoints) return TEXT("Use up to 1,024 points.");
    if (D.bClosed && D.Points.Num() < 3) return TEXT("A loop needs at least three points.");
    if (D.PitSegment < -1 || D.PitSegment >= D.Points.Num()) return TEXT("Invalid pit segment.");
    if (D.PitSide!=1 && D.PitSide!=-1) return TEXT("Choose a pit side.");
    if (D.Pit.IsSet() && (!D.bClosed || !In(D.Pit->Entry,0.,300000.) || !In(D.Pit->Exit,0.,300000.)))
        return TEXT("Reset the pit lane before opening the loop.");
    double Length = 0.;
    for (int32 I = 0; I < D.Points.Num(); ++I)
    {
        const auto& P = D.Points[I];
        if (P.Paving>ERoadFinish::Concrete || P.VenuePaving>ERoadFinish::Concrete || P.Strip>ERoadStrip::Right) return TEXT("Choose a finish and strip.");
        if (P.LeftBarrier>ETrackBarrier::Auto || P.RightBarrier>ETrackBarrier::Auto)
            return TEXT("Choose a valid barrier type.");
        if (P.Runoff>ETrackRunoff::Gravel) return TEXT("Choose a runoff surface.");
        if (P.Kerb>ETrackKerb::Both) return TEXT("Choose a valid kerb side.");
        if (!In(P.X,-100000.,100000.) || !In(P.Y,-100000.,100000.)) return TEXT("Stay within 100 km of the origin.");
        if (!In(P.Radius,0.,10000.)) return TEXT("Radius must be 0–10,000 m.");
        if (!In(P.Elevation,-10000.,10000.)) return TEXT("Elevation must be within 10,000 m of the datum.");
        if (!In(P.Banking,-31.,31.)) return TEXT("Use at most 31 degrees of banking.");
        if (P.Width != 0. && !In(P.Width,1.,100.)) return TEXT("Choose 1–100 m or inherit the layout width.");
        if (I || D.bClosed)
        {
            const auto& Other = I ? D.Points[I-1] : D.Points.Last();
            Length += std::hypot(P.X - Other.X, P.Y - Other.Y);
        }
    }
    if (D.StartDistance.IsSet() && (!D.bClosed || !In(*D.StartDistance,0.,300000.) || *D.StartDistance>=Length))
        return TEXT("Reset the timing line before opening or shortening the loop.");
    return Length > 300000. ? TEXT("Keep the control polygon under 300 km.") : nullptr;
}

// Check the token stream before building a DOM. Duplicate members otherwise
// overwrite earlier values. Version 1 has at most five nested containers.
bool Unambiguous(const FString& Text)
{
    const auto Reader = TJsonReaderFactory<>::Create(Text);
    EJsonNotation Kind;
    // Keep each level's allocation across sibling points, props and terrain samples.
    TSet<FString> Keys[5];
    int32 Depth = 0;
    while (Reader->ReadNext(Kind))
    {
        if (Kind == EJsonNotation::Error) return false;
        if (Kind == EJsonNotation::ObjectEnd || Kind == EJsonNotation::ArrayEnd)
        {
            if (!Depth) return false;
            --Depth;
            continue;
        }
        const FString& Key = Reader->GetIdentifier();
        if (!Key.IsEmpty())
        {
            if (Key.Len() > 32 || !Depth || Keys[Depth-1].Contains(Key)) return false;
            Keys[Depth-1].Add(Key);
        }
        if (Kind == EJsonNotation::ObjectStart || Kind == EJsonNotation::ArrayStart)
        {
            if (Depth >= UE_ARRAY_COUNT(Keys)) return false;
            Keys[Depth++].Reset();
        }
        if (Kind == EJsonNotation::Number && !std::isfinite(Reader->GetValueAsNumber())) return false;
    }
    return !Depth && Reader->GetErrorMessage().IsEmpty();
}

bool Fields(const FJsonObject& Obj, std::initializer_list<const TCHAR*> Allowed)
{
    for (const auto& Pair : Obj.Values)
    {
        bool bKnown = false;
        for (const TCHAR* Name : Allowed)
            if (Pair.Key.ToView().Equals(Name, ESearchCase::CaseSensitive)) { bKnown = true; break; }
        if (!bKnown) return false;
    }
    return true;
}

bool Number(const FJsonObject& Obj, const TCHAR* Name, double& N, bool bRequired = true)
{
    const auto Value = Obj.TryGetField(Name);
    if (!Value) return !bRequired;
    return Value->Type == EJson::Number && Value->TryGetNumber(N) && std::isfinite(N);
}

bool Boolean(const FJsonObject& Obj, const TCHAR* Name, bool& Flag)
{
    return Obj.HasTypedField<EJson::Boolean>(Name) && Obj.TryGetBoolField(Name, Flag);
}

bool Choice(const FJsonObject& Obj, const TCHAR* Name, std::initializer_list<const TCHAR*> Allowed)
{
    if (!Obj.HasField(Name)) return true;
    if (!Obj.HasTypedField<EJson::String>(Name)) return false;
    const FString Text = Obj.GetStringField(Name);
    for (const TCHAR* Option : Allowed)
        if (Text.Equals(Option, ESearchCase::IgnoreCase)) return true;
    return false;
}

constexpr const TCHAR* Finishes[] = {TEXT("auto"),TEXT("asphalt"),TEXT("fresh"),TEXT("worn"),TEXT("patched"),TEXT("concrete")};
constexpr const TCHAR* Protection[]={TEXT("open"),TEXT("concrete"),TEXT("steelRail"),TEXT("beltedTyres"),
                                    TEXT("modular"),TEXT("steelFoam"),TEXT("pitEnd")};
constexpr const TCHAR* Runoffs[] = {TEXT("auto"),TEXT("paved"),TEXT("gravel")};
constexpr const TCHAR* Patterns[] = {TEXT("classic"),TEXT("tricolour"),TEXT("grouped")};
constexpr const TCHAR* Marks[] = {TEXT("slashes"),TEXT("chevron"),TEXT("diamond"),TEXT("bolt"),TEXT("chequer"),TEXT("ring")};
constexpr const TCHAR* Strips[] = {TEXT("full"),TEXT("left"),TEXT("centre"),TEXT("right")};

template<class T, size_t N>
bool ReadEnum(const FJsonObject& O, const TCHAR* Key, T& Value, const TCHAR* const (&Names)[N])
{
    if (!O.HasField(Key)) return true;
    if (!O.HasTypedField<EJson::String>(Key)) return false;
    const auto Text = O.GetStringField(Key);
    for (size_t I=0; I<N; ++I)
        if (Text.Equals(Names[I],ESearchCase::IgnoreCase)) { Value=T(I); return true; }
    return false;
}

bool Knot(const FJsonObject& O, FTrackKnot& P)
{
    if (!Fields(O,{TEXT("x"),TEXT("y"),TEXT("radius"),TEXT("elevation"),TEXT("banking"),TEXT("width"),
        TEXT("kerb"),TEXT("leftBarrier"),TEXT("rightBarrier"),TEXT("paving"),TEXT("venuePaving"),
        TEXT("runoff"),TEXT("strip"),TEXT("waterBridge"),TEXT("jumpBar"),TEXT("jumpRamp")})) return false;
    for (const TCHAR* Name : {TEXT("waterBridge"),TEXT("jumpBar"),TEXT("jumpRamp")})
        if (O.HasField(Name) && !O.HasTypedField<EJson::Boolean>(Name)) return false;
    if ((!O.HasTypedField<EJson::Null>(TEXT("leftBarrier")) && !ReadEnum(O,TEXT("leftBarrier"),P.LeftBarrier,Protection)) ||
        (!O.HasTypedField<EJson::Null>(TEXT("rightBarrier")) && !ReadEnum(O,TEXT("rightBarrier"),P.RightBarrier,Protection))) return false;
    if (O.HasField(TEXT("width")) && !O.HasTypedField<EJson::Null>(TEXT("width")) &&
        (!Number(O,TEXT("width"),P.Width) || !In(P.Width,1.,100.))) return false;
    if (!O.HasTypedField<EJson::String>(TEXT("kerb"))) return false;
    const FString Kerb = O.GetStringField(TEXT("kerb"));
    int32 Mode = 0;
    while (Mode<UE_ARRAY_COUNT(KerbNames) && !Kerb.Equals(KerbNames[Mode],ESearchCase::IgnoreCase)) ++Mode;
    if (Mode==UE_ARRAY_COUNT(KerbNames)) return false;
    P.Kerb = ETrackKerb(Mode);
    return Number(O,TEXT("x"),P.X) && Number(O,TEXT("y"),P.Y) && Number(O,TEXT("radius"),P.Radius) &&
        Number(O,TEXT("elevation"),P.Elevation,false) && Number(O,TEXT("banking"),P.Banking,false) &&
        ReadEnum(O,TEXT("runoff"),P.Runoff,Runoffs) &&
        ReadEnum(O,TEXT("strip"),P.Strip,Strips) && ReadEnum(O,TEXT("paving"),P.Paving,Finishes) &&
        ReadEnum(O,TEXT("venuePaving"),P.VenuePaving,Finishes);
}

bool Present(const FJsonObject& O, const TCHAR* Key)
{
    return O.HasField(Key) && !O.HasTypedField<EJson::Null>(Key);
}

bool Bounded(const FJsonObject& O, const TCHAR* Key, double Min, double Max, bool bInteger = false)
{
    double N;
    return Number(O,Key,N) && In(N,Min,Max) && (!bInteger || N == std::trunc(N));
}

bool Position(const FJsonObject& O)
{
    return Bounded(O,TEXT("x"),-100000.,100000.) && Bounded(O,TEXT("y"),-100000.,100000.);
}

// Scenery is kept with the document but does not instantiate any objects or
// resolve external paths when opening an import preview.
bool Scenery(const FJsonObject& O)
{
    const FObject* Land = nullptr;
    if (Present(O,TEXT("land")))
    {
        if (!O.TryGetObjectField(TEXT("land"),Land) || !Land || !*Land) return false;
        const auto& L = **Land;
        if (!Fields(L,{TEXT("version"),TEXT("preset"),TEXT("seed"),TEXT("hills"),TEXT("trees"),
                       TEXT("lakes"),TEXT("size"),TEXT("shape")}) ||
            !Bounded(L,TEXT("version"),1,1,true) || !Bounded(L,TEXT("seed"),MIN_int32,MAX_int32,true) ||
            !Bounded(L,TEXT("hills"),0,3,true) || !Bounded(L,TEXT("trees"),0,3,true) ||
            !Bounded(L,TEXT("lakes"),0,6,true) || !Bounded(L,TEXT("size"),0,4,true) ||
            (L.HasField(TEXT("shape")) && !Bounded(L,TEXT("shape"),0,6,true)) || !L.HasField(TEXT("preset")) ||
            !Choice(L,TEXT("preset"),{TEXT("flat"),TEXT("rolling"),TEXT("lakeside"),TEXT("ridge"),TEXT("forest")})) return false;
    }
    const FValues* Values = nullptr;
    if (Present(O,TEXT("sculpt")))
    {
        if (!O.TryGetArrayField(TEXT("sculpt"),Values) || Values->Num() > 512) return false;
        for (const auto& Value : *Values)
        {
            if (Value->Type != EJson::Object) return false;
            const auto& S = *Value->AsObject();
            if (!Fields(S,{TEXT("x"),TEXT("y"),TEXT("tool"),TEXT("radius"),TEXT("strength"),TEXT("target")}) ||
                !Position(S) || !Bounded(S,TEXT("radius"),5,200) || !Bounded(S,TEXT("strength"),.1,10) ||
                !Bounded(S,TEXT("target"),-50,150) || !S.HasField(TEXT("tool")) ||
                !Choice(S,TEXT("tool"),{TEXT("raise"),TEXT("lower"),TEXT("smooth"),TEXT("level")})) return false;
        }
    }
    if (Present(O,TEXT("props")))
    {
        if (!O.TryGetArrayField(TEXT("props"),Values) || Values->Num() > 64) return false;
        for (const auto& Value : *Values)
        {
            if (Value->Type != EJson::Object) return false;
            const auto& P = *Value->AsObject();
            if (!Fields(P,{TEXT("x"),TEXT("y"),TEXT("angle"),TEXT("kind"),TEXT("width"),TEXT("length"),
                           TEXT("treeVariant"),TEXT("shape")}) || !Position(P) || !Bounded(P,TEXT("angle"),-360,360) ||
                !P.HasField(TEXT("kind")) || !Choice(P,TEXT("kind"),{TEXT("aircraft"),TEXT("hangar"),TEXT("tower"),
                    TEXT("grandstand"),TEXT("tree"),TEXT("pond"),TEXT("lake")})) return false;
            for (const TCHAR* Key : {TEXT("width"),TEXT("length")})
                if (Present(P,Key) && !Bounded(P,Key,2,512)) return false;
            if (Present(P,TEXT("treeVariant")) && (!Choice(P,TEXT("kind"),{TEXT("tree")}) ||
                !Bounded(P,TEXT("treeVariant"),0,13,true))) return false;
            if (!Choice(P,TEXT("shape"),{TEXT("classic")}) && (!Choice(P,TEXT("kind"),{TEXT("pond"),TEXT("lake")}) ||
                !Choice(P,TEXT("shape"),{TEXT("round"),TEXT("crescent"),TEXT("bay"),TEXT("long"),TEXT("twin"),TEXT("elbow")})))
                return false;
        }
    }
    if (Present(O,TEXT("rivers")))
    {
        if (!O.TryGetArrayField(TEXT("rivers"),Values) || Values->Num() > 16) return false;
        int32 Count = 0;
        double Total = 0.;
        for (const auto& Value : *Values)
        {
            if (Value->Type != EJson::Array || Value->AsArray().Num() < 2) return false;
            TOptional<FVector2D> Previous;
            for (const auto& Point : Value->AsArray())
            {
                if (++Count > MaxPoints || Point->Type != EJson::Object) return false;
                const auto& P = *Point->AsObject();
                if (!Fields(P,{TEXT("x"),TEXT("y"),TEXT("width")}) || !Position(P) || !Bounded(P,TEXT("width"),2,120))
                    return false;
                const FVector2D Here(P.GetNumberField(TEXT("x")),P.GetNumberField(TEXT("y")));
                if (Previous.IsSet())
                {
                    const double Length = FVector2D::Distance(Here,Previous.GetValue());
                    Total += Length;
                    if (Length < 1. || Total > 24000.) return false;
                }
                Previous = Here;
            }
        }
    }
    return true;
}

bool Attributes(const FJsonObject& O, bool bClosed)
{
    for (const TCHAR* Key : {TEXT("forest"),TEXT("kerbEmblem"),TEXT("dirtCourse")})
        if (O.HasField(Key) && !O.HasTypedField<EJson::Boolean>(Key)) return false;
    for (const TCHAR* Key : {TEXT("kerbStripe"),TEXT("kerbBand"),TEXT("kerbAccent")})
        if (Present(O,Key) && !Bounded(O,Key,0,0xffffff,true)) return false;
    for (const TCHAR* Key : {TEXT("patchSeed"),TEXT("dressingSeed")})
        if (O.HasField(Key) && !Bounded(O,Key,0,255,true)) return false;
    if (O.HasField(TEXT("woodlandStyle")) && !Bounded(O,TEXT("woodlandStyle"),0,5,true)) return false;
    if (Present(O,TEXT("pitEntryDistance")) != Present(O,TEXT("pitExitDistance"))) return false;
    for (const TCHAR* Key : {TEXT("startDistance"),TEXT("pitEntryDistance"),TEXT("pitExitDistance")})
        if (Present(O,Key) && (!bClosed || !Bounded(O,Key,0,300000))) return false;
    if (Present(O,TEXT("venueId")) != Present(O,TEXT("venueName"))) return false;
    FString Id, Venue;
    if (Present(O,TEXT("venueId")) &&
        (!O.HasTypedField<EJson::String>(TEXT("venueId")) || !O.HasTypedField<EJson::String>(TEXT("venueName")) ||
         !O.TryGetStringField(TEXT("venueId"),Id) || !O.TryGetStringField(TEXT("venueName"),Venue) ||
         !ValidName(Venue) || !ValidName(Id))) return false;
    // A copy may have any layout name. The original venue pair is
    // stable, as required by ProjectStore when reopening in v0.7.
    if ((Id==TEXT("daytona") && !Venue.Equals(TEXT("Daytona International Speedway"),ESearchCase::CaseSensitive)) ||
        (Id==TEXT("indianapolis") && !Venue.Equals(TEXT("Indianapolis Motor Speedway"),ESearchCase::CaseSensitive)))
        return false;
    if (O.HasField(TEXT("speedway")) &&
        !(Id == TEXT("indianapolis") && Choice(O,TEXT("speedway"),{TEXT("indyOval"),TEXT("indyGrandPrix"),
             TEXT("indyUsGp"),TEXT("indySportsCar"),TEXT("indyRunoffs")})) &&
        !(Id == TEXT("daytona") && Choice(O,TEXT("speedway"),{TEXT("daytonaOval"),TEXT("daytonaSportsCar"),
             TEXT("daytonaNascar2021")}))) return false;
    return Choice(O,TEXT("flag"),{TEXT("none"),TEXT("vertical"),TEXT("horizontal"),TEXT("slashes"),TEXT("diamond"),
            TEXT("chevron"),TEXT("cross"),TEXT("chequer"),TEXT("belgium"),TEXT("netherlands"),TEXT("france"),
            TEXT("germany"),TEXT("italy"),TEXT("austria"),TEXT("ireland"),TEXT("japan"),TEXT("sweden"),TEXT("finland"),
            TEXT("denmark"),TEXT("switzerland"),TEXT("uk"),TEXT("apex"),TEXT("wings"),TEXT("split"),TEXT("bullseye"),
            TEXT("chicane"),TEXT("podium"),TEXT("launch"),TEXT("compass"),TEXT("spain"),TEXT("monaco"),TEXT("poland"),
            TEXT("ukraine"),TEXT("norway"),TEXT("iceland"),TEXT("england"),TEXT("scotland"),TEXT("hungary"),TEXT("romania"),
            TEXT("estonia"),TEXT("latvia"),TEXT("lithuania"),TEXT("bulgaria"),TEXT("luxembourg"),TEXT("czechia"),
            TEXT("thailand"),TEXT("uae"),TEXT("peru"),TEXT("colombia"),TEXT("bahrain"),TEXT("qatar"),TEXT("nigeria"),
            TEXT("bangladesh"),TEXT("argentina"),TEXT("bolivia"),TEXT("mali"),TEXT("southAfrica")}) && Scenery(O);
}

// As in Circuit.LegacySpeedway, resolve pre-ID copies on load only.
// Moving an infield point must never switch the inactive roads on reopen.
void RetainSpeedway(FJsonObject& Source,const TArray<FTrackKnot>& Points)
{
    FString Id;
    if (Source.HasField(TEXT("speedway")) || !Source.TryGetStringField(TEXT("venueId"),Id)) return;
    const TCHAR* Route;
    if (Id==TEXT("daytona"))
    {
        if (!Points.ContainsByPredicate([](const auto& K){ return std::abs(K.X)<200. && std::abs(K.Y)<150.; }))
            Route=TEXT("daytonaOval");
        else Route=Points.ContainsByPredicate([](const auto& K){ return K.X>-450. && K.X<-340. && K.Y>210. && K.Y<310.; })
            ? TEXT("daytonaNascar2021") : TEXT("daytonaSportsCar");
    }
    else if (Id==TEXT("indianapolis"))
    {
        if (!Points.ContainsByPredicate([](const auto& K){ return std::abs(K.X)<150. && std::abs(K.Y)<520.; }))
            Route=TEXT("indyOval");
        else if (Points.ContainsByPredicate([](const auto& K){ return K.X>-120. && K.X<0. && K.Y>520. && K.Y<650.; }))
            Route=Points.ContainsByPredicate([](const auto& K){ return K.X<-220. && K.Y>-330. && K.Y<-200.; })
                ? TEXT("indyRunoffs") : TEXT("indyGrandPrix");
        else Route=Points.ContainsByPredicate([](const auto& K){ return K.X>160. && K.Y>200. && K.Y<290.; })
            ? TEXT("indyUsGp") : TEXT("indySportsCar");
    }
    else return;
    Source.SetStringField(TEXT("speedway"),Route);
}

const TCHAR* ProfileConflict(const FJsonObject& Source)
{
    for (const auto& Value : Source.GetArrayField(TEXT("points")))
    {
        const auto& P = *Value->AsObject();
        bool bJump = false;
        if ((P.TryGetBoolField(TEXT("jumpBar"),bJump) && bJump) || (P.TryGetBoolField(TEXT("jumpRamp"),bJump) && bJump))
            return TEXT("Edit this jump and its crest together in the authoring editor.");
    }
    return nullptr;
}

bool Decode(const FString& Text, FObject& Source, FTrackDesign& D)
{
    FObject Root;
    double Version, Side, Segment;
    const FObject* Circuit = nullptr;
    if (!Unambiguous(Text) ||
        !FJsonSerializer::Deserialize(TJsonReaderFactory<>::Create(Text),Root,FJsonSerializer::EFlags::StoreNumbersAsStrings) ||
        !Root || !Fields(*Root,{TEXT("version"),TEXT("circuit")}) ||
        !Number(*Root,TEXT("version"),Version) || Version != 1. ||
        !Root->TryGetObjectField(TEXT("circuit"),Circuit) || !Circuit || !*Circuit) return false;
    Source = *Circuit;
    const FJsonObject& O = *Source;
    if (!Fields(O,{TEXT("name"),TEXT("points"),TEXT("closed"),TEXT("width"),TEXT("pitSide"),TEXT("pitSegment"),
        TEXT("pitEnabled"),TEXT("autoKerbs"),TEXT("forest"),TEXT("woodlandStyle"),TEXT("dirtCourse"),
        TEXT("venueId"),TEXT("venueName"),TEXT("speedway"),TEXT("props"),TEXT("rivers"),TEXT("land"),TEXT("sculpt"),
        TEXT("paving"),TEXT("venuePaving"),TEXT("patchSeed"),TEXT("dressingSeed"),TEXT("kerbStripe"),
        TEXT("kerbBand"),TEXT("kerbAccent"),TEXT("pattern"),TEXT("kerbEmblem"),TEXT("kerbMark"),TEXT("flag"),
        TEXT("startDistance"),TEXT("pitEntryDistance"),TEXT("pitExitDistance")})) return false;
    const FValues* Points = nullptr;
    bool Flag;
    if (!O.HasTypedField<EJson::String>(TEXT("name")) || !O.TryGetStringField(TEXT("name"),D.Name) ||
        !Number(O,TEXT("width"),D.Width) || !Boolean(O,TEXT("closed"),D.bClosed) ||
        !Boolean(O,TEXT("pitEnabled"),Flag) || !Boolean(O,TEXT("autoKerbs"),D.bAutoKerbs) ||
        !Number(O,TEXT("pitSide"),Side) || std::abs(Side) != 1. ||
        !Number(O,TEXT("pitSegment"),Segment) || !In(Segment,-1.,MaxPoints) || std::trunc(Segment) != Segment ||
        !O.TryGetArrayField(TEXT("points"),Points) || Points->Num() > MaxPoints ||
        !ReadEnum(O,TEXT("paving"),D.Paving,Finishes) || !ReadEnum(O,TEXT("venuePaving"),D.VenuePaving,Finishes) ||
        !ReadEnum(O,TEXT("pattern"),D.KerbPaint.Pattern,Patterns) ||
        !ReadEnum(O,TEXT("kerbMark"),D.KerbPaint.Mark,Marks) ||
        !Attributes(O,D.bClosed)) return false;
    // Keep absent/default fields and original spellings in the source document.
    auto& Paint=D.KerbPaint;
    if (Present(O,TEXT("kerbStripe"))) Paint.Stripe=uint32(O.GetNumberField(TEXT("kerbStripe")));
    if (Present(O,TEXT("kerbBand"))) Paint.Band=uint32(O.GetNumberField(TEXT("kerbBand")));
    if (Present(O,TEXT("kerbAccent"))) Paint.Accent=uint32(O.GetNumberField(TEXT("kerbAccent")));
    if (O.HasField(TEXT("kerbEmblem"))) Paint.bEmblem=O.GetBoolField(TEXT("kerbEmblem"));
    if (O.HasField(TEXT("patchSeed"))) D.PatchSeed = uint8(O.GetNumberField(TEXT("patchSeed")));
    if (O.HasField(TEXT("dressingSeed"))) D.DressingSeed = uint8(O.GetNumberField(TEXT("dressingSeed")));
    if (Present(O,TEXT("land")))
        D.LandSeed = uint8(int64(O.GetObjectField(TEXT("land"))->GetNumberField(TEXT("seed"))));
    if (Present(O,TEXT("venueId")))
    {
        const auto Id = O.GetStringField(TEXT("venueId"));
        D.bSpeedway = Id==TEXT("daytona") || Id==TEXT("indianapolis");
        Paint.bDaytona=Id==TEXT("daytona");
        const TCHAR* Names[] = {TEXT("heathrow"),TEXT("antwerp"),TEXT("snetterton"),TEXT("kyalami"),TEXT("monza"),
                                TEXT("kestrel-ridge"),TEXT("lommel"),TEXT("suzuka"),TEXT("fiorano")};
        for (int32 I=0; I<UE_ARRAY_COUNT(Names); ++I) if (Id==Names[I]) D.Venue=uint8(I+1);
    }
    D.PitSegment = int32(Segment);
    D.PitSide = int32(Side);
    if (Present(O,TEXT("pitEntryDistance")))
        D.Pit = FPitAnchors{O.GetNumberField(TEXT("pitEntryDistance")),O.GetNumberField(TEXT("pitExitDistance"))};
    if (Present(O,TEXT("startDistance"))) D.StartDistance=O.GetNumberField(TEXT("startDistance"));
    D.Points.Reserve(Points->Num());
    for (const auto& V : *Points)
    {
        FTrackKnot P;
        if (!V || V->Type != EJson::Object || !Knot(*V->AsObject(),P)) return false;
        P.SourceIndex = D.Points.Num();
        D.Points.Add(P);
    }
    return !Invalid(D);
}

// Copy the imported maps and replace only editable fields. Source indices
// keep per-knot kerbs, paving and barrier data attached through insertions.
FString Encode(const FTrackDesign& D, const FObject& Source)
{
    FObject C = MakeShared<FJsonObject>();
    const FValues* SourcePoints = nullptr;
    if (Source)
    {
        C->Values = Source->Values;
        Source->TryGetArrayField(TEXT("points"),SourcePoints);
    }
    else
    {
        C->SetBoolField(TEXT("pitEnabled"),true);
    }
    C->SetBoolField(TEXT("autoKerbs"),D.bAutoKerbs);
    const auto& Paint=D.KerbPaint;
    const FKerbPaint Default;
    auto Swatch=[&](const TCHAR* Key,uint32 Value,uint32 Fallback)
    {
        if (Value!=Fallback || Present(*C,Key)) C->SetNumberField(Key,Value);
    };
    Swatch(TEXT("kerbStripe"),Paint.Stripe,Default.Stripe);
    Swatch(TEXT("kerbBand"),Paint.Band,Default.Band);
    Swatch(TEXT("kerbAccent"),Paint.Accent,Default.Accent);
    if (Paint.Pattern!=Default.Pattern || C->HasField(TEXT("pattern")))
        C->SetStringField(TEXT("pattern"),Patterns[int(Paint.Pattern)]);
    if (Paint.Mark!=Default.Mark || C->HasField(TEXT("kerbMark")))
        C->SetStringField(TEXT("kerbMark"),Marks[int(Paint.Mark)]);
    if (Paint.bEmblem || C->HasField(TEXT("kerbEmblem"))) C->SetBoolField(TEXT("kerbEmblem"),Paint.bEmblem);
    C->SetStringField(TEXT("name"),D.Name);
    C->SetNumberField(TEXT("width"),D.Width);
    C->SetBoolField(TEXT("closed"),D.bClosed);
    C->SetNumberField(TEXT("pitSegment"),D.PitSegment);
    C->SetNumberField(TEXT("pitSide"),D.PitSide);
    if (D.Pit.IsSet())
    {
        C->SetNumberField(TEXT("pitEntryDistance"),D.Pit->Entry);
        C->SetNumberField(TEXT("pitExitDistance"),D.Pit->Exit);
    }
    else
    {
        C->RemoveField(TEXT("pitEntryDistance"));
        C->RemoveField(TEXT("pitExitDistance"));
    }
    if (D.StartDistance.IsSet()) C->SetNumberField(TEXT("startDistance"),*D.StartDistance);
    else C->RemoveField(TEXT("startDistance"));
    if (D.Paving!=ERoadFinish::Auto || C->HasField(TEXT("paving")))
        C->SetStringField(TEXT("paving"),Finishes[int(D.Paving)]);
    if (D.PatchSeed || C->HasField(TEXT("patchSeed"))) C->SetNumberField(TEXT("patchSeed"),D.PatchSeed);
    if (D.DressingSeed || C->HasField(TEXT("dressingSeed"))) C->SetNumberField(TEXT("dressingSeed"),D.DressingSeed);
    FValues Points;
    Points.Reserve(D.Points.Num());
    for (const auto& P : D.Points)
    {
        FObject V = MakeShared<FJsonObject>();
        if (SourcePoints && SourcePoints->IsValidIndex(P.SourceIndex))
            V->Values = (*SourcePoints)[P.SourceIndex]->AsObject()->Values;
        if (P.Paving!=ERoadFinish::Auto || V->HasField(TEXT("paving")))
            V->SetStringField(TEXT("paving"),Finishes[int(P.Paving)]);
        if (P.VenuePaving!=ERoadFinish::Auto || V->HasField(TEXT("venuePaving")))
            V->SetStringField(TEXT("venuePaving"),Finishes[int(P.VenuePaving)]);
        if (P.Strip!=ERoadStrip::Full || V->HasField(TEXT("strip")))
            V->SetStringField(TEXT("strip"),Strips[int(P.Strip)]);
        if (P.Runoff!=ETrackRunoff::Auto || V->HasField(TEXT("runoff")))
            V->SetStringField(TEXT("runoff"),Runoffs[int32(P.Runoff)]);
        const auto WriteBarrier = [&](const TCHAR* Key,ETrackBarrier Kind)
        {
            if (Kind==ETrackBarrier::Auto)
            {
                if (!V->HasTypedField<EJson::Null>(Key)) V->RemoveField(Key);
            }
            else V->SetStringField(Key,Protection[int32(Kind)]);
        };
        WriteBarrier(TEXT("leftBarrier"),P.LeftBarrier);
        WriteBarrier(TEXT("rightBarrier"),P.RightBarrier);
        V->SetStringField(TEXT("kerb"),KerbNames[int32(P.Kerb)]);
        V->SetNumberField(TEXT("x"),P.X);
        V->SetNumberField(TEXT("y"),P.Y);
        V->SetNumberField(TEXT("radius"),P.Radius);
        V->SetNumberField(TEXT("elevation"),P.Elevation);
        if (P.Banking != 0.) V->SetNumberField(TEXT("banking"),P.Banking);
        else V->RemoveField(TEXT("banking"));
        if (P.Width != 0.) V->SetNumberField(TEXT("width"),P.Width);
        else V->RemoveField(TEXT("width"));
        Points.Add(MakeShared<FJsonValueObject>(V));
    }
    C->SetArrayField(TEXT("points"),MoveTemp(Points));
    FObject Root = MakeShared<FJsonObject>();
    Root->SetNumberField(TEXT("version"),1);
    Root->SetObjectField(TEXT("circuit"),C);
    FString Text;
    const auto Writer = TJsonWriterFactory<TCHAR,TCondensedJsonPrintPolicy<TCHAR>>::Create(&Text);
    return FJsonSerializer::Serialize(Root,Writer) ? Text : FString();
}
}

bool FTrackDesign::operator==(const FTrackDesign& Other) const
{
    return Name.Equals(Other.Name, ESearchCase::CaseSensitive) && Width == Other.Width &&
           bClosed == Other.bClosed && bAutoKerbs == Other.bAutoKerbs && bSpeedway == Other.bSpeedway &&
           KerbPaint==Other.KerbPaint && Paving==Other.Paving && VenuePaving==Other.VenuePaving && Venue==Other.Venue &&
           PatchSeed==Other.PatchSeed && DressingSeed==Other.DressingSeed && LandSeed==Other.LandSeed &&
           PitSide == Other.PitSide && Pit == Other.Pit &&
           StartDistance == Other.StartDistance && PitSegment == Other.PitSegment && Points == Other.Points &&
           Basins == Other.Basins && Rivers == Other.Rivers;
}

void FTrackDocument::New(bool bStarterLoop)
{
    Source.Reset();
    Baseline = {};
    Baseline.Name = bStarterLoop ? TEXT("Workshop loop") : TEXT("New circuit");
    Baseline.bClosed = bStarterLoop;
    if (bStarterLoop)
        Baseline.Points = {{-220.,-110.,65.},{120.,-110.,55.},{240.,-25.,60.},
                           {170.,115.,55.},{-70.,65.,45.},{-220.,125.,55.}};
    Cancel();
}

bool FTrackDocument::Fail(const TCHAR* Reason)
{
    LastError = Reason;
    return false;
}

void FTrackDocument::Remember(FTrackDesign Previous)
{
    Future.Reset();
    if (Past.Num() >= Portable::MaxHistory) Past.RemoveAt(0);
    Past.Add(MoveTemp(Previous));
}

bool FTrackDocument::Change(FTrackDesign Next)
{
    if (const TCHAR* Reason = Portable::Invalid(Next)) return Fail(Reason);
    LastError.Reset();
    if (Current == Next) return true;
    if (Source && (Current.Points != Next.Points || Current.bClosed != Next.bClosed ||
                   Current.Width != Next.Width || Current.Pit!=Next.Pit || Current.PitSide!=Next.PitSide))
    {
        if (const TCHAR* Reason = Portable::ProfileConflict(*Source)) return Fail(Reason);
    }
    if (!BeforeEdit.IsSet()) Remember(MoveTemp(Current));
    Current = MoveTemp(Next);
    return true;
}

bool FTrackDocument::SetPoint(int32 I, FTrackKnot P)
{
    if (!Current.Points.IsValidIndex(I)) return Fail(TEXT("Select a point first."));
    FTrackDesign Next = Current;
    P.SourceIndex = Next.Points[I].SourceIndex;
    P.LeftBarrier=Next.Points[I].LeftBarrier;
    P.RightBarrier=Next.Points[I].RightBarrier;
    Next.Points[I] = P;
    return Change(MoveTemp(Next));
}

bool FTrackDocument::InsertPoint(int32 I, FTrackKnot P)
{
    if (I < 0 || I > Current.Points.Num()) return Fail(TEXT("Choose a valid insertion point."));
    FTrackDesign Next = Current;
    P.SourceIndex = INDEX_NONE;
    P.LeftBarrier=P.RightBarrier=ETrackBarrier::Auto;
    const int32 Count = Current.Points.Num();
    if (Count && (Current.bClosed || (I>0 && I<Count)))
    {
        if (Current.Venue==3)
            for (int32 J=0; J<Count; ++J)
                if (Next.Points[J].VenuePaving==ERoadFinish::Auto)
                    Next.Points[J].VenuePaving=J%5==1 ? ERoadFinish::Worn : ERoadFinish::Asphalt;
        const auto& Span = Next.Points[I ? I-1 : Count-1];
        P.Paving=Span.Paving;
        P.Strip=Span.Strip;
        P.Runoff=Span.Runoff;
        P.VenuePaving=Span.VenuePaving;
    }
    Next.Points.Insert(P,I);
    if (Next.PitSegment >= I) ++Next.PitSegment;
    return Change(MoveTemp(Next));
}

bool FTrackDocument::RemovePoint(int32 I)
{
    if (!Current.Points.IsValidIndex(I)) return Fail(TEXT("Select a point first."));
    if (I == Current.PitSegment) return Fail(TEXT("Keep the pinned pit point."));
    FTrackDesign Next = Current;
    Next.Points.RemoveAt(I);
    if (Next.PitSegment > I) --Next.PitSegment;
    return Change(MoveTemp(Next));
}

bool FTrackDocument::SetBarriers(const FTrackDesign& Draft)
{
    if (Current.Points.Num()!=Draft.Points.Num()) return Fail(TEXT("Reopen the barrier editor."));
    auto Next = Current;
    for (int32 I=0; I<Next.Points.Num(); ++I)
    {
        Next.Points[I].LeftBarrier=Draft.Points[I].LeftBarrier;
        Next.Points[I].RightBarrier=Draft.Points[I].RightBarrier;
    }
    return Change(MoveTemp(Next));
}

bool FTrackDocument::SetKerbPaint(FKerbPaint Paint)
{
    if ((Paint.Stripe|Paint.Band|Paint.Accent)>0xffffff || Paint.Stripe==Paint.Band ||
        Paint.Pattern>EKerbPattern::Grouped || Paint.Mark>EKerbMark::Ring)
        return Fail(TEXT("Choose a valid kerb pattern with distinct stripe and band colours."));
    auto Next=Current;
    Paint.bDaytona=Current.KerbPaint.bDaytona;
    Next.KerbPaint=Paint;
    return Change(MoveTemp(Next));
}

bool FTrackDocument::SetPaving(const FTrackDesign& Draft)
{
    if (Current.Points.Num()!=Draft.Points.Num()) return Fail(TEXT("Reopen the surface editor."));
    auto Next = Current;
    Next.Paving = Draft.Paving;
    Next.PatchSeed = Draft.PatchSeed;
    Next.DressingSeed = Draft.DressingSeed;
    for (int32 I=0; I<Next.Points.Num(); ++I)
    {
        Next.Points[I].Paving = Draft.Points[I].Paving;
        Next.Points[I].Strip = Draft.Points[I].Strip;
        Next.Points[I].Runoff = Draft.Points[I].Runoff;
    }
    return Change(MoveTemp(Next));
}

bool FTrackDocument::SetWidth(double Width)
{
    FTrackDesign Next = Current;
    Next.Width = Width;
    return Change(MoveTemp(Next));
}

bool FTrackDocument::SetTimingLine(TOptional<double> Station,double LengthM)
{
    if (Station.IsSet() && (!Current.bClosed || !(*Station>=0. && *Station<LengthM)))
        return Fail(TEXT("Choose a point on a closed road."));
    FTrackDesign Next = Current;
    Next.StartDistance = Station;
    return Change(MoveTemp(Next));
}

bool FTrackDocument::SetPit(int32 Side, TOptional<FPitAnchors> Anchors, double LengthM)
{
    if (Anchors.IsSet() && !Anchors->Fits(LengthM))
        return Fail(TEXT("Leave 72 m for the pit lane and 144 m for the rest of the lap."));
    FTrackDesign Next = Current;
    Next.PitSide = Side;
    Next.Pit = Anchors;
    return Change(MoveTemp(Next));
}

bool FTrackDocument::SetClosed(bool bClosed)
{
    FTrackDesign Next = Current;
    Next.bClosed = bClosed;
    return Change(MoveTemp(Next));
}

bool FTrackDocument::SetAutoKerbs(bool bEnabled)
{
    FTrackDesign Next = Current;
    Next.bAutoKerbs = bEnabled;
    return Change(MoveTemp(Next));
}

bool FTrackDocument::Rename(const FString& Name)
{
    FTrackDesign Next = Current;
    Next.Name = Name.TrimStartAndEnd();
    return Change(MoveTemp(Next));
}

void FTrackDocument::BeginEdit()
{
    if (!BeforeEdit.IsSet()) BeforeEdit = Current;
}

bool FTrackDocument::CommitEdit()
{
    const bool bChanged = BeforeEdit.IsSet() && !(Current == BeforeEdit.GetValue());
    if (bChanged) Remember(MoveTemp(BeforeEdit.GetValue()));
    BeforeEdit.Reset();
    return bChanged;
}

void FTrackDocument::CancelEdit()
{
    if (BeforeEdit.IsSet()) Current = MoveTemp(BeforeEdit.GetValue());
    BeforeEdit.Reset();
    LastError.Reset();
}

bool FTrackDocument::Undo()
{
    if (!CanUndo()) return Fail(TEXT("No edit to undo."));
    Future.Add(MoveTemp(Current));
    Current = Past.Pop();
    LastError.Reset();
    return true;
}

bool FTrackDocument::Redo()
{
    if (!CanRedo()) return Fail(TEXT("No edit to redo."));
    Past.Add(MoveTemp(Current));
    Current = Future.Pop();
    LastError.Reset();
    return true;
}

void FTrackDocument::Cancel()
{
    Current = Baseline;
    BeforeEdit.Reset();
    Past.Reset();
    Future.Reset();
    LastError.Reset();
}

bool FTrackDocument::ListFiles(const FString& Directory, TArray<FString>& Files)
{
    // Enumerate once when the picker opens. Only decode the chosen circuit.
    Files.Reset();
    if (Directory.IsEmpty() || FPaths::IsRelative(Directory) ||
        !IFileManager::Get().IterateDirectory(*Directory,[&Files](const TCHAR* Path, bool bDirectory)
        {
            if (!bDirectory && FStringView(Path).EndsWith(TEXT(".tracklab"),ESearchCase::IgnoreCase))
                Files.Add(FPaths::GetCleanFilename(Path));
            return true;
        }))
    {
        Files.Reset();
        return Fail(TEXT("Can't list this profile's tracks. Check the folder permissions."));
    }
    Files.Sort([](const FString& A,const FString& B){ return B < A; });
    LastError.Reset();
    return true;
}

bool FTrackDocument::Import(const FString& Path)
{
    if (BeforeEdit.IsSet()) return Fail(TEXT("Finish the current edit first."));
    if (!Path.EndsWith(TEXT(".tracklab"))) return Fail(TEXT("Choose a .tracklab file."));
    if (IFileManager::Get().IsSymlink(*Path)) return Fail(TEXT("Choose a local circuit file instead of a link."));
    TUniquePtr<FArchive> File(IFileManager::Get().CreateFileReader(*Path, FILEREAD_Silent));
    if (!File) return Fail(TEXT("Could not open that circuit."));
    const int64 Size = File->TotalSize();
    if (Size <= 0 || Size > Portable::MaxBytes) return Fail(TEXT("Choose a nonempty circuit of at most 1 MiB."));
    FString Text;
    {
        // Release the raw file and both conversion buffers before building the JSON tree.
        TArray<uint8> Bytes;
        Bytes.SetNumUninitialized(int32(Size));
        File->Serialize(Bytes.GetData(), Size);
        if (!File->Close() || File->IsError()) return Fail(TEXT("Could not read the entire circuit."));
        const int32 Skip = Size >= 3 && !FMemory::Memcmp(Bytes.GetData(),"\xef\xbb\xbf",3) ? 3 : 0;
        const int32 Length = Bytes.Num()-Skip;
        const auto* Start = reinterpret_cast<const ANSICHAR*>(Bytes.GetData()+Skip);
        const FUTF8ToTCHAR Decoded(Start, Length);
        Text = FString(Decoded.Length(),Decoded.Get());
        const FTCHARToUTF8 Check(*Text);
        if (Length <= 0 || Length != Check.Length() || FMemory::Memcmp(Start,Check.Get(),Length))
            return Fail(TEXT("The circuit must contain valid UTF-8."));
    }
    return Adopt(Text);
}

static const Stock::FLayout* StockLayout(const TCHAR* RouteId)
{
    if (RouteId)
        for (const auto& Layout : Stock::Layouts)
            if (FCString::Strcmp(Layout.Id,RouteId)==0) return &Layout;
    return nullptr;
}

bool FTrackDocument::HasStock(const TCHAR* RouteId)
{
    return StockLayout(RouteId)!=nullptr;
}

bool FTrackDocument::OpenStock(const TCHAR* RouteId)
{
    if (BeforeEdit.IsSet() || Dirty()) return Fail(TEXT("Save or revert your current draft first."));
    const auto* Layout=StockLayout(RouteId);
    if (!Layout) return Fail(TEXT("This layout has no editable road."));
    return Adopt(Layout->Document,Layout->Id);
}

// File imports and public factory designs share validation and source-field preservation.
bool FTrackDocument::Adopt(const FString& Text, FStringView StockId)
{
    Portable::FObject Candidate;
    FTrackDesign Design;
    if (!Portable::Decode(Text,Candidate,Design)) return Fail(TEXT("Choose a valid version 1 TrackLab circuit."));
    Portable::RetainSpeedway(*Candidate,Design.Points);
    WorkshopWater::Decode(*Candidate,Design,StockId);
    Source = MoveTemp(Candidate);
    Baseline = MoveTemp(Design);
    Cancel();
    return true;
}

bool FTrackLoad::StartLarge(const FString& Path, int32 Driver)
{
    Cancel();
    IFileManager& Files = IFileManager::Get();
    if (!GThreadPool || FPaths::IsRelative(Path) || Files.IsSymlink(*Path)) return false;
    // A dense 64 KiB loop can already consume most of a 60 Hz frame.
    const int64 Size = Files.FileSize(*Path);
    if (Size < 32*1024 || Size > Portable::MaxBytes) return false;
    Owner = Driver;
    Pending = AsyncPool(*GThreadPool, [Path]()
    {
        FTrackDocument Candidate;
        Candidate.Import(Path);
        return Candidate;
    });
    return true;
}

FTrackLoad::EResult FTrackLoad::Poll(int32 Driver, FTrackDocument& Draft, FString& Error)
{
    if (Owner != Driver || !Pending.IsValid())
    {
        Cancel();
        return EResult::Cancelled;
    }
    if (!IsReady()) return EResult::Waiting;
    FTrackDocument Candidate = Pending.Consume();
    Error = Candidate.Error();
    if (!Error.IsEmpty()) return EResult::Failed;
    Draft = MoveTemp(Candidate);
    return EResult::Opened;
}

bool FTrackDocument::ExportNew(const FString& Path)
{
    if (BeforeEdit.IsSet()) return Fail(TEXT("Finish the current edit first."));
    if (!Path.EndsWith(TEXT(".tracklab"))) return Fail(TEXT("Choose a new .tracklab filename."));
    if (const TCHAR* Reason = Portable::Invalid(Current)) return Fail(Reason);
    if (Source && Source->HasField(TEXT("speedway")))
    {
        if (const TCHAR* Reason = WorkshopRoad::ValidateSpeedway(Current)) return Fail(Reason);
    }
    const FString Text = Portable::Encode(Current,Source);
    const FTCHARToUTF8 Bytes(*Text);
    if (!Bytes.Length() || Bytes.Length() > Portable::MaxBytes) return Fail(TEXT("The design must fit within 1 MiB."));
    // The UE generic file manager does not forward NoReplaceExisting to
    // OpenWrite on all platforms. Request exclusive creation at the OS boundary.
    const FString FullPath = FPaths::ConvertRelativePathToFull(Path);
    std::FILE* File = nullptr;
#if PLATFORM_WINDOWS
    _wfopen_s(&File,*FullPath,L"wbx");
#else
    File = std::fopen(TCHAR_TO_UTF8(*FullPath),"wbx");
#endif
    if (!File) return Fail(TEXT("Choose a new filename in a writable folder."));
    const bool bWritten = std::fwrite(Bytes.Get(),1,Bytes.Length(),File) == size_t(Bytes.Length());
    if (std::fclose(File) != 0 || !bWritten)
    {
        IFileManager::Get().Delete(*FullPath);
        return Fail(TEXT("Could not finish saving the circuit."));
    }
    Baseline = Current;
    LastError.Reset();
    return true;
}
}
