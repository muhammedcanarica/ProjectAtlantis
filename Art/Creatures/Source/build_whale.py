"""Build the five ATL-C03 whale carriers for ATL-C03-R01 with Blender 5.3."""

import argparse
from hashlib import sha256
from math import cos, exp, pi, sin, sqrt
from pathlib import Path
import sys

sys.dont_write_bytecode = True
sys.path.insert(0, str(Path(__file__).resolve().parent))

import bpy
from mathutils import Vector
import numpy as np

from creature_pipeline import (
    ART, PROJECT, SOURCE, TAU, Creature, aim_camera, band, chain_weights, color,
    curve, eye_paint, flecks, make_action, make_atlas, render_settings, render_still,
    review_ink, review_label, scale_studio, set_pose, smooth, spline, studio,
)


NAME = "Creature_Whale"
DESTINATION = PROJECT / "Assets/Atlantis/Content/Creatures/Whale"
RENDERS = ART / "Renders/Whale"
LENGTHS = (3.0, 5.0, 8.0, 14.0, 23.0)
BODY = (0, 0, 2, 2, "U")
FIN = (2, 0, 1, 2, "U")
FLUKE = (3, 0, 1, 2, "U")
JAW = (0, 2, 2, 1, "U")
EYE, LID, SADDLE = 10, 11, 12
SPINE = tuple(f"Spine.{index:02}" for index in range(1, 8))
CLIP_ENDS = {"Idle": 121, "Swim": 49, "Turn": 49, "Collect": 37, "Deliver": 46}
BLINK_FRAME, SWIM_FRAME = 60, 19
OPEN_START, OPEN_FRAME, HOLD_END, CLOSE_FRAME = 4, 12, 29, 36
RELEASE_START, RELEASE_FRAME, RELEASE_END = 21, 24, 29
PLEATS = (.611, .652, .699, .750, .801, .848, .889)

# Half-girth, tail span radius, pectoral span radius, dorsal rise, rostrum origin,
# eye radius, mid-flank and back colour. Geometry is specified per metre of length.
GROWTH = (
    (.129, .164, .180, .020, .264, .027, (.37, .66, .76), (.22, .45, .65)),
    (.124, .178, .190, .024, .240, .024, (.27, .65, .58), (.13, .41, .46)),
    (.119, .186, .200, .027, .224, .021, (.23, .56, .65), (.15, .34, .52)),
    (.115, .196, .206, .033, .208, .019, (.22, .45, .58), (.19, .28, .46)),
    (.113, .201, .217, .036, .192, .017, (.28, .49, .63), (.28, .28, .50)),
)


def asset_name(level):
    return NAME if level == 1 else f"{NAME}_L{level}"


def atlas_charts(level):
    *_, flank, crown = GROWTH[level - 1]
    cream = (.92, .865, .744)
    pearl = (.74, .88, .80)

    def body(u, v):
        angle = u * TAU
        back = np.sin(angle)
        _, _, _, _, corner, _, *_ = GROWTH[level - 1]
        scallop = .04*np.sin(19*v + .6) + .025*np.sin(52*v)
        dorsal = color(flank, crown, smooth(-.24, .91, back))
        light = 1 - smooth(-.67, -.40, back + scallop)
        base = color(dorsal, color(cream, (.66, .82, .80), smooth(-.98, -.43, back)), light)

        # Young animals are lightly freckled. Adults have swept flank markings
        # and the eldest has an additional pearlescent ribbon along the back.
        fade = smooth(.23, .46, v) * (1 - smooth(.87, .97, v))
        spots = flecks(v, (back + 1)*.5, 19, 17, .57)
        base = color(base, pearl, spots * fade * smooth(.70, .96, np.abs(np.cos(angle))) * .25)
        for index in range(level - 1):
            center = .48 + index*.072
            sweep = .04 + .11*sin(index*.8) + .22*np.cos((v-center)*22)
            stroke = band(center, .036, v) * band(sweep, .076, back)
            base = color(base, pearl, stroke * (.26 + .08*level))
        if level >= 4:
            ribbon = .55 + .16*np.sin(17*v) + .068*np.sin(37*v)
            base = color(base, (.63, .83, .86), fade*band(ribbon, .061, back)*.60)
            if level == 5:
                base = color(base, (.85, .75, .59), fade * band(ribbon + .16, .045, back) * .68)
                stars = flecks(v, (back + 1)*.5, 32, 15, .54)
                base = color(base, (.85, .81, .92), fade*stars*smooth(.35, .88, back)*.65)

        groove = sum(band(center, .009, u) for center in PLEATS)
        groove *= smooth(.53, .63, v) * (1 - smooth(corner+.48, corner+.57, v))
        base = color(base, (.46, .58, .61), groove*.43)

        # The dark underside of the maxilla becomes the upper palate as the jaw opens.
        mouth = smooth(corner+.49, corner+.58, v) * (1 - smooth(-.31, .01, back))
        base = color(base, (.20, .093, .16), mouth*.89)
        notch = (band(.230, .012, u) + band(.270, .012, u)) * band(corner+.585, .019, v)
        base = color(base, (.075, .17, .22), notch*.89)
        grain = flecks(v, u, 72, 48, .72)
        return base * (1 - .026*grain[..., None]), -.045*groove - .085*notch + .006*grain, .53 + .08*light


    def appendage(u, v, tail):
        top = np.sin(TAU * u)
        tint = color(flank, crown, smooth(.04, 1, v))
        base = color(tint, cream, (1 - smooth(-.84, -.03, top)) * (.49 if tail else .72))
        edge = (.54 if tail else .65) + .043*np.cos(TAU*u*2)
        markings = band(edge, .029, v) + .50*band(edge + .079, .018, v)
        base = color(base, pearl, markings * (.16 if level < 3 else .55))
        tips = smooth(.76, .99, v) * (.46 + .15*np.cos(TAU*u*3))
        base = color(base, (.76, .72, .88), tips)
        spots = flecks(v, u, 13, 16, .50)
        return color(base, pearl, spots*.16), .016*spots, .54

    def jaw(u, v):
        upper = np.sin(TAU*u)
        skin = color(cream, (.65, .79, .79), smooth(-.93, .16, upper))
        lip = color(flank, (.32, .20, .28), .58)
        base = color(skin, lip, smooth(-.12, .08, upper))
        interior = color((.21, .085, .14), (.53, .27, .35),
                         band(.65, .30, v) * smooth(.15, .94, upper))
        base = color(base, interior, smooth(.05, .40, upper))
        groove = sum(band(center, .012, u) for center in PLEATS)
        groove *= smooth(.02, .17, v) * (1 - smooth(.70, .93, v))
        return color(base, (.48, .59, .61), groove*.49), -.048*groove, .55 - .17*smooth(.05, .8, upper)


    def eye(u, v):
        base, relief, roughness = eye_paint(u, v)
        iris = smooth(.51, .56, v) * (1 - smooth(.72, .759, v))
        honey = color((.39, .23, .20), (.83, .60, .32),
                      band(.632, .070, v) * (.79 + .16 * np.cos(TAU * u * 37)))
        return color(base, honey, iris*.86), relief, roughness

    def lid(u, v):
        base = color(flank, crown, .45 + .32*np.sin(TAU*u))
        return base, np.zeros_like(u), .55

    def saddle(u, v):
        edge = .5 + .5 * np.cos(TAU * u)
        seam = band(.65 + .10 * np.cos(8*TAU*u), .029, v)
        grain = flecks(u, v, 28, 18, .62)
        base = color((.41, .23, .35), (.71, .44, .47), smooth(.19, .69, v))
        base = color(base, (.92, .77, .60), seam * (.41 + .26*edge))
        return base * (1 - .05*grain[..., None]), .021*grain, .67

    charts = {
        BODY: body, JAW: jaw, EYE: eye, LID: lid,
        FIN: lambda u, v: appendage(u, v, False),
        FLUKE: lambda u, v: appendage(u, v, True),
    }
    if level == 5:
        charts[SADDLE] = saddle
    return charts


