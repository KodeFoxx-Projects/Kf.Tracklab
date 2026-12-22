namespace TrackLab;

public partial class Studio
{
    string pitPrompt="";

    // Work follows the same locked stop and class clock as the wheel crews.
    // Keep a short Formula stop to a single hold call before clearance.
    static string WorkPrompt(PitService work,float remaining,CarClass car)
    {
        if(remaining<=0) return "";
        float elapsed=work.Duration-remaining;
        float routine=PitService.RoutineSeconds(car);
        if(work.Duration>=8 && remaining<=2.9f) return "pitwait";
        if(work.Duration>routine && elapsed>=System.Math.Max(2.8f,routine*.61f)) return "pitrepair";
        if(routine>=10 && elapsed>=System.Math.Max(2.8f,routine*.25f)) return "pitwheels";
        return "pithold";
    }

    void PitRadio(bool completed)
    {
        string cue=completed ? "pitgo" :
            race.ServiceRemaining>0 ? WorkPrompt(race.LastService,race.ServiceRemaining,carClass) :
            race.ArrivingAtPit ? "pitentry" : "";
        if(cue==pitPrompt) return;
        pitPrompt=cue;
        if(cue=="" || racePaused || inRecovery || race.NeedsRecovery || race.StagingCrash ||
            messagePriority==3 || pendingMarshal.Length>0) return;
        if(completed)
        {
            if(race.Phase is not ("OUT LAP" or "PIT BOX") || race.PitRequested || race.ServiceRemaining>0 ||
                race.Flag is not (TrackFlag.None or TrackFlag.Green) || race.Compound!=race.LastService.NewSet) return;
            // A speed change may have compressed the stop under an active
            // instruction. Never leave "hold" playing after clearance.
            if(activeCue is "pithold" or "pitwheels" or "pitrepair" or "pitwait") ResetRadio();
        }
        else if(multiplier!=1) return;
        if(cue=="pitentry" && activeCue is "box" or "copy" or "tyreask" or "tyrebox" or "fuelask" or "fuelbox")
            ResetRadio();
        // A stage prompt must go out now or be dropped. Never queue stale
        // work behind a hazard or an ongoing high-priority conversation.
        if(messagePriority>=2 && !ClearRadio) return;
        Radio("",cue,priority:2);
    }
}
