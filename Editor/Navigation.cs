using Godot;

namespace TrackLab;
public partial class Studio
{
    bool returnToStart;
    void DrawNavigation()
    {
        float x=Size.X-648,y=Size.Y-Footer+4;
        Button(new(x,y,98,30),"Start screen",GoHome);
        Button(new(x+102,y,83,30),"Exit game",RequestExit);
    }

    void GoHome()
    {
        if(view==View.Race)
        {
            returnToStart=true;
            RequestExit();
            return;
        }
        FinishDrag();
        FlushSession(force:false);
        if(saveFailed) return;
        CompleteHome();
    }

    void CompleteHome()
    {
        if(view==View.Race)
        {
            FlushSession(force:false);
            if(saveFailed) return;
            EndSession();
        }
        confirmExit=returnToStart=deskOpen=mixOpen=false;
        Open(Dialog.None);
        Welcome();
        targets.Clear();
        QueueRedraw();
    }

    void MenuNavigation()
    {
        Vector2 start=new(Size.X-127,9), step=new(0,37), size=new(119,33);
        // At high display scales, keep the panel's own actions reachable.
        Rect2 area=new(start,size+step);
        if(dialog==Dialog.Landscape && LandscapePanel.Intersects(area))
        {
            start=LandscapePanel.Position+new Vector2(486,16);
            step=new(125,0);
        }
        else if(dialog==Dialog.Paving && PavingPanel.Intersects(area))
        {
            start=PavingPanel.Position+new Vector2(181,17);
            step=new(125,0);
        }
        Button(new(start,size),"Start screen",GoHome);
        Button(new(start+step,size),"Exit game",RequestExit,"power");
    }
}
