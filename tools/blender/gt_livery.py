"""TrackLab GT paint for Blender. Catalogue IDs follow Storage/RaceDesigns.cs.

Pass the gt_body module namespace to apply_livery after assembling the vehicle.
The projection uses vehicle-local coordinates on the original, untransformed
body meshes. It leaves the cockpit, glass, running gear and decals untouched.
"""
from pathlib import Path
import re
import bpy


def _catalogue():
    root = Path(__file__).resolve().parents[2]

    def read(rel):
        return (root/rel).read_text(encoding="utf-8-sig")

    def section(source, key, end):
        return source.split(key, 1)[1].split(end, 1)[0]

    rows = section(read("Storage/RaceDesigns.cs"), "Design[] All =", "];")
    pattern = (r'new\("([^"]+)",\s*"([^"]+)",\s*(\d+),\s*'
               r'"(\w{6})",\s*"(\w{6})",\s*"(\w{6})"(?:,\s*\d+)?\)')
    designs = re.findall(pattern, rows)
    if not designs or len(designs) != rows.count('new("'):
        raise ValueError("Unrecognised design entry. Preserve the catalogue order.")
    garage = read("Storage/Garage.cs")
    names = re.findall(r'"([^"]+)"',section(read("Editor/Showroom.cs"),"string[] Patterns =","];"))
    colours = re.findall(r'"([0-9a-fA-F]{6})"',section(garage,"// GT","// Truck")
                         + section(garage,"string[] CometPalette =","];"))
    if len(colours) != 3*len(names) or len(names) != 10:
        raise ValueError("GT colour and pattern counts do not match.")
    designs.extend((name, "GT", i, *colours[3*i:3*i+3]) for i,name in enumerate(names))
    return tuple(dict(name=name, group=group, index=i, scheme=int(shape),
                      main=coat, second=stripe, accent=edge)
                 for i,(name,group,shape,coat,stripe,edge) in enumerate(designs))


LIVERIES = _catalogue()


def _rgba(value):
    rgb = bytes.fromhex(value.removeprefix("#"))
    if len(rgb) != 3:
        raise ValueError("Paint colours require six hex digits.")
    return (*((c/255/12.92 if c<=10 else ((c/255+.055)/1.055)**2.4) for c in rgb), 1)


