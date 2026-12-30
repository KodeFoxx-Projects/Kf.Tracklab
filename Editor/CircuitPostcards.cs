using Godot;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace TrackLab;

public partial class Studio
{
    // One viewport, at most one venue pending. No scene nodes or file reads
    // are created by the draw call. Unseen pages drop out of the queue.
    const int CardLimit=16;
    readonly Dictionary<ulong,(ImageTexture texture,ulong stamp)> cardImages=new();
    // Stock textures stay resident independently of the player's LRU.
    // Their names are derived from the exact same scene inputs as edits.
    readonly Dictionary<ulong,Texture2D> stockCards=new();
    bool stockCardsLoaded;
    bool bakeCards;
    static string StockCardPath(ulong key)=>$"res://Assets/CircuitCards/circuit-{key:x16}.png";
    readonly Dictionary<ulong,Circuit> cardRequests=new();
    readonly HashSet<ulong> failedCards=new();
    string cardFolder="";
    SubViewport? cardView;
    CircuitWorld? cardWorld;
    Camera3D? cardCamera;
    PostcardScene? cardShot;
    IEnumerator<byte>? cardBuild;
    Task<PostcardCache.Result>? pendingCard;
    Task<string?>? cardWriter;
    ulong activeCard,cardClock,requestFrame;
    int cardFrame;
    int PostcardRenders { get; set; }
    ulong libraryOpened,libraryDrawn,libraryUi,cardRequested;
    int libraryOpens,libraryHits,libraryMisses;
    ulong slowestFetch,slowestReadback,slowestBuild,slowestPreviewFrame,previewSubmitted;
    ulong slowestSetup,slowestPhase,terrainWait,meshWait,stageSubmitted;
    byte longestPhase;
    bool StageFirstPostcard=>PostcardRenders==0 && !bakeCards && OperatingSystem.IsWindows() &&
        RenderingServer.GetCurrentRenderingMethod()=="gl_compatibility";
    void BeginLibraryTiming(ulong opened,ulong scan)
    {
        libraryOpened=opened;
        libraryDrawn=libraryUi=slowestFetch=slowestReadback=slowestBuild=slowestPreviewFrame=0;
        slowestSetup=slowestPhase=terrainWait=meshWait=stageSubmitted=longestPhase=0;
        libraryHits=libraryMisses=0;
        playtest?.Write("library",FormattableString.Invariant(
            $"open={++libraryOpens} setupMs={(scan-opened)*.001:F2} scanMs={(Time.GetTicksUsec()-scan)*.001:F2} saved={saved.Length} cached={cardImages.Count}"));
    }

    void LibraryFrame()
    {
        if(libraryOpened==0) return;
        if(dialog!=Dialog.Library) { libraryOpened=0; return; }
        ulong now=Time.GetTicksUsec();
        if(libraryDrawn!=0 && libraryDrawn!=ulong.MaxValue)
        {
            playtest?.Write("library",FormattableString.Invariant(
                $"open={libraryOpens} firstDrawMs={(libraryDrawn-libraryOpened)*.001:F2} uiMs={libraryUi*.001:F2} nextProcessMs={(now-libraryDrawn)*.001:F2}"));
            libraryDrawn=ulong.MaxValue;
        }
        if(libraryDrawn!=ulong.MaxValue || !PostcardsReady) return;
        playtest?.Write("library",FormattableString.Invariant(
            $"open={libraryOpens} readyMs={(now-libraryOpened)*.001:F2} diskHits={libraryHits} generated={libraryMisses} maxFetchMs={slowestFetch*.001:F2} maxReadbackMs={slowestReadback*.001:F2} maxBuildMs={slowestBuild*.001:F2} maxPreviewFrameMs={slowestPreviewFrame*.001:F2} maxSetupMs={slowestSetup*.001:F2} phase={longestPhase} maxPhaseMs={slowestPhase*.001:F2} terrainWaitMs={terrainWait*.001:F2} meshWaitMs={meshWait*.001:F2}"));
        libraryOpened=0;
    }
    bool drawingCard;
    bool PostcardsReady=>!drawingCard && cardBuild==null && pendingCard==null && cardRequests.Count==0 && cardWriter==null;

    void InitPostcards(string path)
    {
        if(DisplayServer.GetName()=="headless") return;
        cardFolder=Path.Combine(path,"cache","circuit-postcards");
        bakeCards=isolated && OS.GetCmdlineUserArgs().Contains("--cards-probe") &&
            OS.GetCmdlineUserArgs().Contains("--bake-postcards");
        stockCardsLoaded=false;
    }