def hull(creature, width, crest, corner):
    calf = (5 - creature.level) / 4
    # Tail stock to shoulder and across the flattened rostrum.
    # Y, centre/lip height, half-girth, dorsal depth, ventral depth.
    rings = list(spline([
        (-.476, .098, .011, .007, .007),
        (-.442, .103, .018, .014, .013),
        (-.380, .111, .024, .023, .019),
        (-.292, .119, .041, .037, .035),
        (-.200, .120, .068, .051, .051),
        (-.100, .118, width*.84, .067, .071),
        (.012, .116, width*.98, .081, .091),
        (.113, .113, width, .092, .105),
        (corner-.045, .109, width*.96, .090 + .005*calf, .100),
        (corner+.019, .093, width*.87, .087 + .008*calf, .051),
        (.349, .076, width*.77, .079 + .006*calf, .007),
        (.423, .082, width*.62, .056, .006),
        (.471, .090, width*.36, .034, .004),
        (.490, .093, width*.18, .019, .003),
        (.500, .094, .002, .004, .0015),
    ], 3))

    def shape(row, angle, _v):
        y, center, half_width, high, low = rings[row]
        side, height = cos(angle), sin(angle)
        dorsal = crest * exp(-((y+.190)/(.058 if y < -.190 else .045))**2)
        dorsal *= max(0, height)**28
        depth = height * (max(.0015, low) if height < 0 else high)
        u = angle/TAU
        blowholes = sum(exp(-((u-center_u)/.015)**2) for center_u in (.23, .27))
        depth -= .0020 * blowholes * exp(-((y-corner-.085)/.020)**2)
        if height < 0:
            pleats = sum(exp(-((u-center_u)/.011)**2) for center_u in PLEATS)
            depth += .0016*pleats*float(smooth(.025, .13, y)*(1-smooth(corner-.018, corner+.041, y)))
        return side*half_width, y, center + depth + dorsal

    aft = chain_weights((*SPINE, "Tail"), (.026, .095, .173, .248, .324, .378, .429), .035)

    def skin(v, u):
        y = rings[round(v*(len(rings)-1))][0]
        if y > -.025:
            head = float(smooth(-.025, corner-.018, y))
            throat = float(band(corner-.045, .063, y) * smooth(.30, .92, -sin(TAU*u)))
            return {"Spine.01": (1-head)*(1-throat), "Head": head*(1-throat), "Throat": throat}
        return aft(-y, 0)

    # Use axial position for atlas patterns, independent of ring density.
    def uv_map(u, v):
        index = v * (len(rings)-1)
        a = min(int(index), len(rings)-2)
        y = rings[a][0] + (index-a)*(rings[a+1][0]-rings[a][0])
        return u, y+.5

    creature.surface(BODY, 40, len(rings), shape, skin, uv_map)
    return rings


