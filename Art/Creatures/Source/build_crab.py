"""Build and export Kazıcı Yengeç using Blender 5.3."""

from math import cos, pi, sin
from pathlib import Path
from random import Random
import sys

sys.dont_write_bytecode = True
sys.path.insert(0, str(Path(__file__).resolve().parent))

import numpy as np
import bmesh
import bpy
from mathutils import Matrix, Vector

from creature_pipeline import (TAU, band, chain_weights, color, curve, eye_paint, flecks,
                               make_action, run, set_pose, smooth, spline)


def carapace(u, v):
    wave = .025 * np.cos(6 * TAU * u) + .023 * np.sin(12 * TAU * u + v * 8)
    rim = band(.28 + wave, .045, v)
    plates = band(.51 + wave, .021, v) + .65 * band(.64 + wave, .023, v)
    shoulder = (1 - smooth(.3, 1, np.abs(np.sin(TAU * u)))) * band(.54, .25, v)
    spots = flecks(u, v, 31, 11, .59) * band(.64, .28, v)
    micro = flecks(u, v, 121, 58, .73)
    base = color((.28, .069, .10), (.87, .32, .145), smooth(.22, .75, v))
    base = color(base, (.96, .65, .37), .73 * rim + .23 * plates)
    base = color(base, (.57, .17, .14), .55 * shoulder)
    base = color(base, (.99, .74, .42), .43 * spots + .08 * micro)
    base = color(base, (.45, .69, .63), .52 * spots * band(.42, .08, v))
    return base, .34 * rim + .20 * plates + .08 * spots + .07 * micro, .37 + .13 * micro


def underside(u, v):
    ribs = (.5 + .5 * np.cos(9 * TAU * v + 1.7 * np.cos(TAU * u))) ** 8
    spots = flecks(u, v, 32, 14, .6)
    base = color((.28, .105, .14), (.85, .59, .38), .48 + .44 * np.sin(TAU * u) ** 2)
    return color(base, (.44, .18, .17), .48 * ribs + .13 * spots), .21 * ribs + .05 * spots, .6


def legs(u, v):
    flutes = (.5 + .5 * np.cos(6 * TAU * u + v * 3)) ** 6
    articulation = band(.43 + .035 * np.cos(TAU * u), .03, v)
    cuff = band(.52, .07, v)
    base = color((.35, .11, .15), (.88, .43, .23), .45 + .21 * np.sin(TAU * u) + v * .27)
    base = color(base, (.98, .73, .43), cuff * .55 + .15 * flutes)
    base = color(base, (.27, .13, .22), articulation * .65 + .53 * smooth(.81, 1, v))
    return base, .20 * flutes + .22 * cuff - .08 * articulation, .49


def sockets(u, v):
    ribs = (.5 + .5 * np.cos(TAU * 9 * v + np.cos(TAU * u) * 1.3)) ** 7
    collar = band(.86, .065, v)
    base = color((.51, .16, .19), (.99, .59, .33), v * .75 + .2 * np.sin(TAU * u))
    base = color(base, (.28, .33, .36), collar * .76)
    return base, .075 * ribs + .24 * collar, .42


LOWER_TEETH = (.58, .70, .81)
UPPER_TEETH = (.46, .59, .72)


def blade_paint(u, v, inside, teeth):
    center = .5 + .035 * np.cos(2 * TAU * u) + .02 * np.sin(5 * TAU * u)
    flutes = (.5 + .5 * np.cos(11 * TAU * u + np.sin(v * 4))) ** 8
    pits = flecks(u, v, 43, 15, .67)
    enamel = smooth(.60, .94, v)
    top = .5 + .5 * np.sin(TAU * u)
    base = color((.67, .18, .19), (.98, .52, .28), top * .55 + .19 * flutes)
    inner_edge = band(.54, .36, inside*np.sin(TAU*u))
    tooth_color = sum(band(t, .038, v) for t in teeth)*inner_edge
    base = color(base, (.99, .77, .48), np.maximum(enamel*.78, tooth_color*.83))
    base = color(base, (.51, .27, .23), .33 * band(center, .016, v) + .3 * pits)
    return base, .18 * flutes + .11 * pits + .13 * band(center, .021, v), .39 + .15 * pits


