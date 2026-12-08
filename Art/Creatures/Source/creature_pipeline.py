"""Geometry, atlas, animation and studio tools shared by the two Atlantis creatures."""

import argparse
from math import cos, pi, sin
from pathlib import Path
import shutil
import struct
import sys
import zlib

import bmesh
import bpy
from mathutils import Vector
import numpy as np


TAU = 2 * pi
ATLAS_SIZE = 2048
TILE = ATLAS_SIZE // 4
GUTTER = 12
SOURCE = Path(__file__).resolve().parent
ART = SOURCE.parent
PROJECT = ART.parents[1]


def smooth(low, high, value):
    t = np.clip((value - low) / (high - low), 0, 1)
    return t * t * (3 - 2 * t)


def band(center, width, value):
    return np.exp(-((value - center) / width) ** 2)


def color(a, b, amount):
    return np.array(a) + (np.array(b) - a) * np.asarray(amount)[..., None]


def flecks(u, v, columns, rows, density):
    """Periodic staggered spots with deterministic per-cell size and placement."""
    row = np.floor(v * rows)
    x = u * columns + (row % 2) * .5
    cell = np.floor(x) % columns
    variation = np.mod(np.sin(cell * 12.9898 + row * 72.233) * 43758.5453, 1)
    dx = x % 1 - (.33 + variation * .3)
    dy = v * rows % 1 - (.62 - variation * .25)
    return (1 - smooth(.05, .18 + variation * .13, np.hypot(dx, dy))) * (variation < density)


def eye_paint(u, v):
    # A front-polar chart. Longitude wraps around the iris and pupil.
    iris = smooth(.55, .62, v)
    ray = .65 + .23 * np.sin(31 * TAU * u + v * 18) + .12 * np.sin(53 * TAU * u)
    aqua = color((.10, .34, .35), (.47, .87, .74), ray)
    aqua = color(aqua, (.030, .13, .16), band(.603, .029, v) * .87)
    base = color((.76, .82, .67), (.98, .96, .80), smooth(.20, .57, v))
    base = color(base, aqua, iris)
    base = color(base, (.018, .046, .063), smooth(.71, .755, v))
    return base, np.zeros_like(u), .22 + .13 * (1 - iris)


def write_png(path, pixels):
    """Write an exact 8-bit RGB atlas without color management altering data maps."""
    height, width, _ = pixels.shape

    def chunk(tag, data):
        return struct.pack(">I", len(data)) + tag + data + struct.pack(">I", zlib.crc32(tag + data))

    rows = b"".join(b"\0" + row.tobytes() for row in pixels[::-1])
    path.write_bytes(
        b"\x89PNG\r\n\x1a\n"
        + chunk(b"IHDR", struct.pack(">IIBBBBB", width, height, 8, 2, 0, 0, 0))
        + chunk(b"IDAT", zlib.compress(rows, 6))
        + chunk(b"IEND", b"")
    )


def make_atlas(name, folder, charts):
    """Paint a new atlas set or load the existing set when charts is None."""
    defaults = {"BaseColor": (47, 51, 55), "Normal": (128, 128, 255), "Roughness": (128, 128, 128)}
    maps = {label: np.full((ATLAS_SIZE, ATLAS_SIZE, 3), rgb, dtype=np.uint8)
            for label, rgb in defaults.items()} if charts is not None else {}
    for index, painter in (charts or {}).items():
        col, row, width, height, wrap = chart_bounds(index)
        u = (np.arange(width, dtype=np.float32) + .5 - GUTTER) / (width - 2 * GUTTER)
        v = (np.arange(height, dtype=np.float32) + .5 - GUTTER) / (height - 2 * GUTTER)
        u, v = np.meshgrid(u % 1 if wrap == "U" else np.clip(u, 0, 1),
                           v % 1 if wrap == "V" else np.clip(v, 0, 1))
        base, relief, roughness = painter(u, v)
        dy, dx = np.gradient(relief)
        normal = np.stack((-dx * 15, -dy * 15, np.ones_like(u)), axis=-1)
        normal = normal / np.linalg.norm(normal, axis=-1, keepdims=True) * .5 + .5
        for label, pixels in (("BaseColor", base), ("Normal", normal),
                              ("Roughness", np.broadcast_to(roughness, u.shape)[..., None])):
            maps[label][row:row+height, col:col+width] = (
                np.clip(pixels, 0, 1) * 255 + .5).astype(np.uint8)

    material = bpy.data.materials.new(name + "_Skin")
    material.use_nodes = True
    nodes = material.node_tree.nodes
    links = material.node_tree.links
    bsdf = nodes.get("Principled BSDF")
    bsdf.location = (200, 220)
    bsdf.inputs["Coat Weight"].default_value = .10
    bsdf.inputs["Coat Roughness"].default_value = .28
    nodes.get("Material Output").location = (540, 220)
    for index, label in enumerate(defaults):
        filename = name + "_" + label + ".png"
        source_path = SOURCE / "textures" / filename
        if charts is not None:
            write_png(source_path, maps[label])
            shutil.copyfile(source_path, folder / filename)
        tex = nodes.new("ShaderNodeTexImage")
        tex.label = label
        tex.location = (-560, 260 - index * 290)
        tex.image = bpy.data.images.load(str(source_path))
        tex.image.colorspace_settings.name = "sRGB" if label == "BaseColor" else "Non-Color"
        tex.image.pack()
        tex.image.filepath = "//textures/" + filename
        for packed in tex.image.packed_files:
            packed.filepath = tex.image.filepath
        if label == "Normal":
            normal = nodes.new("ShaderNodeNormalMap")
            normal.location = (-210, -60)
            normal.inputs["Strength"].default_value = .65
            links.new(tex.outputs["Color"], normal.inputs["Color"])
            links.new(normal.outputs["Normal"], bsdf.inputs["Normal"])
        else:
            links.new(tex.outputs["Color"], bsdf.inputs["Base Color" if index == 0 else label])
    return material


