"""Rebuild the original endurance shell with Blender --background --factory-startup --python-exit-code 1 --python tools/blender/CupCars/fun_cup.py.

The 2.410 m wheelbase and 1.740 m envelope use the European Fun Cup
homologation as a body reference. The UK running gear, pilot, lamps, livery
and removable hardware are assembled by RaceCar in metres. No photo textures.
"""
import json
import struct
from math import cos, sin, pi
from pathlib import Path

import bpy
from mathutils import Vector


ROOT = Path(__file__).resolve().parents[3]
TARGET = ROOT / "Assets/CupCars/FunCup.glb"
# Integer U islands are read before applying the game's projected paint.
PAINT, SEAL, SILL, STRIPE, PIN, GLASS, METAL, WING, END, BIB, LIP = range(11)
vertices, faces, roles = [], [], []


def steps(n):
    return [i/n for i in range(n+1)]


def mix(a, b, t):
    return a + (b-a)*t


def patch(rows, material, outward):
    """Local points are (right, distance aft, height). Share the rolled edges."""
    origin = len(vertices)
    span = len(rows[0])
    for row in rows:
        vertices.extend(Vector(p) for p in row)
    for j in range(len(rows)-1):
        for i in range(span-1):
            a = origin+j*span+i
            quad = (a, a+1, a+span+1, a+span)
            p, q, r, s = (vertices[k] for k in quad)
            normal = (r-p).cross(s-q)
            direction = outward(i,j) if callable(outward) else outward
            # Reflection in Blender Y reverses winding.
            faces.append(quad[::-1] if normal.dot(Vector(direction))>0 else quad)
            roles.append(material(i,j) if callable(material) else material)


def loft(stations, count=2):
    """Monotone Hermite spans avoid overshooting at the crown and beltline."""
    def tangent(a, b):
        return 2*a*b/(a+b) if a*b>0 else 0
    for i, (a, b) in enumerate(zip(stations, stations[1:])):
        prev, after = stations[max(0,i-1)], stations[min(len(stations)-1,i+2)]
        for t in steps(count)[:-1]:
            yield tuple(mix(x,y,t*t*(3-2*t)) + t*(1-t)*(
                (1-t)*tangent(x-u,y-x)-t*tangent(y-x,v-y))
                for u,x,y,v in zip(prev,a,b,after))
    yield stations[-1]


def hull():
    # Station, shoulder half-width, rolled waist, crown and lower return.
    # The narrow middle tub leaves real open wells for the rotating wheels.
    stations = [
        (-1.815,.228,.255,.300,.210), (-1.773,.291,.371,.430,.267),
        (-1.615,.376,.545,.642,.327), (-1.405,.432,.677,.759,.452),
        (-1.185,.503,.748,.815,.485), (-.954,.576,.809,.861,.485),
        (-.760,.645,.836,.882,.570), (-.696,.658,.847,.883,.641),
        (-.534,.663,.847,.849,.642), (.32,.663,.847,.849,.642),
        (.600,.662,.846,.854,.612), (.862,.657,.847,.857,.472),
        (1.208,.646,.845,.870,.464), (1.360,.614,.826,.866,.468),
        (1.529,.511,.691,.744,.439), (1.650,.433,.503,.566,.427),
        (1.695,.368,.325,.366,.366), (1.703,.332,.216,.239,.342)]
    for side in (-1,1):
        strips = []
        for d, w, edge, top, base in loft(stations):
            curve = [(base*.94,.103),(base,.173),(base,.52*edge+.092),
                     (mix(base,w,.74),edge*.80),(w,edge-.05),(w*.991,edge),
                     (w*.915,mix(top,edge,.49)),(w*.735,mix(top,edge,.20)),
                     (w*.43,mix(top,edge,.053)),(0,top)]
            strips.append([(side*x,d,h) for x,h in curve])
        patch(strips, PAINT, lambda i,j: (side,0,0) if i<5 else (0,0,1))
        # Form a separate rolled step below the door, pinstripe on the reveal.
        patch([[(side*x,d,h) for x,h in [(.56,.251),(.727,.225),(.803,.191),
              (.807,.177),(.815,.10),(.790,.076),(.49,.076)]]
              for d in (-.918,-.698,.561,.924)],
              lambda i,j: [PAINT,PAINT,PIN,STRIPE,SILL,SILL][i],
              lambda i,j:(0,0,1) if i<2 else (side,0,-.35))