def lower_jaw(creature, width, corner):
    # The first section is buried under the cheek; the arc meets the snout
    # under the maxilla. The shallower upper side is the visible oral floor.
    rings = list(spline([
        (corner-.056, .082, width*.65, .059),
        (corner-.004, .087, width*.82, .063),
        (corner+.057, .079, width*.84, .054),
        (.360, .067, width*.75, .035),
        (.426, .074, width*.60, .030),
        (.472, .084, width*.34, .023),
        (.490, .088, width*.17, .013),
        (.498, .090, .002, .003),
    ], 3))

    def shape(row, angle, v):
        y, lip, span, depth = rings[row]
        wave = sin(angle)
        if wave < 0:
            u = angle/TAU
            pleats = sum(exp(-((u-center_u)/.014)**2) for center_u in PLEATS)
            lip += .0017*pleats*float(smooth(.02, .17, v)*(1-smooth(.70, .93, v)))
        return span*cos(angle), y, lip + wave*(.004 if wave > 0 else depth)

    def skin(v, _u):
        y = rings[round(v*(len(rings)-1))][0]
        blend = float(smooth(corner-.045, corner+.075, y))
        return {"Head": 1-blend, "Jaw": blend}

    creature.surface(JAW, 32, len(rings), shape, skin)


def paddle(creature, chart, side, suffix, name, parent, sections):
    """Loft a cambered blade along its span with individual base and tip bones."""
    joint, distal = sections[2], sections[-1]
    root = (side*sections[0][0], *sections[0][1:3])
    hinge = (side*joint[0], *joint[1:3])
    tip = (side*distal[0], *distal[1:3])
    base = creature.bone(f"{name}.{suffix}", root, hinge, parent, (0, 0, 1))
    end = creature.bone(f"{name}.Tip.{suffix}", hinge, tip, base, (0, 0, 1))
    rings = list(spline(sections, 3))

    def shape(row, angle, v):
        x, y, z, chord, thickness = rings[row]
        edge = cos(angle)
        bevel = 1 - .37*edge
        return (side*min(x, distal[0]), max(-.5, y + chord*edge),
                z + thickness*(bevel*sin(angle) + .12*edge) + .004*sin(pi*v))

    blade = chain_weights((base, end), (.45,), .23)

    def skin(v, u):
        move = float(smooth(0, .25, v))
        weights = {bone: weight*move for bone, weight in blade(v, u).items()}
        weights[parent] = 1-move
        return weights

    creature.surface(chart, 18, len(rings), shape, skin)


def build_eye(creature, side, suffix, width, corner, radius):
    center = Vector((side*width*.875, corner+.010, .114))
    outward = Vector((side*.98, .20, .10)).normalized()
    across = outward.cross(Vector((0, 0, 1)))
    up = Vector((0, 0, 1))
    blink = creature.bone(f"Blink.{suffix}", center, center + outward*.022, "Head", up)

    def eyeball(_row, angle, v):
        polar = pi*(.995*v + .0025)
        rim = across*(1.10*cos(angle)) + up*sin(angle)
        return center + radius*(rim*sin(polar) - outward*cos(polar))

    def eyelid(_row, angle, v):
        x = (2*v - 1)*.999
        span = sqrt(1 - x*x)
        sweep = -1.13 + 1.56*cos(angle)
        thickness = radius*(1.049 + .028*sin(angle))*span
        return (center + across*(radius*1.16*x)
                + thickness*(outward*sin(sweep) + up*cos(sweep)))

    creature.surface(EYE, 20, 14, eyeball, "Head")
    creature.surface(LID, 16, 12, eyelid, blink)


def build_geometry(creature):
    level = creature.level
    width, span, fin, crest, corner, eye_radius, *_ = GROWTH[level - 1]
    creature.bone("Grip", (0, 0, 0), (0, .10, 0), roll_up=(0, 0, 1))
    joints = ((0, .063, .116), (0, -.026, .117), (0, -.095, .118), (0, -.173, .120),
              (0, -.248, .120), (0, -.324, .116), (0, -.378, .111), (0, -.429, .104))
    parent = "Grip"
    for name, start, end in zip(SPINE, joints, joints[1:]):
        parent = creature.bone(name, start, end, parent, (0, 0, 1))
    creature.bone("Tail", joints[-1], (0, -.482, .099), parent, (0, 0, 1))
    creature.bone("Head", joints[0], (0, .345, .116), SPINE[0], (0, 0, 1))
    creature.bone("Jaw", (0, corner-.012, .089), (0, .483, .089), "Head", (0, 0, 1))

    creature.bone("Throat", (0, corner-.086, .055), (0, corner+.015, .050), "Head", (0, 0, 1))
    rings = hull(creature, width, crest, corner)
    belly_end = len(creature.vertices)
    lower_jaw(creature, width, corner)
    sweep = .014*(5-level)/4
    for side, suffix in ((1, "R"), (-1, "L")):
        build_eye(creature, side, suffix, width, corner, eye_radius)
        paddle(creature, FIN, side, suffix, "Pectoral", SPINE[0], [
            (width*.70, .189, .068, .036, .015),
            (width*.94, .153, .058, .043, .013),
            (fin*.71, .080, .047, .038, .010),
            (fin*.87, -.018+sweep, .040, .025, .007),
            (fin*.97, -.111+sweep, .039, .013, .004),
            (fin, -.166+2*sweep, .043, .002, .0015),
        ])
        paddle(creature, FLUKE, side, suffix, "Fluke", "Tail", [
            (0, -.431, .103, .025, .010),
            (span*.19, -.438, .102, .047, .012),
            (span*.49, -.453, .105, .047, .009),
            (span*.74, -.452, .111, .036, .007),
            (span*.93, -.459, .118, .022, .004),
            (span, -.475, .124, .002, .0017),
        ])

    # Grip remains at the bottom-centre origin; side grips keep their names.
    for side, suffix in ((-1, "L"), (1, "R")):
        creature.socket(f"Grip_{suffix}", (side*width*.72, .063, .067), SPINE[0])
    creature.socket("MouthTip", (0, .502, .091), "Head")
    if level == 5:
        # Fit the small organic pad to the forward back above the swim pivot.
        y = .105
        above = next(index for index, ring in enumerate(rings) if ring[0] >= y)
        before, after = rings[above-1:above+1]
        t = (y-before[0])/(after[0]-before[0])
        z = (1-t)*(before[1]+before[3]) + t*(after[1]+after[3])
        seat = (0, y, z+.005)
        profile = ((.07, -.004), (.61, -.006), (.89, -.004), (1, 0),
                   (.88, .005), (.60, .003), (.025, 0))

        def pad(row, angle, _v):
            radius, rise = profile[row]
            x, fore = radius*cos(angle), radius*sin(angle)
            x *= 1 + .08*cos(3*angle) + .045*cos(5*angle)
            return .034*x, y+.037*fore, seat[2]+rise-.006*x*x-.002*fore*fore

        creature.surface(SADDLE, 32, len(profile), pad, SPINE[0])
        creature.socket("Seat", seat, SPINE[0])

    # All profiles are authored against the same one-metre snout-to-fluke datum.
    # Convert to actual metres here, placing the rest-pose ventral skin at Z=0.
    floor = min(v[2] for v in creature.vertices[:belly_end])
    length = LENGTHS[level-1]
    creature.rescale(length, -floor*length)
    return belly_end, length, floor


