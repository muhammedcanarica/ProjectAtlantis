"""Shared character atlas, skinning and review helpers for ATL-D06.0.1."""

from math import cos, pi, sin
from pathlib import Path
import sys

import bpy
from mathutils import Vector
import numpy as np

SOURCE = Path(__file__).resolve().parent
ART = SOURCE.parent
PROJECT = ART.parents[1]
EXPORT = PROJECT / "Assets/Atlantis/Content/Characters"
RENDERS = ART / "Renders"
sys.path.insert(0, str(ART.parent / "Creatures/Source"))
from creature_pipeline import area, band, color, point_at, smooth, spline, write_png

TAU = pi * 2
SIZE = 2048
TILE = 256
PAD = 8
PALETTE = {
    "Skin": "B97650", "Face": "B97650", "Ear": "B96E52", "Lip": "8F4639",
    "Hair": "35201A", "Braid": "492C20", "LavenderHair": "483026", "Brow": "311D1B",
    "Teal": "376D6B", "TealKey": "447977", "TealWave": "518B85",
    "Cream": "DCC6A5", "CreamKey": "DDC8A4", "CreamWave": "DDC8A4",
    "Rose": "C9867A", "Gold": "D9AE5F", "Lavender": "8A86C2",
    "Leather": "704D40", "Shell": "F1D9BF", "Pearl": "E6E4D3", "SeaBead": "82BDBC",
    "White": "EEE1CF", "Iris": "391F15", "Pupil": "24130D", "Glint": "FFF5E4",
    "Mouth": "5B282C", "Tongue": "D67575", "Star": "FFD274",
    "Wrap": "AB9F91", "DarkTeal": "315B5D", "Sole": "54362D", "Coral": "D8978B",
    "Forearm": "B97650", "CreamSpiral": "D6B588", "SeaHair": "40302A",
}
CHART = {key: i for i, key in enumerate(PALETTE)}


def rgb(hex_color):
    return tuple(int(hex_color[i:i+2], 16) / 255 for i in (0, 2, 4))


def atlas_uv(chart, u, v):
    row, col = divmod(CHART[chart], 8)
    return ((col*TILE + PAD + u*(TILE-2*PAD))/SIZE,
            (row*TILE + PAD + v*(TILE-2*PAD))/SIZE)


def stroke(u, v, path, width):
    distance = np.full_like(u, 10.)
    for (ax, ay), (bx, by) in zip(path, path[1:]):
        dx, dy = bx-ax, by-ay
        t = np.clip(((u-ax)*dx + (v-ay)*dy) / (dx*dx + dy*dy), 0, 1)
        distance = np.minimum(distance, np.hypot(u-ax-t*dx, v-ay-t*dy))
    return 1-smooth(width*.45, width, distance)


def spiral(u, v, x, y, radius, mirror=1):
    path = [(x + mirror*radius*(1-.77*t)*cos(5.5*t+.2),
             y + radius*(1-.77*t)*sin(5.5*t+.2))
            for t in np.linspace(0, 1, 22)]
    return stroke(u, v, path, radius*.16)