    // Load bundled 36 stock circuit card PNGs lazily on first library open instead
    // of blocking cold startup and allocating 18 MiB VRAM before the player opens Library.
    void EnsureStockCards()
    {
        if(stockCardsLoaded || bakeCards || DisplayServer.GetName()=="headless") return;
        stockCardsLoaded=true;
        ulong start=Time.GetTicksUsec();
        foreach(var course in StockCircuits)
        {
            if(course.PrivatePreview) continue;
            ulong key=PostcardCache.Key(course);
            string resource=StockCardPath(key);
            if(!ResourceLoader.Exists(resource)) continue;
            var texture=ResourceLoader.Load<Texture2D>(resource);
            if(texture?.GetWidth()==PostcardCache.Width && texture.GetHeight()==PostcardCache.Height)
                stockCards[key]=texture;
        }
        playtest?.Write("postcards",FormattableString.Invariant(
            $"builtIn={stockCards.Count} loadMs={(Time.GetTicksUsec()-start)*.001:F2}"));
    }

    Texture2D? Postcard(Circuit course)
    {
        EnsureStockCards();
        ulong frame=Engine.GetProcessFrames();
        if(requestFrame!=frame)
        {
            requestFrame=frame;
            cardRequests.Clear();
        }
        if(cardFolder.Length==0 || course.PrivatePreview || course.Points.Count<2) return null;
        ulong key=PostcardCache.Key(course);
        if(stockCards.TryGetValue(key,out var ready)) return ready;
        if(cardImages.TryGetValue(key,out var hit))
        {
            cardImages[key]=(hit.texture,++cardClock);
            return hit.texture;
        }
        if(!failedCards.Contains(key)) cardRequests[key]=course;
        return null;
    }

    void TickPostcards()
    {
        LibraryFrame();
        if(cardFolder.Length==0) return;
        if(closing || view==View.Race || dialog is not (Dialog.Library or Dialog.Layouts) || benchmarking)
        {
            if(cardRequests.Count>0) cardRequests.Clear();
            if(pendingCard is {IsCompleted:true}) pendingCard=null;
            if(cardView!=null) ReleasePostcardWorld();
            return;
        }
        if(cardWriter!=null)
        {
            if(!cardWriter.IsCompleted) return;
            if(cardWriter.Result is string problem) playtest?.Write("warning","Preview cache · "+problem);
            cardWriter=null;
        }
        if((drawingCard || cardBuild!=null) && !cardRequests.ContainsKey(activeCard))
        {
            ReleasePostcardWorld();
            return;
        }
        if(cardBuild!=null)
        {
            ulong start=Time.GetTicksUsec();
            // These are elapsed frame intervals, including scheduling. The
            // private terrain and mesh draws never read back a texture.
            if(stageSubmitted!=0)
            {
                if(cardBuild.Current==2) terrainWait=Math.Max(terrainWait,start-stageSubmitted);
                if(cardBuild.Current==7) meshWait=Math.Max(meshWait,start-stageSubmitted);
                stageSubmitted=0;
            }
            try { BuildPostcard(); slowestBuild=Math.Max(slowestBuild,Time.GetTicksUsec()-start); }
            catch(Exception e) { ReleasePostcardWorld(); FailedPostcard(e.GetType().Name); }
            return;
        }
        if(drawingCard)
        {
            if(Engine.GetFramesDrawn()==cardFrame) return;
            cardView!.RenderTargetUpdateMode=SubViewport.UpdateMode.Disabled;
            // Includes frame scheduling and other rendering before readback.
            slowestPreviewFrame=Math.Max(slowestPreviewFrame,Time.GetTicksUsec()-previewSubmitted);
            ulong readback=Time.GetTicksUsec();
            using var image=cardView!.GetTexture().GetImage();
            slowestReadback=Math.Max(slowestReadback,Time.GetTicksUsec()-readback);
            drawingCard=false;
            if(image==null || image.IsEmpty()) { FailedPostcard("Viewport unavailable"); return; }
            PostcardRenders++;
            image.Convert(Image.Format.Rgba8);
            PublishPostcard(image);
            cardWriter=PostcardCache.Store(cardFolder,activeCard,image.GetData());
            return;
        }
        if(pendingCard!=null)
        {
            if(!pendingCard.IsCompleted) return;
            var result=pendingCard.Result;
            slowestFetch=Math.Max(slowestFetch,Time.GetTicksUsec()-cardRequested);
            pendingCard=null;
            if(!cardRequests.ContainsKey(activeCard)) return;
            if(result.Pixels is {} pixels)
            {
                libraryHits++;
                using var image=Image.CreateFromData(PostcardCache.Width,PostcardCache.Height,false,Image.Format.Rgba8,pixels);
                PublishPostcard(image);
            }
            else if(result.Scene is {} scene)
            {
                libraryMisses++;
                ulong start=Time.GetTicksUsec();
                try { DrawPostcard(scene); slowestSetup=Math.Max(slowestSetup,Time.GetTicksUsec()-start); }
                catch(Exception e) { ReleasePostcardWorld(); FailedPostcard(e.GetType().Name); }
            }
            else FailedPostcard(result.Error??"No geometry");
            return;
        }
        foreach(var request in cardRequests)
        {
            activeCard=request.Key;
            cardRequested=Time.GetTicksUsec();
            pendingCard=PostcardCache.Fetch(cardFolder,request.Key,request.Value.Copy());
            return;
        }
        if(cardView!=null) ReleasePostcardWorld();
    }

