using Godot;
using System;
using V = System.Numerics.Vector2;

namespace TrackLab;

public partial class CircuitWorld
{
    private MultiMeshInstance3D? _antwerpHands;
    private Timer? _antwerpTick;
    private TimeZoneInfo? _antwerpTime;
    private static readonly V Belfry = new(169,222);
    private const float ClockHeight = 60;

    private void HideAntwerpClock()
    {
        if (_antwerpHands==null) return;
        _antwerpTick!.Stop();
        _antwerpHands.Visible=false;
    }

    private void ShowAntwerpClock()
    {
        if (_antwerpHands==null)
        {
            // Brussels observes daylight saving. The Windows zone is available
            // even on machines without ICU's IANA-to-Windows conversion.
            if(!TimeZoneInfo.TryFindSystemTimeZoneById(OperatingSystem.IsWindows()?
                "Romance Standard Time":"Europe/Brussels",out _antwerpTime))
                _antwerpTime=TimeZoneInfo.Local;
            var hands=new MultiMesh
            {
                TransformFormat=MultiMesh.TransformFormatEnum.Transform3D,
                Mesh=new BoxMesh { Size=Vector3.One, Material=new StandardMaterial3D
                {
                    AlbedoColor=new Color("ffdb6c"), ShadingMode=BaseMaterial3D.ShadingModeEnum.Unshaded
                }},
                InstanceCount=8
            };
            _antwerpHands=new MultiMeshInstance3D { Name="BelfryHands", Multimesh=hands,
                CastShadow=GeometryInstance3D.ShadowCastingSetting.Off };
            AddChild(_antwerpHands);
            MaterialWarmup.Submit(this,hands);
            _antwerpTick=new Timer { WaitTime=1, Name="BelfryTick" };
            _antwerpTick.Timeout+=UpdateAntwerpClock;
            AddChild(_antwerpTick);
        }
        _antwerpHands.Visible=true;
        UpdateAntwerpClock();
        _antwerpTick!.Start();
    }

    private void UpdateAntwerpClock()
    {
        var time=TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow,_antwerpTime!);
        var mesh=_antwerpHands!.Multimesh;
        for(int i=0;i<8;i++) mesh.SetInstanceTransform(i,ClockHand(i,time));
    }

    private static Transform3D ClockHand(int index,DateTime time)
    {
        V n=(index/2) switch { 0=>V.UnitX, 1=>V.UnitY, 2=>-V.UnitX, _=>-V.UnitY };
        bool minute=index%2==1;
        float minutes=time.Minute+time.Second/60f;
        float angle=MathF.Tau*(minute?minutes/60f:(time.Hour%12+minutes/60f)/12f);
        var (sin,cos)=MathF.SinCos(angle);
        // Screen right when looking at this face is -Right(n) in map space.
        var right=At(-Right(n),0);
        var axis=right*sin+Vector3.Up*cos;
        var cross=right*cos-Vector3.Up*sin;
        float reach=minute?2.70f:1.84f,counterweight=minute?1.30f:.53f;
        var basis=new Basis(cross*(minute?.14f:.24f),axis*(reach+counterweight),At(n,0)*.09f);
        var centre=At(Belfry+n*(minute?10.14f:10.01f),ClockHeight);
        return new Transform3D(basis,centre+axis*((reach-counterweight)*.5f));
    }

    // The restored four dials are nearly seven metres across. The minute
    // hand has a 2.70 m reach and a 1.30 m counterweight (Antwerp TOPA).
    private void ClockFace(V n,bool detail)
    {
        const uint brass=0xf5c24d,pale=0xffdb70;
        Vector3 east=At(-Right(n),0),front=At(n,0);
        Vector3 centre=At(Belfry+n*9.7f,ClockHeight);
        Vector3 Rim(float a,float r)=>centre+(east*MathF.Sin(a)+Vector3.Up*MathF.Cos(a))*r;
        for(int i=0;i<36;i++)
        {
            float a=i*MathF.Tau/36,b=(i+1)*MathF.Tau/36;
            _batch.Quad(Rim(a,0),Rim(a,1.93f),Rim(b,1.93f),Rim(b,0),0x293d48);
            _batch.Quad(Rim(a,1.93f),Rim(a,2.02f),Rim(b,2.02f),Rim(b,1.93f),brass);
            _batch.Quad(Rim(a,2.02f),Rim(a,3.32f),Rim(b,3.32f),Rim(b,2.02f),0x14202c);
            _batch.Quad(Rim(a,3.32f),Rim(a,3.5f),Rim(b,3.5f),Rim(b,3.32f),brass);
            if(i%3==0)
            {
                var cap=front*.60f;
                _batch.Quad(centre+cap,Rim(a,.23f)+cap,Rim(a+MathF.PI/6,.23f)+cap,centre+cap,brass);
            }
        }
        ReadOnlySpan<string> numbers=["XII","I","II","III","IIII","V","VI","VII","VIII","IX","X","XI"];
        for(int h=0;h<12;h++)
        {
            float a=h*MathF.PI/6;
            Vector3 across=east*MathF.Cos(a)-Vector3.Up*MathF.Sin(a);
            Vector3 up=east*MathF.Sin(a)+Vector3.Up*MathF.Cos(a);
            Vector3 p=centre+front*.12f+up*2.67f;
            string text=detail?numbers[h]:"I";
            float slot=Math.Min(.51f,1.19f/text.Length);
            for(int j=0;j<text.Length;j++)
            {
                var middle=p+across*((j-(text.Length-1)*.5f)*slot);
                void Stroke(float bottom,float top)
                {
                    var q=middle+across*(bottom*slot)-up*.55f;
                    var r=middle+across*(top*slot)+up*.55f;
                    var w=across*.065f;
                    _batch.Quad(q-w,q+w,r+w,r-w,pale);
                }
                if(text[j]=='I') Stroke(0,0);
                else
                {
                    float split=text[j]=='V'?0:.37f;
                    Stroke(-split,.37f);
                    Stroke(split,-.37f);
                }
            }
        }
    }
}