def eyelid(u, v):
    lift = .52 + .20*np.cos(TAU*u) + .18*v
    return color((.53, .19, .16), (.92, .45, .29), lift), np.zeros_like(u), .45


def mouth_paint(u, v):
    lift = .15+.20*v+.23*np.sin(TAU*u)**2
    return color((.13, .041, .052), (.41, .16, .14), lift), np.zeros_like(u), .51


DIG_WRIST = (.131, .183, .017)
DIG_SCALE = 1.60
SMALL_SCALE = .57 * 1.30
FIXED_TIP = (.003, .157, -.004)


def claw_frame(wrist, side):
    forward = Vector((0, .987, -.16)).normalized()
    jaw_up = Vector((side*.70, .115, .706)).normalized()
    across = forward.cross(jaw_up).normalized()
    jaw_up = across.cross(forward)
    return Vector(wrist), across, forward, jaw_up


def chela_point(frame, scale, x, y, z):
    origin, across, forward, jaw_up = frame
    return origin + scale*(across*float(x) + forward*float(y) + jaw_up*float(z))


def build_chela(creature, frame, scale, scoop, hinge, wide):
    # Propodus grows into the lower finger. Its hollow inner edge and the
    # dactyl's rounded teeth are sculpted directly into the loft sections.
    lower = [
        (-.008, 0, 0, .019, .017), (.006, 0, .003, .030, .025),
        (.029, 0, .005, .043, .033), (.054, -.004, .002, .046, .031),
        (.075, -.009, -.014, .036, .023), (.094, -.011, -.028, .029, .017),
        (.116, -.008, -.032, .023, .014), (.138, -.003, -.021, .014, .011),
        (.152, .002, -.011, .006, .006),
        (FIXED_TIP[1], FIXED_TIP[0], FIXED_TIP[2], .0018, .0020),
    ]
    upper = [
        (.039, .000, .022, .018, .015), (.051, .001, .030, .025, .020),
        (.070, .001, .038, .026, .019), (.092, .001, .030, .024, .017),
        (.113, .001, .020, .019, .014), (.133, .003, .011, .013, .010),
        (.149, .004, .004, .006, .006), (.155, .004, -.001, .0019, .0022),
    ]
    for sections, bone, inside in ((lower, scoop, 1), (upper, hinge, -1)):
        rings = list(spline(sections, 3 if wide else 2))
        teeth = LOWER_TEETH if inside == 1 else UPPER_TEETH

        def shape(row, a, v):
            y, x, z, width, thickness = rings[row]
            cross = cos(a)
            face = max(0, inside*sin(a))
            cup = .007*float(band(.67, .20, v))*(1-cross*cross)*face**2
            nubs = sum(float(band(t, .046, v)) for t in teeth)
            rim = float(band(.54, .35, inside*sin(a)))
            bump = nubs*rim*.012
            return chela_point(frame, scale, x+(width+.26*bump)*cross, y,
                               z+thickness*sin(a)+inside*(bump-cup))

        sides = (24 if inside == 1 else 22) if wide else (16 if inside == 1 else 14)
        creature.surface(5 if inside == 1 else 8, sides, len(rings), shape, bone)


