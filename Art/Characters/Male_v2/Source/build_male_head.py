"""Build ATL-D06.0.1b from an empty scene with Blender 5.3."""

import argparse
import math
import sys
from pathlib import Path

import bmesh
import bpy
import numpy as np
from mathutils import Vector
from mathutils.bvhtree import BVHTree


ROOT = Path(__file__).resolve().parents[1]
CONCEPT = ROOT.parents[2] / "docs/references/Atlantean_Character_Concept_v1.png"
TAU = math.tau
EYE_RADIUS = .291
EYE_DEPTH = .221
EYE_X, EYE_Y, EYE_Z = .427, -.475, 1.116
IRIS_RADIUS = .604
GAZE = Vector((.058, -1., .225)).normalized()
ANGLES = [
    0, .043, .086, .129, .174, .226, .30, .38, .47, .57, .68, .80,
    .93, 1.07, 1.19, 1.32, 1.46, 1.61, 1.76, 1.91, 2.06, 2.21,
    2.36, 2.51, 2.66, 2.81, 2.96, math.pi,
]
# Height, width, foremost depth, rear depth. Front faces negative Y.
PROFILE = [
    (-.35, .509, -.195, .714), (-.326, .566, -.234, .756), (-.27, .572, -.237, .766),
    (-.19, .561, -.233, .769), (-.10, .552, -.240, .777), (-.02, .570, -.280, .797),
    (.055, .597, -.373, .826), (.112, .639, -.522, .855), (.164, .697, -.680, .885),
    (.224, .777, -.765, .920), (.30, .837, -.779, .960), (.40, .895, -.763, .999),
    (.56, .927, -.744, 1.050),
    (.73, .968, -.729, 1.104), (.90, .979, -.717, 1.156),
    (1.10, .946, -.735, 1.192), (1.31, .926, -.750, 1.205),
    (1.48, .904, -.754, 1.172), (1.63, .858, -.718, 1.104),
    (1.77, .769, -.635, 1.006), (1.87, .656, -.511, .875),
    (1.961, .498, -.349, .704), (2.028, .268, -.110, .494),
    (2.049, .109, .081, .326),
]
HEIGHTS = sorted(set([p[0] for p in PROFILE] + [
    .335, .46, .51, .615, .665, .704, .733, .762, .793, .825, .86,
    .89, .94, .99, 1.04, 1.15, 1.20, 1.25, 1.37, 1.43, 1.56, 1.70, 1.81,
]))
HAIRLINE = [
    (0, 1.605), (.22, 1.585), (.46, 1.630), (.67, 1.619), (.86, 1.554),
    (1.02, 1.435), (1.16, 1.280), (1.30, 1.140), (1.40, 1.085), (1.53, 1.197),
    (1.72, 1.262), (1.94, 1.242), (2.19, 1.157), (2.55, 1.035), (math.pi, .943),
]
VIEWS = {
    "Head_Front": (0, -8, .18),
    "Head_Side": (-8, 0, .06),
    "Head_Back": (0, 8, .16),
    "Head_ThreeQuarter": (-3.0, -7.1, -.44),
    "Head_ThreeQuarter_Left": (3.3, -7, .23),
}


def mix(a, b, t):
    return a + (b - a) * t


def smooth(low, high, value):
    t = min(1., max(0., (value - low) / (high - low)))
    return t * t * (3 - 2 * t)


def bell(x, z, center_x, center_z, width, height):
    return math.exp(-(((x - center_x) / width) ** 2 + ((z - center_z) / height) ** 2))


def blend_minimum(a, b, radius):
    blend = max(0, radius - abs(a-b))
    return min(a, b) - blend*blend/(4*radius)


def srgb(rgb):
    return tuple(c / 12.92 if c <= .04045 else ((c + .055) / 1.055) ** 2.4 for c in rgb)


def color(rgb):
    return (*srgb(rgb), 1.)


def table_sample(rows, x):
    """Cubic Hermite profile through hand-placed sections."""
    for index, (key, *right) in enumerate(rows[1:], 1):
        if x <= key:
            left_key, *left = rows[index - 1]
            prev_key, *prev = rows[max(index - 2, 0)]
            next_key, *following = rows[min(index + 1, len(rows) - 1)]
            length = key - left_key
            t = (x - left_key) / length
            return tuple(
                (2*t**3 - 3*t*t + 1)*a + (t**3 - 2*t*t + t)*length*(b-p)/(key-prev_key)
                + (-2*t**3 + 3*t*t)*b + (t**3 - t*t)*length*(n-a)/(next_key-left_key)
                for a, b, p, n in zip(left, right, prev, following)
            )
    return tuple(rows[-1][1:])


def front_landmarks(x, z):
    u = abs(x)
    brow_height = 1.32 + .055 * math.exp(-((u-.40)/.24)**2)
    cheek_height = .744 + .070*smooth(.31, .87, u)
    return (
        .149 * bell(u, z, .582, cheek_height, .310, .204)
        + .020 * bell(u, z, .662, .637, .299, .248)
        - .023 * bell(u, z, .657, .514, .242, .144)
        + .042 * bell(u, z, .125, .585, .318, .182)
        + .020 * bell(u, z, .391, .630, .152, .131)
        + .046 * bell(u, z, .093, .267, .325, .154)
        + .083 * bell(u, z, .411, brow_height, .359, .155)
        + .034 * bell(u, z, .050, 1.269, .130, .192)
        - .097 * bell(u, z, EYE_X, 1.113, .258, .187)
        + .095 * bell(u, z, .0, 1.021, .124, .241)
        + .158 * bell(u, z, .0, .848, .109, .102)
        + .119 * bell(u, z, .135, .782, .064, .067)
        + .041 * bell(u, z, .016, .742, .050, .066)
        + .017 * bell(u, z, .035, .666, .026, .067)
        - .010 * bell(u, z, .0, .656, .023, .062)
        - .048 * bell(u, z, .108, .747, .040, .027)
        - .029 * bell(u, z, .211, .793, .029, .061)
        - .015 * bell(u, z, .370, .580, .056, .064)
        - .020 * bell(u, z, .0, .390, .238, .070)
    )


def eye_surface(x, z, radius=EYE_RADIUS):
    horizontal = abs(x) - EYE_X
    depth = 1 - (horizontal**2 + (z - EYE_Z)**2)/radius**2
    return EYE_Y - EYE_DEPTH*math.sqrt(depth) if depth > 0 else None


def skin_depth(x, z, facing, center, front):
    curvature = mix(.79, .57, bell(x, z, 0, .98, 1.65, .48))
    # A rounded transition through the temple avoids the sharp derivative of
    # a fractional power at the join to the side of the skull.
    rounding = (facing+.075)**curvature - .075**curvature
    rounding /= 1.075**curvature - .075**curvature
    depth = center + (front-center)*rounding
    depth -= front_landmarks(x, z)*smooth(0, .67, facing)
    depth -= .031*bell(abs(x), z, .207, -.12, .094, .196)
    globe = eye_surface(x, z, EYE_RADIUS+.027)
    if globe is not None:
        depth = blend_minimum(depth, globe-.027, .061)
    return depth


def skull_center(height):
    return .122 + .168*(1-smooth(-.25, .47, height)) + .096*smooth(1.36, 2.05, height)


