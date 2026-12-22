using Godot;

namespace TrackLab;

public partial class Studio
{
    void AboutPanel()
    {
        var size=new Vector2(748,536);
        var card=new Rect2((Size-size)/2,size);
        Register(card);
        float x=card.Position.X,y=card.Position.Y,r=card.End.X;
        // Keep the studio artwork on its original charcoal field in every palette.
        Color paper=new("202026"),rule=new("3b3b44"),mutedText=new("bfc0ca"),orange=new("ffa362");
        Box(card.Grow(1),rule,17);
        Box(card,paper,16);
        Box(new(x,y,size.X,177),new Color("191919"),16);
        Box(new(x,y+155,size.X,22),new Color("191919"));
        DrawTextureRect(studioLogo,new(x+26,y+11,150,150),false);
        Line(x+205,y+33,x+205,y+144,rule);
        Icon("mark",new(x+259,y+59),SignalRed,53);
        Label("TRACKLAB",x+295,y+58,55,White,display);
        Label(BuildInfo.Version+"    /    Build "+BuildInfo.Id,x+237,y+105,14,mutedText);
        Label(StudioCredit,x+237,y+138,16,White,bold);

        var close=new Rect2(r-56,y+16,40,40);
        if(Hot(close)) Box(close,rule,7);
        Icon("close",close.GetCenter(),White,21);
        Register(close,CancelDialog,"Close  ·  Esc",PadFocus.Item);

        Label("Draw a circuit or copy an example. Corners and kerbs update as you move each point.",
            x+32,y+207,15,White);
        Label("Test it offline in a Formula car, GT or truck. Drive yourself or let the AI learn your track.",
            x+32,y+233,15,White);

        float left=x+32,right=x+400;
        Icon("draw",new(left+10,y+277),orange,20);
        Label("CIRCUIT DESIGN",left+29,y+277,13,orange,bold);
        Icon("flag",new(right+10,y+277),orange,21);
        Label("HOTLAPS",right+29,y+277,13,orange,bold);
        Line(x+374,y+269,x+374,y+437,rule);
        void Shortcut(float column,int row,string keys,string action)
        {
            float cy=y+314+row*36;
            var cap=new Rect2(column,cy-13,78,26);
            Box(cap,new Color("34343e"),5);
            Center(keys,cap,13,White,bold);
            Label(action,column+92,cy,14,White);
        }
        Shortcut(left,0,"D","Draw points with a click");
        Shortcut(left,1,"Enter","Close the circuit");
        Shortcut(left,2,"E","Open the elevation profile");
        Shortcut(left,3,"Tab","Switch between plan and 3D");
        Shortcut(right,0,"F5","Set up a hotlap");
        Shortcut(right,1,"Arrows","Take over and drive");
        Shortcut(right,2,"Tab","Switch between AI and manual");
        Shortcut(right,3,"P","Request a pit stop");

        Line(x+32,y+456,r-32,y+456,rule);
        Label("Real-world circuits are approximations. Vehicle behaviour and lap times",
            x+32,y+481,14,mutedText);
        Label("in TrackLab cannot predict real-world performance.",x+32,y+504,14,mutedText);
        var done=new Rect2(r-150,y+474,118,42);
        Box(done,Hot(done)?new Color("ffbe8e"):orange,8);
        Center("Done",done,15,new Color("18181d"),bold);
        Register(done,CancelDialog,"Done",PadFocus.Initial);
    }
}
