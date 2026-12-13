"""Build the five ATL-C03 whale carriers with Blender 5.3."""

import argparse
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
LENGTHS = (1.2, 2.2, 3.5, 5.0, 7.5)
BODY = (0, 0, 2, 2, "U")
FIN = (2, 0, 1, 2, "U")
FLUKE = (3, 0, 1, 2, "U")
JAW = (0, 2, 2, 1, "U")
EYE, LID, SADDLE = 10, 11, 12
TAIL_CHAIN = tuple(f"Spine.{index:02}" for index in range(1, 6))
CLIP_ENDS = {"Idle": 121, "Swim": 49, "Turn": 49, "Collect": 37, "Deliver": 46}
BLINK_FRAME, SWIM_FRAME, OPEN_FRAME, RELEASE_FRAME = 60, 13, 19, 23

# Body widths, tail spans, dorsal rise, eye radius, flank and crown colours.
GROWTH = (
    (.234, .275, .045, .060, (.48, .76, .77), (.45, .65, .78)),
    (.209, .300, .060, .050, (.36, .73, .62), (.38, .66, .57)),
    (.207, .320, .079, .045, (.29, .62, .65), (.33, .50, .69)),
    (.235, .351, .086, .042, (.21, .43, .52), (.32, .31, .53)),
    (.249, .372, .098, .037, (.27, .51, .58), (.49, .38, .65)),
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
        scallop = .043 * np.sin(13*v + .8) + .029 * np.sin(31*v)
        dorsal = color(flank, crown, smooth(-.20, .99, back))
        pale_edge = color(cream, (.72, .85, .80), smooth(.48, .74, back + .88))
        light = 1 - smooth(-.67, -.44, back + scallop)
        base = color(dorsal, pale_edge, light)

        # Bilaterally arranged pearlescent spots taper from shoulder to tail.
        side = np.abs(np.cos(angle))
        shoulder = smooth(.10, .37, v) * (1 - smooth(.77, .90, v))
        spots = flecks(v, (back + 1) * .5, 9 + level, 9, .66)
        base = color(base, pearl, spots * shoulder * smooth(.65, .95, side) * (.17 + .05*level))
        if level >= 2:
            for i in range(level + 1):
                center = .42 + i * .057
                sweep = .12 + .11 * sin(i * .95) + .18 * np.cos((v-center) * 22)
                dash = band(center, .029, v) * band(sweep, .049, back)
                base = color(base, pearl, dash * (.35 if level < 4 else .59))
        if level >= 4:
            ribbon = .52 + .17 * np.sin(18 * v) + .079 * np.sin(32 * v + .5)
            fade = smooth(.17, .34, v) * (1 - smooth(.68, .87, v))
            base = color(base, (.69, .83, .79), fade * band(ribbon, .032, back) * .73)
            if level == 5:
                base = color(base, (.79, .71, .57), fade * band(ribbon + .12, .023, back) * .68)
                crest_spots = flecks(v, (back + 1) * .5, 22, 12, .49)
                base = color(base, (.84, .81, .91), fade * crest_spots * smooth(.65, .97, back) * .55)

        # Pleats belong to the skin, with shallow surface relief and rounded ends.
        pleats = sum(band(center, .0058, u) for center in (.633, .678, .725, .775, .822, .867))
        length = smooth(.32, .46, v) * (1 - smooth(.60, .72, v))
        groove = pleats * length * (.38 if level < 3 else .83)
        base = color(base, (.66, .70, .64), groove * .42)
        palate = (1 - smooth(-.67, -.46, back)) * smooth(.61, .74, v)
        base = color(base, (.38, .23, .30), palate * .92)
        grain = flecks(v, u, 62, 46, .76)
        return base * (1 - .026*grain[..., None]), -.046*groove + .008*grain, .53 + .08*light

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
        upper = np.sin(TAU * u)
        lower = color(cream, (.86, .76, .65), smooth(-.75, .16, upper))
        lip = color(flank, (.52, .37, .46), .37)
        base = color(lower, lip, smooth(-.12, .12, upper))
        interior = color((.28, .125, .20), (.64, .35, .43),
                         band(.61, .26, v) * smooth(.4, .98, upper))
        base = color(base, interior, smooth(.12, .46, upper))
        grooves = sum(band(center, .007, u) for center in (.637, .687, .736, .764, .813, .863))
        grooves *= smooth(.09, .30, v) * (1 - smooth(.72, .89, v))
        grooves *= .35 if level < 3 else .87
        return color(base, (.65, .63, .56), grooves*.34), -.037*grooves, .53 - .15*smooth(.04, .8, upper)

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
        base = color((.58, .31, .39), (.84, .60, .48), smooth(.19, .69, v))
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


def hull(creature, width, crest):
    level = creature.level
    calf = (5 - level) / 4
    breadth = width / .234
    # Y, height of the section centre, half width, dorsal depth, ventral depth.
    cage = [
        (-.465, .202, .024, .016, .015),
        (-.409, .205, .055, .030, .028),
        (-.326, .219, .071, .049, .041),
        (-.227, .243, (.131 - .018*calf)*breadth, .088, .073),
        (-.108, .251, .178*breadth, .140, .125),
        (.018, .257, .223*breadth, .174 + .021*calf, .162),
        (.151, .260, width, .177 + .030*calf, .172 + .017*calf),
        (.264, .254, (.221 + .014*calf)*breadth, .156 + .031*calf, .122),
        (.365, .244, (.186 + .020*calf)*breadth, .117 + .026*calf, .065),
        (.445, .232, .129*breadth, .078 + .014*calf, .042),
        (.483, .224, .067*breadth, .047, .025),
        (.498, .220, .020, .018, .009),
        (.500, .220, .0035, .004, .0025),
    ]
    rings = list(spline(cage, (4, 5, 6, 7, 8)[level - 1]))

    def shape(row, angle, v):
        y, center, half_width, high, low = rings[row]
        side, height = cos(angle), sin(angle)
        fin = crest * exp(-((y + .118) / (.080 if y < -.118 else .126))**2)
        fin *= max(0, height)**(25 if level < 4 else 17)
        bumps = 0.0
        if level >= 4:
            bumps = sum(.012*exp(-((y-y_bump)/.031)**2) for y_bump in (-.257, -.303, -.349))
            bumps *= max(0, height)**21
        groove = 0.0
        if level >= 3 and height < 0:
            groove = sum(exp(-((angle/TAU-center_u)/.006)**2)
                         for center_u in (.633, .678, .725, .775, .822, .867))
            groove *= .0037*float(smooth(.32, .46, v) * (1 - smooth(.60, .72, v)))
        depth = height * (low if height < 0 else high)
        return side*max(.0025, half_width), y, center + depth + fin + bumps + groove

    # Independent fore and aft blends keep the eyes and maxilla solid on the head.
    aft = chain_weights((*TAIL_CHAIN, "Tail"), (.045, .125, .214, .303, .408), .047)

    def skin(v, _u):
        section = min(v*(len(rings)-1), len(rings)-1)
        row = min(int(section), len(rings)-2)
        t = section - row
        y = (1-t)*rings[row][0] + t*rings[row+1][0]
        if y > .035:
            weight = float(smooth(.035, .202, y))
            return {"Spine.01": 1-weight, "Head": weight}
        return aft(-y, 0)

    creature.surface(BODY, (48, 48, 64, 68, 72)[level - 1], len(rings), shape, skin)


def lower_jaw(creature, width):
    sections = [
        (0, .134, .140, .100, .020),
        (0, .209, .136, width*.78, .042),
        (0, .283, .148, width*.89, .051),
        (0, .365, .167, width*.80, .049),
        (0, .434, .189, width*.59, .034),
        (0, .476, .202, width*.30, .021),
        (0, .489, .209, .014, .009),
    ]
    # The dorsal side is flatter to leave a broad inner lip shelf.
    rings = list(spline(sections, 4 if creature.level >= 3 else 3))

    def shape(row, angle, _v):
        _, y, z, span, height = rings[row]
        wave = sin(angle)
        return span*cos(angle), y, z + height*wave*(.56 if wave > 0 else 1)

    def skin(v, _u):
        blend = float(smooth(.03, .37, v))
        return {"Head": 1-blend, "Jaw": blend}

    creature.surface(JAW, 40 if creature.level >= 3 else 32, len(rings), shape, skin)


def paddle(creature, chart, side, suffix, name, parent, sections):
    """Loft a cambered blade along its span with individual base and tip bones."""
    joint, distal = sections[2], sections[-1]
    root = (side*sections[0][0], *sections[0][1:3])
    hinge = (side*joint[0], *joint[1:3])
    tip = (side*distal[0], *distal[1:3])
    base = creature.bone(f"{name}.{suffix}", root, hinge, parent, (0, 0, 1))
    end = creature.bone(f"{name}.Tip.{suffix}", hinge, tip, base, (0, 0, 1))
    rings = list(spline(sections, 5 if creature.level >= 3 else 4))

    def shape(row, angle, v):
        x, y, z, chord, thickness = rings[row]
        edge = cos(angle)
        bevel = 1 - .37*edge
        return side*x, y + chord*edge, z + thickness*(bevel*sin(angle) + .17*edge) + .009*sin(pi*v)

    blade = chain_weights((base, end), (.45,), .23)

    def skin(v, u):
        move = float(smooth(0, .25, v))
        weights = {bone: weight*move for bone, weight in blade(v, u).items()}
        weights[parent] = 1-move
        return weights

    creature.surface(chart, 28 if creature.level >= 3 else 22, len(rings), shape, skin)


def build_eye(creature, side, suffix, width, radius):
    center = Vector((side*(width*.815), .318, .272 + radius*.21))
    outward = Vector((side*.85, .52, 0)).normalized()
    across = outward.cross(Vector((0, 0, 1)))
    up = Vector((0, 0, 1))
    blink = creature.bone(f"Blink.{suffix}", center, center + outward*.045, "Head", up)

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

    creature.surface(EYE, 28, 18, eyeball, "Head")
    creature.surface(LID, 22, 16, eyelid, blink)


def build_geometry(creature):
    level = creature.level
    width, span, crest, eye_radius, *_ = GROWTH[level - 1]
    creature.bone("Grip", (0, 0, 0), (0, .10, 0), roll_up=(0, 0, 1))
    joints = ((0, .07, .25), (0, -.045, .249), (0, -.125, .246), (0, -.214, .238),
              (0, -.303, .220), (0, -.408, .205))
    parent = "Grip"
    for name, start, end in zip(TAIL_CHAIN, joints, joints[1:]):
        parent = creature.bone(name, start, end, parent, (0, 0, 1))
    creature.bone("Tail", joints[-1], (0, -.495, .199), parent, (0, 0, 1))
    creature.bone("Head", joints[0], (0, .35, .247), TAIL_CHAIN[0], (0, 0, 1))
    creature.bone("Jaw", (0, .206, .161), (0, .483, .193), "Head", (0, 0, 1))

    hull(creature, width, crest)
    belly_end = len(creature.vertices)
    lower_jaw(creature, width)
    cheek_end = len(creature.vertices)
    for side, suffix in ((1, "R"), (-1, "L")):
        build_eye(creature, side, suffix, width, eye_radius)
        fin_tip = (.358, .393, .424, .453, .491)[level - 1]
        paddle(creature, FIN, side, suffix, "Pectoral", TAIL_CHAIN[0], [
            (width*.67, .110, .175, .069, .031),
            (width*.97, .090, .147, .087, .028),
            (fin_tip*.69, .030, .109, .079, .022),
            (fin_tip*.85, -.055, .080, .058, .015),
            (fin_tip*.96, -.127, .070, .033, .010),
            (fin_tip, -.164, .080, .004, .003),
        ])
        paddle(creature, FLUKE, side, suffix, "Fluke", "Tail", [
            (0, -.413, .206, .033, .012),
            (.065, -.412, .207, .078, .018),
            (span*.45, -.415, .216, .091, .018),
            (span*.71, -.456, .223, .069, .014),
            (span*.91, -.489, .236, .035, .009),
            (span, -.525, .253, .005, .003),
        ])

    # Grip is the fixed origin. Side grips are compatibility landmarks for the asset conventions.
    for side, suffix in ((-1, "L"), (1, "R")):
        creature.socket(f"Grip_{suffix}", (side*width*.69, .025, .141), TAIL_CHAIN[0])
    creature.socket("MouthTip", (0, .504, .188), "Head")
    if level == 5:
        first_pad_vertex = len(creature.vertices)
        creature.rider_seat(SADDLE, (0, .138, .451), (.122, .109), TAIL_CHAIN[0])
        for index in range(first_pad_vertex, len(creature.vertices)):
            x, y, z = creature.vertices[index]
            offset = (y-.138)/.109
            creature.vertices[index] = (x, y, z - .025*(x/.122)**2 - .019*offset**2 - .016*offset)

    length = max(v[1] for v in creature.vertices) - min(v[1] for v in creature.vertices)
    size = LENGTHS[level - 1] / length
    # The rest-pose ventral skin sets the floating reference plane.
    belly_bottom = min(v[2] for v in creature.vertices[:belly_end])
    creature.rescale(size, -belly_bottom*size)
    return belly_end, cheek_end, size, belly_bottom


def add_capacity_shape(mesh, belly_end, cheek_end, size, belly_bottom):
    mesh.shape_key_add(name="Basis")
    full = mesh.shape_key_add(name="BellyFull")
    for index in range(cheek_end):
        x, y, z = mesh.data.vertices[index].co / size
        z += belly_bottom
        flank = exp(-((y - .094) / .225)**4) * float(1 - smooth(.20, .30, z))
        cheek = exp(-((y - .323) / .103)**4) * float(smooth(.10, .17, abs(x)))
        if index < belly_end:
            cheek *= float(smooth(.15, .20, z) * (1 - smooth(.223, .257, z)))
            dx, dz = x*(.19*flank + .13*cheek), -.057*flank - .006*cheek
        else:
            dx, dz = x*(.13*flank + .13*cheek), -.024*flank - .006*cheek
        full.data[index].co += Vector((dx*size, 0, dz*size))


def make_clips(rig, length):
    def motion(phase, amplitude, bank=0, yaw=0, hover=0, blink=0, jaw=0, breath=0):
        # The spine points aft, so its local pitch produces the opposite world rotation to the head.
        poses = {
            "Spine.01": ((-1.7*amplitude*sin(phase), -bank, -yaw),
                         (0, 0, length*hover), (1+breath*.025, 1, 1+breath*.049)),
            "Head": ((-1.1*amplitude*sin(phase) + .11*jaw, 0, -yaw*.19), (0, 0, 0), (1, 1, 1)),
            "Jaw": ((-jaw, 0, 0), (0, 0, 0), (1, 1, 1)),
            "Tail": ((9*amplitude*sin(phase - 1.94), 0, -yaw*.09), (0, 0, 0), (1, 1, 1)),
        }
        for index, bone in enumerate(TAIL_CHAIN[1:], 1):
            poses[bone] = ((amplitude*(2.0 + index)*sin(phase - .44*index), 0, -yaw*.17),
                           (0, 0, 0), (1, 1, 1))
        for sign, side in ((1, "R"), (-1, "L")):
            stroke = sin(phase + .72)
            for bone, rotation in (
                ("Blink", (-blink, 0, 0)),
                ("Pectoral", (15*amplitude*stroke + .20*bank*sign, -7*amplitude*stroke*sign,
                              9*amplitude*stroke*sign)),
                ("Pectoral.Tip", (8*amplitude*sin(phase + .21), 5*amplitude*stroke*sign, 0)),
                ("Fluke", (0, 10*amplitude*sin(phase-2.2)*sign, 3*amplitude*cos(phase)*sign)),
                ("Fluke.Tip", (0, 7*amplitude*sin(phase-2.6)*sign, 0)),
            ):
                poses[f"{bone}.{side}"] = (rotation, (0, 0, 0), (1, 1, 1))
        return poses

    def phase(frame, name):
        end = CLIP_ENDS[name]
        return 0 if frame == end else TAU*(frame-1)/(end-1)

    def idle(frame):
        t = phase(frame, "Idle")
        blink = curve(frame, ((1, 0), (55, 0), (BLINK_FRAME, 108), (66, 0), (121, 0)))
        return motion(t, .18, bank=1.9*sin(t), hover=.017*sin(t), blink=blink,
                      breath=.16*sin(2*t))

    def swim(frame):
        t = phase(frame, "Swim")
        return motion(t, 1, bank=3.3*sin(t+.3), hover=.022*sin(t-.51), jaw=1.1)

    def turn(frame):
        t = phase(frame, "Turn")
        lean = (1-cos(t))*.5
        return motion(t, .62, bank=24*lean, yaw=20*lean, hover=.017*sin(t))

    def collect(frame):
        jaw = curve(frame, ((1, 0), (7, 2), (OPEN_FRAME, 30), (24, 22), (31, 4), (37, 0)))
        inhale = curve(frame, ((1, 0), (12, 0), (22, .95), (33, .72), (37, 0)))
        return motion(.14*frame, .15, hover=-.018*inhale, blink=22*inhale, jaw=jaw, breath=inhale)

    def deliver(frame):
        jaw = curve(frame, ((1, 0), (15, 6), (RELEASE_FRAME, 35), (31, 19), (41, 0), (46, 0)))
        release = curve(frame, ((1, 0), (17, -.28), (RELEASE_FRAME, .6), (35, -.29), (46, 0)))
        return motion(.12*frame, .22, hover=.025*release, jaw=jaw, breath=-release)

    samples = (idle, swim, turn, collect, deliver)
    markers = {"Idle": (("Blink", BLINK_FRAME),), "Collect": (("Mouth open", OPEN_FRAME),),
               "Deliver": (("Sand release", RELEASE_FRAME),)}
    return {name: make_action(rig, name, end, sample, markers.get(name, ()))
            for (name, end), sample in zip(CLIP_ENDS.items(), samples)}


def review_studio(length):
    target = Vector((0, 0, length*.16))
    camera, floor = studio(target, -length*.12)
    scale_studio(camera, floor, target, length*2.7)
    return camera


def frame_camera(camera, label, length):
    target = Vector((0, -.035*length, .151*length))
    position = target + length*Vector((1.22, .95, .58))
    aim_camera(camera, label, position, target, 1.40*length)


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
    low, high = (8000, 15000) if level <= 2 else (15000, 40000)
    assert low <= triangles <= high, triangles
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
        distance = (.021 + .246*t) * length
        spread = (.014 + .075*t)*scatter*length
        drop = length*(.15*t*t if release else .11*t)
        center = tip + Vector((cos(angle)*spread, distance, sin(angle)*spread - drop))
        radius = float((.0015 + .0052*size)*length)
        points.extend(center + radius*Vector(point) for point in template)
        faces.extend(tuple(6*index + corner for corner in face) for face in triangles)
    data = bpy.data.meshes.new("Sand cue")
    data.from_pydata(points, [], faces)
    obj = bpy.data.objects.new(data.name, data)
    bpy.context.scene.collection.objects.link(obj)
    material = bpy.data.materials.new("Warm sediment")
    material.diffuse_color = (.66, .40, .16, 1)
    material.use_nodes = True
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
    scene.render.resolution_x = scene.render.resolution_y = 1280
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
        frame_camera(camera, label, length)
        if clip in ("Collect", "Deliver"):
            target = Vector((0, .118*length, .122*length))
            aim_camera(camera, label, target + length*Vector((1.25, 1, .28)), target, 1.50*length)
        if label == "Seat":
            target = Vector((0, -.034*length, .16*length))
            aim_camera(camera, label, target + length*Vector((.81, .91, 1.16)), target, 1.40*length)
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


def render_lineups(last_level, preview):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    camera = review_studio(LENGTHS[last_level - 1])
    scene.render.resolution_x, scene.render.resolution_y = 2400, 1000
    render_settings(scene, preview)
    models = [load_level(level) for level in range(1, last_level + 1)]
    ink = review_ink("Growth labels", (.76, .88, .84))
    labels = [review_label(camera, ink, f"L{level}    /    {LENGTHS[level-1]:g} m", .27)
              for level in range(1, last_level + 1)]
    for rig, _, actions in models:
        set_pose(rig, actions["Idle"], 1)
    target = Vector((0, 0, 1.32))
    framing = 28 if last_level == 5 else 4.2 + sum(LENGTHS[:last_level])*1.26
    for label, offset in (("Front", (0, 24, 1.6)), ("Side", (24, 0, 1.6)),
                          ("ThreeQuarter", (20, 19, 8.2))):
        aim_camera(camera, label, target + Vector(offset), target, framing)
        camera.location += camera.rotation_euler.to_matrix().col[2] * (2.1*framing)
        right = camera.rotation_euler.to_matrix().col[0]
        bounds = []
        for rig, _, _ in models:
            rig.location = (0, 0, 0)
        bpy.context.view_layer.update()
        for _, mesh, _ in models:
            evaluated = mesh.evaluated_get(bpy.context.evaluated_depsgraph_get())
            projection = [right.dot(evaluated.matrix_world @ vertex.co) for vertex in evaluated.data.vertices]
            bounds.append((min(projection), max(projection)))
        gap = .76
        occupied = sum(high-low for low, high in bounds) + gap*(len(bounds)-1)
        assert occupied < .95*framing, (label, occupied, framing)
        edge = -.5*occupied
        for (rig, _, _), caption, (low, high) in zip(models, labels, bounds):
            rig.location = right*(edge-low)
            caption.location = (edge + .5*(high-low), -framing*.125, -.36)
            edge += high-low+gap
        render_still(scene, RENDERS / f"Whale_Growth_Lineup_L1-L{last_level}_{label}.png")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--level", type=int, choices=range(1, 6))
    parser.add_argument("--preview", action="store_true", help="Render review images at 40 percent.")
    output = parser.add_mutually_exclusive_group()
    output.add_argument("--no-render", action="store_true", help="Export the source and Unity assets only.")
    output.add_argument("--growth-renders", action="store_true", help="Review saved sources through the given level (default 5).")
    args = parser.parse_args(sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else [])
    bpy.ops.wm.read_factory_settings(use_empty=True)
    if args.growth_renders:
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