def patch_depth(x, z):
    width, front, _ = table_sample(PROFILE, z)
    facing = math.sqrt(max(0., 1-(x/width)**2))
    return skin_depth(x, z, facing, skull_center(z), front)


def skull(angle, height):
    width, front, back = table_sample(PROFILE, height)
    tangent, facing = math.sin(angle), math.cos(angle)
    jaw = bell(abs(angle), height, 1.50, .387, .61, .237)
    under_jaw = bell(abs(angle), height, 1.32, .167, .60, .121)
    x = (width + .043*jaw - .014*under_jaw) * tangent
    z = height + smooth(-.35, .08, height)*(
        .088*(1-facing)*math.exp(-((height-.24)/.445)**2) + .022*jaw
    )
    center = skull_center(height)
    depth = front if facing >= 0 else back
    y = center + (depth - center) * abs(facing)**(.71 if facing >= 0 else .92)
    if facing > 0:
        y = skin_depth(x, z, facing, center, front)
    return Vector((x, y, z))


def face_color(point):
    x, y, z = point
    u = abs(x)
    front = smooth(-.09, -.65, y)
    tone = Vector((.747, .466, .336))
    tone = tone.lerp(Vector((.686, .417, .328)), .66 * bell(u, z, .59, .27, .68, .28))
    tone = tone.lerp(Vector((.805, .432, .345)), front * .61 * bell(u, z, .56, .730, .32, .222))
    tone = tone.lerp(Vector((.818, .443, .351)), front * .75 * bell(u, z, .025, .805, .21, .123))
    tone = tone.lerp(Vector((.856, .519, .387)), front * .46 * bell(u, z, .018, .842, .092, .065))
    tone = tone.lerp(Vector((.790, .530, .391)), front * .34 * bell(u, z, .54, 1.57, .52, .32))
    tone = tone.lerp(Vector((.434, .216, .165)), front * .43 * bell(u, z, .112, .747, .033, .020))
    return tuple(tone)


def scalp_distance(angle, z):
    edge = table_sample(HAIRLINE, abs(angle))[0]
    ripple = (.012*math.sin(9*angle) + .011*math.sin(16*angle+.82))*max(0., math.cos(angle))**2
    fade = 1+.53*smooth(2.04, math.pi, abs(angle))
    return (z-edge+ripple)/fade


class Cage:
    def __init__(self):
        self.vertices = []
        self.faces = []
        self.tones = []
        self.scalp = []
        self.ear_uv = []
        self.ear_pigment = []

    def point(self, point, rgb=None, scalp=-1., ear_uv=(0., 0.), ear_pigment=0.):
        index = len(self.vertices)
        self.vertices.append(point)
        self.tones.append(color(face_color(point) if rgb is None else rgb))
        self.scalp.append(scalp)
        self.ear_uv.append(ear_uv)
        self.ear_pigment.append(ear_pigment)
        return index

    def bridge(self, outer, inner):
        for i, first in enumerate(outer):
            j = (i + 1) % len(outer)
            self.faces.append((first, outer[j], inner[j], inner[i]))


def patch_perimeter(grid, left, right, low, high):
    row_low, row_high = HEIGHTS.index(low), HEIGHTS.index(high)
    bottom = [(column, row_low) for column in range(left, right)]
    outer = [(right, row) for row in range(row_low, row_high)]
    top = [(column, row_high) for column in range(right, left, -1)]
    inner = [(left, row) for row in range(row_high, row_low, -1)]
    perimeter = []
    for column, row in bottom + outer + top + inner:
        u = 2 * (column - left) / (right - left) - 1
        v = 2 * (HEIGHTS[row] - low) / (high - low) - 1
        perimeter.append((grid[column, row], math.atan2(v, u)))
    return perimeter


def oval_ear_root(cage, perimeter, side, left, right, low, high):
    first, last = sorted((ANGLES[abs(left)], ANGLES[abs(right)]))
    for index, angle in perimeter:
        azimuth = side*mix(first, last, .5+.5*side*math.cos(angle))
        height = mix(low, high, .5+.5*math.sin(angle))
        point = skull(azimuth, height)
        cage.vertices[index] = point
        cage.tones[index] = color(face_color(point))
        cage.scalp[index] = scalp_distance(azimuth, point.z)


def eye_patch(cage, perimeter, side):
    # The upper tarsal fold rolls over the globe, with a thin inner edge.
    # The lower transition follows the cheek plane.
    previous = [index for index, _ in perimeter]
    for stage in (.23, .44, .63, .80, .92, 1., 1.068):
        ring = []
        for index, angle in perimeter:
            u, v = math.cos(angle) * side, math.sin(angle)
            top = v >= 0
            x = side * (EYE_X + .239 * u)
            lid_height = .180 if top else .149
            z = EYE_Z + .015*u + math.copysign(abs(v)**.94, v)*lid_height*(1 + .09*u)
            target = Vector((x, eye_surface(x, z) - .019, z))
            outside = cage.vertices[index]
            if stage <= 1.:
                point = outside.lerp(target, stage)
                boundary_offset = outside.y - patch_depth(outside.x, outside.z)
                surface = patch_depth(point.x, point.z) + boundary_offset*(1-smooth(0., .56, stage))
                point.y = surface
                globe = eye_surface(point.x, point.z)
                if globe is not None:
                    roll = (.050 if top else .014)*math.exp(-((stage-.79)/.19)**2)*abs(v)
                    fold = globe - .020 - roll
                    covered = blend_minimum(surface, fold, .033)
                    point.y = mix(covered, fold, smooth(.60, 1., stage))
            else:
                point = target + Vector((-side*u*.008, .044, -v*.008))
            tone = Vector(face_color(point))
            if top:
                liner = smooth(.85, 1.0, stage)*(.41+.30*abs(v))
                tone = tone.lerp(Vector((.443, .215, .160)), liner)
            else:
                tone = tone.lerp(Vector((.791, .483, .378)), .24*smooth(.77, 1.0, stage))
            width = table_sample(PROFILE, point.z)[0]
            scalp = scalp_distance(math.asin(point.x/width), point.z)
            ring.append(cage.point(point, tuple(tone), scalp))
        cage.bridge(previous, ring)
        previous = ring


def jaw_test_weight(point):
    _, y, z = point
    return smooth(-.22, .17, z)*(1-smooth(.38, .63, z))*(1-smooth(.06, .59, y))