def mudguards():
    # Concentric outer lips and deep inner returns wrap over the tyres.
    # A quarter-elliptic crown meets the narrow bonnet and rounded rear deck.
    for side in (-1,1):
        for end in (-1,1):
            rows = []
            angles = [pi*(i/24) for i in range(25)]
            for angle in [0,*angles,pi]:
                lower = not rows or len(rows)==len(angles)+1
                u, v = cos(angle), sin(angle)
                blend = .5+.5*end*u
                reach = mix(.58,.615 if end<0 else .504,blend)
                inner = mix(.49,.197 if end<0 else .296,blend)
                def p(x, radius, height, bottom=.105):
                    return (side*x,end*1.205+u*radius,bottom if lower else .288+height*v)
                rows.append([
                    p(.456,.343,.337), p(.828,.343,.337), p(.851,.351,.347),
                    p(.866,.382,.372), p(.869,.437,.420), p(.837,.488,.457),
                    p(.749,.531,.476), p(.644,reach*.97,.479),
                    p(inner,reach,.374), p(inner*.89,reach-.049,.241)])
            def normal(i,j):
                a = angles[min(j,len(angles)-1)]
                if i==0:
                    return (0,-cos(a),-sin(a))
                if i<4:
                    return (side,cos(a)*.35,sin(a)*.35)
                return (side*.2,cos(a),sin(a))
            patch(rows,lambda i,j: SEAL if not i else PAINT,normal)
            # Dark fibre liner spans the open well behind the steerable tyre.
            patch([[(side*.457,y,.099),(side*.457,y,z)] for x,y,z in
                   (r[0] for r in rows[1:-1])],SEAL,(side,0,0))


def canopy():
    # The same two rails form the window outlines, pillars and roof edges.
    def front(t): return -.713+.358*t**1.36
    def rear(t): return 1.382-.816*t**1.51
    def belt(t): return .649-.110*t**1.45
    def height(t): return .802+.483*t
    def quarter(t): return .077*(1-t)**2
    def roof_edge(u): return 1.285+.059*sin(pi*u)**.76
    loop = [0,.061,.092,.116,.28,.52,.70,.806,.84,.876,1]
    cross = [-1,-.925,-.884,-.839,-.70,-.47,-.25,0,.25,.47,.70,.839,.884,.925,1]
    for end,rail in ((-1,front),(1,rear)):
        rows = []
        for t in loop:
            row = []
            for u in cross:
                bow=1-u*u
                d = rail(t)+end*.041*bow*(1-t)
                h = height(t)+(.055+.021*t)*bow
                row.append((u*(belt(t)-(quarter(t) if end>0 else 0)),d,h))
            rows.append(row)
        def pane(i,j):
            margin=min(i,len(cross)-2-i)
            if j in (0,9) or margin==0: return PAINT
            if j in (1,8) or margin==1: return SEAL
            return SILL if j==7 and end<0 else GLASS
        patch(rows,pane,(0,end,1))
    for side in (-1,1):
        rows=[]
        for t in loop:
            a,b=front(t),rear(t)
            # A straight B post, with the quarter light following the rear arc.
            corner = .042*min(1,max(0,(t-.702)/.174))**2
            sections=[a,a+.05+corner,a+.068+corner,mix(a,.193,.38),mix(a,.193,.74),
                      .139-corner*.5,.154-corner*.5,.226+corner*.5,.242+corner*.5,
                      mix(.242,b,.34),mix(.242,b,.58),mix(.242,b,.76)-corner,
                      mix(.242,b,.79)-corner,b]
            row=[]
            for d in sections:
                k=(d-a)/(b-a)
                rise=(roof_edge(k)-1.285)*t*t
                row.append((side*(belt(t)+.011*sin(pi*k)-quarter(t)*k**6),d,height(t)+rise))
            rows.append(row)
        def side_glass(i,j):
            if j in (0,9) or i in (0,6,12): return PAINT
            if j in (1,8) or i in (1,5,7,11): return SEAL
            return GLASS
        patch(rows,side_glass,(side,0,.15))
    patch([[(u*(belt(1)+.011*sin(pi*k)),mix(front(1),rear(1),k),
             roof_edge(k)+(.076-.012*sin(pi*k))*(1-u*u))
            for u in cross] for k in steps(15)],PAINT,(0,0,1))
    # Forward-facing ram intake with a dark recess and rounded back.
    rows=[]
    for d,w,z in [( .08,.179,1.469),(.096,.180,1.472),(.19,.168,1.466),
                  (.31,.133,1.430),(.403,.068,1.376)]:
        rows.append([(w*u,d,z-(z-1.355)*abs(u)**5) for u in cross])
    patch(rows,lambda i,j: PIN if j==0 else PAINT,(0,0,1))
    patch([[(x,d,1.353) for x,d,h in rows[0]],rows[0]],SEAL,(0,-1,0))