def chart_bounds(chart):
    if isinstance(chart, int):
        row, col = divmod(chart, 4)
        return col*TILE, row*TILE, TILE, TILE, "U"
    col, row, width, height, wrap = chart
    return col*TILE, row*TILE, width*TILE, height*TILE, wrap


def spline(sections, steps):
    """Sample a Catmull–Rom cage, keeping the original section locations."""
    values = [Vector(section) if len(section) <= 4 else np.array(section) for section in sections]
    for i in range(len(values) - 1):
        a, b, c, d = (values[min(max(j, 0), len(values)-1)] for j in (i-1, i, i+1, i+2))
        for step in range(steps):
            t = step / steps
            yield .5 * (2*b + (c-a)*t + (2*a-5*b+4*c-d)*t*t + (3*b-a-3*c+d)*t*t*t)
    yield values[-1]


def chain_weights(names, joints, blend=.13):
    def weights(v, _u):
        for i, joint in enumerate(joints):
            if v <= joint + blend:
                w = float(smooth(joint - blend, joint + blend, v))
                return {names[i]: 1 - w, names[i + 1]: w}
        return {names[-1]: 1}
    return weights


class Creature:
    def __init__(self, name, level):
        self.name = name
        self.level = level
        self.vertices, self.faces, self.uv, self.weights = [], [], [], []
        self.bones = {}
        self.sockets = set()

    def bone(self, name, head, tail, parent=None, roll_up=None):
        self.bones[name] = (head, tail, parent, roll_up)
        return name

    def rider_seat(self, chart, centre, radii, parent):
        """Loft a shallow pad with a raised rim around its seating surface."""
        x, y, z = centre
        width, length = radii
        profile = list(spline([
            (.07, -.025), (.55, -.023), (.88, -.015), (1, -.003),
            (.97, .010), (.83, .014), (.64, .008), (.39, .001), (.026, 0),
        ], 3))

        def shape(row, angle, _v):
            radius, height = profile[row]
            bolster = max(0, -sin(angle)) * .006 * float(band(.91, .28, radius))
            return x + radius*width*cos(angle), y + radius*length*sin(angle), z + height + bolster

        self.surface(chart, 36, len(profile), shape, parent)
        self.socket("Seat", centre, parent)

    def socket(self, name, position, parent, forward=(0, 1, 0), up=(0, 0, 1)):
        tail = Vector(position) + .020 * Vector(forward)
        self.bone(name, position, tail, parent, up)
        self.sockets.add(name)

    def rescale(self, size, floor_offset=0):
        self.vertices = [tuple(size * value for value in point) for point in self.vertices]
        for name, (head, tail, parent, roll_up) in self.bones.items():
            if name != "Grip":
                self.bones[name] = (size * Vector(head), size * Vector(tail), parent, roll_up)
        if floor_offset:
            lift = Vector((0, 0, floor_offset))
            self.vertices = [(x, y, z + floor_offset) for x, y, z in self.vertices]
            for name, (head, tail, parent, roll_up) in self.bones.items():
                if name != "Grip":
                    self.bones[name] = (head + lift, tail + lift, parent, roll_up)

    def surface(self, chart, sides, rows, shape, weights, uv_map=None):
        """Build a ring loft with a sewn UV seam and pole fans at the ends."""
        start = len(self.vertices)
        if isinstance(weights, str):
            bone = weights
            weights = lambda _v, _u: {bone: 1}
        for row in range(rows):
            for col in range(sides):
                v, u = row / (rows - 1), col / sides
                self.vertices.append(tuple(shape(row, u * TAU, v)))
                self.weights.append(weights(v, u))

        x, y, width, height, _ = chart_bounds(chart)

        def face(indices, corners):
            self.faces.append(indices)
            if uv_map:
                corners = [uv_map(u, v) for u, v in corners]
            self.uv.append([
                ((x + GUTTER + u * (width - 2 * GUTTER)) / ATLAS_SIZE,
                 (y + GUTTER + v * (height - 2 * GUTTER)) / ATLAS_SIZE)
                for u, v in corners])

        for row in range(rows - 1):
            low, high = row / (rows - 1), (row + 1) / (rows - 1)
            for col in range(sides):
                i = start + row * sides + col
                j = start + row * sides + (col + 1) % sides
                a, b = col / sides, (col + 1) / sides
                face((i, j, j + sides, i + sides), ((a, low), (b, low), (b, high), (a, high)))
        for row, end in ((0, 0.), (rows - 1, 1.)):
            ring = start + row * sides
            step = .32 / (rows - 1) * (1 if row == 0 else -1)
            points = [Vector(point) for point in self.vertices[ring:ring+sides]]
            pole = len(self.vertices)
            self.vertices.append(tuple(sum(points, Vector()) / sides))
            self.weights.append(weights(end, .5))
            for col in range(sides):
                a, b = col / sides, (col + 1) / sides
                face((ring+col, ring+(col+1) % sides, pole),
                     ((a, end), (b, end), ((a+b)*.5, end+step)))

    def tube(self, chart, sides, sections, weights, steps=3, across=(1, 0, 0), sculpt=None):
        """Sweep interpolated elliptical profiles along an anatomical centerline."""
        rings = list(spline(sections, steps))
        frames = []
        for i, section in enumerate(rings):
            center = Vector(section[:3])
            tangent = Vector(rings[min(i+1, len(rings)-1)][:3]) - Vector(rings[max(i-1, 0)][:3])
            tangent.normalize()
            lateral = Vector(across)
            lateral = (lateral - tangent * lateral.dot(tangent)).normalized()
            frames.append((center, lateral, lateral.cross(tangent), max(.00025, section[3]),
                           max(.00025, section[4])))

        def shape(i, angle, v):
            center, lateral, vertical, width, height = frames[i]
            scale = 1 if sculpt is None else sculpt(angle, v)
            return center + scale * (lateral * (cos(angle) * width) + vertical * (sin(angle) * height))

        self.surface(chart, sides, len(rings), shape, weights)

    def eye(self, center, radii, stalk, blink):
        """Fixed globe and orbital cup with a hinged upper lid wrapped around the eye."""
        x, y, z = center
        rx, r = radii

        def globe(_i, angle, v):
            latitude = pi * (.994 * v + .003)
            return (x + rx * sin(latitude) * cos(angle),
                    y - r * cos(latitude),
                    z + r * sin(latitude) * sin(angle))

        def socket(_i, angle, v):
            latitude = .012 + v * (1.59 - .28*sin(angle))
            thickness = .00085 + .00165*float(band(.92, .15, v))
            return (x + (rx + thickness)*sin(latitude)*cos(angle),
                    y - (r + thickness)*cos(latitude),
                    z + (r + thickness)*sin(latitude)*sin(angle))

        def lid(_i, angle, v):
            sideways = 2*v - 1
            span = (.999 - sideways*sideways) ** .5 if abs(sideways) < .999 else .042
            # Each ring traces a thin closed section of the eyelid from rim to back.
            theta = -.70 + 1.39*cos(angle)
            radius = (r + .0025 + .0016*sin(angle)) * span
            return (x + (rx + .0021)*sideways*.997, y + radius*sin(theta), z + radius*cos(theta))

        self.surface(2, 24, 16, globe, stalk)
        self.surface(6, 24, 10, socket, stalk)
        self.surface(6, 20, 14, lid, blink)

    def assemble(self, material):
        data = bpy.data.armatures.new(self.name)
        rig = bpy.data.objects.new(self.name, data)
        bpy.context.collection.objects.link(rig)
        bpy.context.view_layer.objects.active = rig
        rig.select_set(True)
        rig.show_in_front = True
        bpy.ops.object.mode_set(mode="EDIT")
        for name, (head, tail, parent, roll_up) in self.bones.items():
            bone = data.edit_bones.new(name)
            bone.head, bone.tail = head, tail
            bone.use_deform = name not in self.sockets
            if parent:
                bone.parent = data.edit_bones[parent]
            if roll_up:
                bone.align_roll(Vector(roll_up))
        bpy.ops.object.mode_set(mode="OBJECT")
        data.display_type = "STICK"
        mesh_data = bpy.data.meshes.new(self.name + "_Geometry")
        mesh_data.from_pydata(self.vertices, [], self.faces)
        mesh_data.update()
        uv = mesh_data.uv_layers.new(name="Atlas")
        for polygon, corners in zip(mesh_data.polygons, self.uv):
            for loop, coordinates in zip(polygon.loop_indices, corners):
                uv.data[loop].uv = coordinates
            polygon.use_smooth = True
        bm = bmesh.new()
        bm.from_mesh(mesh_data)
        bmesh.ops.recalc_face_normals(bm, faces=list(bm.faces))
        assert all(edge.is_manifold for edge in bm.edges), "Open or non-manifold component"
        assert all(face.calc_area() > 1e-13 for face in bm.faces), "Degenerate mesh face"
        bm.to_mesh(mesh_data)
        bm.free()
        mesh = bpy.data.objects.new(self.name + "_Mesh", mesh_data)
        bpy.context.collection.objects.link(mesh)
        mesh.data.materials.append(material)
        mesh.parent = rig
        deform = mesh.modifiers.new("Skin", "ARMATURE")
        deform.object = rig
        groups = {name: mesh.vertex_groups.new(name=name) for name in self.bones if name not in self.sockets}
        for i, influences in enumerate(self.weights):
            assert abs(sum(influences.values()) - 1) < .00001
            for name, weight in influences.items():
                if weight > .00001:
                    groups[name].add([i], weight, "REPLACE")
        mesh_data.calc_loop_triangles()
        budget = (15000, 22000, 22000, 30000, 40000)[self.level-1]
        assert 5000 <= len(mesh_data.loop_triangles) <= budget, len(mesh_data.loop_triangles)
        assert len(mesh.data.materials) == 1 and len(mesh.data.uv_layers) == 1
        assert self.level != 5 or len(rig.data.bones) <= 60
        return rig, mesh