    void DrawPostcard(PostcardScene scene)
    {
        if(cardView==null)
        {
            cardView=new SubViewport {
                OwnWorld3D=true, Size=new(PostcardCache.Width,PostcardCache.Height),
                Msaa3D=Viewport.Msaa.Msaa2X, HandleInputLocally=false,
                RenderTargetUpdateMode=SubViewport.UpdateMode.Disabled
            };
            AddChild(cardView);
            cardCamera=new Camera3D { Current=true };
            cardView.AddChild(cardCamera);
            cardWorld=new CircuitWorld { ProcessMode=ProcessModeEnum.Disabled };
            cardView.AddChild(cardWorld);
            var sun=new DirectionalLight3D();
            cardWorld.AddChild(sun);
            cardWorld.SetTrackSun(sun);
            cardWorld.SetLightingQuality(2);
            cardWorld.Shadows(false);
        }
        cardShot=scene;
        cardBuild=cardWorld!.RebuildPhases(scene.Course,scene.Layout,true,true).GetEnumerator();
    }

    // Work on at most one venue at a time. Yield between substantial steps
    // and before the GPU readback, never while a race is in progress.
    void BuildPostcard()
    {
        ulong until=Time.GetTicksUsec()+2400;
        do
        {
            ulong start=Time.GetTicksUsec();
            bool more=cardBuild!.MoveNext();
            ulong cost=Time.GetTicksUsec()-start;
            if(cost>slowestPhase)
            {
                slowestPhase=cost;
                longestPhase=more?cardBuild.Current:(byte)9;
            }
            if(!more)
            {
                cardBuild.Dispose();
                cardBuild=null;
                cardShot=null;
                cardFrame=Engine.GetFramesDrawn();
                previewSubmitted=Time.GetTicksUsec();
                drawingCard=true;
                cardView!.RenderTargetUpdateMode=SubViewport.UpdateMode.Once;
                return;
            }
            // Distribute first-use OpenGL work over the terrain, uploaded
            // track mesh and final tree pass. Only the complete scene above
            // enables readback, publication and caching.
            if(cardBuild.Current is 2 or 7 && StageFirstPostcard)
            {
                stageSubmitted=Time.GetTicksUsec();
                cardView!.RenderTargetUpdateMode=SubViewport.UpdateMode.Once;
                return;
            }
            if(cardBuild.Current==5) cardShot!.Frame(cardWorld!,cardCamera!);
        }
        while(Time.GetTicksUsec()<until);
    }

    void PublishPostcard(Image image)
    {
        // A bake holds every stock texture until all layouts can be saved together.
        if(!bakeCards && cardImages.Count>=CardLimit)
        {
            ulong oldest=ulong.MaxValue,evict=0;
            foreach(var pair in cardImages)
                if(pair.Value.stamp<oldest) { oldest=pair.Value.stamp; evict=pair.Key; }
            cardImages[evict].texture.Dispose();
            cardImages.Remove(evict);
        }
        cardImages[activeCard]=(ImageTexture.CreateFromImage(image),++cardClock);
        cardRequests.Remove(activeCard);
        QueueRedraw();
    }

    void FailedPostcard(string problem)
    {
        playtest?.Write("warning","Circuit preview · "+problem);
        failedCards.Add(activeCard);
        cardRequests.Remove(activeCard);
        QueueRedraw();
    }

    void ReleasePostcardWorld()
    {
        stageSubmitted=0;
        cardBuild?.Dispose();
        cardBuild=null;
        cardShot=null;
        drawingCard=false;
        if(cardView==null) return;
        cardView.RenderTargetUpdateMode=SubViewport.UpdateMode.Disabled;
        cardView.QueueFree();
        cardView=null;
        cardWorld=null;
        cardCamera=null;
    }

    void DisposePostcards()
    {
        ReleasePostcardWorld();
        foreach(var card in cardImages.Values) card.texture.Dispose();
        cardImages.Clear();
        stockCards.Clear();
        cardRequests.Clear();
        cardFolder="";
    }
}