def add_capacity_shape(mesh, belly_end, length, floor):
    mesh.shape_key_add(name="Basis")
    full = mesh.shape_key_add(name="BellyFull")
    height = max(v.co.z for v in mesh.data.vertices)
    for index in range(belly_end):
        _, y, z = mesh.data.vertices[index].co / length
        mask = float(smooth(-.18, -.06, y) * (1-smooth(.135, .214, y))
                     * (1-smooth(.024-floor, .087-floor, z)))
        full.data[index].co.z -= .055*height*mask


def make_clips(rig, length):
    def motion(phase, stroke, bank=0, bend=0, hover=0, blink=0,
               head_lift=0, jaw=0, throat=0, steer=0):
        # Each spine joint turns by the difference between adjacent segment
        # pitches. The delayed segment peaks carry a wave toward the fluke.
        pitch = [stroke*(3 + 2.4*i)*sin(phase - .43*i) for i in range(len(SPINE)+1)]
        poses = {
            SPINE[0]: ((pitch[0], -bank, -.32*bend), (0, 0, hover*length), (1, 1, 1)),
            "Head": ((pitch[0]+head_lift, 0, .19*bend), (0, 0, 0), (1, 1, 1)),
            "Jaw": ((-jaw, 0, 0), (0, 0, 0), (1, 1, 1)),
            "Throat": ((0, 0, 0), (0, 0, throat*length), (1, 1, 1)),
        }
        for index, bone in enumerate((*SPINE[1:], "Tail"), 1):
            poses[bone] = ((pitch[index]-pitch[index-1], 0, -.16*bend), (0, 0, 0), (1, 1, 1))
        for sign, side in ((1, "R"), (-1, "L")):
            fin = 6*stroke*sin(phase + .72)
            for bone, rotation in (
                ("Blink", (-blink, 0, 0)),
                ("Pectoral", (fin + 4*steer*sign, -fin*.65*sign, 4*steer*sign)),
                ("Pectoral.Tip", (fin*.55, 2*steer*sign, 0)),
                ("Fluke", (0, 4*stroke*sin(phase-3.5)*sign, 0)),
                ("Fluke.Tip", (0, 3*stroke*sin(phase-3.8)*sign, 0)),
            ):
                poses[f"{bone}.{side}"] = (rotation, (0, 0, 0), (1, 1, 1))
        return poses

    def phase(frame, name):
        end = CLIP_ENDS[name]
        return 0 if frame == end else TAU*(frame-1)/(end-1)

    def idle(frame):
        t = phase(frame, "Idle")
        blink = curve(frame, ((1, 0), (55, 0), (BLINK_FRAME, 101), (66, 0), (121, 0)))
        return motion(t, .17, bank=1.5*sin(t), hover=.009*sin(t), blink=blink,
                      steer=.22*sin(t))

    def swim(frame):
        t = phase(frame, "Swim")
        return motion(t, 1, bank=3.5*sin(t+.3), hover=.012*sin(t-.51), steer=.56*sin(t+.65))

    def turn(frame):
        t = phase(frame, "Turn")
        lean = (1-cos(t))*.5
        return motion(t, .65, bank=25*lean, bend=27*lean, hover=.009*sin(t), steer=lean)

    def collect(frame):
        open_amount = curve(frame, ((1, 0), (OPEN_START, 0), (OPEN_FRAME, 1),
                                    (HOLD_END, 1), (CLOSE_FRAME, 0), (37, 0)))
        # A low head and wide, still gape give gameplay a holdable intake pose.
        return motion(0, 0, hover=-.014*open_amount, head_lift=-7*open_amount,
                      jaw=38*open_amount, throat=-.003*open_amount, steer=-.3*open_amount)

    def deliver(frame):
        lift = curve(frame, ((1, 0), (11, -.22), (RELEASE_START, .95),
                             (RELEASE_FRAME, 1), (RELEASE_END, .75), (46, 0)))
        jaw = curve(frame, ((1, 0), (17, 0), (RELEASE_START, 13), (RELEASE_FRAME, 19),
                            (RELEASE_END, 10), (35, 0), (46, 0)))
        pulse = curve(frame, ((1, 0), (16, -.24), (RELEASE_START, .40),
                              (RELEASE_FRAME, 1), (RELEASE_END, .48), (36, 0)))
        return motion(0, 0, hover=.011*lift, head_lift=15*lift, jaw=jaw,
                      throat=.014*pulse, blink=27*pulse, steer=.45*lift)

    samples = (idle, swim, turn, collect, deliver)
    markers = {
        "Idle": (("Blink", BLINK_FRAME),),
        "Collect": (("Open start", OPEN_START), ("Hold start", OPEN_FRAME),
                    ("Hold end", HOLD_END), ("Closed", CLOSE_FRAME)),
        "Deliver": (("Release start", RELEASE_START), ("Release peak", RELEASE_FRAME),
                    ("Release end", RELEASE_END)),
    }
    return {name: make_action(rig, name, end, sample, markers.get(name, ()))
            for (name, end), sample in zip(CLIP_ENDS.items(), samples)}