def make_action(rig, name, end, sample, markers=()):
    action = bpy.data.actions.new(name)
    action.use_fake_user = True
    action.use_frame_range = True
    action.frame_start, action.frame_end = 1, end
    animation = rig.animation_data_create()
    animation.action = action
    slot = action.slots.new("OBJECT", rig.name)
    animation.action_slot = slot
    for label, frame in markers:
        action.pose_markers.new(label).frame = frame
    for frame in range(1, end + 1):
        poses = sample(frame)
        assert "Grip" not in poses, "The grip is a stationary root"
        for bone in rig.pose.bones:
            if not bone.bone.use_deform:
                continue
            rotation, translation, scale = poses.get(bone.name, ((0, 0, 0), (0, 0, 0), (1, 1, 1)))
            bone.rotation_mode = "XYZ"
            bone.rotation_euler = tuple(angle * pi / 180 for angle in rotation)
            bone.location = translation
            bone.scale = scale
            bone.keyframe_insert("rotation_euler", frame=frame, group=bone.name)
            bone.keyframe_insert("location", frame=frame, group=bone.name)
            bone.keyframe_insert("scale", frame=frame, group=bone.name)
    return action


def curve(frame, keys):
    """Smooth, exactly timed pose envelopes."""
    for (start, before), (end, after) in zip(keys, keys[1:]):
        if frame <= end:
            return before + (after - before) * float(smooth(start, end, frame))
    return keys[-1][1]