def build(creature):
    b = creature.bone
    tube = creature.tube
    b("Grip", (0, 0, 0), (0, .075, 0), roll_up=(0, 0, 1))
    b("Body", (0, .014, .046), (0, .104, .046), "Grip", (0, 0, 1))
    shell_sections = list(spline([
        (.025, .072, .060), (.033, .111, .074), (.047, .138, .086),
        (.056, .144, .091), (.067, .136, .086), (.074, .138, .084),
        (.090, .129, .081), (.109, .111, .072), (.124, .081, .055),
        (.135, .040, .033), (.139, .0015, .0015),
    ], 3))

    def shell(row, a, v):
        z, x, y = shell_sections[row]
        flank = .022 * cos(6 * a) + .015 * sin(10 * a)
        dome = (.0025 * cos(7 * a + v * 2) + .0023 * sum(
            float(band(c + .019 * cos(6*a), .032, v)) for c in (.57, .71))) * sin(pi*v)
        dome *= 1 - float(smooth(.72, .96, v))
        rim = float(band(.31, .08, v))
        lobes = sum(float(band(c, .12, a)) for c in (1.19, 1.57, 1.95))
        flare = 1 + flank + .018*rim*cos(a)**4
        return (x*cos(a)*flare, .024 + y*sin(a)*flare - .014*v + .014*rim*lobes,
                z+dome+.0045*rim*lobes)

    creature.surface(0, 48, len(shell_sections), shell, "Body")
    tube(1, 20, [
        (0, -.055, .028, .034, .009), (0, -.034, .023, .095, .018),
        (0, .016, .020, .126, .025), (0, .067, .023, .108, .022),
        (0, .099, .037, .069, .015), (0, .105, .043, .023, .008),
    ], "Body", steps=2)

    for side, suffix in ((1, "R"), (-1, "L")):
        base = (side * .062, .070, .086)
        tip = (side * .081, .102, .150)
        eye = (side * .086, .114, .164)
        stalk = b("Stalk." + suffix, base, tip, "Body", (0, 0, 1))
        blink = b("Blink." + suffix, eye, (eye[0], eye[1] + .026, eye[2]), stalk, (0, 0, 1))
        tube(4, 16, [
            (*base, .019, .016), (side*.073, .083, .106, .014, .012),
            (side*.079, .091, .135, .011, .010), (*tip, .020, .016),
            (side*.086, .109, .158, .023, .021),
        ], stalk, steps=3)
        creature.eye(eye, (.025, .027), stalk, blink)

        for i in range(4):
            front = i / 3
            hip = (side*(.113 - .018*front**3), .056 - .103*front, .033)
            knee = (side*(.179 - .020*front**2), .068 - .135*front, .005 + .014*sin(i))
            tip = (side*(.213 - .028*front), .047 - .150*front, -.046 + .010*front)
            upper = b(f"Leg{i+1}.Upper.{suffix}", hip, knee, "Body", (0, 0, 1))
            lower = b(f"Leg{i+1}.Lower.{suffix}", knee, tip, upper, (0, 0, 1))
            tube(3, 11, [
                (*hip, .014, .014), (side*(abs(hip[0])+.027), hip[1]+.008, .029, .016, .014),
                (*knee, .0135, .013), (knee[0]+side*.022, knee[1]-.002, knee[2]-.017, .013, .010),
                (tip[0]+side*.004, tip[1]+.007, tip[2]+.012, .008, .007),
                (*tip, .0025, .0025),
            ], chain_weights((upper, lower), (.40,), .12), steps=2, across=(0, 1, 0))

        wide = side == 1
        shoulder = (side * .091, .082, .033)
        elbow = (side * (.155 if wide else .131), .122, .024)
        wrist = DIG_WRIST if wide else (-.131, .149, .035)
        wrist_scale = 1 if wide else .57
        size = DIG_SCALE if wide else SMALL_SCALE
        frame = claw_frame(wrist, side)
        end = chela_point(frame, wrist_scale, 0, .085, 0)
        pivot = chela_point(frame, size, 0, .047, .030)
        arm = b("Arm." + suffix, shoulder, elbow, "Body", (0, 0, 1))
        wrist_bone = b("Wrist." + suffix, elbow, wrist, arm, (0, 0, 1))
        scoop = b("Scoop." + suffix, wrist, end, wrist_bone, frame[3])
        hinge = b("Hinge." + suffix, pivot, pivot + .040*frame[2], scoop, frame[3])
        tube(3, 16, [
            (*shoulder, .020, .019), (side*.125, .099, .041, .024, .022),
            (*elbow, .020, .018),
            (side*(.145 if wide else .137), wrist[1]-.019, wrist[2]+.007,
             .027*wrist_scale, .023*wrist_scale),
            (side*.132, wrist[1]-.008, wrist[2]+.003, .023*wrist_scale, .020*wrist_scale),
            (*wrist, .015*wrist_scale, .014*wrist_scale),
        ], chain_weights((arm, wrist_bone, scoop), (.43, .94), .085), steps=3)
        build_chela(creature, frame, size, scoop, hinge, wide)

        # Small palps tuck against the cheeks and frame the mouth.
        tube(4, 10, [(side*.034, .091, .043, .008, .007),
                     (side*.032, .101, .037, .007, .005),
                     (side*.020, .107, .035, .004, .003),
                     (side*.013, .108, .038, .002, .002)], "Body", steps=2)
    tube(7, 10, [(-.025, .111, .048, .0009, .001), (-.016, .112, .044, .0016, .0025),
                 (0, .114, .042, .0014, .0032), (.016, .112, .044, .0016, .0025),
                 (.025, .111, .048, .0009, .001)], "Body", steps=3, across=(0, 1, 0))
    creature.socket("Grip_L", (-.062, -.025, .010), "Body")
    creature.socket("Grip_R", (.062, -.025, .010), "Body")
    frame = claw_frame(DIG_WRIST, 1)
    creature.socket("ClawTip", chela_point(frame, DIG_SCALE, *FIXED_TIP), "Scoop.R", frame[2], frame[3])