def mouth_patch(cage, perimeter, corner_index):
    # Paired samples start at the right commissure and run over the upper lip
    # to the left commissure, then back along the lower lip.
    outline = [index for index, _ in perimeter]
    previous = outline[corner_index:] + outline[:corner_index]
    exterior = previous[:]
    size = len(previous)
    half = size//2
    samples = []
    for i in range(size):
        angle = TAU*i/size
        u = math.cos(angle)
        v = 0. if i in (0, half) else math.sin(angle)
        smile = .508 + .064*u*u + .010*abs(u)**8 + .005*u
        samples.append((u, v, smile))
    test_weights = {}
    for stage in (.36, .66, .80, .91, 1.):
        ring = []
        for index, (u, v, smile) in zip(exterior, samples):
            x = .346*u
            upper = v >= 0
            fullness = abs(v)**1.28
            bow = .049 + .015*math.exp(-((abs(u)-.27)/.19)**2)
            border = v*bow if upper else -.065*fullness
            if stage <= .66:
                point = cage.vertices[index].lerp(Vector((x, 0., smile+border)), stage/.66)
                projection = .008*fullness*smooth(.36, .66, stage)
            else:
                lip = (stage-.66)/.34
                x *= 1-.025*lip*abs(u)**4
                projection = (.012 + (.032 if upper else .021)*math.sin(math.pi*lip))*fullness
                point = Vector((x, 0., smile+border*(1-lip)+.0019*v*lip))
            corner_recess = .022*smooth(.68, 1., stage)*abs(u)**8
            point.y = patch_depth(point.x, point.z) - projection + corner_recess
            point.y += (cage.vertices[index].y - patch_depth(cage.vertices[index].x, cage.vertices[index].z))*(
                1-smooth(0., .66, stage)
            )
            middle = Vector((.663, .368, .303) if upper else (.763, .431, .354))
            tone = Vector(face_color(point)).lerp(middle, smooth(.54, .93, stage)*(.23+.66*fullness))
            tone = tone.lerp(Vector((.425, .202, .158)), .40*smooth(.89, 1., stage))
            vertex = cage.point(point, tuple(tone))
            turn = mix(.30, .04 if upper else 1., abs(v)**.60)
            test_weights[vertex] = mix(jaw_test_weight(point), turn, smooth(.32, 1., stage))
            ring.append(vertex)
        cage.bridge(previous, ring)
        previous = ring

    # Inward-facing upper and lower lip lining diverge behind the nearly
    # closed seam. Both terminate in quad rows on a recessed back wall.
    for depth, width, height, tone in [
        (.014, .969, .004, (.478, .231, .192)),
        (.045, .947, .020, (.399, .176, .155)),
        (.099, .893, .049, (.268, .095, .084)),
        (.222, .768, .087, (.190, .063, .062)),
    ]:
        ring = []
        for u, v, smile in samples:
            x = .346*width*u
            point = Vector((x, patch_depth(x, smile)+depth, smile+height*v))
            index = cage.point(point, tone)
            test_weights[index] = mix(.30, .06 if v >= 0 else .91, abs(v)**.58)
            ring.append(index)
        cage.bridge(previous, ring)
        previous = ring

    upper = previous[:half+1]
    lower = [previous[-i % size] for i in range(half+1)]
    back = [upper[0]]
    for top, bottom in zip(upper[1:-1], lower[1:-1]):
        point = cage.vertices[top].lerp(cage.vertices[bottom], .5)
        point.y += .029
        index = cage.point(point, (.163, .049, .052))
        test_weights[index] = .41
        back.append(index)
    back.append(upper[-1])
    for first, second in ((upper, back), (back, lower)):
        for i in range(half):
            quad = (first[i], first[i+1], second[i+1], second[i])
            face = tuple(dict.fromkeys(quad))
            cage.faces.append(face)
    return test_weights


def ear_patch(cage, perimeter, side):
    # Rotate the leaf's cross-sections along the rearward sweep so the front
    # of the concha is exposed from both the front and the profile.
    sections = [
        (.09, .987, .312, .950, .164, .165, .161, .82),
        (.20, 1.027, .338, .948, .183, .188, .143, .53),
        (.31, 1.099, .373, .946, .216, .228, .139, .24),
        (.43, 1.193, .450, .951, .255, .245, .141, .04),
        (.56, 1.294, .548, .969, .258, .223, .139, 0.),
        (.68, 1.397, .655, 1.004, .223, .189, .122, 0.),
        (.79, 1.482, .750, 1.050, .179, .146, .094, 0.),
        (.88, 1.557, .833, 1.101, .122, .107, .069, 0.),
        (.95, 1.624, .907, 1.148, .072, .069, .043, 0.),
        (.99, 1.661, .955, 1.180, .029, .033, .019, 0.),
    ]
    previous = [index for index, _ in perimeter]
    attachment = {index: .38 for index in previous}
    for t, span, y, z, top, bottom, thickness, root_weight in sections:
        ring = []
        rotation = .80*smooth(.08, .60, t)
        normal_x, normal_y = math.sin(rotation), -math.cos(rotation)
        for index, angle in perimeter:
            u, v = math.cos(angle) * side, math.sin(angle)
            front = smooth(.13, -.54, u)
            bowl = front * bell(t, v, .56, .025, .26, .69)
            antihelix = front * bell(t, v, .48, -.42 + .91*t, .22, .165)
            crus = front * bell(t, v, .45, .63 - .52*t, .19, .153)
            tragus = front * bell(t, v, .24, -.20, .096, .23)
            lobe = front * bell(t, v, .355, -.70, .166, .291)
            helix = front*bell(t, v, .58, .78, .37, .203)
            lower_rim = front*bell(t, v, .67, -.77, .28, .185)
            relief = .113*bowl - .067*antihelix - .043*crus - .048*tragus - .057*lobe
            relief -= .090*helix + .054*lower_rim
            normal_distance = -thickness*u - relief
            ear_point = Vector((
                side*(span + normal_distance*normal_x),
                y + normal_distance*normal_y,
                z + v*(top if v >= 0 else bottom),
            ))
            base = cage.vertices[index] + Vector((side*.037*(1-t), .022*(1-t), 0.))
            point = ear_point.lerp(base, root_weight)
            tone = Vector(face_color(point)).lerp(Vector((.814, .444, .349)), .54*(1-root_weight))
            tone = tone.lerp(Vector((.508, .349, .330)), .67*bowl)
            tone = tone.lerp(Vector((.853, .530, .405)), .32*antihelix + .36*lobe)
            root_scalp = mix(-1., cage.scalp[index], root_weight)
            pigment = smooth(.16, -.42, u)*smooth(.24, .39, t)
            ring.append(cage.point(point, tuple(tone), root_scalp, (t, .5+.5*v), pigment))
        if root_weight > .20:
            attachment.update((index, root_weight*.50) for index in ring)
        cage.bridge(previous, ring)
        previous = ring
    cap = cage.point(Vector((side*1.677, .975, 1.198)), (.783, .462, .350))
    for i, index in enumerate(previous):
        cage.faces.append((index, previous[(i+1) % len(previous)], cap))
    return attachment


def smooth_ear_roots(cage, attachment):
    # Smooth the attachment while keeping neighboring skull rows on the skull.
    neighbors = [set() for _ in cage.vertices]
    for face in cage.faces:
        for index, following in zip(face, (*face[1:], face[0])):
            neighbors[index].add(following)
            neighbors[following].add(index)
    for _ in range(4):
        changes = {}
        for index, weight in attachment.items():
            adjacent = neighbors[index]
            average = sum((cage.vertices[i] for i in sorted(adjacent)), Vector()) / len(adjacent)
            changes[index] = cage.vertices[index].lerp(average, weight)
        for index, point in changes.items():
            cage.vertices[index] = point


def mesh_object(name, points, faces, material):
    data = bpy.data.meshes.new(name)
    data.from_pydata(points, [], faces)
    data.update()
    edit = bmesh.new()
    edit.from_mesh(data)
    bmesh.ops.recalc_face_normals(edit, faces=list(edit.faces))
    edit.to_mesh(data)
    edit.free()
    obj = bpy.data.objects.new(name, data)
    bpy.context.collection.objects.link(obj)
    obj.data.materials.append(material)
    for face in obj.data.polygons:
        face.use_smooth = True
    return obj


