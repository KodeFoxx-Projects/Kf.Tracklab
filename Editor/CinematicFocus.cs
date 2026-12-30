using Godot;
using System;

namespace TrackLab;

public partial class Studio
{
    // Approach, hold and release are timed to each camera move. Keep a little
    // separation at the widest point and use real shot time when replaying.
    static float FocusBeat(float t,float start=.38f,float release=.62f) =>
        Mathf.SmoothStep(0,start,t)*(1-Mathf.SmoothStep(release,1,t));

    float FilmAperture(FilmShot cue)
    {
        float end=filmIndex+1<OpeningShots.Length?OpeningShots[filmIndex+1].At:Reveal;
        float t=(opening-cue.At)/(end-cue.At);
        return cue.Camera switch
        {
            FilmCamera.Livery=>.87f+.53f*FocusBeat(t,.45f,.77f),
            FilmCamera.Helmet=>1.15f+.28f*FocusBeat(t),
            FilmCamera.Banking or FilmCamera.Brands or FilmCamera.Donington=>.12f+.17f*Mathf.SmoothStep(.35f,1,t),
            FilmCamera.Underpass=>.16f+.28f*Mathf.SmoothStep(.47f,1,t),
            FilmCamera.Monster or FilmCamera.Jump=>.73f+.58f*FocusBeat(t,.31f,.70f),
            FilmCamera.Kyalami=>.10f+.19f*Mathf.SmoothStep(.35f,1,t),
            FilmCamera.PitService=>.36f+.25f*FocusBeat(t),
            FilmCamera.Braking=>.92f+.44f*FocusBeat(t,.62f,.84f),
            FilmCamera.Approach=>.62f+.79f*FocusBeat(t,.65f,.84f),
            FilmCamera.TracksidePass=>.62f+.48f*FocusBeat(t,.25f,.31f)-.34f*Mathf.SmoothStep(.35f,.86f,t),
            FilmCamera.Kerb=>.66f+.62f*FocusBeat(t,.41f,.59f),
            FilmCamera.Contact=>.78f+.59f*FocusBeat(t,.61f,.72f),
            FilmCamera.TitleBoom=>.93f-.38f*Mathf.SmoothStep(0,.86f,t),
            _=>.89f+.39f*FocusBeat(t)
        };
    }

    float RecoveryAperture()
    {
        if(reel<TruckCut) return .79f+.51f*FocusBeat(reel/TruckCut,.55f,.73f);
        if(reel<LiftCut) return .71f+.43f*FocusBeat(ProgressAt(reel,TruckCut,LiftCut));
        if(reel<DriveCut) return .68f+.42f*FocusBeat(ProgressAt(reel,LiftCut,DriveCut),.53f,.72f);
        if(reel<PitCut) return .86f+.30f*FocusBeat(ProgressAt(reel,DriveCut,PitCut));
        return .69f+.30f*FocusBeat(ProgressAt(reel,PitCut,GarageCut));
    }

