"""Generate the native stock preview table using only public stock circuits.

Run from the repository root with a matching .NET SDK. The temporary console
application links the simulation core, not the Godot editor or its storage APIs.
"""
import argparse
import json
import os
import re
from pathlib import Path
import struct
import subprocess
import tempfile
import xml.etree.ElementTree as ET
from xml.sax.saxutils import escape

ROOT = Path.cwd()
EDITOR = ROOT/'Editor'


def between(source,start,end):
    left=source.index(start)
    return source[left:source.index(end,left)]


def program():
    # Keep the canonical order, labels, closures, turn semantics and image keys.
    layouts=(EDITOR/'VenueLayouts.cs').read_text('utf-8-sig')
    cards=(EDITOR/'CircuitCards.cs').read_text('utf-8-sig')
    cache=(EDITOR/'PostcardCache.cs').read_text('utf-8-sig')
    stock=between(layouts,'readonly Circuit[] airfield','readonly record struct VenueRoute')
    key=between(cache,'internal static ulong Key(','static string FileName(')
    location=between(layouts,'Label(airport?"LONDON',',r,y+39')[6:]
    note=between(layouts,'Label(airport?"One pit',',x,y+80')[6:]
    turns=between(layouts,'string turns=row.Source','Label($"{Number(l.Length/1000')
    caption=between(layouts,'string caption=row.Source','Label(caption,left')
    tint=between(cards,'Color tint=course.VenueId','if(full)').replace('Color tint=course.', 'string tint=c.')
    tint=tint.replace('course.Forest','c.Forest').replace('new("','("')
    return '''using System.Numerics;
using System.Text;
using System.Text.Json;
using System.Security.Cryptography;
namespace TrackLab;
sealed class Stock
{
    readonly Circuit[] examples=Examples.All();
    '''+stock+key+'''
    public static void Main()=>new Stock().Export();
    void Export()
    {
        string VenueKey(Circuit c)=>c.VenueId??"local-"+Convert.ToHexString(
            SHA256.HashData(Encoding.UTF8.GetBytes(c.Name.Trim().Normalize().ToUpperInvariant())));
        var venues=new List<object>();
        foreach(var group in StockCircuits.GroupBy(VenueKey).OrderBy(g=>g.First().VenueName??g.First().Name,StringComparer.OrdinalIgnoreCase))
        {
            var source=group.First();
            bool airport=source.VenueId==Heathrow.Id;
            string location='''+location+''';
            string note='''+note+''';
            var routes=new List<object>();
            int i=0,start=0;
            foreach(var c in group)
            {
                if(c.PrivatePreview) throw new InvalidDataException("Non-public preview");
                var l=Geometry.Build(c);
                var row=new {Source="ORIGINAL"};
                '''+turns+caption+tint+'''
                int origin=Math.Max(0,Array.FindIndex(l.Road,p=>p.Distance>=l.StartDistance));
                var road=l.Road.Select(p=>p.Position).ToArray();
                if (c.Closed) {
                    if(Vector2.Distance(road[0],road[^1])>.01f) throw new InvalidDataException(c.Name);
                    road=road.Skip(origin).Concat(road.Skip(1).Take(origin)).ToArray();
                }
                routes.Add(new { c.Name,caption,turns,c.Width,c.Closed,km=l.Length/1000f,
                    tint,card=$"circuit-{Key(c):x16}.png",points=road.Select(p=>new[]{p.X,p.Y}) });
                ++i;
            }
            if(source.VenueId==Lommel.Id)
                routes.Add(new { Name=Lommel.Pad,caption=$"{2*Lommel.PadRadius} m  ·  Untimed  ·  Dry asphalt",
                    Width=0,Closed=false,km=0,turns="0",tint="73cdff",card="",points=Array.Empty<int>() });
            venues.Add(new { key=group.Key,name=source.VenueName??source.Name,location,note,routes });
        }
        File.WriteAllText("stock.json", JsonSerializer.Serialize(venues));
    }
}
'''


def collect(work_root):
    target=ET.parse(ROOT/'Kf.TrackLab.csproj').findtext('.//TargetFramework')
    with tempfile.TemporaryDirectory(dir=work_root,prefix='catalogue-') as name:
        work=Path(name)
        (work/'Program.cs').write_text(program(),'utf-8')
        (work/'Cards.csproj').write_text(f'''<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>{target}</TargetFramework>
    <OutputType>Exe</OutputType>
    <ImplicitUsings>enable</ImplicitUsings>
    <Nullable>enable</Nullable>
  </PropertyGroup>
  <ItemGroup><Compile Include="{escape((ROOT/'Core').as_posix())}/*.cs" /></ItemGroup>
</Project>''','utf-8')
        (work/'NuGet.Config').write_text('<configuration><packageSources><clear /></packageSources></configuration>')
        env=dict(os.environ,DOTNET_CLI_TELEMETRY_OPTOUT='1',DOTNET_NOLOGO='1',DOTNET_ADD_GLOBAL_TOOLS_TO_PATH='0',
                 DOTNET_CLI_HOME=name,DOTNET_SKIP_FIRST_TIME_EXPERIENCE='1')
        subprocess.run(['dotnet','run','--project','Cards.csproj','--disable-build-servers',
                        '-p:UseSharedCompilation=false'],cwd=work,env=env,check=True)
        return json.loads((work/'stock.json').read_text('utf-8'))