def _pattern(tree, scheme, palette):
    """Translate Scenery/RaceCar.cs paint() to continuous Cycles shader nodes."""
    def plug(slot, value):
        if isinstance(value, Scalar):
            value = value.out
        if isinstance(value, bpy.types.NodeSocket):
            tree.links.new(value,slot)
        else:
            slot.default_value = value

    def op(name, *args):
        node = tree.nodes.new("ShaderNodeMath")
        node.operation = name
        for slot,arg in zip(node.inputs,args):
            plug(slot,arg)
        return Scalar(node.outputs[0])

    class Scalar:
        def __init__(self,out): self.out = out
        def __add__(self,k): return op('ADD',self,k)
        __radd__ = __add__
        def __sub__(self,k): return op('SUBTRACT',self,k)
        def __rsub__(self,k): return op('SUBTRACT',k,self)
        def __mul__(self,k): return op('MULTIPLY',self,k)
        __rmul__ = __mul__
        def __abs__(self): return op('ABSOLUTE',self)

    def smooth(a,b,t):
        u = op('MINIMUM',1,op('MAXIMUM',0,(t-a)*(1/(b-a))))
        return u*u*(3-2*u)

    def band(t,w):
        return 1-smooth(-.002,.002,abs(t)-w)

    def mix(a,b,t):
        node = tree.nodes.new('ShaderNodeMixRGB')
        for slot,v in zip(node.inputs,(t,a,b)):
            plug(slot,v)
        return node.outputs[0]

    def largest(a,b): return op('MAXIMUM',a,b)
    def mod(a,b): return op('FLOORED_MODULO',a,b)
    def fract(a): return op('FRACT',a)
    def floor(a): return op('FLOOR',a)
    def sin(a): return op('SINE',a)
    def length(a,b): return op('SQRT',a*a+b*b)

    coat, stripe, edge = palette
    def colour(main,detail):
        return mix(mix(coat,stripe,main),edge,detail)

    coords = tree.nodes.new('ShaderNodeTexCoord')
    xyz = tree.nodes.new('ShaderNodeSeparateXYZ')
    plug(xyz.inputs[0],coords.outputs['Object'])
    forward, left, height = map(Scalar,xyz.outputs)
    # Godot +X right, +Y up, -Z forward. Scale to the new coupe envelope.
    x,y,z = left*(-1/1.02),height*(1/1.22),(.05-forward)*(1/2.35)
    lateral = abs(x)
    wrap = lateral+(.76-y)*smooth(.25,.78,lateral)*.68
    if scheme == 0:
        lane,side = lateral-.17,y-.37-.14*z
        mask = smooth(.49,.65,lateral)
        return colour(largest(band(lane,.105),mask*band(side,.082)),
                      largest(band(lane-.145,.018),mask*band(side+.13,.023)))
    if scheme == 1:
        v = mod(z-.43*wrap+.27,.68)-.34
        return colour(band(v,.097),band(v+.157,.029))
    if scheme == 2:
        line = z+.45*x-.36*y+.24
        return colour(smooth(.02,.04,line),largest(band(line+.071,.059),band(line+.195,.017)))
    if scheme == 3:
        t = z+.2*wrap
        d = length(fract(6*(x-.49*y)+.5*mod(floor(14*t),2))-.5,fract(14*t)-.5)
        dots = 1-smooth(0,.075,d-.32*(1-smooth(.07,.61,abs(t-.28))))
        return colour(smooth(-.71,.79,t),largest(dots,band(t+.69,.022)))
    if scheme == 4:
        cut = z+.26*wrap
        tile = mod(floor((x-.72*y)*4.5)+floor(z*10),2)
        return colour(tile*smooth(-.29,-.275,cut),largest(band(cut+.32,.049),band(cut+.443,.018)))
    if scheme == 5:
        s = z+.13
        track = wrap-(.4+.2*s+.36*fract(s*1.72)-.18)
        return colour(smooth(-.01,.01,track),largest(band(track,.072),band(track+.184,.022)))
    if scheme == 6:
        lane = x+.22+.12*z
        return colour(band(lane,.21),largest(band(abs(lane)-.27,.022),band(z-.47,.04)))
    if scheme == 7:
        arc = wrap-.32-.45*sin(1.95*z+.35)
        return colour(1-smooth(-.02,.02,arc),largest(band(arc,.045),band(arc-.13,.015)))
    if scheme == 8:
        bar = mod(z-.24*wrap,.29)-.145
        taper = smooth(.04,.84,wrap)
        return colour(band(bar,.021+.068*taper)*taper,largest(band(wrap-.17,.04),band(z+.7,.035)))
    if scheme == 9:
        side = smooth(.48,.91,lateral)
        lane = (lateral-.36)*(1-side)+(y-.41)*side
        arc = lane-.13*z-.065*z*z
        head = length((z+.28)*1.8,arc)
        fan = largest(z+.28-2.65*abs(arc),z-.52+.7*lane)
        mask = largest(smooth(-.018,.018,fan),1-smooth(.17,.19,head))
        streak = largest(band(arc,.04),band(abs(arc)-.13-.11*z,.018))
        c = colour(mask,largest(smooth(-.31,-.1,z)*streak,band(head-.112,.028)))
        return mix(coat,c,smooth(.061,.08,head))
    if scheme == 10:
        seam = z+.27*op('COSINE',3.2*x)-.42*wrap
        return colour(smooth(-.05,-.03,seam),largest(band(seam+.34,.15),band(seam-.08,.018)))
    if scheme == 11:
        peak = wrap+.69*z-.25
        return colour(smooth(.04,.06,peak),largest(band(peak,.04),band(wrap-.94,.051)))
    if scheme == 12:
        bow = wrap-.34+.26*sin(2.6*z)
        return colour(band(bow,.27),largest(band(abs(bow)-.34,.018),band(bow,.021)))
    if scheme == 13:
        waist = y-.54+.18*z
        return colour(smooth(-.02,.02,waist),largest(band(waist-.08,.031),band(lateral-.13,.038)))
    if scheme == 14:
        slash = z-.82*x+.38*y
        return colour(band(slash-.28,.49),largest(band(slash+.31,.051),band(slash-.88,.03)))
    if scheme == 15:
        line = z-.37*wrap+.42
        gate = smooth(.14,.19,wrap)*(1-smooth(.72,.81,line))
        return colour(gate*band(abs(fract(line*3)-.5),.21),
                      largest(band(line-.83,.075),band(wrap-.1,.029)))
    if scheme == 16:
        window = length(z+.23,.93*wrap-.74)-.46
        return colour(1-smooth(-.01,.01,window),largest(band(window,.037),band(window-.086,.018)))
    if scheme == 17:
        tail = wrap-.18-.27*(1+z)
        return colour(smooth(.01,.04,tail),largest(band(tail-.18,.06),band(z+.75,.046)))
    if scheme == 18:
        tile,cell = abs(fract((z+.28*wrap)*3)-.5),abs(fract((x-.46*y)*2)-.5)
        return colour(smooth(.43,.48,cell+tile)*smooth(-.58,.72,z),
                      largest(band(z+.56,.09),band(wrap-.68,.025)))
    raise ValueError(f"Unknown livery scheme {scheme}")


