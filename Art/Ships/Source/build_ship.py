"""Build the ATL-C04 ship family with Blender 5.3."""

import argparse
import math
import os
from pathlib import Path
import struct
import sys
import zlib

import bmesh
import bpy
from mathutils import Vector


SOURCE = Path(__file__).resolve().parent
RENDERS = SOURCE.parent / "Renders"
CONTENT = SOURCE.parents[2] / "Assets" / "Atlantis" / "Content"
DESTINATION = CONTENT / "Ships"
ATLAS = "Ship_Palette.png"
MATERIAL = "Ship_Palette"

# Each profile station is (length fraction, half beam fraction, deck height, keel height).
# Stations are authored independently for the five hulls, from stern to bow.
HULLS = (
    (8, 4.06, (
        (-.50, .35, .87, -.30), (-.44, .65, .73, -.53), (-.32, .88, .62, -.74),
        (-.16, .99, .59, -.85), (.04, 1, .59, -.85), (.23, .88, .64, -.81),
        (.36, .68, .76, -.67), (.45, .38, .96, -.50), (.50, .045, 1.13, -.26))),
    (11, 4.84, (
        (-.50, .68, .98, -.64), (-.43, .88, .93, -.90), (-.29, .99, .86, -1.04),
        (-.05, 1, .86, -1.10), (.19, .95, .94, -1.08), (.34, .75, 1.10, -1.03),
        (.44, .45, 1.33, -.80), (.50, .055, 1.59, -.39))),
    (17, 6.80, (
        (-.50, .54, 1.33, -.70), (-.44, .80, 1.23, -1.12), (-.35, .96, 1.16, -1.26),
        (-.18, 1, 1.13, -1.30), (.05, .99, 1.13, -1.30), (.24, .92, 1.20, -1.27),
        (.36, .73, 1.34, -1.17), (.45, .43, 1.55, -.89), (.50, .052, 1.82, -.45))),
    (26, 9.68, (
        (-.50, .22, 2.31, -.63), (-.46, .56, 1.96, -1.04), (-.37, .82, 1.60, -1.32),
        (-.24, .96, 1.44, -1.43), (-.02, 1, 1.37, -1.44), (.19, .96, 1.46, -1.41),
        (.30, .84, 1.75, -1.35), (.40, .65, 2.37, -1.18), (.47, .36, 2.94, -.90),
        (.50, .053, 3.23, -.44))),
    (38, 13.40, (
        (-.50, .41, 2.93, -.71), (-.47, .70, 2.66, -1.10), (-.40, .87, 2.31, -1.37),
        (-.28, .97, 2.05, -1.50), (-.11, 1, 1.95, -1.54), (.08, .99, 1.99, -1.54),
        (.24, .91, 2.14, -1.51), (.37, .71, 2.56, -1.34), (.45, .49, 3.36, -1.13),
        (.48, .29, 3.97, -.87), (.50, .050, 4.32, -.58))),
)
NAMES = ("Küçük Tekne", "Balıkçı Teknesi", "Araştırma Gemisi",
         "Okyanus Gemisi", "Atlantis Sefer Gemisi")
PALETTE = {
    "deep": "294C50", "sea_shadow": "3D6B6B", "sea": "5FA8A0", "foam": "A1C5AF",
    "ivory": "EADFC8", "cream": "F4E9CE", "stone": "CABDA1", "linen": "F0DEB1",
    "coral": "C9867A", "clay": "A9675D", "wine": "794C4D", "rose": "E1A590",
    "gold": "D9AE5F", "bronze": "A17842", "sun": "F8DB8B", "pearl": "FFE9B6",
    "cedar": "AD7B59", "oak": "BF9169", "pine": "D2A27A", "endgrain": "805748",
    "rope": "C4A577", "sack": "D5BB8A", "glass": "335969", "blue_glass": "63999D",
    "night": "294248", "lavender": "8A86C2", "plum": "605D8D", "mist": "B6B1D5",
    "moss": "899478", "mint": "C0D7BF",
}
TRIANGLE_BUDGETS = ((1500, 4000), (2800, 7200), (4800, 11500),
                    (7500, 17000), (12000, 25000))
SHAFT = ((-1.50, -1.50, -2.30), (1.50, 1.50, -.0001))
PLATFORM = ((-2.96, -2.56, -2.30), (2.96, 2.56, -.0001))


def reset():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.context.scene.unit_settings.system = "METRIC"
    bpy.context.preferences.filepaths.save_version = 0


def palette_material():
    """Write one swatch atlas and pack the same bytes into each authored source."""
    tiles = [bytes.fromhex(hex_color) for hex_color in PALETTE.values()]
    tiles += [tiles[0]] * (32 - len(tiles))
    rows = [b"".join(tile * 16 for tile in tiles[i:i + 8]) for i in range(0, 32, 8)]
    pixels = b"".join((b"\0" + row) * 16 for row in reversed(rows))

    def chunk(kind, data):
        return struct.pack(">I", len(data)) + kind + data + struct.pack(">I", zlib.crc32(kind + data))

    path = DESTINATION / ATLAS
    png = b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", struct.pack(">2I5B", 128, 64, 8, 2, 0, 0, 0))
    path.write_bytes(png + chunk(b"IDAT", zlib.compress(pixels, 9)) + chunk(b"IEND", b""))
    image = bpy.data.images.load(str(path))
    image.pack()
    image.filepath = "//" + Path(os.path.relpath(path, SOURCE)).as_posix()

    material = bpy.data.materials.new(MATERIAL)
    material.diffuse_color = (.44, .59, .52, 1)
    shader = material.node_tree.nodes.get("Principled BSDF")
    shader.inputs["Roughness"].default_value = .82
    texture = material.node_tree.nodes.new("ShaderNodeTexImage")
    texture.image = image
    texture.interpolation = "Closest"
    texture.location = (-360, 250)
    material.node_tree.links.new(texture.outputs["Color"], shader.inputs["Base Color"])
    return material