def review_studio(length):
    target = Vector((0, 0, length*.115))
    camera, floor = studio(target, -length*.12)
    scale_studio(camera, floor, target, length*2.7)
    return camera


def frame_camera(camera, label, length):
    target = Vector((0, -.005*length, .105*length))
    position = target + length*Vector((1.45, .78, .62))
    aim_camera(camera, label, position, target, 1.13*length)


def export_level(level):
    bpy.context.preferences.filepaths.save_version = 0
    bpy.context.preferences.filepaths.file_preview_type = "NONE"
    (SOURCE / "textures").mkdir(exist_ok=True)
    DESTINATION.mkdir(parents=True, exist_ok=True)
    scene = bpy.context.scene
    name = asset_name(level)
    creature = Creature(NAME, level)
    capacity = build_geometry(creature)
    rig, mesh = creature.assemble(make_atlas(name, DESTINATION, atlas_charts(level)))
    add_capacity_shape(mesh, *capacity)
    actions = make_clips(rig, LENGTHS[level - 1])
    camera = review_studio(LENGTHS[level - 1])
    frame_camera(camera, "ThreeQuarter", LENGTHS[level - 1])
    scene.frame_start, scene.frame_end = 1, CLIP_ENDS["Idle"]
    set_pose(rig, actions["Idle"], 1)

    bpy.ops.object.select_all(action="DESELECT")
    mesh.select_set(True)
    rig.select_set(True)
    bpy.context.view_layer.objects.active = rig
    # Blender 5.3 bakes even an unkeyed relative shape into every take at zero.
    # Its absolute-key export keeps the target geometry and skips the take curves.
    keys = mesh.data.shape_keys
    belly = keys.key_blocks["BellyFull"]
    keys.use_relative = False
    keys.eval_time = 0
    belly.value = 0
    try:
        bpy.ops.export_scene.fbx(
            filepath=str(DESTINATION / (name + ".fbx")), use_selection=True,
            object_types={"ARMATURE", "MESH"}, global_scale=1.0, apply_unit_scale=True,
            apply_scale_options="FBX_SCALE_UNITS", use_space_transform=True,
            axis_forward="-Z", axis_up="Y", bake_space_transform=False,
            use_mesh_modifiers=True, mesh_smooth_type="FACE", use_tspace=True,
            add_leaf_bones=False, use_armature_deform_only=False, armature_nodetype="NULL", bake_anim=True,
            bake_anim_use_all_bones=True, bake_anim_use_nla_strips=False,
            bake_anim_use_all_actions=True, bake_anim_force_startend_keying=True,
            bake_anim_step=1.0, bake_anim_simplify_factor=0.0, path_mode="STRIP")
    finally:
        keys.use_relative = True
        belly.value = 0

    mesh.data.calc_loop_triangles()
    triangles = len(mesh.data.loop_triangles)
    assert 4000 <= triangles <= 12000, triangles
    print(f"ASSET {name} triangles={triangles} bones={len(rig.data.bones)}")
    print("BIND_SIZE " + " ".join(f"{max(axis)-min(axis):.6f}" for axis in zip(*creature.vertices)))
    for socket in sorted(creature.sockets):
        print(f"SOCKET {socket} " + " ".join(f"{value:.6f}" for value in rig.data.bones[socket].head_local))

    for screen in bpy.data.screens:
        for editor in screen.areas:
            if editor.type == "VIEW_3D":
                viewport = editor.spaces.active
                viewport.region_3d.view_perspective = "CAMERA"
                viewport.shading.type = "MATERIAL"
                viewport.shading.use_scene_lights = True
                viewport.shading.use_scene_world = True
                viewport.overlay.show_overlays = False
    scene.render.filepath = f"//../Renders/Whale/Whale_L{level}_ThreeQuarter.png"
    bpy.ops.wm.save_as_mainfile(filepath=str(SOURCE / (name + ".blend")),
                                relative_remap=False, compress=True)
    return rig, mesh, actions, camera


def load_level(level):
    source = SOURCE / (asset_name(level) + ".blend")
    with bpy.data.libraries.load(str(source)) as (_, loaded):
        loaded.objects = [NAME, NAME + "_Mesh"]
        loaded.actions = list(CLIP_ENDS)
    rig, mesh = loaded.objects
    scene = bpy.context.scene
    for obj in (rig, mesh):
        scene.collection.objects.link(obj)
    return rig, mesh, dict(zip(CLIP_ENDS, loaded.actions))


