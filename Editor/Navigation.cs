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
        if(saveDelay>=0 || saveFailed) FlushSession();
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
        // Keep clear of the dialog, even when the designer is letterboxed.
        float x=Size.X-127;
        Button(new(x,9,119,33),"Start screen",GoHome);
        Button(new(x,46,119,33),"Exit game",RequestExit,"power");
    }
}