def make_atlas(female):
    # TintMask RGB encodes skin, hair, and cloth. PatternMask and Emission are separate.
    labels = ("BaseColor", "Normal", "Roughness", "Emission", "TintMask", "PatternMask")
    maps = {label:np.zeros((SIZE, SIZE, 3), np.uint8) for label in labels}
    maps["Normal"][:] = (128, 128, 255)
    maps["Roughness"][:] = 160
    axis = (np.arange(TILE, dtype=np.float32) + .5 - PAD) / (TILE-2*PAD)
    u, v = np.meshgrid(np.clip(axis, 0, 1), np.clip(axis, 0, 1))
    grain = np.sin(173*u+39*v)*np.cos(73*v-16*u) + .45*np.sin(247*v+295*u)
    for key, index in CHART.items():
        tint = ((1, 0, 0) if key in ("Skin", "Face", "Ear", "Forearm") else
                (0, 1, 0) if key in ("Hair", "Braid", "LavenderHair", "SeaHair", "Brow") else
                (0, 0, 1) if key in ("Teal", "TealKey", "TealWave", "Cream", "CreamKey",
                                     "CreamWave", "CreamSpiral", "Rose", "Lavender",
                                     "DarkTeal", "Wrap") else (0, 0, 0))
        skin = "C0845F" if female else "B97650"
        hex_color = skin if key in ("Skin", "Face", "Forearm") else PALETTE[key]
        base = np.broadcast_to(rgb(hex_color), (*u.shape, 3)).copy()
        relief = grain*.075
        rough = np.full_like(u, .66)
        emissive = np.zeros_like(u)
        pattern = np.zeros_like(u)
        if key == "Face":
            cheek = np.maximum(*(np.exp(-((u-x)/.13)**2-((v-.365)/.115)**2) for x in (.22, .78)))
            base = color(base, rgb("CA745B"), cheek*.57)
            nose = np.exp(-((u-.5)/.085)**2-((v-.333)/.065)**2)
            base = color(base, rgb("CC8058"), nose*.46)
            for x, sign in ((.205, 1), (.795, -1)):
                emissive = np.maximum(emissive, spiral(u, v, x, .332, .055, sign))
                curve = [(x-sign*.067,.275),(x-sign*.087,.326),
                         (x-sign*.075,.370),(x-sign*.058,.381)]
                emissive = np.maximum(emissive, stroke(u,v,curve,.009))
                for dx, dy, radius in ((.058,.052,.008), (.084,.042,.006), (.111,.020,.006),
                                        (.05,.092,.006), (-.016,-.079,.009)):
                    dot = 1-smooth(radius*.55, radius, np.hypot(u-x-sign*dx, v-.35-dy))
                    base = color(base, rgb("AC6052"), dot*.45)
        if key == "Ear":
            edge = smooth(.58, .97, np.hypot((u-.42)*1.6, (v-.5)*1.75))
            base = color(base, rgb(skin), edge)
            base = color(base, rgb("C6917A"), .45*band(.43,.29,u)*band(.50,.28,v))
            emissive = np.maximum(spiral(u,v,.37,.51,.17),
                                  stroke(u,v,[(.53,.35),(.62,.46),(.74,.53),(.80,.54)], .023))
        if key == "Forearm":
            compressed_v = (v-.65)*1.8+.65
            mark = spiral(u,compressed_v,.25,.65,.085)
            stem = stroke(u,compressed_v,[(.17,.545),(.154,.622),(.173,.690)],.008)
            emissive = .49*np.maximum(mark,stem)
        if key in ("Hair", "Braid", "LavenderHair", "SeaHair"):
            groove = np.sin(TAU*(u*(11 if key == "Hair" else 6)+v*2.4))*.5+.5
            sheen = np.sin(TAU*(u+v*.19))*.5+.5
            base = color(base, rgb("80472D"), .08 + .17*sheen + .19*groove)
            if key in ("LavenderHair","SeaHair"):
                hue = "A17C9A" if key=="LavenderHair" else "759D9D"
                stripe = band(.32+.05*np.sin(TAU*v),.13,u)
                base = color(base, rgb(hue), stripe*(.40+.12*groove))
            relief += groove*.32
        if key == "CreamSpiral":
            ornament = spiral((u*3)%1,v,.49,.55,.26)
            pattern = ornament*.75+band(.88,.024,v)*.25
            base = color(base, rgb("B98948"),pattern*.55)
            relief += pattern*.15
        if key.endswith(("Key", "Wave")):
            inset = smooth(.049,.073,v)*(1-smooth(.927,.951,v))
            rule = band(.14,.021,v)+band(.86,.021,v)
            s = (u*4) % 1
            if key.endswith("Key"):
                maze = []
                for offset in (-1, 0, 1):
                    maze.append(stroke(s, v, [(offset+x,y) for x,y in (
                        (-.21,.30),(.87,.30),(.87,.70),(.14,.70),(.14,.46),(.60,.46),(.60,.57))], .043))
                motif = np.maximum.reduce(maze)
            else:
                motif = np.maximum(spiral(s, v, .57,.52,.24),
                    stroke(s,v,[(0,.32),(.20,.34),(.31,.50),(.37,.61),(.50,.72)], .041))
            pattern = np.clip(motif + rule, 0, 1)
            base = color(np.broadcast_to(rgb("D9AE5F"), base.shape), base, inset)
            base = color(base, rgb("E1B673" if key.startswith("Teal") else "4D8982"), pattern*.96)
            relief += pattern*.6
        if key == "Shell":
            ridges = np.cos(TAU*u*6)*.5+.5
            base = color(base, rgb("CF9E88"), ridges*.22 + band(.86,.14,v)*.10)
            relief += ridges*.46
        if key == "Iris":
            ray = np.sin(TAU*u*23+v*23)*.5+.5
            base = color(base, rgb("77472F"), (.24+.16*ray)*band(.64,.40,v))
            base = color(base, rgb("32211A"), smooth(.83,1,v)*.70)
            rough[:] = .83
        if key in ("Pupil","White","Glint"):
            rough[:] = .80
        if key in ("Pearl", "SeaBead", "Gold", "Star"):
            rough[:] = .33
        base = color(base, rgb("724D4B"), (grain+1.45)*.008)
        base = color(base, rgb("AEDED2"), emissive*.88)
        dy, dx = np.gradient(relief)
        normal = np.stack((-dx*2.8, -dy*2.8, np.ones_like(u)), axis=-1)
        normal = normal/np.linalg.norm(normal, axis=-1, keepdims=True)*.5+.5
        row, col = divmod(index, 8)
        tile = np.s_[row*TILE:(row+1)*TILE, col*TILE:(col+1)*TILE]
        for label, data in zip(labels, (base, normal, rough[...,None], emissive[...,None],
                                        tint, pattern[...,None])):
            maps[label][tile] = (np.clip(data,0,1)*255+.5).astype(np.uint8) if isinstance(data,np.ndarray) else np.array(data)*255
    name = "Atlantean_" + ("Female" if female else "Male")
    mat = bpy.data.materials.new(name + "_Atlas")
    mat.use_nodes = True
    nodes, links = mat.node_tree.nodes, mat.node_tree.links
    shader = nodes.get("Principled BSDF")
    shader.inputs["Specular IOR Level"].default_value = .21
    shader.inputs["Subsurface Weight"].default_value = .017
    shader.inputs["Subsurface Scale"].default_value = .025
    shader.inputs["Emission Color"].default_value = (.24,.87,.77,1)
    shader.inputs["Emission Strength"].default_value = .38
    for i, (label, pixels) in enumerate(maps.items()):
        filename = f"{name}_{label}.png"
        write_png(EXPORT / filename, pixels)
        node = nodes.new("ShaderNodeTexImage")
        node.name = node.label = label
        node.location = (-690, 390-i*260)
        node.image = bpy.data.images.load(str(EXPORT / filename))
        node.image.colorspace_settings.name = "sRGB" if label == "BaseColor" else "Non-Color"
        node.image.pack()
        node.image.filepath = "//../../../Assets/Atlantis/Content/Characters/" + filename
        for packed in node.image.packed_files:
            packed.filepath = node.image.filepath
        if label == "Normal":
            normal = nodes.new("ShaderNodeNormalMap")
            normal.inputs["Strength"].default_value = .44
            links.new(node.outputs["Color"], normal.inputs["Color"])
            links.new(normal.outputs["Normal"], shader.inputs["Normal"])
        elif label in ("BaseColor", "Roughness"):
            links.new(node.outputs["Color"], shader.inputs["Base Color" if label == "BaseColor" else label])
        elif label == "Emission":
            strength = nodes.new("ShaderNodeMath")
            strength.operation = "MULTIPLY"
            strength.inputs[1].default_value = .38
            links.new(node.outputs["Color"], strength.inputs[0])
            links.new(strength.outputs[0], shader.inputs["Emission Strength"])
    return mat


