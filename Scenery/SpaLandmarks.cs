using System;
using Godot;
using V=System.Numerics.Vector2;

namespace TrackLab;

public partial class CircuitWorld
{
    Node3D? _enduranceTower;
    V? _spaTowerSite,_raidillonSite,_enduranceGarages;
    static readonly V EnduranceAxis=V.Normalize(new V(1,-.47f));
    static readonly V RaidillonFront=V.Normalize(new V(1,.17f));

    // The Belgian colours change sides on the climb. Keep the existing
    // shoulder width and camber, including where a designer moves an apex.
    bool RaidillonApron(Sample a,Sample b,int side,float half)
    {
        if(a.OnBridge || b.OnBridge || a.EdgeInset!=0 || b.EdgeInset!=0 ||
            a.Position.X is < -630 or > -260 || a.Position.Y is < -620 or > -395 ||
            a.Tangent.X<=0 || side!=(a.Position.X< -525?-1:1)) return false;
        void Paint(float from,float to,uint colour)=>
            Ribbon(a,b,side*(half+from),side*(half+to),-.035f,colour,1);
        Paint(2.25f,2.88f,0xcd2232);
        Paint(2.88f,3.51f,0xffcb22);
        Paint(3.51f,4.14f,0x242526);
        // A pale concrete lip and the inset drain in the last 26 cm.
        Paint(4.14f,4.4f,0xbeb9aa);
        if(!ReducedTrackside && (int)(a.Distance/2)%6!=0)
            Ribbon(a,b,side*(half+4.19f),side*(half+4.35f),-.021f,0x494945,1);
        return true;
    }

    void DrawSpaLandmarks(Layout layout,bool low)
    {
        _spaTowerSite=_raidillonSite=_enduranceGarages=null;
        if(_enduranceTower!=null) _enduranceTower.Visible=false;
        if(_venue.Sign!="SPA" || layout.Road.Length<3) return;

        // Anchor to the descent and crest on the supplied Spa layout. After
        // major edits leave the sites vacant instead of guessing at a new road.
        bool Fits(V p,V f,float width,float depth)
        {
            if(!_clearance.Fits(p,f,width+6,depth+6) || !ClearOfProps(p,f,width,depth)) return false;
            float radius=width*.5f+28;
            foreach(var centre in MainStands)
                if(V.DistanceSquared(centre,p)<radius*radius) return false;
            return true;
        }
        bool Beside(V p,float limit)
        {
            foreach(var s in layout.Road)
                if(V.DistanceSquared(s.Position,p)<limit*limit) return true;
            return false;
        }
        V tower=new(-775,-324);
        if(Beside(tower,40) && Fits(tower,V.UnitX,20,20))
        {
            _spaTowerSite=tower;
            float deck=_terrain.Ground(tower,out _)+.75f;
            _batch.Align(new Sample { Height=deck });
            Box(tower,V.UnitX,18,18,-5,0,0x697077);
            DrawEnduranceTower(tower,deck,low);
            SetFlyoverSite("Endurance Tower",tower,22);
            V garages=tower+EnduranceAxis*29;
            if(Fits(garages,EnduranceAxis,34,17))
            {
                _enduranceGarages=garages;
                DrawEnduranceGarages(garages,low);
            }
        }
        V stand=new(-418,-581);
        if(Beside(stand,55) && Fits(stand,RaidillonFront,98,26))
        {
            _raidillonSite=stand;
            DrawRaidillonStand(stand,RaidillonFront,low);
            if(FlyoverSite==null) SetFlyoverSite("Raidillon",stand,19);
        }
        _batch.Align(default);
    }

    void ReserveSpaTrees()
    {
        if(_spaTowerSite is V tower) Reserve(_cleared,tower,19);
        if(_enduranceGarages is V garages)
            for(int i=-1;i<=1;i++) Reserve(_cleared,garages+EnduranceAxis*(11*i),17);
        if(_raidillonSite is V stand)
            for(int i=-4;i<=4;i++) Reserve(_cleared,stand+RaidillonFront*(11*i),21);
    }

    void DrawEnduranceTower(V p,float deck,bool low)
    {
        const string model="res://Assets/Spa/Endurance.glb";
        if(!low && _enduranceTower==null && ResourceLoader.Exists(model))
        {
            _enduranceTower=GD.Load<PackedScene>(model).Instantiate<Node3D>();
            _enduranceTower.Name="EnduranceTower";
            AddChild(_enduranceTower);
        }
        if(!low && _enduranceTower!=null)
        {
            _enduranceTower.Position=At(p,deck);
            _enduranceTower.Visible=true;
            return;
        }
        // Retain the glazed hexagon and red uprights in the shared track
        // batch when detail is reduced or the exported mesh is unavailable.
        V Rim(int corner,float radius)
        {
            float a=corner*MathF.Tau/6;
            return p+new V(MathF.Cos(a),MathF.Sin(a))*radius;
        }
        for(int i=0;i<6;i++)
        {
            var a=Rim(i,7.8f);
            var b=Rim(i+1,7.8f);
            void Wall(float bottom,float top,uint colour)=>
                _batch.Quad(At(a,deck+bottom),At(a,deck+top),At(b,deck+top),At(b,deck+bottom),colour);
            Wall(0,3.8f,0x656e74);
            for(int floor=0;floor<5;floor++)
            {
                float y=3.8f+floor*3.4f;
                Wall(y,y+.57f,0xd3d9d4);
                Wall(y+.57f,y+3.4f,i%2==0?0x305066u:0x42617au);
            }
            Box(a,V.UnitX,.58f,.58f,0,21.5f,0xc5332e);
            Wall(20.8f,21.5f,0xb5302a);
        }
        Vector3 Roof(int i)=>At(Rim(i,7.8f),deck+21.5f);
        _batch.Quad(Roof(0),Roof(1),Roof(2),Roof(3),0x54606b);
        _batch.Quad(Roof(3),Roof(4),Roof(5),Roof(0),0x54606b);
    }