def _layout(tree, original, output, shader):
    """Keep the live pattern editable in the Shader Editor on each switch."""
    incoming = {}
    for link in tree.links:
        incoming.setdefault(link.to_node, []).append(link.from_node)
    depths = {}
    def visit(node, depth):
        if node in original or depths.get(node,0) >= depth:
            return
        depths[node] = depth
        for source in incoming.get(node,()):
            visit(source,depth+1)
    visit(output.node,1)
    rows = {}
    for node in list(tree.nodes):
        if node in original:
            continue
        if node not in depths:
            tree.nodes.remove(node)
            continue
        depth = depths[node]
        row = rows.get(depth,0)
        node.location = (shader.location.x-240*depth,shader.location.y-290*row)
        rows[depth] = row+1
        node["gt_pattern"] = True


def apply_livery(body, index, *, colours=None, centre=None):
    """Set one catalogue entry, optional (main, second, accent) and centre hex."""
    if not 0 <= index < len(LIVERIES):
        raise IndexError(index)
    entry = LIVERIES[index].copy()
    if colours is not None:
        main, second, accent = colours
        entry.update(main=main, second=second, accent=accent)
    palette = [_rgba(entry[c]) for c in ('main','second','accent')]
    pin = _rgba(centre or entry['accent'])
    paint = body['gt_paint']
    tree = paint.node_tree
    for node in list(tree.nodes):
        if node.get("gt_pattern"):
            tree.nodes.remove(node)
    original = set(tree.nodes)
    output = _pattern(tree,entry['scheme'],palette)
    paint.diffuse_color = palette[0]
    bsdf = tree.nodes.get("Principled BSDF")
    _layout(tree,original,output,bsdf)
    bsdf.inputs['Base Color'].default_value = palette[0]
    bsdf.inputs['Metallic'].default_value = .43
    tree.links.new(output,bsdf.inputs['Base Color'])
    paint.name = f"GT | {index:03d} {entry['group']} - {entry['name']}"
    for label in ('GT | Glacier blue lacquer', 'Glacier blue'):
        m = bpy.data.materials.get(label)
        if m:
            m.diffuse_color = pin
            m.node_tree.nodes.get('Principled BSDF').inputs['Base Color'].default_value = pin
    return entry