class Surface:
    """A collection of UV quad cages sharing one material and one skin."""
    def __init__(self):
        self.vertices, self.faces, self.uvs, self.weights, self.transforms = [], [], [], [], []

    def grid(self, rings, chart, weights, *, wrap=True, caps=True, uv=None, morph=None, reverse=False):
        rows, columns = len(rings), len(rings[0])
        first = len(self.vertices)
        width = columns if wrap else columns-1
        for j, ring in enumerate(rings):
            for i, point in enumerate(ring):
                u, v = i/width, j/(rows-1)
                self.vertices.append(tuple(point))
                self.weights.append({weights: 1.} if isinstance(weights, str) else weights(u,v,point))
                self.transforms.append((morph, u, v))
        for j in range(rows-1):
            for i in range(width):
                coords = ((i,j), (i+1,j), (i+1,j+1), (i,j+1))
                if reverse:
                    coords = coords[::-1]
                self.faces.append(tuple(first+y*columns+x%columns for x,y in coords))
                mapped = (uv(x/width,y/(rows-1),rings[y][x%columns]) if uv else
                          (x/width,y/(rows-1)) for x,y in coords)
                self.uvs.append(tuple(atlas_uv(chart,*item) for item in mapped))
        if wrap and caps:
            for row, backwards in ((0,not reverse),(rows-1,reverse)):
                point = sum((Vector(p) for p in rings[row]),Vector())/columns
                center = len(self.vertices)
                self.vertices.append(tuple(point))
                self.weights.append({weights:1.} if isinstance(weights,str) else weights(.5,row/(rows-1),point))
                self.transforms.append((morph,.5,row/(rows-1)))
                for i in range(columns):
                    face = (center,first+row*columns+(i+1)%columns, first+row*columns+i)
                    self.faces.append(face if backwards else face[::-1])
                    self.uvs.append((atlas_uv(chart,.5,row/(rows-1)), atlas_uv(chart,(i+1)/width,row/(rows-1)),
                                     atlas_uv(chart,i/width,row/(rows-1))))

    def object(self, name, material, rig, morphs=(), socket=None):
        mesh = bpy.data.meshes.new(name)
        mesh.from_pydata(self.vertices, [], self.faces)
        mesh.update()
        uv = mesh.uv_layers.new(name="Atlas")
        for polygon, coords in zip(mesh.polygons, self.uvs):
            polygon.use_smooth = True
            for i, xy in zip(polygon.loop_indices, coords):
                uv.uv[i].vector = xy
        obj = bpy.data.objects.new(name, mesh)
        bpy.context.collection.objects.link(obj)
        mesh.materials.append(material)
        obj.parent = rig
        if socket:
            obj.parent_type, obj.parent_bone = "BONE", socket
            bpy.context.view_layer.update()
            obj.matrix_parent_inverse = obj.matrix_world.inverted()
        else:
            modifier = obj.modifiers.new("Shared character skin", "ARMATURE")
            modifier.object = rig
            modifier.use_deform_preserve_volume = True
            groups = {}
            for index, weights in enumerate(self.weights):
                total = sum(weights.values())
                for bone, weight in weights.items():
                    if weight <= 0:
                        continue
                    if bone not in groups:
                        groups[bone] = obj.vertex_groups.new(name=bone)
                    groups[bone].add([index], weight/total, "REPLACE")
        if morphs:
            obj.shape_key_add(name="Basis", from_mix=False)
            for name in morphs:
                coords = []
                for point, (transform,u,v) in zip(self.vertices,self.transforms):
                    coords.extend(transform(name, Vector(point),u,v) if transform else point)
                obj.shape_key_add(name=name, from_mix=False).points.foreach_set("co", coords)
        mesh.calc_loop_triangles()
        return obj