    void DrawEnduranceGarages(V p,bool low)
    {
        // The former pit blocks face the descent on the driver's right.
        // These are scenery only. Pit stops still use the main pit lane.
        V f=EnduranceAxis,r=Right(f);
        float grade=(_terrain.Ground(p+f*16,out _)-_terrain.Ground(p-f*16,out _))/32;
        _batch.Align(new Sample(p,f,0,0,false,false)
        {
            Height=_terrain.Ground(p,out _)+.24f,Grade=Math.Clamp(grade,-.09f,.09f)
        });
        Box(p+r*1.6f,f,33,12,-4,7.7f,0xadb4b5);
        Box(p-r*6,f,33,4,-3,.07f,0x777e84);
        Box(p-r*4.5f,f,33,.27f,4.9f,7.5f,0x314658);
        Box(p-r*4.8f,f,33,2.4f,4.4f,4.93f,0xb43d35);
        Box(p+r*.65f,f,33,14.4f,7.6f,8,0x4a5861);
        for(int i=0;i<6;i++)
        {
            var bay=p+f*((i-2.5f)*5.35f)-r*4.5f;
            Box(bay,f,4.8f,.3f,.04f,4.26f,0x47535d);
            Box(bay-r*.2f,f,4.52f,.14f,.15f,3.54f,i%3==0?0x912e31u:0x758695u);
            if(low) continue;
            Box(bay-r*.34f,f,4.14f,.06f,2.28f,2.89f,0x233d4b);
            Box(bay+f*2.52f-r*.2f,f,.24f,.2f,4.92f,7.6f,0xe1e1d8);
            if(i%2==0)
            {
                var pole=bay+r;
                Box(pole,f,.12f,.12f,8,12.4f,0xaab5c5);
                VenueFlag(pole,12.32f,2.7f,CircuitFlag.Belgium);
            }
        }
    }

    void DrawRaidillonStand(V centre,V along,bool low)
    {
        var front=Right(along);
        float grade=(_terrain.Ground(centre+along*45,out _)-_terrain.Ground(centre-along*45,out _))/90;
        _batch.Align(new Sample(centre,along,0,0,false,false)
        {
            Height=_terrain.Ground(centre,out _),Grade=Math.Clamp(grade,-.09f,.09f)
        });
        const uint stone=0xb9bdbb,steel=0x323d49,glass=0x304d60;
        // A stepped concrete base and a band of hospitality windows sit
        // under the seating. All roof supports are behind the back row.
        Box(centre,along,94,19,-9,5.6f,stone);
        Box(centre+front*9.6f,along,92,.42f,2.1f,5.1f,glass);
        Box(centre+front*10,along,95,1.3f,5.1f,5.65f,0xe5e4d8);
        for(int bay=-6;bay<=6;bay++)
        {
            var p=centre+along*(bay*7.6f);
            Box(p+front*10,along,.52f,.73f,-6,5.6f,stone);
            Box(p-front*9,along,.65f,1,5,18.55f,steel);
            if(!low)
            {
                Box(p,front,21,.35f,18.2f,18.62f,steel);
                for(int k=-1;k<=1;k+=2)
                    Box(p+front*9.85f+along*(k*2.35f),along,.13f,.15f,2.15f,5,0xadc2c8);
            }
        }
        MainStands.Add(centre);
        RegisterSeats(centre,along,front,StandType.Raidillon,true);
        const int rows=10;
        for(int j=0;j<rows;j++)
        {
            float step=16f/rows, top=5.75f+(j+1)*7.4f/rows;
            var p=centre+front*(8.1f-j*step);
            Box(p,along,94,step,5.5f,top,stone);
            for(int k=-3;k<=3;k++)
            {
                var middle=p+along*(k*13f);
                _batch.Flat(middle,along,12,step*.82f,top+.035f,k%2==0?0x596875u:0x405465u);
            }
        }
        Box(centre,along,97,23,18.6f,19.1f,0x505c68);
        Box(centre+front*11.55f,along,97,.32f,18.5f,19.23f,0xdee3e4);
        Box(centre-front*9.6f,along,94,.48f,13,16.9f,0x485867);
    }
}
