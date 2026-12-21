using Godot;
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;

namespace TrackLab;

public partial class Studio
{
    // One viewport, at most one venue pending. No scene nodes or file reads
    // are created by the draw call. Unseen pages drop out of the queue.
    const int CardLimit=16;
    readonly Dictionary<ulong,(ImageTexture texture,ulong stamp)> cardImages=new();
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
    bool drawingCard;
    bool PostcardsReady=>!drawingCard && cardBuild==null && pendingCard==null && cardRequests.Count==0 && cardWriter==null;

    void InitPostcards(string path)
    {
        if(DisplayServer.GetName()!="headless")
            cardFolder=Path.Combine(path,"cache","circuit-postcards");
    }

    Texture2D? Postcard(Circuit course)
    {
        ulong frame=Engine.GetProcessFrames();
        if(requestFrame!=frame)
        {
            requestFrame=frame;
            cardRequests.Clear();
        }
        if(cardFolder.Length==0 || course.PrivatePreview || course.Points.Count<2) return null;
        ulong key=PostcardCache.Key(course);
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
            try { BuildPostcard(); }
            catch(Exception e) { ReleasePostcardWorld(); FailedPostcard(e.GetType().Name); }
            return;
        }
        if(drawingCard)
        {
            if(Engine.GetFramesDrawn()==cardFrame) return;
            cardView!.RenderTargetUpdateMode=SubViewport.UpdateMode.Disabled;
            using var image=cardView!.GetTexture().GetImage();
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
            pendingCard=null;
            if(!cardRequests.ContainsKey(activeCard)) return;
            if(result.Pixels is {} pixels)
            {
                using var image=Image.CreateFromData(PostcardCache.Width,PostcardCache.Height,false,Image.Format.Rgba8,pixels);
                PublishPostcard(image);
            }
            else if(result.Scene is {} scene)
            {
                try { DrawPostcard(scene); }
                catch(Exception e) { ReleasePostcardWorld(); FailedPostcard(e.GetType().Name); }
            }
            else FailedPostcard(result.Error??"No geometry");
            return;
        }
        foreach(var request in cardRequests)
        {
            activeCard=request.Key;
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
            if(!cardBuild!.MoveNext())
            {
                cardBuild.Dispose();
                cardBuild=null;
                cardShot=null;
                cardFrame=Engine.GetFramesDrawn();
                drawingCard=true;
                cardView!.RenderTargetUpdateMode=SubViewport.UpdateMode.Once;
                return;
            }
            if(cardBuild.Current==5) cardShot!.Frame(cardWorld!,cardCamera!);
        }
        while(Time.GetTicksUsec()<until);
    }

    void PublishPostcard(Image image)
    {
        if(cardImages.Count>=CardLimit)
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
        cardRequests.Clear();
        cardFolder="";
    }
}