    bool TryCinematicFocus(out float metres,out float band,out float aperture)
    {
        metres=band=0;
        aperture=1;
        if(showingLineup || dialog!=Dialog.None || deskOpen || mixOpen ||
           camera.Projection!=Camera3D.ProjectionType.Perspective) return false;

        RaceCar? hero;
        var type=carClass;
        if(home)
        {
            if(film==null)
            {
                hero=displayCar;
                aperture=1.05f+.17f*MathF.Sin(orbitTime*.46f);
            }
            else
            {
                if(warmupFrames>0 || (uint)filmIndex>=(uint)filmCars.Length) return false;
                var cue=OpeningShots[filmIndex];
                if(cue.Cars.Length==0) return false;
                if(cue.Camera==FilmCamera.Contact && opening-cue.At<CockpitDuration ||
                   cue.Camera==FilmCamera.Kerb && opening-cue.At<KerbCabin)
                {
                    // Inside the cockpit focus through the visor, not on it.
                    (metres,band,aperture)=(17,13,.29f);
                    return true;
                }
                if(cue.Camera==FilmCamera.PitService && opening-cue.At>=DeskCut)
                {
                    // The pit car is behind this lens. Hold the engineer and
                    // monitor together as the hand reaches the headset.
                    (metres,band,aperture)=(deskFocus,.61f,FilmAperture(cue));
                    return true;
                }
                int i=cue.Camera==FilmCamera.Livery ? PaintBeat(opening-cue.At) : 0;
                hero=filmCars[filmIndex][i];
                type=cue.Cars[i].Class;
                aperture=FilmAperture(cue);
            }
        }
        else
        {
            if(view!=View.Race || racePaused || backInPit) return false;
            if(inRecovery)
            {
                hero=reel<TruckCut ? doubleCar : model;
                aperture=RecoveryAperture();
            }
            else
            {
                if(angle!=Chase.Director || tvShot==TvShot.None) return false;
                hero=model;
                float maximum=tvShot switch
                {
                    TvShot.LongLens=>1.35f,
                    TvShot.Kerb=>1.23f,
                    TvShot.Terrace=>.88f,
                    TvShot.Pit=>.98f,
                    TvShot.Establishing=>.38f,
                    TvShot.Aerial=>.49f,
                    TvShot.Rear=>.86f,
                    _=>1.1f
                };
                aperture=maximum*(.60f+.40f*tvFocusPhase);
            }
        }
        if(hero==null || !hero.IsVisibleInTree()) return false;

        // Project the whole oriented car onto the optical axis. This tracks the
        // actual exposure on each cut, even with an off-centre or tilted camera.
        var lens=camera.GetCameraTransform();
        var axis=-lens.Basis.Z;
        (float depth,float radius) Span(Transform3D pose,Vector3 centre,Vector3 half)
        {
            var local=pose.Basis.Transposed()*axis;
            return (axis.Dot(pose.Origin-lens.Origin)+local.Dot(centre),local.Abs().Dot(half));
        }
        var size=type switch
        {
            CarClass.Truck=>new Vector3(1.2f,1.45f,3.16f),
            CarClass.MonsterTruck=>new Vector3(1.9f,1.88f,2.85f),
            CarClass.StadiumTruck=>new Vector3(1.125f,1.14f,2.35f),
            CarClass.GT=>new Vector3(.98f,.7f,2.45f),
            CarClass.ClioCup=>new Vector3(.9f,.73f,2.03f),
            CarClass.M2CS=>new Vector3(.94f,.7f,2.23f),
            CarClass.FunCup=>new Vector3(.87f,.705f,1.925f),
            _=>new Vector3(1,.6f,2.63f)
        };
        (metres,band)=Span(hero.GlobalTransform,Vector3.Up*size.Y,size);
        if(home && film!=null && OpeningShots[filmIndex].Camera==FilmCamera.Helmet)
            (metres,band)=Span(hero.GlobalTransform,hero.DriverHead,new(.18f,.18f,.16f));
        if(home && film!=null && OpeningShots[filmIndex].Camera==FilmCamera.Braking)
            (metres,band)=Span(hero.GlobalTransform,new(.94f,.36f,-1.59f),new(.12f,.29f,.30f));
        if(!home && inRecovery && reel>=TruckCut && rig!=null)
        {
            var cab=Span(rig.GlobalTransform,new(0,1.75f,-4.35f),new(1.34f,1.75f,1.2f));
            if(reel<LiftCut)
            {
                // Hold the arriving cab until the camera cuts to the crane.
                // Gradually include more of the bed as the driver stops.
                float bed=1.6f*Mathf.SmoothStep(.2f,.96f,ProgressAt(reel,TruckCut,LiftCut));
                metres=cab.depth+bed;
                band=cab.radius+bed;
            }
            else if(reel>=PitCut)
            {
                // The pit camera frames the loaded truck. Extend the cargo's
                // sharp interval towards the cab without including the whole rig.
                float extra=Math.Clamp(Math.Abs(cab.depth-metres)-band,0,2.6f)*.5f;
                metres+=MathF.CopySign(extra,cab.depth-metres);
                band+=extra;
            }
        }
        // A smaller aperture leaves more of the track in focus. Follow the
        // actual chassis depth without time lag, including on a camera cut.
        band+=.12f+Math.Clamp(1.2f-aperture,0,.7f)*Math.Min(3,metres*.14f);
        return float.IsFinite(metres) && metres>camera.Near && metres<camera.Far && float.IsFinite(band);
    }
}