class Mesh:
    def __init__(self):
        self.vertices = []
        self.faces = []
        self.colors = []

    def face(self, vertices, color):
        self.faces.append(tuple(vertices))
        self.colors.append(color)

    def patch(self, points, color):
        start = len(self.vertices)
        self.vertices.extend(points)
        self.face(range(start, len(self.vertices)), color)

    def connect(self, previous, current, colors):
        for i, color in enumerate(colors):
            j = (i + 1) % len(previous)
            self.face((previous[i], previous[j], current[j], current[i]), color)

    def ring(self, points):
        start = len(self.vertices)
        self.vertices.extend(points)
        return tuple(range(start, len(self.vertices)))

    def loft(self, rings, colors, caps):
        previous = self.ring(rings[0])
        self.face(reversed(previous), caps[0])
        for points, band in zip(rings[1:], colors, strict=True):
            current = self.ring(points)
            self.connect(previous, current, band)
            previous = current
        self.face(previous, caps[1])

    def box(self, center, size, color, bevel=0, angle=0, top=None):
        x, y, z = center
        a, b, c = (dimension / 2 for dimension in size)
        if bevel:
            d = min(bevel, a * .48, b * .48)
            profile = [(-a + d, -b), (a - d, -b), (a, -b + d), (a, b - d),
                       (a - d, b), (-a + d, b), (-a, b - d), (-a, -b + d)]
        else:
            profile = [(-a, -b), (a, -b), (a, b), (-a, b)]
        ca, sa = math.cos(angle), math.sin(angle)
        rings = [[(x + u * ca - v * sa, y + u * sa + v * ca, z + level)
                  for u, v in profile] for level in (-c, c)]
        self.loft(rings, [[color] * len(profile)], (color, top or color))

    def tube(self, points, radius, color, sides=6, tip=None):
        path = [Vector(point) for point in points]
        direction = (path[-1] - path[0]).normalized()
        guide = Vector((0, 0, 1)) if abs(direction.z) < .88 else Vector((0, 1, 0))
        rings = []
        for i, point in enumerate(path):
            tangent = (path[min(i + 1, len(path) - 1)] - path[max(0, i - 1)]).normalized()
            u = guide.cross(tangent).normalized()
            v = tangent.cross(u)
            if u.length < .001:
                u = tangent.orthogonal().normalized()
                v = tangent.cross(u)
            r = radius if tip is None else radius + (tip - radius) * i / (len(path) - 1)
            rings.append([point + r * (u * math.cos(math.tau * j / sides) +
                                        v * math.sin(math.tau * j / sides)) for j in range(sides)])
        self.loft(rings, [[color] * sides] * (len(rings) - 1), (color, color))

    def disk(self, center, normal, radius, depth, color, sides=12):
        center, axis = Vector(center), Vector(normal).normalized() * (depth / 2)
        self.tube((center - axis, center + axis), radius, color, sides)

    def shape(self, center, size, color, sides=8):
        x, y, z = center
        a, b, c = size
        rings = [[(x + a * r * math.cos(math.tau * j / sides),
                   y + b * r * math.sin(math.tau * j / sides), z + c * h)
                  for j in range(sides)] for h, r in ((-.5, .50), (-.24, .94), (.26, 1), (.5, .58))]
        self.loft(rings, [[color] * sides] * 3, (color, color))

    def object(self, name, material=None):
        data = bpy.data.meshes.new(name)
        data.from_pydata(self.vertices, [], self.faces)
        data.update()
        if material:
            data.materials.append(material)
            uv = data.uv_layers.new(name="Palette").data
            swatches = {color: i for i, color in enumerate(PALETTE)}
            for polygon, color in zip(data.polygons, self.colors, strict=True):
                i = swatches[color]
                for j, loop in enumerate(polygon.loop_indices):
                    angle = math.tau * j / polygon.loop_total
                    uv[loop].uv = ((i % 8 + .5 + .16 * math.cos(angle)) / 8,
                                   (i // 8 + .5 + .16 * math.sin(angle)) / 4)
        obj = bpy.data.objects.new(name, data)
        bpy.context.collection.objects.link(obj)
        return obj


def interpolate(stations, y):
    for a, b in zip(stations, stations[1:]):
        if a[0] <= y <= b[0]:
            t = (y - a[0]) / (b[0] - a[0])
            return tuple(v + (w - v) * t for v, w in zip(a[1:], b[1:]))
    raise ValueError(y)


def carve(obj, name, tool, material):
    cutter = tool.object(name, material)
    bpy.context.view_layer.objects.active = obj
    modifier = obj.modifiers.new(name, "BOOLEAN")
    modifier.operation = "DIFFERENCE"
    modifier.solver = "EXACT"
    modifier.object = cutter
    bpy.ops.object.modifier_apply(modifier=modifier.name)
    data = cutter.data
    bpy.data.objects.remove(cutter, do_unlink=True)
    bpy.data.meshes.remove(data)


def hull(level, material):
    length, width, profile = HULLS[level - 1]
    stations = tuple((y * length, half * width / 2, deck, keel) for y, half, deck, keel in profile)
    lower = ("clay", "clay", "sea_shadow", "sea_shadow", "plum")[level - 1]
    upper = ("sea", "ivory", "ivory", "sea", "sea")[level - 1]
    boat = Mesh()
    rings = []
    for y, b, deck, keel in stations:
        # The broad upper shoulders, tucked chines and raked stem read at water level.
        stem = .79 if y > length * .45 else 1
        rake = length * (.025 * max(0, (-y / length - .31) / .19) ** 2 -
                         .034 * max(0, (y / length - .30) / .20) ** 2)
        side = ((b, y, deck), (.992 * b, y, deck - .09), (.93 * b, y, .32),
                (.896 * b * stem, y + rake * .07, .220), (.884 * b * stem, y + rake * .11, .173),
                (.86 * b * stem, y + rake * .24, .026), (.72 * b * stem, y + rake * .64, keel * .47),
                (.52 * b * stem, y + rake, keel))
        rings.append([(-x, v, z) for x, v, z in side] + list(reversed(side)))
    sides = ["gold", upper, upper, "bronze", lower, lower, lower]
    bands = sides + [lower] + sides[::-1] + ["endgrain"]
    boat.loft(rings, [bands] * (len(rings) - 1), (upper, upper))
    obj = boat.object("01 · Hull and waterline", material)
    bm = bmesh.new()
    bm.from_mesh(obj.data)
    bmesh.ops.recalc_face_normals(bm, faces=list(bm.faces))
    bm.to_mesh(obj.data)
    bm.free()
    recess = Mesh()
    rings = []
    for half_x, half_y, z in ((3.84, 4.43, -2.70), (3.15, 3.36, -.64), (3.05, 2.68, .055)):
        corner = .10
        rings.append([(-half_x + corner, -half_y, z), (half_x - corner, -half_y, z),
                      (half_x, -half_y + corner, z), (half_x, half_y - corner, z),
                      (half_x - corner, half_y, z), (-half_x + corner, half_y, z),
                      (-half_x, half_y - corner, z), (-half_x, -half_y + corner, z)])
    recess.loft(rings, [["deep"] * 8] * 2, ("deep", "deep"))
    carve(obj, "Operations platform recess", recess, material)
    shaft = Mesh()
    shaft.box((0, 0, .15), (3.26, 3.30, 5.5), "deep")
    carve(obj, "Dive well", shaft, material)
    return stations, upper


def rounded_roof(mesh, x, y, z, width, depth, rise, color, trim):
    profile = ((-.5, 0), (-.43, .53), (-.26, .88), (0, 1),
               (.26, .88), (.43, .53), (.5, 0))
    rings = [[(x + u * width, y + v * depth, z + h * rise)
              for u, h in profile] for v in (-.50, -.44, .44, .50)]
    mesh.loft(rings, [[trim] * 7, [color] * 6 + [trim], [trim] * 7], (trim, trim))
    for side in (-1, 1):
        mesh.box((x + side * width * .48, y, z), (.095, depth, .095), trim, .03)


def deck_details(mesh, stations, level, upper):
    def plank_height(a, b):
        return interpolate(stations, a)[1] + b

    stops = sorted({y for y, *_ in stations} | {-1.65, 1.65})
    plank_count = (14, 16, 22, 28, 36)[level - 1]
    planks = ("oak", "pine", "oak", "cedar", "pine", "oak", "pine")
    for row, (a, b) in enumerate(zip(stops, stops[1:])):
        aw, az, _ = interpolate(stations, a)
        bw, bz, _ = interpolate(stations, b)
        inner = 1.634 if a >= -1.65 and b <= 1.65 else 0
        for side in (-1, 1):
            for i in range(plank_count // 2):
                u = (i + .014) / (plank_count / 2)
                v = (i + .986) / (plank_count / 2)
                outer_a, outer_b = aw - .035, bw - .035
                xa, xb = inner + (outer_a - inner) * u, inner + (outer_b - inner) * u
                ya, yb = inner + (outer_a - inner) * v, inner + (outer_b - inner) * v
                points = ((side * xa, a + .009, plank_height(a + .009, .012)),
                          (side * ya, a + .009, plank_height(a + .009, .012)),
                          (side * yb, b - .009, plank_height(b - .009, .012)),
                          (side * xb, b - .009, plank_height(b - .009, .012)))
                mesh.patch(points if side > 0 else reversed(points),
                           planks[(3 * i + row + (side > 0)) % len(planks)])
    for side in (-1, 1):
        # Hull-top cap follows the actual sheer line; rails leave boarding gaps.
        mesh.tube([(side * w * .98, y, z + .038) for y, w, z, _ in stations],
                  .037 + level * .011, "bronze", 6)
        back, front = stations[0][0], stations[-1][0]
        if level == 1:
            ranges = ((back + .68, -1.94), (1.86, front - .53))
        else:
            ranges = ((back + .59, -.88), (.80, front - .62))
        for a, b in ranges:
            count = max(3, math.ceil((b - a) / (1.25 if level < 3 else 1.52)) + 1)
            posts = [a + (b - a) * i / (count - 1) for i in range(count)]
            path = []
            for y in posts:
                w, z, _ = interpolate(stations, y)
                x = side * (w - .15)
                rail_height = .46 if level == 1 else .74
                mesh.tube(((x, y, z), (x, y, z + rail_height)), .037 + level * .005, "sea_shadow")
                mesh.disk((x, y, z + rail_height), (0, 0, 1), .065, .085, "gold", 8)
                path.append((x, y, z + rail_height))
            mesh.tube(path, .045 if level < 3 else .06, "bronze")
            if level >= 3:
                mesh.tube([(x, y, z - .31) for x, y, z in path], .022, "rope", 4)

    # A U-shaped rail frames the dive well; the forward edge is the open approach.
    mesh.box((0, -1.725, interpolate(stations, -1.725)[1] + .065),
             (3.39, .12, .13), "sea_shadow", .041, top="gold")
    for side in (-1, 1):
        x = side * 1.706
        points = [(x, y, interpolate(stations, y)[1]) for y in (-1.62, 0, 1.62)]
        mesh.tube([(x, y, z + .065) for x, y, z in points], .054, "gold")
        for x, y, z in points:
            mesh.tube(((x, y, z), (x, y, z + .42)), .039, upper)
        mesh.tube([(x, y, z + .42) for x, y, z in points], .039, "bronze")


def crate(mesh, x, y, z, size=1, angle=0):
    for i, color in enumerate(("cedar", "oak", "cedar")):
        mesh.box((x, y, z + (.11 + i * .163) * size),
                 (.76 * size, .63 * size, .153 * size), color, .035, angle)
    for sign in (-1, 1):
        u = sign * .29 * size
        mesh.box((x + u * math.cos(angle), y + u * math.sin(angle), z + .263 * size),
                 (.091 * size, .672 * size, .545 * size), "endgrain", .014, angle)
    mesh.box((x, y, z + .535 * size), (.75 * size, .64 * size, .06 * size), "oak", .022, angle)


def sack(mesh, x, y, z, size=1):
    mesh.shape((x, y, z + .26 * size), (.26 * size, .21 * size, .52 * size), "sack")
    mesh.shape((x, y, z + .535 * size), (.083 * size, .081 * size, .13 * size), "linen", 6)
    mesh.disk((x, y, z + .485 * size), (0, 0, 1), .083 * size, .04 * size, "rope", 6)


def lantern(mesh, x, y, z, size=1):
    mesh.shape((x, y, z), (.105 * size, .105 * size, .25 * size), "sun", 6)
    for dz in (-.128, .128):
        mesh.disk((x, y, z + dz * size), (0, 0, 1), .099 * size, .055 * size, "bronze", 6)
    for i in range(4):
        angle = math.tau * i / 4
        u, v = x + .082 * size * math.cos(angle), y + .082 * size * math.sin(angle)
        mesh.tube(((u, v, z - .115 * size), (u, v, z + .115 * size)), .012 * size, "bronze", 4)


def scallop(mesh, center, horizontal, normal, size, color="gold", inset="cream"):
    """A ribbed relief with a shell's fan-shaped silhouette."""
    origin, across, depth = Vector(center), Vector(horizontal), Vector(normal)
    up = Vector((0, 0, 1))
    tip = mesh.ring([origin])[0]
    far_tip = mesh.ring([origin - depth * size * .07])[0]
    front, back = [], []
    segments = 16
    for i in range(segments + 1):
        angle = math.radians(-78 + 156 * i / segments)
        r = size * (1 if i % 2 == 0 else .88)
        p = origin + r * (across * math.sin(angle) + up * math.cos(angle))
        front.append(p + depth * size * (.105 if i % 2 == 0 else .032))
        back.append(p - depth * size * .075)
    f, b = mesh.ring(front), mesh.ring(back)
    for i in range(segments):
        mesh.face((tip, f[i], f[i + 1]), color if i % 2 == 0 else inset)
        mesh.face((far_tip, b[i + 1], b[i]), color)
        mesh.face((f[i + 1], f[i], b[i], b[i + 1]), color)
    mesh.face((tip, far_tip, b[0], f[0]), color)
    mesh.face((tip, f[-1], b[-1], far_tip), color)


def portholes(mesh, stations, marks, side, accent):
    for y, radius in marks:
        b, deck, _ = interpolate(stations, y)
        center = (side * b * .977, y, .32 + (deck - .32) * .53)
        outward = (side, 0, 0)
        mesh.disk(center, outward, radius, .085, accent, 12)
        mesh.disk((center[0] + side * .052, y, center[2]), outward, radius * .75, .028, "glass", 12)
        mesh.disk((center[0] + side * .069, y - radius * .19, center[2] + radius * .22),
                  outward, radius * .29, .012, "blue_glass", 8)


def awning(mesh, x, y, z, width, depth, rise, color):
    for side in (-1, 1):
        for end in (-1, 1):
            u, v = x + side * width * .44, y + end * depth * .43
            mesh.tube(((u, v, z), (u, v, z + 1.91)), .042, "endgrain", 7)
            mesh.disk((u, v, z + 1.84), (0, 0, 1), .058, .085, "gold", 8)
    rounded_roof(mesh, x, y, z + 1.88, width, depth, rise, color, "linen")
    for side in (-1, 1):
        for i in range(7):
            v = y - depth * .47 + depth * .94 * i / 7
            dv = depth * .94 / 7
            u = x + side * width * .50
            mesh.patch(((u, v, z + 1.88), (u, v + dv, z + 1.88),
                        (u, v + dv * .88, z + 1.72), (u, v + dv * .12, z + 1.72)),
                       color if i % 2 else "ivory")


def wheelhouse(mesh, x, y, z, width, depth, wall, roof_color, main="ivory"):
    tall = wall * .66
    mesh.box((x, y, z + .09), (width + .10, depth + .13, .18), "sea_shadow", .12)
    mesh.box((x, y, z + tall / 2), (width, depth, tall), main, .19)
    mesh.box((x, y, z + (tall + wall) / 2), (width * .94, depth * .92, wall - tall), "glass", .16)
    for side in (-1, 1):
        for end in (-1, 0, 1):
            mesh.box((x + side * width * .466, y + end * depth * .38, z + (tall + wall) / 2),
                     (.06, .082, wall - tall + .10), "bronze", .013)
            mesh.box((x + end * width * .39, y + side * depth * .459, z + (tall + wall) / 2),
                     (.082, .061, wall - tall + .10), "ivory", .013)
        mesh.box((x + side * width * .47, y, z + tall + .045), (.07, depth * .83, .067), "gold", .016)
    door = (x, y - depth / 2, z + tall * .50)
    mesh.box(door, (.52, .041, tall * .84), "cedar", .052)
    mesh.disk((x + .16, door[1] - .03, door[2]), (0, -1, 0), .047, .037, "gold", 8)
    rounded_roof(mesh, x, y, z + wall, width + .35, depth + .44, .22 + wall * .11, roof_color, "gold")


def steps(mesh, x, y, z, width, run, rise, count, direction):
    for i in range(count):
        height = rise * (i + 1) / count
        center = (x, y + direction * run * (i + .5) / count, z + height / 2)
        mesh.box(center, (width, run / count + .012, height), "cedar", .028, top="pine")


def rail_box(mesh, x, y, z, width, depth, color, gap=False):
    for side in (-1, 1):
        a = x + side * width / 2
        posts = [(a, y + depth * t, z) for t in (-.5, -.25, 0, .25, .5)]
        for u, v, w in posts:
            mesh.tube(((u, v, w), (u, v, w + .82)), .055, "sea_shadow")
            mesh.disk((u, v, w + .81), (0, 0, 1), .078, .083, "gold", 6)
        mesh.tube([(u, v, w + .79) for u, v, w in posts], .056, color)
        mesh.tube([(u, v, w + .39) for u, v, w in posts], .031, "rope", 5)
    for side in ((1,) if gap else (-1, 1)):
        v = y + side * depth / 2
        mesh.tube(((x - width / 2, v, z + .79), (x + width / 2, v, z + .79)), .056, color)
        mesh.tube(((x - width / 2, v, z + .39), (x + width / 2, v, z + .39)), .031, "rope", 5)


def pen(mesh, x, y, z, width, depth):
    mesh.box((x, y, z + .048), (width + .15, depth + .15, .096), "oak", .16)
    mesh.box((x, y, z + .114), (width * .83, depth * .86, .044), "moss", .19)
    rail_box(mesh, x, y, z + .09, width, depth, "oak", gap=True)
    mesh.box((x, y + depth * .28, z + .23), (width * .57, .46, .22), "sea_shadow", .11, top="foam")
    lantern(mesh, x + width / 2, y + depth / 2, z + 1.02, 1.05)


def net(mesh, x, y, z):
    def knot(i, j):
        return (x + .16 * i, y + .19 * j + .083 * (i % 2),
                z + .43 * (1 - max(0, j - 3) / 3) + .023 * (i - 3) ** 2 / 5)

    for i in range(7):
        mesh.tube([knot(i, j) for j in range(7)], .012, "rope", 4)
    for j in range(7):
        mesh.tube([knot(i, j) for i in range(7)], .012, "rope", 4)
    for i in (0, 3, 6):
        for j in (0, 6):
            mesh.shape(knot(i, j), (.074, .065, .103), "coral", 6)


def pennant(mesh, x, y, z, size, color):
    for i in range(6):
        u, v = i / 6, (i + 1) / 6

        def point(t, upper):
            height = (.32 * (1 - .63 * t)) if upper else 0
            return (x + t * size * .42, y - size * t,
                    z + size * (height + .07 * math.sin(t * math.tau)))

        mesh.patch((point(u, False), point(v, False), point(v, True), point(u, True)),
                   "linen" if i in (2, 3) else color)


def square_sail(mesh, y, low, high, width, billow, color):
    yaw = math.radians(-28)
    ca, sa = math.cos(yaw), math.sin(yaw)

    def surface(u, v):
        breadth = width * (.97 + .13 * (1 - v) - .11 * math.sin(math.pi * v))
        sag = (.24 if width > 4 else .14) * (1 - u * u)
        x = breadth * u / 2
        forward = billow * math.sin(math.pi * v) * (1 - .34 * u * u)
        return (x * ca - forward * sa, y + forward * ca + x * sa, low + (high - low) * v - sag)

    columns, rows = 16, 10
    grid = [mesh.ring([surface(2 * i / columns - 1, j / rows) for i in range(columns + 1)])
            for j in range(rows + 1)]
    for j in range(rows):
        for i in range(columns):
            shade = color
            if j in (0, rows - 1):
                shade = "gold"
            elif i in (1, columns - 2):
                shade = "mint" if color == "sea" else "ivory"
            mesh.face((grid[j][i], grid[j][i + 1], grid[j + 1][i + 1], grid[j + 1][i]), shade)
    for height in (0, 1):
        points = [surface(i / 4, height) for i in range(-4, 5)]
        mesh.tube(points, .052 if height == 0 else .078, "endgrain", 6)
        for x, yy, z in (points[0], points[-1]):
            mesh.shape((x, yy, z), (.115, .115, .19), "gold", 8)
    for u in (-1, 1):
        mesh.tube([surface(u, j / rows) for j in range(rows + 1)], .027, "rope", 5)
    # Place the fan in sail UV space so the relief follows the billowed cloth.
    def motif(u, v):
        x, yy, z = surface(u, v)
        return x - sa * .045, yy + ca * .045, z

    for i in range(16):
        # Subdivision keeps the coloured relief in front of the cloth's facets.
        angle_a, angle_b = (math.radians(-77 + 154 * k / 16) for k in (i, i + 1))
        for fraction in (.25, .5, .75, 1):
            points = []
            for t, k, angle in ((fraction, i, angle_a), (fraction, i + 1, angle_b),
                                (fraction - .25, i + 1, angle_b), (fraction - .25, i, angle_a)):
                points.append(motif(t * math.sin(angle) * (.44 if k % 2 == 0 else .39),
                                    .31 + t * math.cos(angle) * (.39 if k % 2 == 0 else .34)))
            mesh.patch(points[:3] if fraction == .25 else points, "bronze" if i % 2 else "gold")


def lateen(mesh, x, y, low, high, span, color):
    # The triangular sail sweeps aft from its angled spar.
    head, clew, tack = (Vector(p) for p in (
        (x, y + span * .27, high), (x, y - span * .73, low + .32), (x, y + .20, low)))
    mesh.tube((head, clew), .062, "endgrain", 7)
    mesh.tube((clew, tack), .029, "rope", 5)
    mesh.tube((tack, head), .029, "rope", 5)

    def point(i, j):
        u, v = i / 10, j / 10
        return tack + u * (head - tack) + v * (clew - tack) + Vector((1.63 * u * v * (1 - u - v), 0, 0))

    for i in range(10):
        for j in range(10 - i):
            shade = "gold" if i == 0 or j == 0 else color
            mesh.patch((point(i, j), point(i + 1, j), point(i, j + 1)), shade)
            if i + j < 9:
                mesh.patch((point(i + 1, j), point(i + 1, j + 1), point(i, j + 1)), shade)


def mast(mesh, stations, y, top, radius, stays=True):
    z = interpolate(stations, y)[1]
    mesh.tube(((0, y, z), (0, y, top)), radius, "endgrain", 10, tip=radius * .54)
    mesh.disk((0, y, z + .26), (0, 0, 1), radius * 2.1, .34, "sea_shadow", 10)
    mesh.disk((0, y, top - .24), (0, 0, 1), radius * 1.25, .13, "gold", 10)
    mesh.shape((0, y, top), (radius * .86, radius * .86, radius * 2.7), "gold", 8)
    if stays:
        target_y = y - 1.35
        beam, deck, _ = interpolate(stations, target_y)
        for side in (-1, 1):
            root = (side * beam * .82, target_y, deck + .12)
            mesh.tube(((0, y, top - 1.04), (root[0] * .53, y - .53, (top + deck) * .5), root),
                      .026, "rope", 5)
            mesh.disk(root, (0, 0, 1), .107, .16, "bronze", 8)


def wave_frieze(mesh, stations, side, start, end, count):
    for i in range(count):
        y = start + (end - start) * (i + .5) / count
        beam, deck, _ = interpolate(stations, y)
        z = .32 + (deck - .32) * .55
        half = (end - start) / count * .44
        points = []
        for j in range(9):
            t = j / 8
            v = y + (2 * t - 1) * half
            b, d, _ = interpolate(stations, v)
            dz = .16 * math.sin(math.tau * t)
            x = b * (.93 + .062 * (z + dz - .32) / (d - .41)) + .043
            points.append((side * x, v, z + dz))
        mesh.tube(points, .028, "gold", 5)
        mesh.disk((side * (beam * .971 + .03), y, z + .253),
                  (side, 0, 0), .063, .043, "cream", 6)


def outfit(level, stations, material):
    def deck(y):
        return interpolate(stations, y)[1] + .018

    structures, supplies, rig = Mesh(), Mesh(), Mesh()
    if level == 1:
        awning(structures, 0, -2.75, deck(-2.75), 1.72, 1.74, .26, "coral")
        bench = deck(-3.36)
        structures.box((0, -3.36, bench + .29), (1.19, .32, .15), "oak", .08)
        for x in (-.42, .42):
            structures.box((x, -3.36, bench + .123), (.14, .25, .25), "endgrain", .028)
        structures.box((0, 3.09, deck(3.09) + .18), (.89, .42, .32), "cedar", .085, top="pine")
        crate(supplies, -.53, 2.27, deck(2.27), .76, -.14)
        sack(supplies, .39, 2.39, deck(2.39), .83)
        lantern(supplies, .69, -2.03, deck(-2.03) + 1.62, .77)
        scallop(supplies, (0, 3.91, 1.06), (1, 0, 0), (0, 1, 0), .28)
    elif level == 2:
        wheelhouse(structures, 0, 2.73, deck(2.73), 2.20, 1.8, 1.88, "sea")
        rig.tube(((0, 2.71, 3.03), (0, 2.51, 4.70)), .074, "sea_shadow", 8, tip=.036)
        pennant(rig, 0, 2.51, 4.50, .87, "coral")
        structures.box((0, -4.19, deck(-4.19) + .24), (2.15, .54, .45), "cedar", .10, top="oak")
        net(supplies, .35, -4.49, deck(-4.14) + .05)
        crate(supplies, -.74, -3.58, deck(-3.58), .94, .12)
        crate(supplies, -1.13, -2.72, deck(-2.72), .72, -.10)
        sack(supplies, .29, -2.36, deck(-2.36))
        for side in (-1, 1):
            portholes(supplies, stations, ((-3.72, .18), (2.63, .17), (3.24, .17)), side, "bronze")
            lantern(supplies, side * 1.12, 2.28, deck(2.28) + 1.29)
        scallop(supplies, (0, 4.82, deck(4.82)), (1, 0, 0), (0, 1, 0), .36)
    elif level == 3:
        z = deck(-4.71)
        structures.box((0, -4.71, z + .43), (4.59, 4.00, .86), "sea_shadow", .29, top="oak")
        steps(structures, 0, -1.86, deck(-1.86), 1.22, .91, .86, 5, -1)
        wheelhouse(structures, 0, -5.30, z + .86, 3.23, 2.34, 1.91, "sea")
        rail_box(structures, 0, -3.62, z + .86, 4.16, 1.68, "bronze", gap=True)
        rig.tube(((0, -5.62, z + 2.95), (0, -5.64, 6.46)), .083, "endgrain", 8, tip=.047)
        rig.tube(((-.53, -5.63, 5.78), (.53, -5.63, 5.78)), .037, "bronze", 6)
        pennant(rig, 0, -5.64, 6.19, .95, "sea")
        for side in (-1, 1):
            pen(structures, side * 1.49, 3.14, deck(3.14), 2.27, 2.34)
            portholes(supplies, stations,
                      ((-5.43, .25), (-4.5, .25), (-3.57, .25), (3.2, .25), (4.2, .25)), side, "gold")
            lantern(supplies, side * 2.00, -3.08, z + 1.87, 1.1)
        crate(supplies, 0, 5.29, deck(5.29), 1.27, .09)
        sack(supplies, .61, 5.38, deck(5.38), 1.1)
        scallop(supplies, (0, 7.89, deck(7.89)), (1, 0, 0), (0, 1, 0), .54)
    elif level == 4:
        aft = deck(-7.29)
        fore = deck(7.00)
        structures.box((0, -7.49, aft + .46), (5.72, 3.86, .92), "sea_shadow", .35, top="oak")
        wheelhouse(structures, 0, -7.85, aft + .92, 4.06, 2.53, 1.98, "coral")
        steps(structures, 0, -5.02, deck(-5.02), 1.45, .85, .96, 5, -1)
        structures.box((0, 7.08, fore + .49), (5.27, 3.18, .98), "ivory", .36, top="oak")
        steps(structures, 0, 4.20, deck(4.20), 1.41, 1.31, fore + .98 - deck(4.20), 8, 1)
        rail_box(structures, 0, 7.11, fore + .98, 4.67, 2.92, "bronze", gap=True)
        mast(rig, stations, 3.78, 11.88, .145)
        square_sail(rig, 3.87, 6.15, 10.18, 6.43, 1.14, "linen")
        pennant(rig, 0, 3.78, 11.60, 1.44, "coral")
        mast(rig, stations, -3.75, 9.25, .113)
        lateen(rig, 0, -3.75, 5.15, 8.98, 5.10, "coral")
        for side in (-1, 1):
            pen(structures, side * 2.61, -2.06, deck(-2.06), 2.48, 3.29)
            portholes(supplies, stations, tuple((y, .28) for y in
                      (-8.8, -7.66, -6.52, -3.50, -2.36, 3.48, 4.62, 5.76, 6.90)), side, "gold")
            wave_frieze(supplies, stations, side, .3, 2.3, 2)
            wave_frieze(supplies, stations, side, 8.0, 11.7, 3)
            lantern(supplies, side * 2.23, 8.39, fore + 2.04, 1.35)
            crate(supplies, side * 2.56, 3.45, deck(3.45), 1.19, .12 * side)
            sack(supplies, side * 2.65, 4.19, deck(4.19), 1.21)
        scallop(supplies, (0, 12.86, deck(12.86) - .04), (1, 0, 0), (0, 1, 0), .83)
    else:
        aft = deck(-13.08)
        fore = deck(11.28)
        structures.box((0, -13.10, aft + .51), (8.10, 5.12, 1.02), "ivory", .49, top="oak")
        structures.box((0, -14.04, aft + 1.45), (6.65, 2.88, .88), "sea_shadow", .37, top="pine")
        wheelhouse(structures, 0, -14.13, aft + 1.89, 4.67, 2.58, 2.08, "lavender")
        rail_box(structures, 0, -12.34, aft + 1.02, 7.15, 3.21, "gold", gap=True)
        steps(structures, 0, -9.12, deck(-9.12), 1.77, 1.51, aft + 1.02 - deck(-9.12), 7, -1)
        structures.box((0, 11.33, fore + .48), (6.92, 4.19, .96), "ivory", .43, top="pine")
        structures.box((0, 13.14, fore + 1.22), (5.57, 2.72, .55), "sea_shadow", .36, top="oak")
        steps(structures, 0, 7.54, deck(7.54), 1.75, 1.73, fore + .96 - deck(7.54), 7, 1)
        rail_box(structures, 0, 11.29, fore + .96, 6.45, 3.71, "bronze", gap=True)
        mast(rig, stations, 10.35, 15.36, .158)
        square_sail(rig, 10.47, 7.65, 13.85, 7.92, 1.52, "sea")
        mast(rig, stations, 3.82, 18.87, .201)
        square_sail(rig, 3.93, 9.60, 16.23, 9.84, 2.02, "linen")
        pennant(rig, 0, 3.82, 18.50, 1.89, "sea")
        mast(rig, stations, -8.00, 14.62, .159)
        square_sail(rig, -7.87, 8.12, 12.84, 7.64, 1.42, "lavender")
        pennant(rig, 0, -8, 14.40, 1.24, "lavender")
        for side in (-1, 1):
            pen(structures, side * 3.18, -4.83, deck(-4.83), 3.69, 5.53)
            awning(structures, side * 3.18, -6.24, deck(-6.24) + .08, 2.45, 2.04, .40, "sea")
            portholes(supplies, stations, tuple((y, .34) for y in
                      (-15.12, -13.90, -12.68, -11.46, -8.10, -6.82, -5.54, -4.26, -2.98,
                       2.98, 4.26, 5.54, 6.82, 8.10, 9.38, 10.66)), side, "gold")
            wave_frieze(supplies, stations, side, -11.1, -8.55, 2)
            wave_frieze(supplies, stations, side, -2.33, 2.33, 4)
            wave_frieze(supplies, stations, side, 11.45, 17.78, 5)
            for y in (-9.44, -1.79, 4.9, 8.19, 12.06):
                width = interpolate(stations, y)[0]
                stanchion = side * (width - .51)
                z = deck(y)
                supplies.tube(((stanchion, y, z), (stanchion, y, z + 1.27)), .063, "sea_shadow")
                lantern(supplies, stanchion, y, z + 1.41, 1.44)
            for y in (3.44, 4.63, 5.81, 6.93):
                crate(supplies, side * (3.22 + .13 * math.sin(y)), y, deck(y), 1.33, .14 * side)
                sack(supplies, side * 4.17, y + .30, deck(y + .30), 1.31)
            scallop(supplies, (side * 4.88, -14.04, aft + .84),
                    (0, 1, 0), (side, 0, 0), 1.06)
        scallop(supplies, (0, 18.80, deck(18.80) - .19), (1, 0, 0), (0, 1, 0), 1.36)
        scallop(supplies, (0, -18.87, deck(-18.87) + .03), (1, 0, 0), (0, -1, 0), 1.54, "gold", "mist")
    structures.object("03 · Deck architecture", material)
    supplies.object("04 · Cargo and ornament", material)
    if rig.faces:
        rig.object("05 · Spars and canvas", material)


def build(level):
    reset()
    name = f"Ship_L{level}"
    material = palette_material()
    stations, upper = hull(level, material)
    deck = Mesh()
    deck_details(deck, stations, level, upper)
    deck.object("02 · Planked deck and rails", material)
    outfit(level, stations, material)
    scene = bpy.context.scene
    scene.name = f"{name} · {NAMES[level - 1]}"
    scene["Waterline"] = "Z = 0 m | Bow +Y | Origin amidships"
    scene["Operations platform"] = "3 m × 3 m clear dive shaft and 5.92 m × 5.12 m platform recess"
    for screen in bpy.data.screens:
        for area in screen.areas:
            if area.type == "VIEW_3D":
                view = area.spaces.active
                view.region_3d.view_rotation = Vector((-1.0, -1.30, -.73)).to_track_quat("-Z", "Y")
                view.region_3d.view_distance = HULLS[level - 1][0] * 1.28
                view.region_3d.view_location.z = HULLS[level - 1][0] * .12
                view.shading.color_type = "TEXTURE"
    bpy.ops.wm.save_as_mainfile(filepath=str(SOURCE / f"{name}.blend"), relative_remap=False, compress=True)

    meshes = [obj for obj in scene.objects if obj.type == "MESH"]
    bpy.ops.object.select_all(action="DESELECT")
    for obj in meshes:
        obj.select_set(True)
    bpy.context.view_layer.objects.active = meshes[0]
    bpy.ops.object.join()
    obj = bpy.context.object
    obj.name = obj.data.name = name
    bpy.ops.export_scene.fbx(
        filepath=str(DESTINATION / f"{name}.fbx"), use_selection=True, object_types={"MESH"},
        axis_forward="-Z", axis_up="Y", global_scale=1, apply_unit_scale=True,
        apply_scale_options="FBX_SCALE_UNITS", bake_space_transform=False, bake_anim=False,
        add_leaf_bones=False, mesh_smooth_type="OFF", use_triangles=True, use_tspace=True,
        path_mode="RELATIVE",
    )


def clip_against_box(vertices, low, high):
    """Clip a triangle against the six planes, including edge crossings of the box."""
    for axis in range(3):
        for bound, sign in ((low[axis], 1), (high[axis], -1)):
            if not vertices:
                return vertices
            clipped = []
            previous = vertices[-1]
            before = sign * (previous[axis] - bound)
            for point in vertices:
                after = sign * (point[axis] - bound)
                if (before >= 0) != (after >= 0):
                    clipped.append(previous.lerp(point, before / (before - after)))
                if after >= 0:
                    clipped.append(point)
                previous, before = point, after
            vertices = clipped
    return vertices


def measurements(level, label):
    bpy.context.view_layer.update()
    meshes = [obj for obj in bpy.context.scene.objects if obj.type == "MESH"]
    assert meshes, label
    assert len({mat for obj in meshes for mat in obj.data.materials}) == 1, label
    all_points = []
    count = 0
    collisions = [0, 0]
    for obj in meshes:
        assert obj.location.length < .0001 and (obj.scale - Vector((1, 1, 1))).length < .0001, obj.name
        # Read evaluated geometry, with FBX coordinate conversion included.
        points = [obj.matrix_world @ v.co for v in obj.data.vertices]
        all_points.extend(points)
        obj.data.calc_loop_triangles()
        count += len(obj.data.loop_triangles)
        for tri in obj.data.loop_triangles:
            corners = [points[index] for index in tri.vertices]
            if min(p.z for p in corners) >= 0:
                continue
            for i, (low, high) in enumerate((SHAFT, PLATFORM)):
                collisions[i] += bool(clip_against_box(corners, low, high))
    low = tuple(min(p[i] for p in all_points) for i in range(3))
    high = tuple(max(p[i] for p in all_points) for i in range(3))
    width, length, height = (b - a for a, b in zip(low, high))
    print(f"{label} L{level}: {length:.3f} × {width:.3f} × {height:.3f} m | "
          f"{count:,} tris | min Z {low[2]:.3f} m | shaft hits {collisions[0]} | platform hits {collisions[1]}",
          flush=True)
    nominal_length, nominal_width, _ = HULLS[level - 1]
    low_budget, high_budget = TRIANGLE_BUDGETS[level - 1]
    assert abs(length - nominal_length) < .21 and abs(width - nominal_width) < .36, label
    assert abs(low[1] + high[1]) < .23 and abs(low[0] + high[0]) < .1, label
    assert low[2] >= -1.6001 and collisions == [0, 0], label
    assert low_budget <= count <= high_budget, (label, count)
    return low, high, count


def verify(levels):
    for level in levels:
        name = f"Ship_L{level}"
        bpy.ops.wm.open_mainfile(filepath=str(SOURCE / f"{name}.blend"))
        source = measurements(level, "BLEND")
        image = next(image for image in bpy.data.images if image.name.startswith(ATLAS))
        assert image.packed_file.data == (DESTINATION / ATLAS).read_bytes(), name
        reset()
        bpy.ops.import_scene.fbx(filepath=str(DESTINATION / f"{name}.fbx"), use_anim=False)
        exported = measurements(level, "FBX")
        obj, = bpy.context.scene.objects
        assert obj.name == name and len(obj.data.uv_layers) == 1 and obj.parent is None, name
        assert max(abs(angle) for angle in obj.rotation_euler) < 1e-4, name
        material = obj.active_material
        color = material.node_tree.nodes.get("Principled BSDF").inputs["Base Color"]
        assert material.name == MATERIAL and color.is_linked, name
        image = color.links[0].from_node.image
        assert Path(bpy.path.abspath(image.filepath)) == DESTINATION / ATLAS, name
        assert all(polygon.area > 1e-10 for polygon in obj.data.polygons), name
        assert source[2] == exported[2] and all(
            abs(a - b) < 1e-4 for bound, converted in zip(source[:2], exported[:2])
            for a, b in zip(bound, converted)), name
    print("PASS: source and FBX budgets, metre scale, waterline pivot, atlas, shaft and platform recess")


def review_device(scene):
    if sys.platform == "win32":
        import ctypes
        from ctypes import wintypes

        user = ctypes.WinDLL("user32")
        user.GetThreadDesktop.restype = wintypes.HANDLE
        user.GetUserObjectInformationW.argtypes = (
            wintypes.HANDLE, ctypes.c_int, wintypes.LPVOID, wintypes.DWORD,
            ctypes.POINTER(wintypes.DWORD))
        desktop = user.GetThreadDesktop(ctypes.windll.kernel32.GetCurrentThreadId())
        receives_input = wintypes.BOOL()
        ok = user.GetUserObjectInformationW(desktop, 6, ctypes.byref(receives_input),
                                             ctypes.sizeof(receives_input), None)
        if ok:
            print(f"Blender background={bpy.app.background}; desktop UOI_IO={bool(receives_input.value)}")

    preferences = bpy.context.preferences.addons["cycles"].preferences
    for backend in ("CUDA", "OPTIX", "HIP", "ONEAPI", "METAL"):
        try:
            preferences.compute_device_type = backend
            preferences.refresh_devices()
        except (RuntimeError, TypeError):
            continue
        hardware = [device for device in preferences.devices if device.type == backend]
        if hardware:
            for device in preferences.devices:
                device.use = device in hardware
            scene.cycles.device = "GPU"
            print(f"Cycles render device: {backend} / {', '.join(d.name for d in hardware)}", flush=True)
            return
    print("Cycles render device: CPU", flush=True)


def studio(resolution, floor_z):
    scene = bpy.context.scene
    scene.render.engine = "CYCLES"
    scene.cycles.samples = 28
    scene.cycles.use_denoising = True
    scene.cycles.seed = 14
    scene.cycles.transparent_max_bounces = 6
    scene.render.resolution_x, scene.render.resolution_y = resolution
    scene.render.resolution_percentage = 100
    scene.render.image_settings.file_format = "PNG"
    scene.render.image_settings.color_mode = "RGB"
    scene.render.image_settings.compression = 35
    scene.view_settings.view_transform = "AgX"
    scene.world = bpy.data.worlds.new("Review sky")
    sky = scene.world.node_tree.nodes.get("Background")
    sky.inputs["Color"].default_value = (.74, .84, .97, 1)
    sky.inputs["Strength"].default_value = .53
    review_device(scene)

    bpy.ops.mesh.primitive_plane_add(size=2000, location=(0, 0, floor_z))
    ground = bpy.data.materials.new("Sea mist studio floor")
    shader = ground.node_tree.nodes.get("Principled BSDF")
    shader.inputs["Base Color"].default_value = (.48, .64, .615, 1)
    shader.inputs["Roughness"].default_value = .91
    bpy.context.object.data.materials.append(ground)
    for name, direction, color, energy in (
        ("Warm key", (-.42, -.56, -.92), (1, .87, .72), 2.15),
        ("Cool fill", (.52, .38, -.84), (.72, .86, 1), .57),
    ):
        data = bpy.data.lights.new(name, "SUN")
        data.energy = energy
        data.angle = math.radians(16)
        data.color = color
        obj = bpy.data.objects.new(name, data)
        scene.collection.objects.link(obj)
        obj.rotation_euler = Vector(direction).to_track_quat("-Z", "Y").to_euler()
    data = bpy.data.cameras.new("Orthographic review")
    data.type = "ORTHO"
    data.clip_end = 1600
    camera = bpy.data.objects.new(data.name, data)
    scene.collection.objects.link(camera)
    scene.camera = camera
    return scene, camera


def aim(camera, view, target, scale):
    direction = Vector(view).normalized()
    # Keep the lower orthographic rays above the studio floor in the shallow elevations.
    camera.location = Vector(target) + max(155, scale * .24 / direction.z) * direction
    camera.rotation_euler = (-direction).to_track_quat("-Z", "Y").to_euler()
    camera.data.ortho_scale = scale
    rotation = camera.rotation_euler.to_quaternion()
    return rotation @ Vector((1, 0, 0)), rotation @ Vector((0, 1, 0))


def ink_material():
    mat = bpy.data.materials.new("Review ink")
    nodes = mat.node_tree.nodes
    emission = nodes.new("ShaderNodeEmission")
    emission.inputs[0].default_value = (.019, .056, .056, 1)
    mat.node_tree.links.new(emission.outputs[0], nodes.get("Material Output").inputs["Surface"])
    return mat


def overlay(camera, ink, text, x, y, size, align="LEFT"):
    data = bpy.data.curves.new(text, "FONT")
    data.body = text
    data.align_x = align
    data.size = size
    data.space_character = 1.08
    obj = bpy.data.objects.new(text, data)
    bpy.context.scene.collection.objects.link(obj)
    obj.parent = camera
    obj.location = (x, y, -7)
    data.materials.append(ink)


def view_bounds(meshes, axis):
    coordinates = [(obj.matrix_world @ v.co).dot(axis) for obj in meshes for v in obj.data.vertices]
    return min(coordinates), max(coordinates)


def render_still(scene, filename):
    scene.render.filepath = str(RENDERS / filename)
    bpy.ops.render.render(write_still=True)


def ship_still(level):
    bpy.ops.wm.open_mainfile(filepath=str(SOURCE / f"Ship_L{level}.blend"))
    meshes = list(bpy.context.scene.objects)
    floor, _ = view_bounds(meshes, Vector((0, 0, 1)))
    scene, camera = studio((1600, 1152), floor - .12)
    view = (1, .84, .66)
    right, up = aim(camera, view, (0, 0, 0), 1)
    left, right_edge = view_bounds(meshes, right)
    bottom, top = view_bounds(meshes, up)
    scale = max((right_edge - left) * 1.26, (top - bottom) * 1.90)
    target = right * ((left + right_edge) / 2) + up * ((bottom + top) / 2 + scale * .037)
    aim(camera, view, target, scale)
    ink = ink_material()
    overlay(camera, ink, "PROJECT ATLANTIS   /   FLEET DEVELOPMENT", -scale * .455, scale * .307,
            scale * .0125)
    overlay(camera, ink, NAMES[level - 1], -scale * .455, scale * .269, scale * .032)
    overlay(camera, ink, f"L{level:02}   /   {HULLS[level - 1][0]} m",
            scale * .455, -scale * .312, scale * .016, "RIGHT")
    render_still(scene, f"Ship_L{level}_ThreeQuarter.png")


def read_ship(level):
    name = f"Ship_L{level}"
    with bpy.data.libraries.load(str(SOURCE / f"{name}.blend"), link=False) as (available, imported):
        imported.objects = available.objects
    root = bpy.data.objects.new(name, None)
    bpy.context.scene.collection.objects.link(root)
    for mesh in imported.objects:
        bpy.context.scene.collection.objects.link(mesh)
        mesh.parent = root
    return root, imported.objects


def import_reference(relative, atlas):
    before = set(bpy.context.scene.objects)
    path = CONTENT / relative
    bpy.ops.import_scene.fbx(filepath=str(path), use_anim=False)
    objects = [obj for obj in bpy.context.scene.objects if obj not in before]
    meshes = [obj for obj in objects if obj.type == "MESH"]
    assert meshes, relative
    root = bpy.data.objects.new(path.stem + " · review reference", None)
    bpy.context.scene.collection.objects.link(root)
    for obj in objects:
        if obj.parent not in objects:
            world = obj.matrix_world.copy()
            obj.parent = root
            obj.matrix_world = world
    image = bpy.data.images.load(str(path.with_name(atlas)), check_existing=True)
    for mat in {m for obj in meshes for m in obj.data.materials if m}:
        tree = mat.node_tree
        shader = tree.nodes.get("Principled BSDF")
        if "bubble" in mat.name.lower():
            rim = tree.nodes.new("ShaderNodeFresnel")
            rim.inputs[0].default_value = 1.09
            transparent = tree.nodes.new("ShaderNodeBsdfTransparent")
            mix = tree.nodes.new("ShaderNodeMixShader")
            tree.links.new(rim.outputs[0], mix.inputs[0])
            tree.links.new(transparent.outputs[0], mix.inputs[1])
            tree.links.new(shader.outputs[0], mix.inputs[2])
            tree.links.new(mix.outputs[0], tree.nodes.get("Material Output").inputs["Surface"])
        elif shader and "glass" not in mat.name.lower() and not shader.inputs["Base Color"].is_linked:
            texture = tree.nodes.new("ShaderNodeTexImage")
            texture.image = image
            tree.links.new(texture.outputs["Color"], shader.inputs["Base Color"])
    return root, meshes


def arrange_row(camera, ink, entries, right, up, view, baseline, caption_y, gap, scale):
    bpy.context.view_layer.update()
    spans = [view_bounds(meshes, right) for _, meshes, _ in entries]
    used = sum(high - low for low, high in spans) + (len(entries) - 1) * gap
    assert used < scale * .93, (used, scale)
    cursor = -used / 2
    backward = Vector((-view[0], -view[1], 0)).normalized()
    for (root, _, caption), (low, high) in zip(entries, spans):
        root.location += right * (cursor - low) + backward * (baseline / backward.dot(up))
        overlay(camera, ink, caption, cursor + (high - low) / 2, caption_y, scale * .0122, "CENTER")
        cursor += high - low + gap


def scale_bar(camera, ink, scale, y):
    start = scale * .45 - 10
    mesh = Mesh()
    mesh.box((start + 5, y, 0), (10, .036 * scale / 128, .03), "night")
    for x in (start, start + 5, start + 10):
        mesh.box((x, y, 0), (.053, .36, .031), "night")
    obj = mesh.object("10 metre scale bar", ink)
    obj.parent = camera
    obj.location.z = -7
    overlay(camera, ink, "10 m", start + 5, y - .82, scale * .0095, "CENTER")


def lineup(last_level, tag, view, references=False):
    reset()
    resolution = (3264, 1512) if references else (3264, 1184)
    scene, camera = studio(resolution, -1.68)
    scale = max(35, sum(hull[0] for hull in HULLS[:last_level]) * 1.24)
    right, up = aim(camera, view, (0, 0, 0), scale)
    ink = ink_material()
    ratio = resolution[1] / resolution[0]
    top = scale * (ratio * .5 - .045)
    overlay(camera, ink, "PROJECT ATLANTIS   /   FLEET DEVELOPMENT", -scale * .451, top,
            scale * .0125)
    overlay(camera, ink, {"Side": "Side elevation", "Front": "Bow elevation",
                          "ThreeQuarter": "Three-quarter view", "Scale": "Fleet scale comparison"}[tag],
            -scale * .451, top - scale * .032, scale * .024)
    ships = [(*read_ship(level), f"L{level}   /   {HULLS[level - 1][0]} m")
             for level in range(1, last_level + 1)]
    gap = scale * (.083 if tag == "Front" else .024)
    arrange_row(camera, ink, ships, right, up, view, scale * (-.007 if references else -.078),
                scale * (-.063 if references else -.138), gap, scale)
    if references:
        player, crab, whale = [import_reference(*spec) for spec in (
            ("Characters/Nerisi/Nerisi_Explorer.fbx", "Nerisi_BaseColor.png"),
            ("Creatures/Crab/Creature_DiggerCrab_L5.fbx", "Creature_DiggerCrab_L5_BaseColor.png"),
            ("Creatures/Whale/Creature_Whale_L5.fbx", "Creature_Whale_L5_BaseColor.png"),
        )]
        bpy.context.view_layer.update()
        vertical = Vector((0, 0, 1))
        longitudinal = Vector((0, 1, 0))
        player_low, player_high = view_bounds(player[1], vertical)
        player_height = player_high - player_low
        print(f"Scale references: Atlantean FBX {player_height:.3f} m tall; "
              "posed on the 1.800 m gameplay height reference", flush=True)
        player[0].scale = (1.8 / player_height,) * 3
        whale_low, whale_high = view_bounds(whale[1], longitudinal)
        assert abs(whale_high - whale_low - 23) < .02, (whale_low, whale_high)
        bpy.context.view_layer.update()
        for root, meshes in (player, crab, whale):
            bottom, _ = view_bounds(meshes, vertical)
            root.location.z = -1.43 - bottom
        arrange_row(camera, ink, ((*player, "ATLANTEAN   /   1.8 m"), (*crab, "CRAB L5"),
                                  (*whale, "WHALE L5   /   23 m")),
                    right, up, view, -scale * .143, -scale * .178, scale * .118, scale)
    scale_bar(camera, ink, scale, -scale * (.198 if references else .158))
    render_still(scene, f"Ship_Lineup_L1-L{last_level}_{tag}.png")


def render_growth(last_level):
    for tag, view in (("Side", (1, 0, .09)), ("Front", (0, 1, .11)),
                      ("ThreeQuarter", (1, .76, .57))):
        lineup(last_level, tag, view)
    if last_level == 5:
        lineup(last_level, "Scale", (.94, .44, .53), references=True)
    for level in range(1, last_level + 1):
        ship_still(level)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--level", type=int, choices=range(1, 6))
    mode = parser.add_mutually_exclusive_group()
    mode.add_argument("--no-render", action="store_true")
    mode.add_argument("--growth-renders", action="store_true")
    mode.add_argument("--verify", action="store_true")
    args = parser.parse_args(sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else [])
    if args.verify:
        verify((args.level,) if args.level else range(1, 6))
    elif args.growth_renders:
        render_growth(args.level or 5)
    else:
        level = args.level or 1
        build(level)
        if not args.no_render:
            ship_still(level)


if __name__ == "__main__":
    main()