def point_attribute(mesh, name, kind, values, field):
    attribute = mesh.attributes.new(name, kind, "POINT")
    attribute.data.foreach_set(field, values)


def create_head(material):
    patches = [
        ("eye", 1, 3, 13, .86, 1.43), ("eye", -1, -13, -3, .86, 1.43),
        ("mouth", 1, -9, 9, .335, .704),
        ("ear", 1, 16, 20, .762, 1.15), ("ear", -1, -20, -16, .762, 1.15),
    ]
    cage = Cage()
    grid = {}
    last_column = len(ANGLES) - 1
    columns = range(-last_column, last_column)
    holes = [(left, right, HEIGHTS.index(low), HEIGHTS.index(high))
             for _, _, left, right, low, high in patches]

    for row, height in enumerate(HEIGHTS):
        for col in columns:
            if any(left < col < right and bottom < row < top for left, right, bottom, top in holes):
                continue
            angle = math.copysign(ANGLES[abs(col)], col)
            point = skull(angle, height)
            grid[col, row] = cage.point(point, scalp=scalp_distance(angle, point.z))
    for row in range(len(HEIGHTS)-1):
        for col in columns:
            if any(left <= col < right and bottom <= row < top for left, right, bottom, top in holes):
                continue
            adjacent = col + 1 if col < last_column - 1 else -last_column
            cage.faces.append((grid[col, row], grid[adjacent, row],
                               grid[adjacent, row+1], grid[col, row+1]))
    for row, pole in [(0, (0, .258, -.357)), (len(HEIGHTS)-1, (0, .214, 2.057))]:
        center = cage.point(Vector(pole), scalp=1. if row else -1.)
        rim = [grid[col, row] for col in columns]
        cage.faces.extend((index, rim[(i+1) % len(rim)], center) for i, index in enumerate(rim))

    attachments = {}
    for part, side, left, right, low, high in patches:
        perimeter = patch_perimeter(grid, left, right, low, high)
        if part == "eye":
            eye_patch(cage, perimeter, side)
        elif part == "mouth":
            corner_index = right-left + (HEIGHTS.index(high)-HEIGHTS.index(low))//2
            mouth_weights = mouth_patch(cage, perimeter, corner_index)
        else:
            oval_ear_root(cage, perimeter, side, left, right, low, high)
            attachments.update(ear_patch(cage, perimeter, side))
    smooth_ear_roots(cage, attachments)

    head = mesh_object("Head · face, neck and pinnae", cage.vertices, cage.faces, material)
    point_attribute(head.data, "Complexion", "FLOAT_COLOR", [c for rgba in cage.tones for c in rgba], "color")
    point_attribute(head.data, "Scalp distance", "FLOAT", cage.scalp, "value")
    face_weights = [smooth(.02, -.362, point.y) for point in cage.vertices]
    point_attribute(head.data, "Face pigment weight", "FLOAT", face_weights, "value")
    point_attribute(head.data, "Ear pigment weight", "FLOAT", cage.ear_pigment, "value")
    face_uv = head.data.uv_layers.new(name="Face pigment")
    ear_uv = head.data.uv_layers.new(name="Ear pigment")
    for loop in head.data.loops:
        x, _, z = cage.vertices[loop.vertex_index]
        face_uv.uv[loop.index].vector = ((x+1.80)/3.60, z/1.35)
        ear_uv.uv[loop.index].vector = cage.ear_uv[loop.vertex_index]
    subdivide(head, 2)
    return head, mouth_weights


def subdivide(obj, level):
    mod = obj.modifiers.new("Surface subdivision", "SUBSURF")
    mod.levels = level
    mod.render_levels = level


def principled(name, rgb, roughness):
    mat = bpy.data.materials.new(name)
    mat.diffuse_color = color(rgb)
    mat.use_nodes = True
    shader = mat.node_tree.nodes.get("Principled BSDF")
    shader.inputs["Base Color"].default_value = color(rgb)
    shader.inputs["Roughness"].default_value = roughness
    return mat, shader


class ShaderNodes:
    def __init__(self, material):
        self.nodes = material.node_tree.nodes
        self.link = material.node_tree.links.new

    def inputs(self, node, **values):
        for key, value in values.items():
            socket = node.inputs[key.replace("_", " ")]
            if isinstance(value, bpy.types.NodeSocket):
                self.link(value, socket)
            else:
                socket.default_value = value
        return node

    def math(self, op, a, b=0.):
        node = self.nodes.new("ShaderNodeMath")
        node.operation = op
        for socket, value in zip(node.inputs, (a, b)):
            if isinstance(value, bpy.types.NodeSocket):
                self.link(value, socket)
            else:
                socket.default_value = value
        return node.outputs[0]

    def blend(self, a, b, factor):
        node = self.nodes.new("ShaderNodeMixRGB")
        for socket, value in zip(node.inputs, (factor, a, b)):
            if isinstance(value, bpy.types.NodeSocket):
                self.link(value, socket)
            else:
                socket.default_value = value
        return node.outputs[0]

    def ramp(self, source, stops):
        node = self.nodes.new("ShaderNodeValToRGB")
        self.link(source, node.inputs[0])
        ramp = node.color_ramp
        ramp.interpolation = "EASE"
        for index, (position, rgba) in enumerate(stops):
            element = ramp.elements[index] if index < 2 else ramp.elements.new(position)
            element.position = position
            element.color = rgba
        return node.outputs[0]

    def attr(self, name):
        node = self.nodes.new("ShaderNodeAttribute")
        node.attribute_name = name
        return node.outputs

    def noise(self, coordinates, scale, detail=2.):
        node = self.inputs(self.nodes.new("ShaderNodeTexNoise"), Vector=coordinates, Scale=scale, Detail=detail)
        return node.outputs["Fac"]


def curve_samples(points):
    extended = [points[0], *points, points[-1]]
    for a, b, c, d in zip(extended, extended[1:], extended[2:], extended[3:]):
        for step in range(9):
            t = step / 9
            yield tuple(.5*((2*y) + (-x+z)*t + (2*x-5*y+4*z-w)*t*t +
                            (-x+3*y-3*z+w)*t**3) for x, y, z, w in zip(a, b, c, d))
    yield points[-1]


def paint_dab(pixels, u, v, radius, channel=0, opacity=1.):
    height, width = pixels.shape[:2]
    px, py, r = u*width, v*height, radius*width
    left, right = max(0, int(px-r-1)), min(width, math.ceil(px+r+1))
    low, high = max(0, int(py-r-1)), min(height, math.ceil(py+r+1))
    axis_x, axis_y = np.meshgrid(np.arange(left, right)+.5, np.arange(low, high)+.5)
    alpha = np.clip(r+.65-np.hypot(axis_x-px, axis_y-py), 0, 1)*opacity
    destination = pixels[low:high, left:right, channel]
    np.maximum(destination, alpha, out=destination)


def paint_paths(paths, dab, radius):
    for path in paths:
        samples = list(curve_samples(path))
        for i, (u, v) in enumerate(samples):
            taper = .26 + .74*math.sin(math.pi*i/(len(samples)-1))**.48
            dab(u, v, radius*taper)


