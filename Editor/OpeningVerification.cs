using Godot;
using System;
using System.Linq;

namespace TrackLab;

public partial class Studio
{
    // The smoke test has already called Welcome(true) on its isolated profile.
    // Advance the same shots as playback, leaving the title active for Skip().
    void VerifyOpening()
    {
        void Check(bool ok,string reason)
        {
            if(!ok) throw new InvalidOperationException($"Intro at {opening:F3} s · {reason}");
        }
        Check(isolated && home && muted && film!=null && filmIndex==0 && opening==0,"initial film state");
        var saved=track;
        var points=track.Points.ToArray();
        var playerDamage=race?.Damage;
        var bend=film!.Points[editIndex];
        Check(bend!=originalBend && !ReferenceEquals(film.Points,track.Points),"private animated bend");

        float rotorPeak=0;
        float low=float.MaxValue,high=0,passTime=0,nearest=float.MaxValue,hitTime=0;
        int frames=0,parts=0;
        MeshInstance3D? panel=null;
        Vector3 launch=default;
        bool moved=false;
        for(int i=0;i<OpeningShots.Length;i++)
        {
            var cue=OpeningShots[i];
            float until=(i+1<OpeningShots.Length?OpeningShots[i+1].At:Reveal)-.01f;
            float shotLow=float.MaxValue,shotHigh=0;
            Vector3 eye=default,axis=default;
            bool first=true, motion=false;
            while(opening<until)
            {
                // Sample the costly blueprint rebuilds sparsely. Unequal frame
                // lengths exercise both sides of the actual impact interval.
                float step=cue.Camera==FilmCamera.Blueprint?.43f:(frames%2==0?1f/24:1f/45);
                float previous=opening;
                opening=first?cue.At:Math.Min(until,opening+step);
                RunFilm(opening-previous);
                ++frames;
                var lens=camera.GetCameraTransform();
                Check(filmIndex==i && lens.IsFinite() && float.IsFinite(camera.Fov) &&
                    float.IsFinite(camera.Size),"camera cut or transform");
                if(first) { eye=lens.Origin; axis=lens.Basis.Z; first=false; }
                motion|=eye.DistanceSquaredTo(lens.Origin)>.01f || axis.DistanceSquaredTo(lens.Basis.Z)>.0001f;
                if(cue.Camera==FilmCamera.Blueprint)
                {
                    if(opening==until) Check(editTime==1 && film!.Points[editIndex]==originalBend,"bend restoration");
                    continue;
                }

                var cars=filmCars[i];
                Check(TryCinematicFocus(out float metres,out float band,out float aperture) &&
                    float.IsFinite(metres) && metres>0 && float.IsFinite(band) && band>0 &&
                    float.IsFinite(aperture) && aperture>0,"invalid focus");
                shotLow=Math.Min(shotLow,aperture);
                shotHigh=Math.Max(shotHigh,aperture);
                foreach(var car in cars)
                {
                    Check(car.GlobalTransform.IsFinite(),"non-finite car pose");
                    if(cue.Camera!=FilmCamera.Contact || opening-cue.At<FilmHit)
                        Check(car.DetachedPartCount==0 && car.DetachedWheelCount==0 && car.CrushAmount==0,
                            "premature vehicle damage");
                }
                if(cue.Camera==FilmCamera.Braking)
                {
                    float warmth=cars[0].DiscGlow(1);
                    if(opening-cue.At<.09f) Check(warmth<.1f,"brake disc flashes on entry");
                    rotorPeak=Math.Max(rotorPeak,warmth);
                    Check(camera.IsPositionInFrustum(cars[0].ToGlobal(new(.94f,.36f,-1.59f))),"lost front brake");
                }
                if(cue.Camera==FilmCamera.TracksidePass && metres<nearest)
                {
                    nearest=metres;
                    passTime=opening;
                }
                if(cue.Camera!=FilmCamera.Contact || opening-cue.At<FilmHit) continue;

                var wreck=cars[0];
                Check(filmStruck && wreck.DetachedWheelCount==1 && wreck.DetachedPartCount>0 &&
                    wreck.CrushAmount>0,"missing impact damage");
                if(panel==null)
                {
                    parts=wreck.DetachedPartCount;
                    hitTime=opening;
                    panel=wreck.GetNode<MeshInstance3D>("Front");
                    launch=panel.GlobalPosition;
                }
                Check(panel.TopLevel && panel.IsVisibleInTree() && panel.GlobalTransform.IsFinite(),
                    "detached panel pose");
                moved|=launch.DistanceSquaredTo(panel.GlobalPosition)>.04f;
            }
            Check(motion,$"stationary {cue.Camera} shot");
            if(cue.Camera==FilmCamera.Blueprint) continue;
            Check(shotHigh-shotLow>.05f,$"fixed aperture during {cue.Camera}");
            low=Math.Min(low,shotLow);
            high=Math.Max(high,shotHigh);
        }
        Check(rotorPeak>.52f,$"missing brake heat ({rotorPeak:P0})");
        Check(Math.Abs(passTime-12.22f)<.09f && nearest<10,"trackside pass cue");
        Check(Math.Abs(hitTime-13.42f)<.06f && moved && panel!=null && !panel.Visible,"impact and debris cleanup");
        Check(ReferenceEquals(saved,track) && points.SequenceEqual(track.Points) && race?.Damage==playerDamage &&
            displayCar is { DetachedPartCount:0, DetachedWheelCount:0, CrushAmount:0 } && !music.Playing,
            "film changed the session, display car or mute state");
        GD.Print(FormattableString.Invariant($"Intro · {OpeningShots.Length} shots · {frames} frames · aperture {low:F2}–{high:F2} · front rotor {rotorPeak:P0} · pass {passTime:F3} s · hit {hitTime:F3} s · {parts} panels and one wheel"));
    }
}
