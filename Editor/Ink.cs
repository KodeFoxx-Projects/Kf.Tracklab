using Godot;
using System;
using System.Collections.Generic;
using System.Globalization;

namespace TrackLab;

/// <summary>Vector drawing primitives shared by the resizable editor, map and dialogs.</summary>
public partial class Studio
{
    Font medium = null!, bold = null!, display = null!;
    readonly Dictionary<(Color,int),StyleBoxFlat> styles = new();
    readonly Dictionary<string,Layout> miniatures = new();
    void InitUi()
    {
        Font inter = GD.Load<Font>("res://Assets/Inter.ttf");
        Font Weight(int weight) => new FontVariation
        {
            BaseFont = inter,
            VariationOpentype = new Godot.Collections.Dictionary { [0x77676874] = weight }
        };
        medium = Weight(500);
        bold = Weight(670);
        display = GD.Load<Font>("res://Assets/BarlowCondensed-SemiBoldItalic.ttf");
        foreach (var c in examples) miniatures[c.Name] = Geometry.Build(c);
        AddChild(nameBox);
        nameBox.AddThemeFontOverride("font", medium);
        nameBox.AddThemeFontSizeOverride("font_size", 17);
        StyleNameBox();
        nameBox.TextSubmitted += _ => Save();
        nameBox.TextChanged += _ => { confirmName = ""; QueueRedraw(); };
    }
    void StyleNameBox()
    {
        nameBox.AddThemeColorOverride("font_color",Text);
        nameBox.AddThemeColorOverride("selection_color",new Color("495663"));
        nameBox.AddThemeColorOverride("caret_color",Accent);
        var style = new StyleBoxFlat { BgColor = Dark, BorderColor = Divider, ContentMarginLeft = 13, ContentMarginRight = 13 };
        style.SetCornerRadiusAll(7);
        style.SetBorderWidthAll(1);
        nameBox.AddThemeStyleboxOverride("normal", style);
        var focus = (StyleBoxFlat)style.Duplicate();
        focus.BorderColor = Accent;
        nameBox.AddThemeStyleboxOverride("focus",focus);
    }
    void Box(Rect2 area, Color color, int radius = 0)
    {
        if (radius == 0) { DrawRect(area,color); return; }
        if (!styles.TryGetValue((color,radius),out var style))
        {
            style = new StyleBoxFlat { BgColor = color, CornerDetail = 8 };
            style.SetCornerRadiusAll(radius);
            styles.Add((color,radius),style);
        }
        DrawStyleBox(style,area);
    }
    void FloatBox(Rect2 area, int r=10)
    {
        Box(new Rect2(area.Position+new Vector2(0,4),area.Size).Grow(3),new Color("0712141c"),r+3);
        Box(new Rect2(area.Position+new Vector2(0,2),area.Size).Grow(1),new Color("0712143a"),r+1);
        Box(area,Ink,r);
    }
    void Line(float x1,float y1,float x2,float y2,Color color,float width=1) =>
        DrawLine(new(x1,y1),new(x2,y2),color,width,true);
    void Dot(Vector2 p,float radius,Color color) => DrawCircle(p,radius,color,true,-1,true);
    float Measure(string s,int px=14,Font? font=null) => (font ?? medium).GetStringSize(s,fontSize:px).X;
    // Keep only visible prefixes. The underlying log and marker text stay intact.
    // Font variations, size and available width all affect the fitted result.
    readonly record struct LabelKey(string Text, Font Face, int Px, float Width);
    readonly Dictionary<LabelKey,string> fittedLabels=new();
    readonly Queue<LabelKey> fittedOrder=new();
    const int FitCapacity=512;
    string FitLabel(string s, Font face, int px, float width)
    {
        var key=new LabelKey(s,face,px,width);
        if(fittedLabels.TryGetValue(key,out string? result)) return result;
        result=s;
        if(Measure(s,px,face)>width)
        {
            // Search grapheme boundaries, so an ellipsis cannot split an accent,
            // a surrogate pair or a sequence such as a country flag.
            int[] starts=StringInfo.ParseCombiningCharacters(s);
            int lo=0, hi=starts.Length;
            result=Measure("…",px,face)<=width?"…":"";
            while(lo+1<hi)
            {
                int mid=(lo+hi)/2;
                string candidate=s[..starts[mid]]+"…";
                if(Measure(candidate,px,face)<=width) { result=candidate; lo=mid; }
                else hi=mid;
            }
        }
        if(fittedOrder.Count==FitCapacity) fittedLabels.Remove(fittedOrder.Dequeue());
        fittedOrder.Enqueue(key);
        fittedLabels.Add(key,result);
        return result;
    }
    void Label(string s,float x,float y,int px,Color color,Font? font=null,float align=0, float limit=0)
    {
        font ??= medium;
        if(limit>0) s=FitLabel(s,font,px,limit);
        if (align != 0) x -= Measure(s,px,font)*align;
        float baseline = y + (font.GetAscent(px)-font.GetDescent(px))/2;
        DrawString(font,new(MathF.Round(x),MathF.Round(baseline)),s,HorizontalAlignment.Left,-1,px,color);
    }
    void Center(string s,Rect2 r,int px,Color color, Font? font=null)
        => Label(s,r.GetCenter().X,r.GetCenter().Y,px,color,font,.5f);
    bool Hot(Rect2 box) => !usingPad && !keyboardFocus && drag==Drag.None && box.HasPoint(pointer) && (dialog==Dialog.None || drawingDialog);
    void Register(Rect2 area, Action? click=null,string hint="",PadFocus pad=PadFocus.None)
        => targets.Add(new Target(area,click,hint,click==null?PadFocus.None:pad));
    void Button(Rect2 area,string title,Action? click, string icon="", bool primary=false, string hint="", bool bare=false,
        bool padDefault=false)
    {
        bool hot=click!=null && Hot(area);
        var fg=click==null?Dim:primary?OnAccent:Text;
        if (primary || hot || !bare) Box(area,primary ? (hot?Accent.Lerp(OnAccent,.12f):Accent) : hot?Divider:Hover,7);
        if (icon!="")
        {
            float x=area.GetCenter().X-(Measure(title,14,bold)+8)/2;
            Icon(icon,new(x,area.GetCenter().Y),fg,18);
            Label(title,x+17,area.GetCenter().Y,14,fg,bold);
        }
        else Center(title,area,14,fg,bold);
        Register(area,click,hint,padDefault?PadFocus.Initial:PadFocus.Item);
    }
    void IconButton(Rect2 a,string icon,Action? action,string tip, bool active=false, bool filled=false)
    {
        if (active || (Hot(a) && action!=null)) Box(a,active ? filled?Accent:Active : Hover,7);
        Icon(icon,a.GetCenter(),action==null?new("535963"):active?(filled?OnAccent:High):Text,20);
        Register(a,action,tip,PadFocus.Item);
    }