def packed_mask(name, pixels):
    height, width = pixels.shape[:2]
    pixels[:, :, 3] = 1.
    image = bpy.data.images.new(name, width, height, alpha=True)
    image.colorspace_settings.name = "Non-Color"
    image.pixels.foreach_set(pixels.reshape(-1))
    image.pack()
    return image


def face_pigment_image():
    """Paint the cheek waves and freckles in the head's front UV island."""
    pixels = np.zeros((768, 2048, 4), dtype=np.float32)

    def dab(x, z, radius, channel=0, opacity=1.):
        paint_dab(pixels, (x+1.80)/3.60, z/1.35, radius/3.60, channel, opacity)

    cheek = [
        [(.633, .754), (.611, .775), (.618, .810), (.649, .812), (.678, .781),
         (.674, .743), (.647, .702), (.639, .661), (.655, .629)],
        [(.712, .831), (.728, .805), (.723, .769), (.700, .725), (.695, .686), (.716, .655)],
        [(.774, .798), (.763, .763), (.744, .734), (.746, .709)],
    ]
    for side in (-1, 1):
        def cheek_dab(x, z, radius):
            adjustment = .005*math.sin(x*11) if side > 0 else 0.
            dab(side*x, z+adjustment, radius)

        paint_paths(cheek, cheek_dab, .0115)
        for x, z, radius in [(.602, .834, .009), (.758, .842, .008), (.792, .814, .006)]:
            dab(side*x, z, radius, opacity=.88)

    rng = np.random.default_rng(32)
    for i in range(56):
        x = rng.uniform(-.61, .61)
        z = .824 + rng.normal(0, .038) + .040*abs(x)
        if .195 < abs(x) < .42:
            z -= .035
        dab(x, z, rng.uniform(.0017, .0051), 1, rng.uniform(.18, .62))
    return packed_mask("Packed pigment · cheek waves and freckles", pixels)


def ear_pigment_image():
    """Paint the shared ear design in span and cartilage height coordinates."""
    pixels = np.zeros((768, 768, 4), dtype=np.float32)
    curls = [
        [(.355,.400), (.416,.354), (.492,.329), (.559,.353), (.606,.420),
         (.605,.504), (.562,.559), (.510,.549), (.486,.494), (.511,.448), (.548,.453)],
        [(.494,.647), (.564,.667), (.635,.634), (.690,.566), (.711,.480),
         (.693,.412), (.654,.363)],
        [(.744,.440), (.771,.515), (.793,.569), (.827,.581), (.862,.614)],
    ]
    paint_paths(curls, lambda u,v,r: paint_dab(pixels, u, v, r), .018)
    for u, v, radius in [(.415,.485,.012), (.626,.687,.012), (.737,.598,.009)]:
        paint_dab(pixels, u, v, radius, opacity=.88)
    return packed_mask("Packed pigment · ear curls", pixels)


def pigment_channels(nodes, uv_name, image):
    uv = nodes.nodes.new("ShaderNodeUVMap")
    uv.uv_map = uv_name
    texture = nodes.inputs(nodes.nodes.new("ShaderNodeTexImage"), Vector=uv.outputs[0])
    texture.image = image
    texture.extension = "CLIP"
    return nodes.inputs(nodes.nodes.new("ShaderNodeSeparateColor"), Color=texture.outputs["Color"]).outputs


def skin_material():
    material, shader = principled("Sun-warm skin · painted complexion and bioluminescence", (.75,.46,.34), .59)
    nodes = ShaderNodes(material)
    position = nodes.nodes.new("ShaderNodeTexCoord").outputs["Object"]
    fine = nodes.noise(position, 103, 2.)
    medium = nodes.noise(position, 26, 3.)
    mottled = nodes.noise(position, 7, 3.)
    skin = nodes.attr("Complexion")["Color"]
    shade = nodes.math("MULTIPLY", mottled, .15)
    skin = nodes.blend(skin, color((.491,.291,.235)), shade)
    shade = nodes.math("MULTIPLY", medium, .09)
    skin = nodes.blend(skin, color((.875,.628,.466)), shade)

    face = pigment_channels(nodes, "Face pigment", face_pigment_image())
    ear = pigment_channels(nodes, "Ear pigment", ear_pigment_image())
    face_weight = nodes.attr("Face pigment weight")["Fac"]
    ear_weight = nodes.attr("Ear pigment weight")["Fac"]
    cheek_glow = nodes.math("MULTIPLY", face["Red"], face_weight)
    ear_glow = nodes.math("MULTIPLY", ear["Red"], ear_weight)
    glow = nodes.math("MAXIMUM", cheek_glow, ear_glow)
    freckles = nodes.math("MULTIPLY", face["Green"], face_weight)
    skin = nodes.blend(skin, color((.520,.291,.219)), freckles)
    skin = nodes.blend(skin, color((.390,.730,.704)), nodes.math("MULTIPLY", glow, .84))

    scalp = nodes.attr("Scalp distance")["Fac"]
    stubble = nodes.math("MULTIPLY", fine, .039)
    scalp = nodes.math("ADD", scalp, stubble)
    # Shader ramps are 0..1, so shift and scale the signed hairline distance.
    scalp = nodes.math("ADD", .33, nodes.math("MULTIPLY", 5.5, scalp))
    hair = nodes.ramp(scalp, [(.08, (0,0,0,1)), (.81, (1,1,1,1))])
    hair_tone = nodes.blend(color((.265,.161,.117)), color((.389,.238,.163)), medium)
    hair_tone = nodes.blend(hair_tone, color((.204,.124,.096)), fine)
    skin = nodes.blend(skin, hair_tone, hair)

    rough = nodes.math("ADD", .52, nodes.math("MULTIPLY", .133, medium))
    rough = nodes.math("ADD", rough, nodes.math("MULTIPLY", .117, hair))
    bump = nodes.inputs(nodes.nodes.new("ShaderNodeBump"), Strength=.105, Distance=.0038, Height=fine)
    nodes.inputs(shader, Base_Color=skin, Roughness=rough, Normal=bump.outputs[0],
                 Specular_IOR_Level=nodes.math("SUBTRACT", .29, nodes.math("MULTIPLY", hair, .235)),
                 Subsurface_Weight=.105, Subsurface_Scale=.095,
                 Subsurface_Radius=(1., .49, .28), Emission_Color=color((.308,.814,.791)),
                 Emission_Strength=nodes.math("MULTIPLY", glow, .38))
    return material