def set_pose(rig, action, frame):
    rig.animation_data.action = action
    rig.animation_data.action_slot = action.slots[0]
    bpy.context.scene.frame_set(frame)


def point_at(obj, target):
    obj.rotation_euler = (Vector(target) - obj.location).to_track_quat("-Z", "Y").to_euler()


def area(name, location, target, energy, size, tint, collection):
    light = bpy.data.lights.new(name, "AREA")
    light.energy, light.shape, light.size, light.color = energy, "DISK", size, tint
    obj = bpy.data.objects.new(name, light)
    collection.objects.link(obj)
    obj.location = location
    point_at(obj, target)


def studio(target, floor_z):
    scene = bpy.context.scene
    stage = bpy.data.collections.new("Review studio")
    scene.collection.children.link(stage)
    floor_data = bpy.data.meshes.new("Backdrop")
    floor_data.from_pydata([(-200, -200, floor_z), (200, -200, floor_z),
                            (200, 200, floor_z), (-200, 200, floor_z)], [], [(0, 1, 2, 3)])
    floor = bpy.data.objects.new("Backdrop", floor_data)
    stage.objects.link(floor)
    material = bpy.data.materials.new("Lagoon backdrop")
    material.use_nodes = True
    nodes = material.node_tree.nodes
    links = material.node_tree.links
    shader = nodes.get("Principled BSDF")
    shader.inputs["Roughness"].default_value = .87
    noise = nodes.new("ShaderNodeTexNoise")
    noise.inputs["Scale"].default_value = 150
    noise.inputs["Detail"].default_value = 3
    links.new(nodes.new("ShaderNodeTexCoord").outputs["Object"], noise.inputs["Vector"])
    ramp = nodes.new("ShaderNodeValToRGB")
    ramp.color_ramp.elements[0].position = .16
    ramp.color_ramp.elements[0].color = (.032, .092, .101, 1)
    ramp.color_ramp.elements[1].position = .84
    ramp.color_ramp.elements[1].color = (.083, .166, .158, 1)
    links.new(noise.outputs["Fac"], ramp.inputs[0])
    links.new(ramp.outputs["Color"], shader.inputs["Base Color"])
    floor.data.materials.append(material)
    area("Warm key", (.35, .44, .67), target, 13, .46, (1, .89, .77), stage)
    area("Sea-glass fill", (-.43, .30, .37), target, 6.5, .42, (.53, .84, 1), stage)
    area("Waterline rim", (-.08, -.51, .47), target, 14, .34, (.51, .97, .89), stage)
    area("Eye light", (.05, .54, .20), target, 1.1, .18, (.83, .94, 1), stage)
    scene.world = bpy.data.worlds.new("Lagoon ambient")
    scene.world.use_nodes = True
    world = scene.world.node_tree.nodes.get("Background")
    world.inputs["Color"].default_value = (.17, .26, .29, 1)
    world.inputs["Strength"].default_value = .42
    camera_data = bpy.data.cameras.new("Review Camera")
    camera = bpy.data.objects.new("Review Camera", camera_data)
    stage.objects.link(camera)
    scene.camera = camera
    scene.render.engine = "CYCLES"
    scene.cycles.samples = 24
    scene.cycles.use_denoising = True
    scene.render.threads_mode = "FIXED"
    scene.render.threads = 8
    scene.view_settings.view_transform = "AgX"
    scene.view_settings.look = "AgX - Medium High Contrast"
    scene.render.image_settings.file_format = "PNG"
    scene.render.image_settings.color_mode = "RGB"
    scene.render.resolution_x = scene.render.resolution_y = 1024
    scene.render.fps = 30
    scene.unit_settings.system = "METRIC"
    return camera, floor