def action_sand(rig, length, release):
    """Studio-only suspended sand granules at the clip's FX cue."""
    tip = rig.matrix_world @ rig.pose.bones["MouthTip"].head
    rng = np.random.default_rng(39 if release else 15)
    points, faces = [], []
    template = ((1, 0, 0), (-1, 0, 0), (0, 1, 0), (0, -1, 0), (0, 0, 1), (0, 0, -1))
    triangles = ((0, 2, 4), (2, 1, 4), (1, 3, 4), (3, 0, 4),
                 (2, 0, 5), (1, 2, 5), (3, 1, 5), (0, 3, 5))
    for index in range(124):
        t, angle, scatter, size = rng.random(4)
        distance = (.008 + (.267 if release else .218)*t)*length
        width = .008 + (.04*t if release else .093*t*t)
        spread = width*scatter*length
        drop = length*(.012 + (.13*t*t if release else .205*t))
        center = tip + Vector((cos(angle)*spread, distance, sin(angle)*spread - drop))
        taper = (.95-.55*t) if release else (.49+.55*t)
        radius = float((.0012 + .0053*size)*length*taper)
        points.extend(center + radius*Vector(point) for point in template)
        faces.extend(tuple(6*index + corner for corner in face) for face in triangles)
    data = bpy.data.meshes.new("Sand cue")
    data.from_pydata(points, [], faces)
    obj = bpy.data.objects.new(data.name, data)
    bpy.context.scene.collection.objects.link(obj)
    material = bpy.data.materials.new("Warm sediment")
    material.diffuse_color = (.66, .40, .16, 1)
    shader = material.node_tree.nodes.get("Principled BSDF")
    shader.inputs["Base Color"].default_value = (.64, .41, .18, 1)
    shader.inputs["Roughness"].default_value = .81
    obj.data.materials.append(material)
    return obj


def seat_marker(camera, rig):
    seat = rig.matrix_world @ rig.pose.bones["Seat"].head
    ink = review_ink("Seat marker", (.055, .18, .20))
    bpy.ops.mesh.primitive_torus_add(major_radius=.15, minor_radius=.022,
                                     location=seat + Vector((0, 0, .024)))
    ring = bpy.context.object
    ring.data.materials.append(ink)
    bpy.ops.mesh.primitive_cylinder_add(vertices=16, radius=.014, depth=.44,
                                         location=seat + Vector((0, 0, .24)))
    pin = bpy.context.object
    pin.data.materials.append(ink)
    caption = review_label(camera, ink, "SEAT", .22)
    label = camera.matrix_world.inverted() @ (seat + Vector((0, 0, .61)))
    caption.location = (label.x, label.y, -.35)
    return ring, pin, caption


def render_level(level, rig, actions, camera, preview):
    scene = bpy.context.scene
    scene.render.resolution_x, scene.render.resolution_y = 1280, 880
    render_settings(scene, preview)
    RENDERS.mkdir(parents=True, exist_ok=True)
    length = LENGTHS[level - 1]
    views = [("ThreeQuarter", "Idle", 1)]
    if level in (3, 5):
        views += [("Swim", "Swim", SWIM_FRAME), ("Collect_Open", "Collect", OPEN_FRAME),
                  ("Deliver_Release", "Deliver", RELEASE_FRAME)]
    if level == 5:
        views.append(("Seat", "Idle", 1))
    for label, clip, frame in views:
        set_pose(rig, actions[clip], frame)
        bpy.data.objects["Backdrop"].location.z = -.10*length if clip == "Collect" else 0
        frame_camera(camera, label, length)
        if clip in ("Collect", "Deliver"):
            target = Vector((0, .140*length, .073*length))
            aim_camera(camera, label, target + length*Vector((1.55, .74, .37)), target, 1.42*length)
        if label == "Seat":
            target = Vector((0, .085*length, .192*length))
            aim_camera(camera, label, target + length*Vector((.80, .52, .88)), target, .43*length)
        # Keep the entire orthographic camera plane above the backdrop.
        camera.location += camera.rotation_euler.to_matrix().col[2] * (4*length)
        bpy.context.view_layer.update()
        markers = ()
        if clip in ("Collect", "Deliver"):
            markers = (action_sand(rig, length, clip == "Deliver"),)
        if label == "Seat":
            markers = seat_marker(camera, rig)
        render_still(scene, RENDERS / f"Whale_L{level}_{label}.png")
        for marker in markers:
            bpy.data.objects.remove(marker, do_unlink=True)


def lineup_scene(preview):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    camera = review_studio(23)
    bpy.data.objects["Backdrop"].location.z = 23*.12 - .55
    scene.render.resolution_x, scene.render.resolution_y = 2400, 880
    render_settings(scene, preview)
    return scene, camera


def render_lineup(scene, camera, models, labels, label, offset, framing, output):
    target = Vector((0, 0, 1.1))
    aim_camera(camera, label, target + Vector(offset), target, framing)
    camera.location += camera.rotation_euler.to_matrix().col[2] * (2.1*framing)
    right = camera.rotation_euler.to_matrix().col[0]
    for root, _ in models:
        root.location.x = root.location.y = 0
    bpy.context.view_layer.update()
    depsgraph = bpy.context.evaluated_depsgraph_get()
    bounds = []
    for _, meshes in models:
        projection = [right.dot(mesh.matrix_world @ vertex.co)
                      for obj in meshes for mesh in (obj.evaluated_get(depsgraph),)
                      for vertex in mesh.data.vertices]
        bounds.append((min(projection), max(projection)))
    gap = framing*.024
    occupied = sum(high-low for low, high in bounds) + gap*(len(bounds)-1)
    assert occupied < .96*framing, (label, occupied, framing)
    edge = -.5*occupied
    for (root, _), caption, (low, high) in zip(models, labels, bounds):
        root.location += right*(edge-low)
        caption.location = (edge + .5*(high-low), -framing*.102, -.36)
        edge += high-low+gap
    render_still(scene, RENDERS / output)