def simplify(road):
    """Split at the largest deviation from the *quantised* finite segment."""
    if not road:
        return []
    rounded=[(round(x),round(y)) for x,y in road]
    points=[]
    def visit(lo,hi):
        a,b=rounded[lo]
        u,v=rounded[hi][0]-a,rounded[hi][1]-b
        length=u*u+v*v
        best,index=1.,None
        for i in range(lo+1,hi):
            x,y=road[i][0]-a,road[i][1]-b
            t=max(0.,min(1.,(x*u+y*v)/length)) if length else 0.
            distance=(x-u*t)**2+(y-v*t)**2
            if distance>best:
                best,index=distance,i
        if index is None:
            if not points or points[-1]!=(a,b):
                points.append((a,b))
        else:
            visit(lo,index)
            visit(index,hi)
    visit(0,len(road)-1)
    if points[-1]!=rounded[-1]:
        points.append(rounded[-1])
    if not all(-32768<=n<=32767 for p in points for n in p):
        raise ValueError('Stock centreline exceeds signed metre representation')
    return points


def generate(data):
    q=lambda value: 'TEXT('+json.dumps(value,ensure_ascii=False)+')'
    sites,routes,points,files=[],[],[],set()
    # Keep existing runtime IDs stable. Other canonical course names become
    # tokens independent of gallery positions, translations and image keys.
    legacy={'Brands Hatch Indy':'Indy','Brands Hatch GP':'GP'}
    ids=set()
    for site in data:
        sites.append('    {'+', '.join(q(site[field]) for field in ('key','name','location','note'))+
                     f', {len(routes)}, {len(site["routes"])}'+'},')
        for layout in site['routes']:
            shape=simplify(layout['points'])
            card=layout['card']
            if card:
                src=ROOT/'Assets/CircuitCards'/card
                with src.open('rb') as image:
                    magic,_,kind,w,h=struct.unpack('>8sI4sII',image.read(24))
                if (magic,kind,w,h)!=(b'\x89PNG\r\n\x1a\n',b'IHDR',512,256):
                    raise ValueError(card)
                files.add(card)
                if len(shape)<3 or layout['Closed']!=(shape[0]==shape[-1]):
                    raise ValueError(layout['Name'])
            turns=int(layout['turns'].split()[0])
            closed=str(layout['Closed']).lower()
            free=str(not bool(card)).lower()
            name=layout['Name']
            route_id=legacy.get(name,re.sub('[^A-Za-z0-9]','',name))
            if not route_id or route_id.casefold() in ids:
                raise ValueError(f'Invalid or repeated layout ID {name}')
            ids.add(route_id.casefold())
            caption=layout['caption']
            fields=[q(name),q(caption),q(card),str(round(layout['km']*1000)),str(turns),
                    str(float(layout['Width']))+'f',closed,free,str(len(points)),str(len(shape)),'0x'+layout['tint'],q(route_id)]
            routes.append('    {'+', '.join(fields)+'},')
            points.extend(shape)
    path=['    '+','.join('{'+f'{x},{y}'+'}' for x,y in points[i:i+10])+',' for i in range(0,len(points),10)]
    print(f'{len(sites)} venues, {len(routes)} routes, {len(files)} stock PNGs, {len(points)} vertices')
    return '\n'.join(['// Generated by venue_catalogue.py from the stock circuits. Preview points in metres, Y south.',
        '// Brands Hatch and Donington Park map data © OpenStreetMap contributors, ODbL 1.0.',
        '// See https://www.openstreetmap.org/copyright and docs/British-Circuits.md.',
        '#pragma once','namespace TrackLab::Venues','{',
        'struct FVenue { const TCHAR *Key, *Name, *Location, *Note; int32 First, Count; };',
        'struct FRoute','{',
        '    const TCHAR *Name, *Caption, *Card;',
        '    int32 LengthM, Turns;',
        '    float WidthM;',
        '    bool bClosed, bFreeDrive;',
        '    int32 First, Count;',
        '    uint32 Tint;',
        '    const TCHAR* Id;',
        '};',
        'struct FPoint { int16 X, Y; };',
        'inline constexpr FVenue Sites[] = {',*sites,'};',
        'inline constexpr FRoute Routes[] = {',*routes,'};',
        '// Closed outlines start and end at the timing pin. The untimed pad has zero samples.',
        'inline constexpr FPoint Points[] = {',*path,'};','}',''])


if __name__=='__main__':
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument('output',type=Path)
    parser.add_argument('--check',action='store_true',help='Check that the generated table matches the file on disk')
    args=parser.parse_args()
    cache=ROOT/'.tools'
    if args.output.resolve().is_relative_to(cache):
        cache=args.output.resolve().parent
    cache.mkdir(parents=True,exist_ok=True)
    table=generate(collect(cache))
    if args.check:
        if args.output.read_text('utf-8-sig')!=table:
            raise SystemExit('Regenerate the venue catalogue')
    else:
        args.output.write_bytes(table.encode('utf-8'))
