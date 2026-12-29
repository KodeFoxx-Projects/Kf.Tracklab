using Godot;
using System;

namespace TrackLab;

public partial class Studio
{
    const string StudioCredit="Designed by Yves Schelpe and Codex · KodeFoxx";
    const float StudioDuration=2.4f;
    const float StudioTail=.55f;
    Texture2D studioLogo=null!;
    Texture2D titleLogo=null!;
    readonly AudioStreamPlayer studioChime=new();

    // Key out the JPEG's charcoal backing only for the moving title shot.
    // Generate the small texture once, before the first camera cut.
    Texture2D TitleMark()
    {
        using var mark=studioLogo.GetImage();
        mark.Convert(Image.Format.Rgba8);
        var rgba=mark.GetData();
        for(int i=0;i<rgba.Length;i+=4)
            rgba[i+3]=(byte)(255*Mathf.SmoothStep(36,126,rgba[i]));
        mark.SetData(mark.GetWidth(),mark.GetHeight(),false,Image.Format.Rgba8,rgba);
        mark.FixAlphaEdges();
        mark.Resize(124,124,Image.Interpolation.Lanczos);
        return ImageTexture.CreateFromImage(mark);
    }
    float studioAge=StudioDuration;
    ulong studioStart;

    void StartStudioIntro()
    {
        studioAge=0;
        // The studio splash is opaque. Once warmed, leave the full-screen
        // capture pass idle until the very first frame of the film.
        grade.Hide();
        studioStart=Time.GetTicksUsec();
        if (!muted)
        {
            studioChime.VolumeLinear=.5623f*MusicGain;
            studioChime.Play();
        }
        // Focus may have gone away before the covered loading draws finished.
        if(!focused) PauseOpening(true);
        playtest?.Write("event","KodeFoxx splash");
    }

    // Keep the film clock and cue sheet relative to the first note of the main score.
    void TickStudio(float delta)
    {
        studioAge=fixedFilmClock ? studioAge+delta : (Time.GetTicksUsec()-studioStart)/1000000f;
        if(studioAge<StudioDuration-.00001f) return;
        studioAge=StudioDuration;
        // The pad rings through the first chord of the film. Skip and exit
        // still stop both players immediately.
        grade.Show();
        ResetFrameWindow();
        previousFrame=windowStart=Time.GetTicksMsec();
        filmStart=Time.GetTicksUsec();
        if(!muted) music.Play();
        playtest?.Write("event","Intro started");
    }

    void DrawStudioSplash()
    {
        var screen=new Rect2(Vector2.Zero,Size);
        // Prime the large glyphs and logo underneath one opaque frame. These
        // font sizes are otherwise first used on a timed music cue.
        if(warmupFrames==2)
        {
            foreach(var cue in OpeningShots)
            {
                bool title=cue.Camera==FilmCamera.TitleBoom;
                Label(cue.Heading,24,90,title?132:15,Colors.White,title?display:bold);
                Label(cue.Caption,24,190,title?22:68,Colors.White,title?medium:display);
            }
            DrawTextureRect(titleLogo,new Rect2(24,240,124,124),false);
        }
        DrawStudioIdent(studioAge);
        Register(screen,()=>Skip(IntroSkip.Pointer));
    }

    // The first pose is also the cover during scene creation and shader
    // compilation. Only start the motion and credit on the first audio cue.
    void DrawStudioIdent(float age)
    {
        float enter=Mathf.SmoothStep(0,.52f,age);
        float opacity=1-Mathf.SmoothStep(1.95f,StudioDuration,age);
        var charcoal=new Color("191919");
        Box(new Rect2(Vector2.Zero,Size),FilmBlack.Lerp(charcoal,opacity));
        float side=Math.Min(400,Size.Y*.43f)*(.93f+.054f*enter+.016f*age/StudioDuration);
        var region=new Rect2((Size-Vector2.One*side)*.5f+new Vector2(0,-side*.065f+14*(1-enter)),Vector2.One*side);
        DrawTextureRect(studioLogo,region,false,new Color(Colors.White,opacity));
        if(bootStep>0 || home && warmupFrames>0)
        {
            string step=bootStep>0?"Preparing graphics":warmupFrames>6?"Preparing the circuit":"Getting the pits ready";
            Label(step,Size.X*.5f,region.End.Y+30,18,Colors.White,bold,.5f);
            if(focused && !closing && !confirmExit && !mixOpen && !deskOpen && dialog==Dialog.None)
            {
                string hint=skipAfterLoad?"Intro skipped  ·  Menu opens when ready":
                    selectedPad>=0?"Skip intro  ·  Esc, click or controller A":"Skip intro  ·  Esc or click";
                Label(hint,Size.X*.5f,region.End.Y+58,16,new Color("d6cbc3"),medium,.5f);
            }
            return;
        }
        Label(StudioCredit,Size.X*.5f,region.End.Y+36,16,new Color(new Color("e4dbd3"),enter*opacity),medium,.5f);
    }
}