def eye_material():
    material, shader = principled("Eye · ivory sclera, amber-brown iris", (.83,.75,.66), .39)
    nodes = ShaderNodes(material)
    uv = nodes.nodes.new("ShaderNodeUVMap")
    uv.uv_map = "Iris"
    separate = nodes.inputs(nodes.nodes.new("ShaderNodeSeparateXYZ"), Vector=uv.outputs[0])
    radial = separate.outputs["Y"]
    angular = separate.outputs["X"]
    waves = nodes.math("SINE", nodes.math("MULTIPLY", angular, TAU*57))
    detail = nodes.math("SINE", nodes.math("ADD", nodes.math("MULTIPLY", angular, TAU*29),
                                          nodes.math("MULTIPLY", radial, 15)))
    grain = nodes.math("ADD", .5, nodes.math("ADD", nodes.math("MULTIPLY", .19, waves),
                                              nodes.math("MULTIPLY", .24, detail)))
    fibres = nodes.blend(color((.167,.087,.061)), color((.422,.215,.129)), grain)
    shade = nodes.ramp(radial, [
        (.0, color((.035,.022,.016))), (.328, color((.045,.025,.019))),
        (.349, color((.181,.083,.050))), (.445, color((.355,.177,.094))),
        (.515, color((.276,.126,.080))), (IRIS_RADIUS-.029, color((.145,.071,.053))),
        (IRIS_RADIUS-.007, color((.217,.133,.104))), (IRIS_RADIUS+.007, color((.861,.780,.690))),
        (.810, color((.908,.837,.758))), (1., color((.735,.611,.529))),
    ])
    strength = nodes.ramp(radial, [(.349,(0,0,0,1)), (.397,(.43,.43,.43,1)),
                                  (.543,(.34,.34,.34,1)), (IRIS_RADIUS-.007,(0,0,0,1))])
    # A single painted glint stays crisp while the cornea carries a restrained
    # physical softbox reflection. Polar UVs keep it in the iris plane.
    theta = nodes.math("MULTIPLY", angular, TAU)
    glint_x = nodes.math("SUBTRACT", nodes.math("MULTIPLY", radial, nodes.math("COSINE", theta)), .202)
    glint_z = nodes.math("SUBTRACT", nodes.math("MULTIPLY", radial, nodes.math("SINE", theta)), .248)
    distance = nodes.math("ADD", nodes.math("MULTIPLY", glint_x, glint_x),
                          nodes.math("MULTIPLY", glint_z, glint_z))
    glint = nodes.ramp(distance, [(.00245, (1,1,1,1)), (.00385, (0,0,0,1))])
    nodes.inputs(shader, Base_Color=nodes.blend(shade, fibres, strength),
                 Specular_IOR_Level=.06, Subsurface_Weight=.046, Subsurface_Scale=.035,
                 Emission_Color=color((1.,.969,.895)), Emission_Strength=nodes.math("MULTIPLY", glint, .95))
    return material


def cornea_material():
    material = bpy.data.materials.new("Cornea · dielectric reflection")
    material.use_nodes = True
    nodes = ShaderNodes(material)
    transparent = nodes.nodes.new("ShaderNodeBsdfTransparent")
    glossy = nodes.nodes.new("ShaderNodeBsdfGlossy")
    glossy.inputs["Roughness"].default_value = .108
    fresnel = nodes.nodes.new("ShaderNodeFresnel")
    fresnel.inputs["IOR"].default_value = 1.38
    mix_node = nodes.nodes.new("ShaderNodeMixShader")
    nodes.inputs(mix_node, Fac=nodes.math("MULTIPLY", fresnel.outputs[0], .19))
    nodes.link(transparent.outputs[0], mix_node.inputs[1])
    nodes.link(glossy.outputs[0], mix_node.inputs[2])
    nodes.link(mix_node.outputs[0], nodes.nodes.get("Material Output").inputs["Surface"])
    return material