def tube(surface, cage, chart, weights, *, sides=10, steps=3, orient=(0,-1,0),
         morph=None, uv=None, flutes=0):
    """Sweep an elliptical cross-section through a smoothed centerline cage."""
    samples = list(spline(cage,steps))
    rings = []
    for i,(x,y,z,width,depth) in enumerate(samples):
        center = Vector((x,y,z))
        tangent = Vector(samples[min(i+1,len(samples)-1)][:3])-Vector(samples[max(i-1,0)][:3])
        tangent.normalize()
        lateral = Vector(orient).cross(tangent).normalized()
        if lateral.length < .1:
            lateral = Vector((1,0,0)).cross(tangent).normalized()
        across = tangent.cross(lateral)
        ring = []
        for j in range(sides):
            angle = j*TAU/sides
            ridge = 1 + flutes*cos(3*angle - i*.46)
            ring.append(center + ridge*(lateral*cos(angle)*max(.0002,width)+across*sin(angle)*max(.0002,depth)))
        rings.append(ring)
    surface.grid(rings,chart,weights,uv=uv,morph=morph)


def orb(surface, center, scale, chart, weight, *, segments=16, rows=10, morph=None,
        angle=0):
    rings = []
    for i in range(rows+1):
        lat = pi*(.002 + .996*i/rows)
        row = []
        for j in range(segments):
            lon = j*TAU/segments
            x = scale[0]*sin(lat)*sin(lon)
            z = -scale[2]*cos(lat)
            row.append((center[0]+x*cos(angle)-z*sin(angle),
                        center[1]-scale[1]*sin(lat)*cos(lon),
                        center[2]+z*cos(angle)+x*sin(angle)))
        rings.append(row)
    surface.grid(rings,chart,weight,morph=morph)


def joint(a, b, at, width):
    def weights(u,v,p):
        w = float(smooth(at-width,at+width,v))
        return {a:1-w,b:w}
    return weights


def export_fbx(filename, rig, objects, *, animation=False, expressions=False):
    bpy.ops.object.select_all(action="DESELECT")
    for obj in (rig,*objects):
        obj.select_set(True)
    bpy.context.view_layer.objects.active = rig
    bpy.ops.export_scene.fbx(filepath=str(EXPORT / filename), use_selection=True,
        object_types={"MESH","ARMATURE"}, global_scale=1, apply_unit_scale=True,
        apply_scale_options="FBX_SCALE_UNITS", axis_forward="-Z", axis_up="Y",
        bake_space_transform=False, use_mesh_modifiers=False, mesh_smooth_type="FACE",
        use_tspace=True, add_leaf_bones=False, armature_nodetype="NULL",
        bake_anim=animation or expressions, bake_anim_use_all_bones=True,
        bake_anim_use_nla_strips=expressions, bake_anim_use_all_actions=animation,
        bake_anim_force_startend_keying=True, bake_anim_step=1, bake_anim_simplify_factor=0,
        path_mode="STRIP")