    readonly Dictionary<int,Vector2[]> iconBuffers = new();
    Vector2[] IconBuffer(int count)
    {
        if(!iconBuffers.TryGetValue(count,out var buffer))
            iconBuffers[count]=buffer=new Vector2[count];
        return buffer;
    }

    void Icon(string name,Vector2 p,Color c,float size=20)
    {
        float s = size/24;
        Vector2 At(float x,float y) => p+new Vector2(x-12,y-12)*s;
        void Path(params ReadOnlySpan<float> pts)
        {
            var line = IconBuffer(pts.Length/2);
            for(int i=0;i<line.Length;i++) line[i]=At(pts[i*2],pts[i*2+1]);
            DrawPolyline(line,c,1.9f*s,true);
        }
        void Fill(params ReadOnlySpan<float> pts)
        {
            var poly = IconBuffer(pts.Length/2);
            for(int i=0;i<poly.Length;i++) poly[i]=At(pts[i*2],pts[i*2+1]);
            DrawColoredPolygon(poly,c);
        }
        void Ring(float x,float y,float radius) => DrawCircle(At(x,y),radius*s,c,false,1.9f*s,true);
        switch (name)
        {
            case "height": Path(2,20,10,5,14,12,17,9,23,20,2,20); Path(7,11,10,13,12,10);break;
            case "forest": Path(12,2,5,11,8,11,3,18,21,18,16,11,19,11,12,2);Path(12,18,12,23);break;
            case "line": Path(3,19,6,9,10,5,14,6,15,12,18,14,22,4); Path(3,22,22,22); break;
            case "settings": Path(3,5,21,5); Path(3,12,21,12); Path(3,19,21,19); Path(8,3,8,7); Path(16,10,16,14); Path(10,17,10,21);break;
            case "sound": Path(2,9,7,9,12,4,12,20,7,15,2,15,2,9);Path(15,8,17,12,15,16);Path(18,5,21,12,18,19);break;
            case "mute": Path(2,9,7,9,12,4,12,20,7,15,2,15,2,9);Path(15,9,22,16);Path(15,16,22,9);break;
            case "palette": Ring(12,12,10); Dot(At(8,9),1.9f*s,c); Dot(At(14,7),1.9f*s,c); Dot(At(17,13),1.9f*s,c); Dot(At(8,16),1.9f*s,c);break;
            case "mark":
                Fill(3,3,23,3,21,7,13,7,6,21,1,21,8,7,1,7);
                Fill(15,9,20,9,16,17,21,17,19,21,9,21);
                break;
            case "chevron": Path(6,9,12,15,18,9); break;
            case "back": Path(15,5,8,12,15,19); break;
            case "next": Path(9,5,16,12,9,19); break;
            case "plus": Path(12,4,12,20); Path(4,12,20,12); break;
            case "minus": Path(4,12,20,12); break;
            case "close": Path(5,5,19,19); Path(19,5,5,19); break;
            case "undo": Path(9,4,3,10,9,16); Path(3,10,14,10,17,11,19,13,20,16,20,20); break;
            case "redo": Path(15,4,21,10,15,16); Path(21,10,10,10,7,11,5,13,4,16,4,20); break;
            case "save": Path(3,3,16,3,21,8,21,21,3,21,3,3); Path(7,3,7,9,16,9,16,3); Path(7,21,7,14,17,14,17,21); break;
            case "open": Path(2,18,2,5,9,5,12,8,21,8,21,12); Path(2,19,5,11,23,11,20,19,2,19); break;
            case "plan": Path(3,3,21,3,21,21,3,21,3,3); Path(3,10,21,10); Path(10,10,10,21); break;
            case "cube": Path(12,2,22,7,22,17,12,22,2,17,2,7,12,2); Path(2,7,12,12,22,7);Path(12,12,12,22);break;
            case "select": Path(4,3,21,11,14,13,19,20,16,22,11,15,7,21,4,3); break;
            case "draw": Path(3,17,16,4,20,8,7,21,3,21,3,17);Path(13,7,17,11);Path(3,17,7,21);break;
            case "pan": Path(7,13,7,5,8,4,10,5,10,11,10,3,12,2,13,3,13,11,13,5,15,4,16,5,16,12,16,8,18,7,20,9,20,16,17,21,9,21,3,13,4,11,7,13);break;
            case "kerb": Path(2,19,7,6,22,6,17,19,2,19);Path(7,19,12,6);Path(12,19,17,6);break;
            case "pit": Path(5,22,5,2);Path(5,19,16,14,16,5,5,2); Ring(16,11,2);break;
            case "grid": Path(8,2,8,22);Path(16,2,16,22);Path(2,8,22,8);Path(2,16,22,16);break;
            case "eye": Path(1,12,5,7,9,5,15,5,19,7,23,12,19,17,15,19,9,19,5,17,1,12);Ring(12,12,3);break;
            case "restore": Path(3,9,9,9,9,3);Path(15,3,15,9,21,9);Path(3,15,9,15,9,21);Path(15,21,15,15,21,15);break;
            case "power": Path(12,2,12,11);Path(7,5,4,8,3,12,4,16,8,20,12,21,16,20,20,16,21,12,20,8,17,5);break;
            case "fit": Path(3,9,3,3,9,3);Path(15,3,21,3,21,9);Path(3,15,3,21,9,21);Path(15,21,21,21,21,15);break;
            case "play": Fill(6,3,21,12,6,21);break;
            case "pause": Fill(5,4,10,4,10,20,5,20); Fill(14,4,19,4,19,20,14,20);break;
            case "check": Path(3,12,9,18,21,6);break;
            case "trash": Path(3,6,21,6);Path(9,6,9,3,15,3,15,6);Path(6,6,7,21,17,21,18,6);Path(10,10,10,17);Path(14,10,14,17);break;
            case "help": Ring(12,12,10); Path(9,9,10,7,14,7,15,9,15,11,12,13,12,14);Dot(At(12,17),1.2f*s,c);break;
            case "bend": Path(4,20,4,13,5,10,7,8,10,7,20,7);Path(15,2,20,7,15,12);break;
            case "log": Path(3,3,21,3,21,21,3,21,3,3);Path(7,8,17,8);Path(7,12,17,12);Path(7,16,13,16);break;
            case "flag":
                Path(4,22,4,3);
                for (int j=0;j<3;j++) for(int i=0;i<4;i++) if ((i+j)%2==0)
                    Box(new Rect2(At(5+i*4,3+j*4),new Vector2(4,4)*s),c);
                break;
        }
    }
}