def create_eye(side, material, cornea):
    center = Vector((side*EYE_X, EYE_Y, EYE_Z))
    gaze = GAZE
    horizontal = gaze.cross(Vector((0,0,1))).normalized()
    vertical = horizontal.cross(gaze).normalized()
    name = "Right" if side < 0 else "Left"
    segments = 96

    def build(label, radii, mat, corneal=False):
        points = [center + gaze*(EYE_RADIUS + (.009 if corneal else 0))]
        faces = []
        uv_radii = [0.]
        for step, phi in enumerate(radii):
            uv_radii.append(math.sin(phi) if phi < math.pi/2 else 1.)
            for j in range(segments):
                angle = TAU*j/segments
                base = center + EYE_RADIUS*(gaze*math.cos(phi) +
                        (horizontal*math.cos(angle) + vertical*math.sin(angle))*math.sin(phi))
                if corneal:
                    base += gaze*(.008*max(0, 1-(phi/radii[-1])**2) + .001)
                points.append(base)
            first = 1 + step*segments
            for j in range(segments):
                nxt = (j+1) % segments
                face = ((0, first+j, first+nxt) if step == 0 else
                        (first+j-segments, first+j, first+nxt, first+nxt-segments))
                faces.append(face)
        if not corneal:
            end = len(points)
            points.append(center - gaze*EYE_RADIUS)
            faces.extend((end-segments+j, end, end-segments+(j+1)%segments) for j in range(segments))
        for point in points:
            point.y = center.y + (point.y-center.y)*EYE_DEPTH/EYE_RADIUS
        eye = mesh_object(f"{name} {label}", points, faces, mat)
        if not corneal:
            uv = eye.data.uv_layers.new(name="Iris")
            for poly in eye.data.polygons:
                loops = [eye.data.loops[k] for k in poly.loop_indices]
                valid = [((loop.vertex_index-1) % segments) for loop in loops
                         if 0 < loop.vertex_index < len(points)-1]
                wrap = 0 in valid and segments-1 in valid
                for loop in loops:
                    index = loop.vertex_index
                    segment = (index-1) % segments
                    if wrap and segment == 0:
                        segment = segments
                    radius = 1. if index == len(points)-1 else uv_radii[(index-1)//segments+1]
                    uv.uv[loop.index].vector = (segment/segments, radius)
        return eye

    radii = [.024,.064,.105,.154,.208,.261,.300,.321,.337,.365,.400,.44,.476,.504,.533,
             .555,.571,.588,.608,.645,.695,.78,.896,1.06,1.25,1.49,1.75,2.0,2.28,2.53,2.74,2.94,3.07]
    eye = build("eye", radii, material)
    lens = build("clear cornea", [.06,.13,.20,.28,.36,.43,.49,.55,.61,.668], cornea, True)
    return eye, lens


def create_brows(head):
    material, shader = principled("Brows · dark umber", (.145,.079,.054), .73)
    nodes = ShaderNodes(material)
    uv = nodes.nodes.new("ShaderNodeUVMap")
    uv.uv_map = "Brow flow"
    vector = nodes.inputs(nodes.nodes.new("ShaderNodeVectorMath"), Vector=uv.outputs[0])
    vector.operation = "MULTIPLY"
    vector.inputs[1].default_value = (16., 1.4, 1.)
    variation = nodes.noise(vector.outputs[0], 10., 2.)
    tone = nodes.blend(color((.113,.060,.044)), color((.283,.163,.108)), variation)
    bump = nodes.inputs(nodes.nodes.new("ShaderNodeBump"), Strength=.15, Distance=.0055, Height=variation)
    nodes.inputs(shader, Base_Color=tone, Normal=bump.outputs[0], Specular_IOR_Level=.15)

    depsgraph = bpy.context.evaluated_depsgraph_get()
    surface = BVHTree.FromObject(head, depsgraph)
    profile = [
        (.149, 1.345, .019, .013), (.176, 1.353, .048, .018),
        (.226, 1.368, .062, .021), (.307, 1.399, .063, .020),
        (.406, 1.432, .057, .017), (.506, 1.434, .052, .016),
        (.598, 1.411, .044, .015), (.673, 1.382, .038, .013),
        (.718, 1.359, .032, .012), (.743, 1.345, .024, .011),
        (.754, 1.338, .013, .009),
    ]
    brows = []
    for side in (-1, 1):
        cage = Cage()
        ring_size = 12
        previous = None
        for x, height, width, depth in profile:
            ring = []
            for i in range(ring_size):
                angle = TAU*i/ring_size
                z = height + width*math.sin(angle) + .006*side*math.sin(5*x)
                xx = x - .021*math.sin(angle)
                hit, _, _, _ = surface.ray_cast((side*xx,-2,z), (0,1,0))
                y = hit.y if hit is not None else -.70
                point = Vector((side*xx, y + .003 - depth*math.cos(angle), z))
                ring.append(cage.point(point))
            if previous is None:
                cage.faces.append(tuple(ring[::-1]))
            else:
                cage.bridge(previous, ring)
            previous = ring
        cage.faces.append(tuple(previous))
        obj = mesh_object("Right brow" if side < 0 else "Left brow", cage.vertices, cage.faces, material)
        uv_data = obj.data.uv_layers.new(name="Brow flow")
        for loop in obj.data.loops:
            row, section = divmod(loop.vertex_index, ring_size)
            uv_data.uv[loop.index].vector = (row/(len(profile)-1), section/ring_size)
        subdivide(obj, 2)
        brows.append(obj)
    return brows


def aim(obj, target):
    obj.rotation_euler = (Vector(target) - obj.location).to_track_quat("-Z", "Y").to_euler()


def create_studio(scene):
    world = bpy.data.worlds.new("Neutral slate studio")
    world.use_nodes = True
    tree = world.node_tree
    illumination = tree.nodes.get("Background")
    illumination.inputs[0].default_value = (.27,.29,.33,1.)
    illumination.inputs[1].default_value = .52
    backdrop = tree.nodes.new("ShaderNodeBackground")
    backdrop.inputs[0].default_value = (.084,.107,.124,1.)
    selector = tree.nodes.new("ShaderNodeLightPath")
    mix_node = tree.nodes.new("ShaderNodeMixShader")
    for socket, source in zip(mix_node.inputs, (selector.outputs["Is Camera Ray"],
                                              illumination.outputs[0], backdrop.outputs[0])):
        tree.links.new(source, socket)
    tree.links.new(mix_node.outputs[0], tree.nodes.get("World Output").inputs["Surface"])
    scene.world = world

    lights = [
        ("Key · large softbox", (-3.65,-4.70,4.35), 520, 3.94, (1.,.94,.87), .34),
        ("Fill · low softbox", (3.85,-2.85,1.17), 256, 4.55, (.89,.95,1.), .08),
        ("Rim · rear softbox", (1.30,3.90,4.35), 470, 3.55, (.93,.96,1.), .24),
    ]
    for name, location, energy, size, tint, gloss in lights:
        data = bpy.data.lights.new(name, "AREA")
        data.energy, data.size, data.color = energy, size, tint
        data.shape = "DISK"
        data.specular_factor = gloss
        light = bpy.data.objects.new(name, data)
        bpy.context.collection.objects.link(light)
        light.location = location
        aim(light, (0,0,.94))

    camera = bpy.data.cameras.new("Portrait orthographic")
    camera.type = "ORTHO"
    camera.ortho_scale = 3.80
    for name in VIEWS:
        obj = bpy.data.objects.new(name, camera)
        bpy.context.collection.objects.link(obj)
        set_view(obj, name)
    scene.camera = bpy.data.objects["Head_ThreeQuarter"]


def set_view(camera, name):
    x, y, z = VIEWS[name]
    target = {
        "Head_ThreeQuarter": (-.19, .14, .84),
        "Head_ThreeQuarter_Left": (.17, .14, .84),
    }.get(name, (0, .08, .84))
    camera.location = (target[0]+x, target[1]+y, target[2]+z)
    aim(camera, target)
    if name == "Head_ThreeQuarter":
        camera.rotation_euler.rotate_axis("Z", math.radians(-8))


def verify_and_count(objects):
    head = objects[0]
    topology = bmesh.new()
    topology.from_mesh(head.data)
    assert all(len(face.verts) <= 4 for face in topology.faces), "Unexpected n-gon in the skin cage"
    reached = set()
    pending = [next(iter(topology.verts))]
    while pending:
        vert = pending.pop()
        if vert in reached:
            continue
        reached.add(vert)
        pending.extend(edge.other_vert(vert) for edge in vert.link_edges)
    assert len(reached) == len(topology.verts), "Head must be a single connected skin cage"
    assert all(len(edge.link_faces) in (1, 2) for edge in topology.edges), "Unexpected nonmanifold edge"
    remaining = {edge for edge in topology.edges if edge.is_boundary}
    assert all(sum(edge.is_boundary for edge in vert.link_edges) in (0, 2) for vert in topology.verts)
    loops = 0
    while remaining:
        loops += 1
        pending = [remaining.pop()]
        while pending:
            edge = pending.pop()
            for vert in edge.verts:
                for neighbor in vert.link_edges:
                    if neighbor in remaining:
                        remaining.remove(neighbor)
                        pending.append(neighbor)
    assert loops == 2, f"Expected two eyelid apertures, got {loops}"
    quads = sum(len(face.verts) == 4 for face in topology.faces)
    print(f"CAGE: {len(reached)} vertices, {quads}/{len(topology.faces)} quads, "
          f"one connected skin, {loops} eye openings", flush=True)
    topology.free()

    graph = bpy.context.evaluated_depsgraph_get()
    surface = BVHTree.FromObject(head, graph)
    for side in (-1, 1):
        ridge_points = [surface.ray_cast((side*EYE_X, -2., z), (0., 1., 0.))[0]
                        for z in (1.30, 1.34, 1.38)]
        assert all(point is not None for point in ridge_points), "Brow ridge ray missed the skin"
        brow_y = min(point.y for point in ridge_points)
        cornea = next(obj for obj in objects if obj.name == ("Right clear cornea" if side < 0 else "Left clear cornea"))
        cornea_y = min(vertex.co.y for vertex in cornea.data.vertices)
        recess = cornea_y - brow_y
        assert recess > 0., f"Cornea projects past the brow plane ({recess:.3f})"
        print(f"ORBIT {cornea.name}: anterior cornea {recess:.3f} Blender units behind the skin brow", flush=True)

    base_count = render_count = 0
    for obj in objects:
        obj.data.calc_loop_triangles()
        base = len(obj.data.loop_triangles)
        evaluated = obj.evaluated_get(graph)
        mesh = evaluated.to_mesh()
        mesh.calc_loop_triangles()
        evaluated_count = len(mesh.loop_triangles)
        evaluated.to_mesh_clear()
        base_count += base
        render_count += evaluated_count
        print(f"TRIANGLES {obj.name}: {base} base, {evaluated_count} evaluated", flush=True)
    assert render_count <= 200_000, f"Render mesh has {render_count} triangles"
    print(f"TRIANGLES total: {base_count} base, {render_count} evaluated", flush=True)


def comparison(render_dir):
    """Pair the approved portrait and turnarounds with the matching render views."""
    def load(path):
        pic = bpy.data.images.load(str(path), check_existing=False)
        w, h = pic.size
        array = np.empty(w*h*4, dtype=np.float32)
        pic.pixels.foreach_get(array)
        bpy.data.images.remove(pic)
        return array.reshape(h,w,4)[::-1]

    def window(array, center, eye, scale, width, height):
        x = np.clip((np.arange(width) - width*.50)/scale + center, 0, array.shape[1]-1)
        y = np.clip((np.arange(height) - height*.49)/scale + eye, 0, array.shape[0]-1)
        left, top = x.astype(int), y.astype(int)
        right, bottom = np.minimum(left+1, array.shape[1]-1), np.minimum(top+1, array.shape[0]-1)
        xf, yf = (x-left)[None,:,None], (y-top)[:,None,None]
        upper = array[top[:,None],left]*(1-xf) + array[top[:,None],right]*xf
        lower = array[bottom[:,None],left]*(1-xf) + array[bottom[:,None],right]*xf
        return upper*(1-yf) + lower*yf

    width, height, gutter, margin = 1024, 920, 10, 20
    layout_width, layout_height = 2*width+gutter+2*margin, height+2*margin
    concept = load(CONCEPT)
    # Coordinates select the male head from the illustration and the turnaround
    # row. Flip the left-facing side drawing to match the profile camera.
    panels = [
        ("Concept_Comparison", "Head_ThreeQuarter", concept, (217, 191, 3.08), (815, 650, .655)),
        ("Concept_Comparison_Front", "Head_Front", concept, (873, 109, 10.25), (800, 695, .670)),
        ("Concept_Comparison_Profile", "Head_Side", concept[:, ::-1], (443, 109, 10.20), (793, 688, .670)),
    ]
    for title, render_name, drawing, drawing_window, render_window in panels:
        render = load(render_dir / f"{render_name}.png")
        canvas = np.empty((layout_height, layout_width, 4), np.float32)
        canvas[:] = (.125,.153,.176,1.)
        canvas[margin:margin+height, margin:margin+width] = window(drawing, *drawing_window, width, height)
        canvas[margin:margin+height, margin+width+gutter:layout_width-margin] = window(
            render, *render_window, width, height)
        photo = bpy.data.images.new(title, layout_width, layout_height)
        photo.pixels.foreach_set(np.ascontiguousarray(canvas[::-1]).reshape(-1))
        photo.filepath_raw = str(render_dir / f"{title}.png")
        photo.file_format = "PNG"
        photo.save()
        bpy.data.images.remove(photo)
        print(f"COMPARISON {title}.png: {layout_width}x{layout_height}", flush=True)


def render_mouth_test(scene, head, mouth_weights, render_dir, preview):
    camera = bpy.data.cameras.new("Temporary mouth close-up")
    camera.type = "ORTHO"
    camera.ortho_scale = 1.02
    view = bpy.data.objects.new(camera.name, camera)
    bpy.context.collection.objects.link(view)
    view.location = (-.35, -5.50, .634)
    aim(view, (0., -.52, .469))
    scene.camera = view
    scene.render.resolution_x = scene.render.resolution_y = 640 if preview else 960
    scene.cycles.samples = 18 if preview else 48
    prefix = "Preview_" if preview else ""
    scene.render.filepath = str(render_dir / f"{prefix}Test_JawNeutral.png")
    bpy.ops.render.render(write_still=True)

    head.shape_key_add(name="Basis")
    test = head.shape_key_add(name="Temporary jaw-open test")
    cosine, sine = math.cos(.226), math.sin(.226)
    for vertex in head.data.vertices:
        x, y, z = vertex.co
        dy, dz = y-.27, z-.644
        opened = Vector((x, .27+dy*cosine-dz*sine, .644+dy*sine+dz*cosine))
        weight = mouth_weights.get(vertex.index, jaw_test_weight(vertex.co))
        test.data[vertex.index].co = vertex.co.lerp(opened, weight)
    test.value = 1.
    scene.render.filepath = str(render_dir / f"{prefix}Test_JawOpen.png")
    bpy.ops.render.render(write_still=True)
    head.shape_key_clear()


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--preview", action="store_true", help="Render front and 3/4 at 640px")
    parser.add_argument("--device", choices=("CPU", "CUDA", "OPTIX"), default="CPU")
    parser.add_argument("--views", choices=list(VIEWS), nargs="+", help="Render selected views only")
    parser.add_argument("--comparison-only", action="store_true", help="Rebuild all comparisons from the final PNGs")
    parser.add_argument("--jaw-test", action="store_true", help="Render neutral and temporary jaw-open mouth close-ups")
    args = parser.parse_args(sys.argv[sys.argv.index("--")+1:] if "--" in sys.argv else [])
    render_dir = ROOT / "Renders"
    render_dir.mkdir(exist_ok=True)
    if args.comparison_only:
        comparison(render_dir)
        return

    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.context.preferences.filepaths.save_version = 0
    scene = bpy.context.scene
    head, mouth_weights = create_head(skin_material())
    iris, cornea = eye_material(), cornea_material()
    actor = [head, *create_eye(-1, iris, cornea), *create_eye(1, iris, cornea), *create_brows(head)]
    verify_and_count(actor)
    create_studio(scene)

    scene.render.engine = "CYCLES"
    scene.cycles.samples = 18 if args.preview else 64
    scene.cycles.seed = 17
    scene.cycles.use_denoising = True
    scene.cycles.adaptive_threshold = .055 if args.preview else .022
    scene.cycles.max_bounces = 8
    scene.cycles.transparent_max_bounces = 8
    scene.render.resolution_x = scene.render.resolution_y = 640 if args.preview else 1600
    scene.render.resolution_percentage = 100
    scene.render.image_settings.file_format = "PNG"
    scene.render.image_settings.color_mode = "RGB"
    scene.render.image_settings.color_depth = "8"
    scene.view_settings.view_transform = "AgX"
    scene.view_settings.look = "AgX - Medium High Contrast"
    scene.view_settings.exposure = .43
    if args.device != "CPU":
        prefs = bpy.context.preferences.addons["cycles"].preferences
        prefs.compute_device_type = args.device
        prefs.refresh_devices()
        available = [dev for dev in prefs.devices if dev.type == args.device]
        if not available:
            raise RuntimeError(f"No {args.device} device available")
        for dev in prefs.devices:
            dev.use = dev in available
        print("CYCLES GPU:", ", ".join(dev.name for dev in available), flush=True)
        scene.cycles.device = "GPU"

    head.select_set(True)
    bpy.context.view_layer.objects.active = head
    for screen in bpy.data.screens:
        for area in screen.areas:
            if area.type == "VIEW_3D":
                area.spaces.active.region_3d.view_perspective = "CAMERA"

    if not args.preview:
        scene.render.filepath = "//../Renders/Head_ThreeQuarter.png"
        bpy.ops.wm.save_as_mainfile(filepath=str(ROOT / "Source" / "Atlantean_Male_Head.blend"))
    views = args.views or (["Head_Front", "Head_ThreeQuarter"] if args.preview else list(VIEWS))
    for name in views:
        scene.camera = bpy.data.objects[name]
        prefix = "Preview_" if args.preview else ""
        scene.render.filepath = str(render_dir / f"{prefix}{name}.png")
        bpy.ops.render.render(write_still=True)
    if not args.preview and args.views is None:
        comparison(render_dir)
    if args.jaw_test:
        render_mouth_test(scene, head, mouth_weights, render_dir, args.preview)


if __name__ == "__main__":
    main()
