"""Original 3 m tyre wall and low guardrail study. Metres, Z up, +X along track.

Run build_barrier() in an empty Blender scene. Hardware and rubber are modelled
for close inspection. The assembly has no certified dimensions or crash response.
"""
import math
import random

import bpy
from mathutils import Vector


def build_barrier():
    rng = random.Random(3591)
    pi, sin, cos = math.pi, math.sin, math.cos
    assembly = bpy.data.collections.new("TrackLab | Tyre wall")
    bpy.context.scene.collection.children.link(assembly)

    def material(name, colour, rough=.54, metal=0, exposure=None):
        mat = bpy.data.materials.new("Wall | "+name)
        if not mat.node_tree:
            mat.use_nodes = True
        mat.diffuse_color = (*colour,1)
        tree = mat.node_tree
        bs = tree.nodes.get("Principled BSDF")
        bs.inputs["Base Color"].default_value = (*colour,1)
        bs.inputs["Metallic"].default_value = metal
        bs.inputs["Roughness"].default_value = rough
        pos = tree.nodes.new("ShaderNodeTexCoord")
        def grain(scale, detail):
            noise = tree.nodes.new("ShaderNodeTexNoise")
            noise.inputs["Scale"].default_value = scale
            noise.inputs["Detail"].default_value = detail
            noise.inputs["Roughness"].default_value = .64
            tree.links.new(pos.outputs["Object"],noise.inputs["Vector"])
            return noise.outputs["Fac"]
        bump = tree.nodes.new("ShaderNodeBump")
        bump.inputs["Strength"].default_value = .33
        bump.inputs["Distance"].default_value = .00055
        tree.links.new(grain(253,3),bump.inputs["Height"])
        tree.links.new(bump.outputs["Normal"],bs.inputs["Normal"])
        ramp = tree.nodes.new('ShaderNodeValToRGB')
        stops = ramp.color_ramp.elements
        stops[0].position, stops[0].color = .28,(*(c*.48 for c in colour),1)
        stops[1].position, stops[1].color = .66,(*colour,1)
        if exposure:
            stops.new(.681).color = (*exposure,1)
            stops.new(.72).color = (.066,.034,.021,1)
        tree.links.new(grain(13,7),ramp.inputs["Fac"])
        tree.links.new(ramp.outputs[0],bs.inputs["Base Color"])
        return mat

    rubber = [material("Used tread "+str(i),(.020+k,.021+k,.022+k),.69)
              for i,k in enumerate((0,.004,.009))]
    inset = material("Sipes",(.004,.004,.005),.82)
    belt = material("Abraded belting",(.033,.035,.038),.58)
    fabric = material("Exposed fibres",(.119,.106,.085),.78)
    ivory = material("Faded ivory",(.72,.687,.539),.47,.05,(.035,.035,.039))
    red = material("Signal red",(.531,.026,.008),.45,.09,(.049,.045,.04))
    paint = material("Chipped rail",(.395,.439,.465),.41,.57,(.185,.127,.078))
    zinc = material("Zinc fasteners",(.27,.29,.28),.32,.82)
    scrape = material("Metal transfer",(.102,.103,.105),.52,.62)
    dark = material("Posts",(.127,.131,.126),.48,.76,(.118,.052,.022))

    def patch(name, rows, mat, flip=False, smooth=True, thickness=0, bevel=0):
        width = len(rows[0])
        verts = [p for row in rows for p in row]
        faces = [(i,i+width,i+width+1,i+1) for i in range(len(verts)-width) if (i+1)%width]
        data = bpy.data.meshes.new(name)
        data.from_pydata(verts,[],[f[::-1] for f in faces] if flip else faces)
        data.materials.append(mat)
        data.polygons.foreach_set('use_smooth',[smooth]*len(faces))
        data.update()
        obj = bpy.data.objects.new(name,data)
        assembly.objects.link(obj)
        if thickness:
            shell = obj.modifiers.new("Sheet thickness",'SOLIDIFY')
            shell.thickness = thickness
            shell.offset = 0
        if bevel:
            edge = obj.modifiers.new("Rolled edge",'BEVEL')
            edge.width, edge.segments = bevel,3
        return obj

    def steps(n):
        return [i/n for i in range(n+1)]

    def bolt(x,y,z):
        # Revolve the profile about -Y. The hexagonal head sits on a dished washer.
        for profile,n,mat in [
            (((.023,0),(.023,.002),(.021,.004),(.012,.005)),36,zinc),
            (((.014,.004),(.014,.013),(.012,.015),(.001,.015)),6,dark)]:
            phase = rng.random()
            patch("Flange bolt", [[(x+r*cos(a),y-d,z+r*sin(a)) for r,d in profile]
                                  for a in [phase+t*2*pi for t in steps(n)]],mat,smooth=n>6)

    # Used road tyres. Bead, swept shoulder, independent sidewall ribs, tread
    # channels and staggered diagonal shoulder cuts, all modelled at true scale.
    half = [( .176,.041),(.172,.074),(.171,.094),(.177,.098),(.192,.098),
            (.193,.099),(.196,.099),(.197,.098),(.220,.103),(.237,.105),
            (.242,.104),(.243,.105),(.246,.105),(.247,.103),(.260,.101),
            (.274,.096),(.285,.089),(.293,.078),(.298,.065),(.298,.05),
            (.297,.048),(.290,.047),(.290,.042),(.298,.041),(.299,.021),
            (.298,.020),(.292,.019),(.292,.014),(.299,.013)]
    profile = [(r,-z) for r,z in half]+list(reversed(half))+[(.176,-.041)]
    for column in range(5):
        cx = (column-2)*.6
        for layer in range(4):
            cy = 2.6+rng.uniform(-.003,.003)
            base = .105+.21*layer
            phase = rng.uniform(-pi,pi)
            def wheel(a,r,h):
                return cx+r*cos(a),cy+r*sin(a),base+h
            patch(f"Tyre {column+1}.{layer+1}",
                  [[wheel(a,r,h) for r,h in profile] for a in [phase+t*2*pi for t in steps(112)]],
                  rng.choice(rubber))
            # Combine the dark diagonal grooves into one mesh per tyre.
            verts, faces = [], []
            for j in range(55):
                for sign in (-1,1):
                    offset = len(verts)
                    for h,r,k in ((.021,.2996,0),(.041,.2991,.012),(.048,.2981,.023),
                                  (.065,.2986,.044),(.078,.2937,.061),(.089,.2855,.087)):
                        a = phase+2*pi*j/55+k+.025*sign
                        verts.extend(wheel(a+d,r,sign*h) for d in (-.005,.005))
                    for i in range(offset,offset+10,2):
                        faces.append((i,i+1,i+3,i+2) if sign>0 else (i+2,i+3,i+1,i))
            data = bpy.data.meshes.new("Sipes")
            data.from_pydata(verts,[],faces)
            data.materials.append(inset)
            data.update()
            assembly.objects.link(bpy.data.objects.new("Shoulder cuts",data))

    def skin(x,z):
        return 2.29+.016*sin(x*pi/.6)**2+.006*((z-.59)/.15)**2
    def panel(name,a,b,z0,z1,mat,offset,n):
        patch(name,[[(x,skin(x,z)-offset,z) for z in [z0+t*(z1-z0) for t in steps(12)]]
                    for x in [a+(b-a)*t for t in steps(n)]],mat,thickness=.009 if not offset else .001)
    panel("Conveyor wrap",-1.32,1.32,.44,.74,belt,0,180)
    for s in (-1,1):
        for i,m in enumerate((ivory,red,ivory)):
            a = .865+i*.126
            panel("Reflective end band",s*a,s*(a+.125),.447,.733,m,.006,12)
        # Turn the belt ends in behind the outer pair, providing a bolted return.
        patch("Belt end return", [[(s*(1.32+.177*sin(t)),2.299+.299*(1-cos(t)),z)
                                  for z in (.44,.74)] for t in [a*pi/2 for a in steps(28)]],
              belt,flip=s<0,thickness=.009)
    for x in (-1.274,-.60,0,.60,1.274):
        panel("Clamping strip",x-.031,x+.031,.451,.729,dark,.009,3)
        for z in (.49,.59,.69):
            bolt(x,skin(x,z)-.011,z)

    def abrasion(name, count, z0,z1, surface, mat):
        for _ in range(count):
            x0,z = rng.uniform(-1.29,1.03),rng.uniform(z0,z1)
            length = rng.uniform(.033,.345)
            rise = rng.uniform(-.012,.012)
            thick = rng.uniform(.0006,.0026)
            rows = []
            for t in steps(13):
                x = x0+length*t
                h = z+t*rise+rng.uniform(-.0009,.0009)
                d = thick*(.08+sin(pi*t))*rng.uniform(.35,1.5)
                rows.append([(x,surface(x,v),v) for v in (h-d,h+d)])
            patch(name,rows,mat)
    abrasion("Skid fibres",54,.469,.702,lambda x,z:skin(x,z)-.0053,fabric)

    # Pressed W-beam. Broad exposed crests pick up parallel contact scratches.
    profile = [(.204,.122),(.159,.129),(.142,.134),(.117,.158),(.106,.175),
               (.106,.211),(.119,.226),(.177,.259),(.181,.267),(.177,.275),
               (.119,.308),(.106,.323),(.106,.359),(.117,.376),(.142,.40),
               (.159,.405),(.204,.412)]
    def wave(x):
        return .0035*sin(6*x)+.009*math.exp(-((x+.44)/.28)**2)
    for a,b,overlap in ((-1.5,.57,0),(.46,1.5,.006)):
        patch("W-beam", [[(x,2+y+wave(x)-overlap,z) for y,z in profile]
                         for x in [a+t*(b-a) for t in steps(100)]],paint,thickness=.005,bevel=.0017)
    for x in (-1.21,.515,1.21):
        patch("Galvanized channel", [[(x+u,v,z) for u,v in
              [(-.055,2.284),(-.055,2.211),(.055,2.211),(.055,2.284)]] for z in (0,.413)],
              dark,smooth=False,thickness=.007,bevel=.002)
        for z in (.192,.341):
            bolt(x,2.101+wave(x)-(.006 if x>.46 else 0),z)
    for z in (.193,.341):
        abrasion("Steel rub",27,z-.005,z+.005,
                 lambda x,h:2.1025+wave(x)-(.006 if x>.46 else 0),scrape)
    return assembly
