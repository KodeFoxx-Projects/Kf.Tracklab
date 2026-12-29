using System;
using Godot;

namespace TrackLab;
public partial class Studio
{
    // Accent is used for controls and branding. Braking and timing colours stay fixed.
    readonly record struct Palette(string Name,string Base,string Surface,string Well,string Hover,
        string Divider,string Text,string Muted,string Primary,string OnPrimary,string Active,string Highlight);
    static readonly Palette[] Palettes =
    {
        new("Grand Prix","14141e","1d1d29","101018","2d2d3f","383847","fafafd","abaabc","ed1826","ffffff","49242e","ff5961"),
        new("Papaya","10151c","19212a","0b1017","253442","354350","f5f7fb","a2afbb","ff8900","151923","412f1c","ff9e38"),
        new("Midnight","081437","101f4a","060f2d","192e62","294078","f7f9ff","a7b3d9","ffd134","111c42","44274a","ff5875"),
        new("Heritage","fffefa","f0f0ec","e2e3e3","e2e3e6","c9ccd0","191b20","535b68","ed2534","ffffff","ffd4d6","bd1220")
    };
    Color Ink, Panel, Dark, Hover, Divider, Text, Dim, Accent, OnAccent, Active, High, Warning;
    int paletteIndex;
    bool femaleDriver, femaleEngineer=true, gpEngineer, teamVoice=true;
    bool mechanicalTrouble;
    string configPath = "";
    void Preferences(string directory)
    {
        configPath = System.IO.Path.Combine(directory,"preferences.cfg");
        using var cfg = new ConfigFile();
        // The restart probe uses a fresh profile for each process. Its launcher
        // puts only the preceding probe's preferences in a private temp root.
        var args=OS.GetCmdlineUserArgs();
        if(isolated && Array.IndexOf(args,"--fps-probe")>=0 && Array.IndexOf(args,"--fps-resume")>=0)
        {
            string saved=System.IO.Path.Combine(System.IO.Path.GetTempPath(),"TrackLab-fps-fixture.cfg");
            if(cfg.Load(saved)!=Error.Ok || !cfg.HasSectionKey("graphics","fps_counter"))
                throw new InvalidOperationException("Missing FPS restart fixture");
        }
        else cfg.Load(configPath);
        ApplyPalette(Math.Clamp(cfg.GetValue("app","palette",0).AsInt32(),0,Palettes.Length-1));
        tapeStrength=Math.Clamp(cfg.GetValue("graphics","tape",1).AsInt32(),0,2);
        captionMode=Math.Clamp(cfg.GetValue("captions","visibility",2).AsInt32(),0,2);
        captionSize=Math.Clamp(cfg.GetValue("captions","size",0).AsInt32(),0,2);
        captionContrast=cfg.GetValue("captions","contrast",false).AsBool();
        hotlapHud=(TyreHud)Math.Clamp(cfg.GetValue("hotlap","tyre_hud",1).AsInt32(),0,2);
        practiceHud=(TyreHud)Math.Clamp(cfg.GetValue("practice","tyre_hud",1).AsInt32(),0,2);
        mechanicalTrouble=cfg.GetValue("hotlap","mechanical_trouble",false).AsBool();
        quality=cfg.GetValue("graphics","quality",1).AsInt32();
        showFps=cfg.GetValue("graphics","fps_counter",true).AsBool();
        syncPreference=cfg.GetValue("graphics","vsync",true).AsBool();
        // A one-launch override must not change the stored preference.
        if(!syncPreference && DisplayServer.GetName()!="headless")
            DisplayServer.WindowSetVsyncMode(DisplayServer.VSyncMode.Disabled);
        if(quality<0 || quality>=QualityNames.Length) quality=1;
        renderLimit=cfg.GetValue("graphics","render_limit",0).AsInt32();
        if(Array.IndexOf(RenderLimits,renderLimit)<0) renderLimit=0;
        economyScenery=cfg.GetValue("graphics","economy_scenery",false).AsBool();
        crowdLevel=Math.Clamp(cfg.GetValue("graphics","crowd_level",2).AsInt32(),0,3);
        windHeading=cfg.GetValue("graphics","wind_heading",DefaultHeading).AsInt32();
        if(windHeading<0 || windHeading>=WindHeadings.Length) windHeading=DefaultHeading;
        windLevel=cfg.GetValue("graphics","wind_strength",1).AsInt32();
        if(windLevel<0 || windLevel>=WindLevels.Length) windLevel=1;
        edgeMode=cfg.GetValue("graphics","msaa",0).AsInt32();
        if(edgeMode<0 || edgeMode>=EdgeNames.Length) edgeMode=0;
        useFocus=cfg.GetValue("graphics","focus",true).AsBool();
        useFlares=cfg.GetValue("graphics","flares",true).AsBool();
        useLensDrops=cfg.GetValue("graphics","lens_drops",true).AsBool();
        reduceOnboardMotion=cfg.GetValue("graphics","steady_onboard",false).AsBool();
        useShadows=cfg.GetValue("graphics","shadows",true).AsBool();
        fullScreenPreference=cfg.GetValue("app","fullscreen",false).AsBool();
        recordTelemetry=cfg.GetValue("history","record",true).AsBool();
        ghostEnabled=cfg.GetValue("history","ghost",false).AsBool();
        ReadMix(cfg);
        femaleEngineer=cfg.GetValue("app","female_engineer",true).AsBool();
        gpEngineer=cfg.GetValue("app","gp_engineer",false).AsBool();
        teamVoice=cfg.GetValue("app","team_voice",true).AsBool();
        muted=cfg.GetValue("app","muted",false).AsBool();
        alternateDriverVoice=cfg.GetValue("app","alternate_driver",false).AsBool();
        alternateEngineerVoice=cfg.GetValue("app","alternate_engineer",false).AsBool();
        femaleDriver=cfg.GetValue("app","female_driver",false).AsBool();
        broadcast=Math.Clamp(cfg.GetValue("app","broadcast",2).AsInt32(),0,BroadcastNames.Length-1);
        int savedClass=cfg.GetValue("app","class",(int)CarClass.ClioCup).AsInt32();
        carClass=(uint)savedClass<Garage.Cars?(CarClass)savedClass:CarClass.ClioCup;
        garage.SelectVoices(DriverSpeaker,EngineerSpeaker);
    }
    void SavePreferences()
    {
        // Both CLI and interactive benchmarks apply temporary graphics settings.
        if(tvTest) return;
        var config=new ConfigFile();
        config.SetValue("app","palette",paletteIndex);
        config.SetValue("app","muted",muted);
        config.SetValue("app","female_driver",femaleDriver);
        config.SetValue("app","alternate_driver",alternateDriverVoice);
        config.SetValue("app","alternate_engineer",alternateEngineerVoice);
        config.SetValue("app","gp_engineer",gpEngineer);
        config.SetValue("app","broadcast",broadcast);
        config.SetValue("app","class",(int)carClass);
        config.SetValue("app","fullscreen",fullScreenPreference);
        config.SetValue("graphics","quality",quality);
        config.SetValue("graphics","fps_counter",showFps);
        config.SetValue("graphics","vsync",syncPreference);
        config.SetValue("graphics","render_limit",renderLimit);
        config.SetValue("graphics","economy_scenery",economyScenery);
        config.SetValue("graphics","crowd_level",crowdLevel);
        config.SetValue("graphics","wind_heading",windHeading);
        config.SetValue("graphics","wind_strength",windLevel);
        config.SetValue("graphics","msaa",edgeMode);
        config.SetValue("graphics","tape",tapeStrength);
        config.SetValue("captions","visibility",captionMode);
        config.SetValue("captions","size",captionSize);
        config.SetValue("captions","contrast",captionContrast);
        config.SetValue("hotlap","mechanical_trouble",mechanicalTrouble);
        config.SetValue("hotlap","tyre_hud",(int)hotlapHud);
        config.SetValue("practice","tyre_hud",(int)practiceHud);
        config.SetValue("graphics","focus",useFocus);
        config.SetValue("graphics","flares",useFlares);
        config.SetValue("graphics","lens_drops",useLensDrops);
        config.SetValue("graphics","steady_onboard",reduceOnboardMotion);
        config.SetValue("graphics","shadows",useShadows);
        config.SetValue("history","record",recordTelemetry);
        config.SetValue("history","ghost",ghostEnabled);
        WriteMix(config);
        config.SetValue("app","female_engineer",femaleEngineer);
        config.SetValue("app","team_voice",teamVoice);
        if (config.Save(configPath)!=Error.Ok) Notify("Could not save preferences");
    }
    void ApplyPalette(int index)
    {
        paletteIndex=index;
        var p=Palettes[index];
        Ink=new(p.Base); Panel=new(p.Surface); Dark=new(p.Well); Hover=new(p.Hover);
        Divider=new(p.Divider); Text=new(p.Text); Dim=new(p.Muted); Accent=new(p.Primary);
        High=new(p.Highlight); OnAccent=new(p.OnPrimary); Active=new(p.Active);
        Warning=new(index==3?"b1490b":"ffb36b");
        QueueRedraw();
    }
    void ThemePicker()
    {
        var size=new Vector2(526,390);
        Rect2 body=new((Size-size)/2,size);
        Register(body);
        FloatBox(body,14); Box(body,Panel,14);
        float x=body.Position.X+26,y=body.Position.Y,r=body.End.X-26;
        Label("App theme",x,y+40,23,Text,bold);
        IconButton(new(r-29,y+21,36,36),"close",()=>Open(Dialog.None),"Close");
        for (int i=0;i<Palettes.Length;i++)
        {
            int theme=i;
            var p=Palettes[i];
            var slot=new Rect2(x,y+76+i*72,r-x,62);
            if (i==paletteIndex || Hot(slot)) Box(slot.Grow(2),i==paletteIndex?Accent:Dim,11);
            Box(slot,new Color(p.Base),9);
            Box(new Rect2(slot.Position.X+1,slot.Position.Y+12,4,38),new Color(p.Primary),2);
            float cy=slot.GetCenter().Y;
            Icon("mark",new(x+32,cy),new Color(p.Primary),26);
            Label(p.Name,x+59,cy,17,new Color(p.Text),bold);
            var swatches=new[]{p.Hover,p.Highlight,p.Primary,p.Text};
            for(int j=0;j<4;j++) Dot(new(r-152+j*27,cy),10,new Color(swatches[j]));
            if (i==paletteIndex) Icon("check",new(r-26,cy),new Color(p.Primary),22);
            Register(slot,()=>{ApplyPalette(theme); SavePreferences(); Open(Dialog.None);},
                pad:i==paletteIndex?PadFocus.Initial:PadFocus.Item);
        }
    }
}