def aim_camera(camera, label, position, aim, framing):
    camera.location = position
    point_at(camera, aim)
    camera.data.type = "PERSP" if label == "FirstPerson" else "ORTHO"
    camera.data.lens = framing if label == "FirstPerson" else 45
    camera.data.ortho_scale = framing if label != "FirstPerson" else .5
    camera.data.clip_start = .008
    camera.data.clip_end = 1000


def render_settings(scene, preview):
    scene.render.resolution_percentage = 40 if preview else 100
    scene.cycles.samples = 10 if preview else 24
    cycles = bpy.context.preferences.addons["cycles"].preferences
    if cycles.get_devices_for_type("OPTIX"):
        cycles.compute_device_type = "OPTIX"
        devices = cycles.get_devices_for_type("OPTIX")
        if any(device.type == "OPTIX" for device in devices):
            for device in devices:
                device.use = device.type == "OPTIX"
            scene.cycles.device = "GPU"
    print(f"CYCLES {scene.cycles.device}", flush=True)


def render_still(scene, path):
    scene.render.filepath = str(path)
    bpy.ops.render.render(write_still=True)


def scale_studio(camera, floor, origin, factor):
    studio_origin = Vector((0, 0, .06))
    for obj in camera.users_collection[0].objects:
        if obj.type == "LIGHT":
            obj.location = Vector(origin) + (obj.location-studio_origin)*factor
            point_at(obj, origin)
            obj.data.size *= factor
            obj.data.energy *= factor**2
    floor.data.materials[0].node_tree.nodes.get("Noise Texture").inputs["Scale"].default_value /= factor


def review_ink(name, tint):
    ink = bpy.data.materials.new(name)
    ink.use_nodes = True
    nodes = ink.node_tree.nodes
    glow = nodes.new("ShaderNodeEmission")
    glow.inputs["Color"].default_value = (*tint, 1)
    ink.node_tree.links.new(glow.outputs[0], nodes.get("Material Output").inputs["Surface"])
    return ink


def review_label(camera, ink, caption, size):
    data = bpy.data.curves.new(caption, "FONT")
    data.body = caption
    data.align_x = data.align_y = "CENTER"
    data.size = size
    data.materials.append(ink)
    label = bpy.data.objects.new(caption, data)
    camera.users_collection[0].objects.link(label)
    label.parent = camera
    return label


def mount_stills(scene, camera, rig, actions, views, folder, creature):
    for label, clip, frame, position, aim, framing in views:
        set_pose(rig, actions[clip], frame)
        aim_camera(camera, label, position, aim, framing)
        camera.location += camera.rotation_euler.to_matrix().col[2] * 10
        if label == "Seat":
            bpy.context.view_layer.update()
            seat = rig.matrix_world @ rig.pose.bones["Seat"].head
            ink = review_ink("Seat marker", (1, .68, .24))
            bpy.ops.mesh.primitive_torus_add(major_radius=.087, minor_radius=.012,
                                             location=seat + Vector((0, 0, .045)))
            ring = bpy.context.object
            ring.data.materials.append(ink)
            bpy.ops.mesh.primitive_cylinder_add(vertices=16, radius=.012, depth=.40,
                                                 location=seat + Vector((0, 0, .24)))
            pin = bpy.context.object
            pin.data.materials.append(ink)
            label_object = review_label(camera, ink, "SEAT", .16)
            top = camera.matrix_world.inverted() @ (seat + Vector((0, 0, .58)))
            label_object.location = (top.x, top.y, -.25)
        render_still(scene, folder / f"{creature}_L5_{label}.png")
        if label == "Seat":
            for obj in (ring, pin, label_object):
                bpy.data.objects.remove(obj, do_unlink=True)
    set_pose(rig, actions["Idle"], 1)