def import_scale_reference(fbx, atlas):
    known = set(bpy.data.objects)
    bpy.ops.import_scene.fbx(filepath=str(fbx), use_anim=False)
    objects = set(bpy.data.objects)-known
    meshes = [obj for obj in objects if obj.type == "MESH"]
    assert meshes, f"No geometry in {fbx.name}"
    root = bpy.data.objects.new(fbx.stem + " scale reference", None)
    bpy.context.scene.collection.objects.link(root)
    for obj in objects:
        if obj.parent not in objects:
            bind = obj.matrix_world.copy()
            obj.parent = root
            obj.matrix_world = bind

    # Use the shipped palette with the existing UVs. No imported data is saved.
    image = bpy.data.images.load(str(fbx.with_name(atlas)), check_existing=True)
    for material in {material for obj in meshes for material in obj.data.materials if material}:
        nodes, links = material.node_tree.nodes, material.node_tree.links
        shader = nodes.get("Principled BSDF")
        if "bubble" in material.name.lower():
            # The Unity oxygen shader has no FBX equivalent. Recreate the clear film in the studio.
            rim = nodes.new("ShaderNodeFresnel")
            rim.inputs["IOR"].default_value = 1.12
            clear = nodes.new("ShaderNodeBsdfTransparent")
            mix = nodes.new("ShaderNodeMixShader")
            links.new(rim.outputs[0], mix.inputs[0])
            links.new(clear.outputs[0], mix.inputs[1])
            links.new(shader.outputs[0], mix.inputs[2])
            links.new(mix.outputs[0], nodes.get("Material Output").inputs["Surface"])
        elif shader and not shader.inputs["Base Color"].is_linked and "glass" not in material.name.lower():
            node = nodes.new("ShaderNodeTexImage")
            node.image = image
            links.new(node.outputs["Color"], shader.inputs["Base Color"])
    return root, meshes


def lineup_whale(level):
    rig, mesh, actions = load_level(level)
    set_pose(rig, actions["Idle"], 1)
    return rig, [mesh]


def render_lineups(last_level, preview):
    scene, camera = lineup_scene(preview)
    models = [lineup_whale(level) for level in range(1, last_level+1)]
    ink = review_ink("Growth labels", (.018, .049, .055))
    framing = 63 if last_level == 5 else max(7, sum(LENGTHS[:last_level])*1.21)
    labels = [review_label(camera, ink, f"L{level}  /  {LENGTHS[level-1]:g} m", framing*.0105)
              for level in range(1, last_level+1)]
    for label, offset in (("Front", (0, 24, 2)), ("Side", (24, 0, 1.7)),
                          ("ThreeQuarter", (24, 16, 8))):
        render_lineup(scene, camera, models, labels, label, offset, framing,
                      f"Whale_Growth_Lineup_L1-L{last_level}_{label}.png")

    if last_level != 5:
        return
    scene, camera = lineup_scene(preview)
    content = DESTINATION.parent.parent
    references = (
        ("Characters/Nerisi/Nerisi_Explorer.fbx", "Nerisi_BaseColor.png"),
        ("Creatures/Crab/Creature_DiggerCrab_L5.fbx", "Creature_DiggerCrab_L5_BaseColor.png"),
        ("Creatures/Snail/Creature_SuctionSnail_L5.fbx", "Creature_SuctionSnail_L5_BaseColor.png"),
    )
    character, crab, snail = [import_scale_reference(content / path, atlas) for path, atlas in references]
    character[0].rotation_euler.z = 1.95
    pawns = [character, lineup_whale(1), crab, snail, lineup_whale(5)]
    # The character and work animals share the same ground height as the whale bind origin.
    bpy.context.view_layer.update()
    for root, meshes in (character, crab, snail):
        root.location.z -= min((obj.matrix_world @ v.co).z for obj in meshes for v in obj.data.vertices)
    ink = review_ink("Scale labels", (.018, .049, .055))
    captions = ("ATLANTEAN", "WHALE L1", "CRAB L5", "SNAIL L5", "WHALE L5  /  23 m")
    labels = [review_label(camera, ink, caption, .38) for caption in captions]
    render_lineup(scene, camera, pawns, labels, "Scale", (24, 10, 6), 43, "Whale_Scale_Comparison.png")



def matrix_difference(a, b):
    return max(abs(x-y) for row_a, row_b in zip(a, b) for x, y in zip(row_a, row_b))