def pose(rotation=(0, 0, 0), translation=(0, 0, 0), scale=(1, 1, 1)):
    return rotation, translation, scale


def animate(rig):
    def idle(frame):
        t = TAU * (frame-1) / 120
        gaze = 7*sin(t) - 3*sin(2*t)
        blink = curve(frame, [(1, 0), (55, 0), (58, -120), (62, 0), (121, 0)])
        poses = {"Body": pose((1.2*sin(t), 0, 0), scale=(1+.009*sin(t), 1, 1+.019*sin(t)))}
        for sign, suffix in ((1, "R"), (-1, "L")):
            poses["Stalk." + suffix] = pose((3*sin(t+sign*.4), sign*3*cos(t), gaze))
            poses["Blink." + suffix] = pose((blink, 0, 0))
            poses["Hinge." + suffix] = pose(((19 if suffix == "R" else 13) + 3*sin(2*t + sign*.7), 0, 0))
            for i in range(4):
                twitch = 1.65*sin(2*t+i*.8)*sin(t)**4
                poses[f"Leg{i+1}.Lower.{suffix}"] = pose((twitch, 0, sign*twitch))
        return poses

    def dig(frame, hold):
        end = 21 if hold else 29
        open_frame, contact, shut, lift = (5, 9, 11, 15) if hold else (7, 12, 15, 22)
        e = lambda values: curve(frame, list(zip((1, open_frame, contact, shut, lift, end), values)))
        pitch = e((0, 10, -31, -34, 17, 0))
        pinch = e((19, 61, 52, -3, 9, 19))
        weight_shift = e((0, 0, -.004, -.009, -.006, 0))
        return {
            "Body": pose((e((0, 4, -8, -9, -4, 0)), e((0, 0, -2, -3, -5, 0)), 0),
                         (weight_shift, e((0, 0, .004, .003, -.008, 0)), weight_shift)),
            "Arm.R": pose((pitch*.42, 0, e((0, -4, 3, 3, -4, 0)))),
            "Wrist.R": pose((pitch*.32, 0, 0)),
            "Scoop.R": pose((pitch*.66, 0, 0)),
            "Hinge.R": pose((pinch, 0, 0)),
            "Arm.L": pose((pitch*-.32, 0, 0)),
            "Hinge.L": pose((e((9, 22, 15, -3, 2, 9)), 0, 0)),
            "Stalk.R": pose((-pitch*.30, 0, -4*sin(pi*(frame-1)/(end-1)))),
            "Stalk.L": pose((-pitch*.35, 0, -5*sin(pi*(frame-1)/(end-1)))),
            **{f"Leg{i}.Upper.{suffix}": pose((pitch * (.21 + i*.035), 0, 0))
               for i in range(1, 5) for suffix in ("L", "R")},
        }

    def equip(frame):
        spread = curve(frame, [(1, 1), (9, -.18), (17, 0)])
        approach = curve(frame, [(1, -.038), (10, .006), (17, 0)])
        return {
            "Body": pose((-25*spread, 8*spread, 0), (0, 0, approach)),
            "Hinge.R": pose((6 + 24*spread, 0, 0)),
            "Wrist.R": pose((-22*spread, 0, 0)),
            "Stalk.R": pose((18*spread, 0, -8*spread)),
            "Stalk.L": pose((18*spread, 0, 8*spread)),
            **{f"Leg{i}.Lower.{suffix}": pose((40 * spread, 0, 0))
               for i in range(1, 5) for suffix in ("L", "R")},
        }

    return {
        "Idle": make_action(rig, "Idle", 121, idle),
        "DigStrike": make_action(rig, "DigStrike", 29, lambda f: dig(f, False), (("SandContact", 12),)),
        "DigHold": make_action(rig, "DigHold", 21, lambda f: dig(f, True), (("SandContact", 9),)),
        "Equip": make_action(rig, "Equip", 17, equip),
    }