def mount_lineups(scene, camera, folder, creature, models):
    scene.render.resolution_x, scene.render.resolution_y = 2400, 1000
    ink = review_ink("Scale reference", (.66, .84, .81))
    # A camera-facing 1.6 m silhouette on the same ground and world scale as the rigs.
    outline = [(0, 1.6), (.056, 1.58), (.085, 1.53), (.078, 1.44), (.040, 1.398),
               (.054, 1.37), (.158, 1.333), (.196, 1.22), (.220, 1.00), (.253, .851),
               (.232, .792), (.194, .796), (.156, .956), (.139, 1.096), (.120, .943),
               (.135, .801), (.094, .398), (.104, .073), (.137, .028), (.128, 0),
               (.047, 0), (.024, .049), (.018, .385), (0, .680)]
    outline += [(-x, z) for x, z in reversed(outline[1:-1])]
    data = bpy.data.meshes.new("1.6 m scale reference")
    data.from_pydata([(x, 0, z) for x, z in outline], [], [tuple(range(len(outline)))])
    person = bpy.data.objects.new(data.name, data)
    camera.users_collection[0].objects.link(person)
    person.data.materials.append(ink)
    labels = [review_label(camera, ink, f"L{level}", .18) for level in range(1, 6)]
    labels.append(review_label(camera, ink, "1.6 m", .18))
    aim = Vector((0, 0, .84))
    quarter_x = -7.4 if creature == "Crab" else 7.4
    for label, offset in (("Front", (0, 10, 1.1)), ("Side", (10, 0, 1.1)),
                          ("ThreeQuarter", (quarter_x, 8.5, 3.4))):
        aim_camera(camera, label, aim+Vector(offset), aim, 11.4)
        basis = camera.rotation_euler.to_matrix()
        right = basis.col[0]
        person.rotation_euler.z = Vector((1, 0, 0)).rotation_difference(right).to_euler().z
        camera.location += basis.col[2] * 14
        for rig, mesh in models:
            rig.location = (0, 0, 0)
            rig.hide_render = mesh.hide_render = False
        bpy.context.view_layer.update()
        projected = []
        for _, mesh in models:
            evaluated = mesh.evaluated_get(bpy.context.evaluated_depsgraph_get())
            points = [evaluated.matrix_world @ v.co for v in evaluated.data.vertices]
            xs = [right.dot(point) for point in points]
            projected.append((min(xs), max(xs), min(point.z for point in points)))
        projected.append((-.253, .253, 0))
        gap = .32
        occupied = sum(high-low for low, high, _ in projected) + gap*5
        assert occupied < camera.data.ortho_scale - .6, (creature, label, occupied)
        edge = -occupied/2
        for i, (obj, caption, (low, high, ground)) in enumerate(
                zip([rig for rig, _ in models] + [person], labels, projected)):
            shift = edge - low
            obj.location = right*shift + Vector((0, 0, -ground if i < 3 else 0))
            caption.location = (edge + (high-low)/2, -1.48, -.25)
            edge += high - low + gap
        render_still(scene, folder / f"{creature}_Growth_Lineup_L1-L5_{label}.png")
    bpy.data.objects.remove(person, do_unlink=True)
    for caption in labels:
        bpy.data.objects.remove(caption, do_unlink=True)


def growth_stills(scene, camera, floor, rig, mesh, actions, views, folder, creature, level, review):
    prepare = review(rig, mesh, floor, actions, level) if review else None
    for label, clip, frame, position, aim, framing in views:
        set_pose(rig, actions[clip], frame)
        if prepare:
            prepare(clip, frame)
        aim_camera(camera, label, position, aim, framing)
        if level == 4:
            # Keep low-angle orthographic rays above the seabed at the camera plane.
            camera.location += camera.rotation_euler.to_matrix().col[2] * 3
        render_still(scene, folder / f"{creature}_L{level}_{label}.png")
    set_pose(rig, actions["Idle"], 1)
    if prepare:
        prepare("Idle", 1)