def verify_model(level, mode):
    scene = bpy.context.scene
    rig = bpy.data.objects[NAME]
    mesh = bpy.data.objects[NAME+"_Mesh"]
    name = asset_name(level)
    actions = {action.name.rsplit("|", 1)[-1]: action for action in bpy.data.actions}
    assert set(actions) == set(CLIP_ENDS), actions.keys()
    assert scene.render.fps / scene.render.fps_base == 30
    assert len(mesh.data.materials) == len(mesh.data.uv_layers) == 1
    mesh.data.calc_loop_triangles()
    triangles, bones = len(mesh.data.loop_triangles), rig.data.bones
    assert 4000 <= triangles <= 12000
    assert all(bones[child].parent == bones[parent]
               for parent, child in zip(("Grip", *SPINE), (*SPINE, "Tail")))
    socket_parents = {"Grip_L": SPINE[0], "Grip_R": SPINE[0], "MouthTip": "Head"}
    if level == 5:
        socket_parents["Seat"] = SPINE[0]
    assert ("Seat" in bones) == (level == 5)
    assert bones["Grip"].parent is None and bones["Grip"].head_local.length < 1e-5
    for socket, parent in socket_parents.items():
        assert bones[socket].parent == bones[parent], socket
    assert all(name in bones for name in ("Blink.L", "Blink.R", "Jaw", "Throat",
                                          "Pectoral.L", "Pectoral.R", "Fluke.L", "Fluke.R"))

    def location(bone):
        return rig.matrix_world @ bone.head_local

    bpy.context.view_layer.update()
    vertices = np.array([mesh.matrix_world @ vertex.co for vertex in mesh.data.vertices])
    width, length, height = np.ptp(vertices, axis=0)
    assert abs(length-LENGTHS[level-1]) < .001 and width/length <= .45
    assert .18 <= height/length <= .22
    mouth = location(bones["MouthTip"])
    assert abs(mouth.x) < 1e-5 and abs(mouth.y-vertices[:, 1].max()) < .003*length
    keys = mesh.data.shape_keys
    assert set(keys.key_blocks.keys()) == {"Basis", "BellyFull"} and not keys.animation_data
    basis, full = keys.key_blocks["Basis"], keys.key_blocks["BellyFull"]
    displacement = max((mesh.matrix_world.to_3x3() @ (a.co-b.co)).length
                       for a, b in zip(basis.data, full.data))
    assert 0 < displacement <= .06*height

    if mode == "BLEND":
        images = {node.label: node.image for node in mesh.data.materials[0].node_tree.nodes
                  if node.type == "TEX_IMAGE"}
        for label in ("BaseColor", "Normal", "Roughness"):
            image = images[label]
            filename = f"{name}_{label}.png"
            assert tuple(image.size) == (2048, 2048)
            assert image.filepath.replace("\\", "/") == "//textures/"+filename
            expected = sha256(image.packed_file.data).digest()
            assert expected == sha256((DESTINATION / filename).read_bytes()).digest()
            assert expected == sha256((SOURCE / "textures" / filename).read_bytes()).digest()

    def pose(action, frame):
        set_pose(rig, actions[action], frame)
        return {bone.name: bone.matrix.copy() for bone in rig.pose.bones}

    loop_error = 0
    for clip, end in CLIP_ENDS.items():
        assert tuple(actions[clip].frame_range) == (1, end), (clip, actions[clip].frame_range)
        start, finish = pose(clip, 1), pose(clip, end)
        for frame in range(1, end+1):
            set_pose(rig, actions[clip], frame)
            assert matrix_difference(start["Grip"], rig.pose.bones["Grip"].matrix) < 1e-5, (clip, frame)
        if clip in ("Idle", "Swim", "Turn"):
            loop_error = max(loop_error, *(matrix_difference(start[b], finish[b]) for b in start))
    assert loop_error < 1e-5

    collect = pose("Collect", OPEN_FRAME)
    for frame in range(OPEN_FRAME+1, HOLD_END+1):
        hold = pose("Collect", frame)
        assert all(matrix_difference(collect[b], hold[b]) < 1e-5 for b in collect)
    closed = pose("Collect", CLOSE_FRAME)
    deliver = pose("Deliver", RELEASE_FRAME)
    # Local jaw pitch, and the tip height relative to the common hold origin.
    jaw_angle = (closed["Head"].inverted() @ closed["Jaw"]).to_quaternion().rotation_difference(
        (collect["Head"].inverted() @ collect["Jaw"]).to_quaternion()).angle
    assert jaw_angle > .60 and deliver["MouthTip"].translation.z > collect["MouthTip"].translation.z+.06*length

    print(f"VERIFY {mode} L{level} triangles={triangles} bones={len(bones)} "
          f"length/width/height={length:.6f}/{width:.6f}/{height:.6f} m "
          f"span={width/length:.3%} BellyFull={displacement:.6f} m ({displacement/height:.3%}) "
          f"loop_error={loop_error:.2g} hold={OPEN_FRAME}-{HOLD_END} jaw={jaw_angle*180/pi:.1f} deg")
    for socket in ("Grip", *socket_parents):
        coords = " ".join(f"{axis:.6f}" for axis in location(bones[socket]))
        print(f"SOCKET {mode} L{level} {socket} {coords}")


def verify_exports(levels):
    for level in levels:
        name = asset_name(level)
        bpy.ops.wm.open_mainfile(filepath=str(SOURCE / (name + ".blend")))
        verify_model(level, "BLEND")
        bpy.ops.wm.read_factory_settings(use_empty=True)
        bpy.ops.import_scene.fbx(filepath=str(DESTINATION / (name + ".fbx")))
        verify_model(level, "FBX")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--level", type=int, choices=range(1, 6))
    parser.add_argument("--preview", action="store_true", help="Render review images at 40 percent.")
    output = parser.add_mutually_exclusive_group()
    output.add_argument("--verify", action="store_true", help="Reopen and reimport saved assets and check their contracts.")
    output.add_argument("--no-render", action="store_true", help="Export the source and Unity assets only.")
    output.add_argument("--growth-renders", action="store_true", help="Review saved sources through the given level (default 5).")
    args = parser.parse_args(sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else [])
    bpy.ops.wm.read_factory_settings(use_empty=True)
    if args.verify:
        verify_exports((args.level,) if args.level else range(1, 6))
    elif args.growth_renders:
        level = args.level or 5
        for current in range(1, level + 1):
            bpy.ops.wm.read_factory_settings(use_empty=True)
            camera = review_studio(LENGTHS[current - 1])
            rig, _, actions = load_level(current)
            render_level(current, rig, actions, camera, args.preview)
        render_lineups(level, args.preview)
    else:
        level = args.level or 1
        rig, _, actions, camera = export_level(level)
        if not args.no_render:
            render_level(level, rig, actions, camera, args.preview)


if __name__ == "__main__":
    main()