def dig_review(rig, mesh, floor, actions):
    """Place the review seabed at the cutting edge and show the lifted payload."""
    set_pose(rig, actions["DigStrike"], 12)
    depsgraph = bpy.context.evaluated_depsgraph_get()
    evaluated = mesh.evaluated_get(depsgraph)
    scoop = mesh.vertex_groups["Scoop.R"]
    cutting_edge = min(
        (evaluated.matrix_world @ vertex.co).z for vertex in evaluated.data.vertices
        if any(group.group == scoop.index and group.weight > .95 for group in vertex.groups))
    neutral_floor = floor.location.z
    floor_delta = cutting_edge - floor.data.vertices[0].co.z + .001
    print(f"CONTACT DigStrike frame 12: cutting edge z={cutting_edge:.4f} m")

    rng = Random(602)
    grains = bmesh.new()
    frame = claw_frame(DIG_WRIST, 1)
    for _ in range(520):
        angle = rng.uniform(0, TAU)
        radius = rng.random() ** .52
        y = .104 + .022*radius*sin(angle)
        x = -.007 + .020*radius*cos(angle)
        z = -.009 + .019*(1-radius**2) - rng.uniform(0, .008)
        size = rng.uniform(.0010, .0025) * DIG_SCALE
        bmesh.ops.create_icosphere(grains, subdivisions=1, radius=size,
                                  matrix=Matrix.Translation(chela_point(frame, DIG_SCALE, x, y, z)))
    data = bpy.data.meshes.new("Lifted sediment (review only)")
    grains.to_mesh(data)
    grains.free()
    load = bpy.data.objects.new(data.name, data)
    floor.users_collection[0].objects.link(load)
    sand = bpy.data.materials.new("Warm seabed sediment")
    sand.use_nodes = True
    shader = sand.node_tree.nodes.get("Principled BSDF")
    shader.inputs["Base Color"].default_value = (.26, .145, .063, 1)
    shader.inputs["Roughness"].default_value = .88
    load.data.materials.append(sand)
    pivot = rig.pose.bones["Scoop.R"]
    inverse_rest = pivot.bone.matrix_local.inverted()

    def prepare(clip, frame):
        floor.location.z = floor_delta if clip == "DigStrike" else neutral_floor
        load.hide_render = load.hide_viewport = (clip, frame) != ("DigStrike", 22)
        load.matrix_world = rig.matrix_world @ pivot.matrix @ inverse_rest
    return prepare


VIEWS = (
    ("Front", "Idle", 1, (.00, .94, .29), (.031, .095, .045), .56),
    ("Side", "Idle", 1, (.87, .080, .205), (.035, .112, .049), .535),
    ("Back", "Idle", 1, (.00, -.80, .39), (.004, .062, .052), .53),
    ("ThreeQuarter", "Idle", 1, (.69, .78, .34), (.025, .133, .051), .61),
    ("FirstPerson", "Idle", 1, (.203, -.334, .429), (.047, .118, .055), 34),
    ("Dig_07_Open", "DigStrike", 7, (-.49, .77, .37), (.025, .116, .040), .62),
    ("Dig_12_Contact", "DigStrike", 12, (-.49, .77, .37), (.024, .140, -.025), .71),
    ("Dig_15_Close", "DigStrike", 15, (-.49, .77, .37), (.025, .116, .040), .62),
    ("Dig_22_Lift", "DigStrike", 22, (-.49, .77, .37), (.024, .140, .001), .71),
    ("Claw_Closeup", "DigStrike", 7, (-.24, .63, .36), (.178, .325, .095), .38),
)

if __name__ == "__main__":
    run("Creature_DiggerCrab", "Crab", build,
        {0: carapace, 1: underside, 2: eye_paint, 3: legs, 4: sockets,
         5: lambda u, v: blade_paint(u, v, 1, LOWER_TEETH), 6: eyelid, 7: mouth_paint,
         8: lambda u, v: blade_paint(u, v, -1, UPPER_TEETH)},
        animate, VIEWS, (0, .067, .035), -.065, review=dig_review)