def render_growth(name, creature, views, growth_views, scale, target, floor_z, review, preview,
                  last_level=3, world_views=(), mount_views=()):
    scene = bpy.context.scene
    folder = ART / "Renders" / "Growth"
    folder.mkdir(parents=True, exist_ok=True)
    camera, floor = studio(target, 0 if last_level >= 4 else floor_z)
    if last_level == 5:
        scale_studio(camera, floor, target, 7)
        scene.render.resolution_x = scene.render.resolution_y = 1280
    render_settings(scene, preview)
    models = []
    for level in range(1, last_level+1):
        suffix = "" if level == 1 else f"_L{level}"
        stills = (mount_views if level == 5 else world_views if level == last_level == 4
                  else growth_views if last_level == 3 else ())
        clips = list(dict.fromkeys(("Idle", *(view[1] for view in stills))))
        source = SOURCE / (name + suffix + ".blend")
        with bpy.data.libraries.load(str(source)) as (_, loaded):
            loaded.objects = [name, name + "_Mesh"]
            loaded.actions = list(clips)
        rig, mesh = loaded.objects
        for obj in (rig, mesh):
            scene.collection.objects.link(obj)
        rig.hide_render = mesh.hide_render = False
        actions = dict(zip(clips, loaded.actions))
        if level == 5:
            mount_stills(scene, camera, rig, actions, stills, folder, creature)
        else:
            growth_stills(scene, camera, floor, rig, mesh, actions, stills, folder, creature, level,
                          review if last_level == 3 else None)
        rig.hide_render = mesh.hide_render = True
        models.append((rig, mesh))

    if last_level == 5:
        mount_lineups(scene, camera, folder, creature, models)
        return

    # All levels share one orthographic projection, ground plane and lighting rig.
    stage = camera.users_collection[0]
    light_spread = 3.2 if last_level == 4 else 2.2
    for obj in stage.objects:
        if obj.type == "LIGHT":
            obj.location = Vector(target) + (obj.location-Vector(target))*light_spread
            obj.data.size *= light_spread
            obj.data.energy *= light_spread**2
    ink = bpy.data.materials.new("Lineup labels")
    ink.use_nodes = True
    nodes = ink.node_tree.nodes
    glow = nodes.new("ShaderNodeEmission")
    glow.inputs["Color"].default_value = (.82, .93, .87, 1)
    ink.node_tree.links.new(glow.outputs[0], nodes.get("Material Output").inputs["Surface"])
    labels = []
    for level in range(1, last_level+1):
        data = bpy.data.curves.new(f"Level {level}", "FONT")
        data.body = f"L{level}"
        data.align_x = data.align_y = "CENTER"
        data.materials.append(ink)
        label = bpy.data.objects.new(data.name, data)
        stage.objects.link(label)
        label.parent = camera
        labels.append(label)
    for label, _, _, position, aim, _ in views:
        if label not in {"Front", "ThreeQuarter", "Side"}:
            continue
        if last_level == 4:
            aim = (*aim[:2], .21)
            position = (*position[:2], position[2]+.18)
        aim_camera(camera, label, position, aim, scale)
        basis = camera.rotation_euler.to_matrix()
        # Keep the near plane above the ground for wide, shallow ortho shots.
        camera.location += basis.col[2] * 8.0
        right = basis.col[0]
        projected = []
        for rig, mesh in models:
            rig.hide_render = mesh.hide_render = False
            rig.location = (0, 0, 0)
            bpy.context.view_layer.update()
            evaluated = mesh.evaluated_get(bpy.context.evaluated_depsgraph_get())
            points = [evaluated.matrix_world @ vertex.co for vertex in evaluated.data.vertices]
            bounds = [right.dot(point-Vector(aim)) for point in points]
            projected.append((min(bounds), max(bounds), min(point.z for point in points)))
        if last_level == 4:
            # Preserve scale while centring the row and keeping space between silhouettes.
            occupied = sum(high-low for low, high, _ in projected)
            gap = max(.084, min(.13*scale, (scale*.91-occupied)/3))
            edge = -(occupied+3*gap)/2
        for column, ((rig, _), text, (low, high, ground)) in enumerate(zip(models, labels, projected)):
            if last_level == 4:
                x = edge + (high-low)/2
                edge += high-low+gap
                lift = -ground if column < 3 else 0
            else:
                x, lift = (column-1)*scale*.318, 0
            rig.location = right*(x - (low+high)/2) + Vector((0, 0, lift))
            text.location = (x, -.158*scale, -.25)
            text.data.size = .042*scale
        series = "_L1-L4" if last_level == 4 else ""
        render_still(scene, folder / f"{creature}_Growth_Lineup{series}_{label}.png")