def aero():
    # Raised splitter cheeks flow into the front wheel arches.
    for side in (-1,1):
        rows=[]
        for x,d,h in loft([(0,-1.842,.252),(.247,-1.842,.253),(.331,-1.827,.331),
                            (.584,-1.801,.378),(.765,-1.743,.383),(.852,-1.638,.30),
                            (.864,-1.579,.213)]):
            rows.append([(side*x,min(-1.557,d+.112),h),(side*x,min(-1.567,d+.049),h-.019),
                (side*x,d+.009,.135),(side*x,d,.102),(side*x,d-.043,.089),
                (side*x,d-.05,.067),(side*x,-1.58,.067)])
        patch(rows,lambda i,j:[BIB,BIB,BIB,END,LIP,LIP][i],
              lambda i,j:(0,-1,1) if i<=3 else (0,-1,-1))
    # Reverse-camber wing. Endplates, trusses and tail lamps are breakable.
    wing=[(1.686,1.243),(1.69,1.268),(1.719,1.274),(1.849,1.276),
          (1.946,1.301),(1.958,1.297),(1.945,1.279),(1.817,1.243),
          (1.736,1.231),(1.692,1.233),(1.686,1.243)]
    patch([[(x,d,h) for d,h in wing] for x in (-.765,-.36,0,.36,.765)],
          WING,lambda i,j:(0,0,1 if i<5 else -1))
    for side in (-1,1):
        patch([[(side*.768,d,h) for d,h in row] for row in (
            [(1.679,1.185),(1.710,1.164),(1.900,1.184),(1.958,1.194)],
            [(1.679,1.270),(1.710,1.287),(1.900,1.310),(1.958,1.318)])],
              END,(side,0,0))


bpy.ops.wm.read_factory_settings(use_empty=True)
hull()
mudguards()
canopy()
aero()
mesh=bpy.data.meshes.new("Endurance shell")
mesh.from_pydata([(x,-d,h) for x,d,h in vertices],[],faces)
assert not mesh.validate(), "Invalid shell topology"
mesh.update()
tags=mesh.uv_layers.new(name="Panel")
for poly,role in zip(mesh.polygons,roles,strict=True):
    poly.use_smooth=True
    for loop in poly.loop_indices:
        tags.data[loop].uv=(role,0)
car=bpy.data.objects.new("FunCup",mesh)
bpy.context.scene.collection.objects.link(car)
bpy.context.view_layer.objects.active=car
car.select_set(True)
bpy.ops.export_scene.gltf(filepath=str(TARGET),export_format="GLB",export_normals=True,
                          export_texcoords=True,export_materials="NONE",export_yup=True)
data=TARGET.read_bytes()
obj=json.loads(data[20:20+struct.unpack_from("<I",data,12)[0]])
part,=obj["meshes"][0]["primitives"]
assert "TEXCOORD_0" in part["attributes"] and len(obj["meshes"])==1
triangles=obj["accessors"][part["indices"]]["count"]//3
assert triangles<=8000
print(f"FunCup · {triangles} triangles · {len(data)} bytes")