def run(name, unity_folder, build, charts, animate, views, target, floor_z, *,
        growth_views, lineup_scale, world_views, world_lineup_scale, mount_views, mount_target, review=None):
    parser = argparse.ArgumentParser()
    parser.add_argument("--level", type=int, choices=(1, 2, 3, 4, 5), default=1)
    parser.add_argument("--preview", action="store_true", help="Render all views at 40 percent for review.")
    output = parser.add_mutually_exclusive_group()
    output.add_argument("--no-render", action="store_true", help="Regenerate Blender, FBX and textures only.")
    output.add_argument("--growth-renders", action="store_true", help="Render growth review from saved sources through L3, L4 or L5.")
    args = parser.parse_args(sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else [])
    bpy.ops.wm.read_factory_settings(use_empty=True)
    mount = args.level == 5
    world = args.level >= 4
    target = mount_target if mount else target
    if args.growth_renders:
        render_growth(name, unity_folder, views, growth_views, world_lineup_scale if world else lineup_scale,
                      target, floor_z, review, args.preview, args.level if world else 3, world_views, mount_views)
        return
    scene = bpy.context.scene
    bpy.context.preferences.filepaths.save_version = 0
    bpy.context.preferences.filepaths.file_preview_type = "NONE"
    folder = PROJECT / "Assets" / "Atlantis" / "Content" / "Creatures" / unity_folder
    renders = ART / "Renders"
    for directory in (SOURCE / "textures", folder, renders):
        directory.mkdir(parents=True, exist_ok=True)

    asset_name = name if args.level == 1 else f"{name}_L{args.level}"
    creature = Creature(name, args.level)
    build(creature)
    level_charts = charts(args.level)
    rig, mesh = creature.assemble(make_atlas(asset_name if level_charts else name, folder, level_charts))
    actions = animate(rig, args.level)
    camera, floor = studio(target, 0 if world else floor_z)
    if mount:
        scale_studio(camera, floor, target, 7)
        scene.render.resolution_x = scene.render.resolution_y = 1280
    scene.frame_start, scene.frame_end = 1, int(actions["Idle"].frame_end)
    set_pose(rig, actions["Idle"], 1)

    bpy.ops.object.select_all(action="DESELECT")
    mesh.select_set(True)
    rig.select_set(True)
    bpy.context.view_layer.objects.active = rig
    bpy.ops.export_scene.fbx(
        filepath=str(folder / (asset_name + ".fbx")), use_selection=True,
        object_types={"ARMATURE", "MESH"}, global_scale=1.0, apply_unit_scale=True,
        apply_scale_options="FBX_SCALE_UNITS", use_space_transform=True,
        axis_forward="-Z", axis_up="Y", bake_space_transform=False,
        use_mesh_modifiers=True, mesh_smooth_type="FACE", use_tspace=True,
        add_leaf_bones=False, use_armature_deform_only=False, armature_nodetype="NULL", bake_anim=True,
        bake_anim_use_all_bones=True, bake_anim_use_nla_strips=False,
        bake_anim_use_all_actions=True, bake_anim_force_startend_keying=True,
        bake_anim_step=1.0, bake_anim_simplify_factor=0.0, path_mode="STRIP")

    quads = sum(len(p.vertices) == 4 for p in mesh.data.polygons)
    print(f"ASSET {asset_name} triangles={len(mesh.data.loop_triangles)} quads={quads} "
          f"vertices={len(mesh.data.vertices)} bones={len(rig.data.bones)} atlas={ATLAS_SIZE}")
    if mount:
        print("BIND_SIZE " + " ".join(f"{max(axis)-min(axis):.6f}" for axis in zip(*creature.vertices))
              + f" FLOOR {min(v[2] for v in creature.vertices):.6f}")
    print("ACTIONS " + ", ".join(f"{key} {int(a.frame_start)}–{int(a.frame_end)}" for key, a in actions.items()))
    for socket in sorted(creature.sockets):
        print(f"SOCKET {socket} " + " ".join(f"{v:.6f}" for v in rig.data.bones[socket].head_local))
    prepare_view = review(rig, mesh, floor, actions, args.level) if review and args.level == 1 else None
    if not args.no_render:
        render_settings(scene, args.preview)
    for label, clip, frame, position, aim, framing in views:
        if args.level > 1 and label != "ThreeQuarter":
            continue
        set_pose(rig, actions[clip], frame)
        if prepare_view:
            prepare_view(clip, frame)
        if mount:
            _, _, _, position, aim, framing = mount_views[0]
        elif world:
            _, _, _, position, aim, framing = world_views[0]
        aim_camera(camera, label, position, aim, framing if args.level == 1 or world else framing*1.34)
        if world:
            camera.location += camera.rotation_euler.to_matrix().col[2] * 3
        filename = f"{unity_folder}_{label}.png"
        if label == "ThreeQuarter":
            # Save a readable rigged source with a studio camera and the neutral pose.
            for screen in bpy.data.screens:
                for editor in screen.areas:
                    if editor.type == "VIEW_3D":
                        viewport = editor.spaces.active
                        viewport.region_3d.view_perspective = "CAMERA"
                        viewport.shading.type = "MATERIAL"
                        viewport.shading.use_scene_lights = True
                        viewport.shading.use_scene_world = True
                        viewport.overlay.show_overlays = False
                    elif editor.type == "FILE_BROWSER" and editor.spaces.active.params:
                        editor.spaces.active.params.directory = b"//textures/"
            review_label = "Seat" if mount else world_views[0][0] if world else "FirstPerson"
            scene.render.filepath = (f"//../Renders/{filename}" if args.level == 1 else
                                     f"//../Renders/Growth/{unity_folder}_L{args.level}_{review_label}.png")
            # The paths are already relative to the destination of this first save.
            bpy.ops.wm.save_as_mainfile(filepath=str(SOURCE / (asset_name + ".blend")),
                                        relative_remap=False, compress=True)
        if not args.no_render and args.level == 1:
            render_still(scene, renders / filename)
    if not args.no_render and args.level > 1:
        growth_renders = renders / "Growth"
        growth_renders.mkdir(exist_ok=True)
        if mount:
            mount_stills(scene, camera, rig, actions, mount_views, growth_renders, unity_folder)
        else:
            growth_stills(scene, camera, floor, rig, mesh, actions, world_views if world else growth_views,
                          growth_renders, unity_folder, args.level, None if world else review)
