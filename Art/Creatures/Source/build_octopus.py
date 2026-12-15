"""ATL-C05-A octopus and shared digger export/review tools.

Run with Blender --background --factory-startup --python-exit-code 1 --python
Art/Creatures/Source/build_octopus.py -- --level 5
"""

import argparse
from hashlib import sha256
from math import cos, pi, sin
from pathlib import Path
from random import Random
import sys

# Running under Blender must not generate bytecode beside the existing sources.
sys.dont_write_bytecode = True
sys.path.insert(0, str(Path(__file__).resolve().parent))

import bpy
from mathutils import Euler, Matrix, Quaternion, Vector
from mathutils.bvhtree import BVHTree
import numpy as np

from creature_pipeline import (
    ART, PROJECT, SOURCE, TAU, Creature, aim_camera, band, chain_weights,
    color, curve, eye_paint, flecks, make_action, make_atlas,
    render_still, review_ink, review_label, set_pose, smooth, spline, studio, point_at,
)

UP = Vector((0, 0, 1))
BUDGET = (18000, 18000, 18000, 26000, 36000)
CONTENT = PROJECT / "Assets/Atlantis/Content"

SPECIES = "Octopus"
SIZES = (.50, .60, .75, 1.80, 7.60)
MANTLES = (.204, .228, .270, .635, 2.20)
COLORS = (
    ((.52, .32, .65), (.83, .57, .79), (.39, .77, .74)),
    ((.48, .27, .65), (.86, .56, .77), (.32, .78, .74)),
    ((.44, .25, .63), (.88, .53, .74), (.27, .78, .73)),
    ((.38, .22, .57), (.89, .50, .71), (.24, .76, .71)),
    ((.32, .18, .51), (.88, .45, .71), (.23, .80, .74)),
)
ARM_ANGLES = tuple((-22.5 + 45 * i) * pi / 180 for i in range(8))

# Cycle intervals at 30 fps, metres per cycle and degrees per cycle.
# The pose at frame 1 is repeated at frame intervals + 1.
LOCOMOTION = {
    "Octopus": {
        4: {"Walk": (32, 1.536, 0), "Run": (16, 3.2*16/30, 0), "Turn": (32, 0, 45)},
        5: {"Walk": (40, 2.400, 0), "Run": (24, 3.040, 0), "Turn": (40, 0, 45)},
    },
    "Lobster": {
        4: {"Walk": (32, 1.248, 0), "Run": (16, 2.6*16/30, 0), "Turn": (32, 0, 42)},
        5: {"Walk": (44, 2.200, 0), "Run": (24, 2.560, 0), "Turn": (36, 0, 42)},
    },
}
GAITS = ("Walk", "Run", "Carry", "Turn", "TurnRight")


def gait_timing(species, level, clip):
    base = {"Carry": "Walk", "TurnRight": "Turn"}.get(clip, clip)
    frames, stride, yaw = LOCOMOTION[species][level][base]
    return frames, stride, -yaw if clip == "TurnRight" else yaw


def gait_specs(species, level):
    return {clip: (gait_timing(species, level, clip)[0]+1, True, {}, ()) for clip in GAITS} if level >= 4 else {}


def step_target(anchor, phase, stance, stride, yaw, height, outward):
    """A fixed ground anchor viewed from the translating or rotating creature."""
    def ground_point(time):
        offset = time-stance/2
        return Quaternion(UP, -yaw*offset*pi/180) @ anchor - Vector((0, stride*offset, 0))

    if phase <= stance:
        return ground_point(phase), 0
    recovery = (phase-stance)/(1-stance)
    # Blend the two anchors in the ground frame. Both endpoint velocities
    # still match the ground during touchdown and lift-off.
    lift = sin(pi*recovery)**2
    return (ground_point(phase).lerp(ground_point(phase-1), smooth(0, 1, recovery))
            + lift*(height*UP+outward)), lift


def octopus_foot_phase(cycle, index, yaw):
    arm = (1-index)%8 if yaw < 0 else index
    # Keep the adjacent lateral arms on each side together so their paths
    # cannot cross when one reaches and the other would be trailing.
    return (cycle-(0, 2, 1, 1, 0, 2, 3, 3)[arm]/4)%1


# frame end, loops, dig contacts, transfer window (start/peak/end)
CLIPS = {
    "Idle": (121, True, {}, ()),
    "Wait": (109, True, {}, ()),
    "Equip": (22, False, {}, ()),
    "DigStrike": (36, False, {16: (1,)}, ()),
    "DigHold": (31, True, {13: (1,)}, ()),
    "MultiDig2": (37, True, {16: (1, 2)}, ()),
    "MultiDig4": (43, True, {19: (1, 2, 3, 4)}, ()),
    "MultiDig8": (49, True, {22: tuple(range(1, 9))}, ()),
    "Transfer": (49, False, {}, (22, 29, 38)),
    "Swim": (55, True, {}, ()),
}


def clip_spec(level):
    return {k: v for k, v in CLIPS.items() if level >= 4 or k not in ("MultiDig8", "Swim")} | gait_specs(SPECIES, level)


def palette(level):
    purple, pink, mint = COLORS[level-1]
    strength = .40 + .13 * (level-1)

    def mantle(u, v):
        phase = TAU * u
        cells = flecks(u, v, 13, 10, .83)
        marbling = .5 + .5 * np.cos(7*phase + 9*v + 2.2*np.sin(3*phase - 8*v))
        blush = .25*band(.29, .16, v) + .34*band(.05, .23, v)
        skin = color(purple, pink, blush + .12*marbling)
        skin = color(skin, (.72, .41, .77), (.18 + .36*strength)*cells)
        stripe = band(.54+.10*np.sin(4*phase+.8), .024+level*.005, v)
        skin = color(skin, mint, stripe*(.15+.52*strength))
        grain = flecks(u, v, 38, 38, .60)
        return skin, .13*cells + .03*grain + .013*marbling, .57-.12*blush-.065*cells

    def arm(u, v):
        underside = band(.75, .23, u) ** .85
        chevrons = band(0, .28, np.sin(pi*((5+level*.45)*v+.44*np.cos(TAU*u))))
        dots = flecks(u, v, 12, 20, .62)
        base = color(purple, pink, .10+.23*v+.62*underside)
        base = color(base, mint, strength*(.46*chevrons+.48*dots)*(1-underside))
        return base, .038*chevrons + .065*dots, .55-.16*underside

    def sucker(u, v):
        flare = band(.52, .21, v)
        center = smooth(.61, .96, v)
        base = color(pink, (.98, .75, .78), flare*.88)
        base = color(base, (.39, .17, .40), center*.95)
        return base, flare*.11, .49-.10*flare

    def tissue(u, v):
        growth = .5+.5*np.sin(TAU*u*10+v*8)
        pale = color(pink, mint, .18+.49*band(.64, .22, v))
        base = color(pale, purple, .35*growth+.47*band(.0, .24, v))
        return base, .09*growth, .55+.1*growth

    def lip(u, v):
        rim = band(.69, .12, v)
        base = color(pink, (.27, .09, .29), smooth(.77, .99, v))
        return color(base, (.96, .65, .80), rim*.65), rim*.19, .47

    return {0: mantle, 1: arm, 2: eye_paint, 3: sucker, 4: tissue, 5: lip, 6: mantle}


def ellipsoid(creature, chart, center, radii, weight, sides=24, rows=14, front=False):
    """Use the same spherical chart convention as the existing painted eyes."""
    x, y, z = center
    rx, ry, rz = radii

    def shape(_row, angle, v):
        latitude = pi*(.998*v+.001)
        a, b = sin(latitude)*cos(angle), sin(latitude)*sin(angle)
        axis = -cos(latitude)
        if front:
            return x + rx*a, y + ry*axis, z + rz*b
        return x + rx*a, y + ry*b, z + rz*axis

    creature.surface(chart, sides, rows, shape, weight)


def eye(creature, center, radius, parent, side, width=1, gaze=False):
    x, y, z = center
    lid = "Blink." + side
    creature.bone(lid, center, (x, y+radius, z), parent, UP)
    globe = parent
    if gaze:
        globe = "Eye." + side
        creature.bone(globe, center, (x, y+radius, z), parent, UP)
    ellipsoid(creature, 2, center, (radius*width, radius, radius), globe, front=True)
    ellipsoid(creature, 6, (x, y-.27*radius, z-.05*radius),
              (radius*width*1.12, radius*.79, radius*1.10), parent, 20, 12, front=True)

    def lid_shape(_row, angle, v):
        across = 2*v-1
        span = max(.006, 1-across*across)**.5
        radius_here = radius*(1.055+.033*sin(angle))*span
        theta = -.70+1.39*cos(angle)
        return (x + radius*width*1.035*across,
                y + radius_here*sin(theta), z + radius_here*cos(theta))

    creature.surface(6, 18, 13, lid_shape, lid)


def dish(creature, center, radii, parent):
    """A low, fluted fold of living tissue with a scooped centre."""
    x, y, z = center
    width, length, height = radii
    profile = list(spline([(.015, -.70), (.51, -.62), (.87, -.46), (1, .02),
                           (.93, .62), (.76, .45), (.51, .12), (.015, 0)], 2))

    def shape(row, angle, _v):
        r, h = profile[row]
        r *= 1+.037*cos(9*angle)
        rim = (.6*max(0, -sin(angle))+.16*cos(9*angle))*max(0, h)
        return x+r*width*cos(angle), y+r*length*sin(angle), z+height*(h+rim)

    creature.surface(4, 32, len(profile), shape, parent)
    creature.socket("Seat", center, parent)


def add_chain(creature, names, path, parent, up=UP, translating=False):
    for name, a, b in zip(names, path, path[1:]):
        # FBX import connects collinear joints and a connected bone discards translation.
        tail = a + Quaternion(UP, .21) @ (b-a) if translating else b
        creature.bone(name, a, tail, parent, up)
        parent = name


ARM_BONES = 10
ARM_RINGS = (41, 41, 41, 51, 61)
ARM_SIDES = (10, 10, 10, 11, 12)


def arm_names(index):
    return tuple(f"Arm.{index}.{part:02d}" for part in range(1, ARM_BONES+1))


def arm_path(level, index, radius):
    i = index-1
    growth = level-1
    a = ARM_ANGLES[i]
    length = radius*(1-.048*(i in (2, 5))-.032*(i in (3, 4)))
    curl = .34+.027*growth
    bias = (.09, -.09, .13, -.07, .08, -.13, .065, -.06)[i]
    z_tip = .116*(1+(i%3-1)*.075)
    cage = tuple((sin(a+offset)*r*length, cos(a+offset)*r*length, radius*z)
                 for r, z, offset in (
                     (.052, .302, 0),
                     (.255-.022*growth, .266, 0),
                     (.35, .221, -.04+bias*.25),
                     (.49, .155, -.069+bias*.55),
                     (.63, .109, -.080+bias),
                     (.76, .099, -.016+bias),
                     (.87, .112, .103+bias*.60),
                     (.97, .133, .235+bias*.30),
                     (1, z_tip, curl),
                 ))
    dense = list(spline(cage, 20))
    arc = np.cumsum([0]+[(b-a).length for a, b in zip(dense, dense[1:])])
    samples = np.column_stack([np.interp(np.linspace(0, arc[-1], ARM_RINGS[growth]), arc, row)
                               for row in np.array(dense).T])
    return [Vector(p) for p in samples]


def arm_weights(names, t):
    """Quadratic B-spline weights over two or three adjacent bone centres."""
    position = .04+t*(ARM_BONES-.08)-.5
    nearest = round(position)
    offset = position-nearest
    weights = {}
    for index, weight in ((nearest-1, .5*(.5-offset)**2), (nearest, .75-offset**2),
                          (nearest+1, .5*(.5+offset)**2)):
        bone = names[min(max(index, 0), ARM_BONES-1)]
        weights[bone] = weights.get(bone, 0)+weight
    return weights


def tube_with_suckers(creature, level, index, path, base_radius):
    names = arm_names(index)
    rings = []
    for j, center in enumerate(path):
        t = j/(len(path)-1)
        tangent = (path[min(j+1, len(path)-1)]-path[max(j-1, 0)]).normalized()
        lateral = tangent.cross(UP).normalized()
        top = lateral.cross(tangent)
        body = .72+.28*float(smooth(0, .19, t))
        taper = (1-max(0, (t-.16)/.84))**.89
        width = base_radius*(.023+.977*taper)*body
        thickness = width*(.84-.19*t)
        rings.append((center, lateral, top, tangent, width, thickness))

    def skin(row, angle, _v):
        center, lateral, top, _, width, thickness = rings[row]
        return center+lateral*(width*cos(angle))+top*(thickness*sin(angle))

    creature.surface(1, ARM_SIDES[level-1], len(rings), skin, lambda t, _u: arm_weights(names, t))
    cups = 5+level
    profile = ((.50, -.18), (1.0, .38), (.71, .61), (.24, -.02))
    for i in range(cups):
        for side in (-1, 1):
            j = round((.107+i*.79/(cups-1)+side*.012)*(len(rings)-1))
            center, lateral, top, tangent, width, thickness = rings[j]
            normal = (.39*side*lateral-.92*top).normalized()
            center = center+side*.43*width*lateral-.85*thickness*top
            cup = .43*width
            rim = normal.cross(tangent)

            def cup_shape(row, radians, _v):
                r, h = profile[row]
                return center+cup*(normal*h+r*(cos(radians)*tangent+sin(radians)*rim))

            weights = arm_weights(names, j/(len(rings)-1))
            creature.surface(3, 5, len(profile), cup_shape, lambda _v, _u: weights)


def webbing(creature, paths, radius):
    for i, left_path in enumerate(paths):
        left, right = arm_names(i+1), arm_names((i+1)%8+1)
        right_path = paths[(i+1)%8]
        rows = 13

        def shape(row, theta, v):
            across = .5+.5*cos(theta)
            distal = v*(.38-.105*sin(pi*across))
            row_at = distal*(len(left_path)-1)
            index = int(row_at)
            a = left_path[index].lerp(left_path[index+1], row_at-index)
            b = right_path[index].lerp(right_path[index+1], row_at-index)
            point = a.lerp(b, across)
            point.z += radius*(.019+.025*sin(pi*across)*sin(pi*v)+.009*sin(theta))
            return point

        def weights(v, u):
            across = .5+.5*cos(TAU*u)
            position = max(.025, v*(.38-.105*sin(pi*across))*ARM_BONES-.5)
            joint = int(position)
            distal = position-joint
            return {left[joint]: (1-across)*(1-distal), right[joint]: across*(1-distal),
                    left[joint+1]: (1-across)*distal, right[joint+1]: across*distal}

        creature.surface(4, 16, rows, shape, weights)


def build(creature, level):
    height = MANTLES[level-1]
    span = SIZES[level-1]
    paths = [arm_path(level, i, 1) for i in range(1, 9)]
    unit_span = max((a[-1].xy-b[-1].xy).length for a in paths for b in paths)
    radius = span/unit_span
    paths = [[p*radius for p in path] for path in paths]
    creature.socket("Grip", (0, 0, 0), None)
    creature.bone("Head", (0, 0, .19*height), (0, .18*height, .19*height), "Grip", UP)
    creature.bone("Mantle", (0, -.12*height, .39*height),
                  (0, .04*height, .70*height), "Head", UP)
    shell_width = height*(.481+.012*level)
    head = (0, -.011*height, .39*height)
    ellipsoid(creature, 0, head, (shell_width*.80, .361*height, .245*height), "Head", 24, 14)

    # The mantle flares above the neck, has a soft rearward lean, and narrows over the crown.
    profile = list(spline([(.02, -.02, .14), (.58, -.10, .23), (.90, -.14, .40),
                           (1, -.19, .58), (.93, -.24, .78), (.63, -.27, .93),
                           (.025, -.25, 1.0)], 3))

    mantle_span = (.70, .76, .81, .86, 1.0)[level-1]

    def mantle_shape(row, angle, _v):
        r, y, z = profile[row]
        crown = 1.14 if level == 5 else 1.0
        z = crown-(1-z)*mantle_span/.86
        return (shell_width*r*cos(angle), height*y+shell_width*.85*r*sin(angle),
                height*(z+.092))

    creature.surface(0, 36+2*(level-1), len(profile), mantle_shape,
                     chain_weights(("Head", "Mantle"), (.34,), .24))
    for sign, side in ((-1, "L"), (1, "R")):
        eye_height = (.508, .512, .520, .605, .735)[level-1]
        center = (sign*shell_width*.58, (.270 if level <= 3 else .300)*height, eye_height*height)
        eye(creature, center, height*(.160-.004*(level-1)), "Head", side, 1.10, gaze=True)
        creature.socket(f"Grip_{side}", (sign*shell_width*.74, -.02*height, .18*height), "Head")

    siphon_start = (.24*height, .10*height, .29*height)
    siphon_end = (.27*height, .385*height, .24*height)
    creature.bone("Siphon", siphon_start, siphon_end, "Head", UP)
    scale = height
    siphon = [(*siphon_start, .10*scale, .083*scale),
              (.30*scale, .225*scale, .253*scale, .11*scale, .081*scale),
              (*siphon_end, .077*scale, .057*scale),
              (.269*scale, .407*scale, .235*scale, .062*scale, .049*scale),
              (.26*scale, .357*scale, .24*scale, .034*scale, .026*scale)]
    creature.tube(5, 18, siphon, "Siphon", steps=3)
    mouth = (0, .025*height, .145*height)
    ellipsoid(creature, 5, mouth, (.116*height, .100*height, .060*height), "Head", 18, 9)
    creature.socket("MouthTip", (0, .025*height, .083*height), "Head")

    bone_paths = []
    for index, rings in enumerate(paths, 1):
        path = rings[::(len(rings)-1)//ARM_BONES]
        bone_paths.append(path)
        names = arm_names(index)
        add_chain(creature, names, path, "Head", translating=True)
        creature.socket(f"ArmTip.{index}", path[-1], names[-1], (path[-1]-path[-2]).normalized())
        tube_with_suckers(creature, level, index, rings, shell_width*(.28+.008*level))
    if level >= 4:
        webbing(creature, paths, radius)
    if level == 5:
        dish(creature, (0, -.25*height, height*1.244), (.39, .54, .145), "Mantle")
    return {"paths": bone_paths, "radius": radius, "height": height}


def pose(rotation=(0, 0, 0), translation=(0, 0, 0), scale=(1, 1, 1)):
   

    return rotation, translation, scale


def chain_solver(rig, names, guide=None):
    """Convert a sampled centreline into FK keys in the armature's rest bases."""
    bones = [rig.data.bones[name] for name in names]
    rest = [bone.matrix_local.copy() for bone in bones]
    parent_rest = bones[0].parent.matrix_local
    local_rest = [a.inverted() @ b for a, b in zip((parent_rest, *rest), rest)]
    rest_axes = ([b-a for a, b in zip(guide, guide[1:])] if guide is not None
                 else [matrix.to_3x3().col[1] for matrix in rest])
    rest_q = [matrix.to_quaternion() for matrix in rest]

    rest_frames = [axis.to_track_quat("Y", "Z").inverted() for axis in rest_axes]

    def solve(poses, targets, parent=parent_rest, keep_up=False):
        for i, name in enumerate(names):
            axis = targets[i+1]-targets[i]
            transport = (axis.to_track_quat("Y", "Z") @ rest_frames[i] if keep_up
                         else rest_axes[i].rotation_difference(axis))
            rotation = transport @ rest_q[i]
            desired = Matrix.LocRotScale(targets[i], rotation, None)
            local = (parent @ local_rest[i]).inverted() @ desired
            angles = tuple(v*180/pi for v in local.to_euler())
            poses[name] = pose(angles, local.translation)
            parent = desired

    return solve


def locked_tip(rig, name, previous, target):
    """Reconstruct the last head so the tip sits at the target without bone scaling."""
    length = rig.data.bones[name].length
    return target - length*(target-previous).normalized()


def with_tip(rig, names, points, tip):
    """Match bone length at the scoop so its child socket hits exactly."""
    result = points[:-1]+[tip]
    result[-2] = locked_tip(rig, names[-1], points[-2], tip)
    return result


def blink_pose(frame, closed, width=5):
    return (curve(frame, [(1, 0), (closed-width, 0), (closed, -111), (closed+width, 0)]), 0, 0)


def local_transform(rest, values):
    rotation, translation, scale = values
    angles = Vector(rotation)*(pi/180)
    return rest @ Matrix.LocRotScale(translation, Euler(angles).to_quaternion(), scale)


def octopus_animation(rig, level, data):
    radius = data["radius"]
    paths = data["paths"]
    names = [arm_names(i) for i in range(1, 9)]
    solves = [chain_solver(rig, chain, path) for chain, path in zip(names, paths)]
    head_rest = rig.data.bones["Head"].matrix_local.copy()
    head_inverse = head_rest.inverted()
    specs = clip_spec(level)

    def sample(clip, frame):
        end, loop, contacts, transfer = specs[clip]
        cycle = 0 if loop and frame == end else (frame-1)/(end-1)
        phase = TAU*cycle
        breath = sin(phase)
        swim, carry, wait = (clip == name for name in ("Swim", "Carry", "Wait"))
        crawl, fast = clip in GAITS, clip == "Run"
        mirror = -1 if clip == "TurnRight" else 1
        pulse = (.5+.5*sin(phase))**4 if swim else 0
        settled = curve(frame, [(1, 1), (12, -.17), (22, 0)]) if clip == "Equip" else 0
        gather = gush = 0
        if transfer:
            start, peak, finish = transfer
            gather = curve(frame, [(1, 0), (start, 1), (peak, .53), (finish, 0)])
            gush = curve(frame, [(1, 0), (start, 0), (peak, 1), (finish, 0)])
        effort = max((curve(frame, [(1, 0), (hit-5, .48), (hit, 1), (hit+5, .32), (end, 0)])
                      for hit in contacts), default=0)
        head = pose((2.8*breath+6*effort+9*pulse+3*gush, 0, 0),
                    radius*Vector((.012*sin(phase), .045*pulse+.023*effort,
                                   .048*wait+.105*swim+.013*breath+.025*crawl-.014*effort)))
        if crawl:
            _, stride, yaw = gait_timing(SPECIES, level, clip)
            roll = mirror*sin(2*phase)
            pull = cos(2*phase-.5)
            head = pose((-(7 if fast else 3)-3*pull, (1.8 if fast else 1.1)*roll, yaw*.09*pull),
                        radius*Vector((.024*roll, (.047 if fast else .030)*sin(2*phase-.5),
                                       .070+.023*pull)))
        parent = local_transform(head_rest, head)
        movement = parent @ head_inverse
        blink = (blink_pose(frame, 60 if clip == "Idle" else 74)
                 if clip in ("Idle", "Wait") else (0, 0, 0))
        poses = {"Head": head}
        for side in ("L", "R"):
            poses[f"Blink.{side}"] = pose(blink)
            poses[f"Eye.{side}"] = pose((4*sin(phase+.4), 0, 16*sin(phase-.6))) if wait else pose()
        mantle_pulse = .034*breath-.14*pulse-.10*settled+.095*gather-.16*gush
        poses["Mantle"] = pose((4*breath-6*pulse, 0, mirror*2.7*sin(phase-.8)),
                                scale=(1+mantle_pulse, 1+.7*mantle_pulse, 1-.41*mantle_pulse))
        poses["Siphon"] = pose((3.3*breath-19*pulse-23*gush, 0, 0))

        for i, (path, solve) in enumerate(zip(paths, solves)):
            angle = (ARM_ANGLES[i]+pi)%TAU-pi
            radial = Vector((sin(angle), cos(angle), 0))
            cross = Vector((cos(angle), -sin(angle), 0))
            sign = -1 if angle < 0 else 1
            rhythm = phase-i*TAU/8
            work = next((hit for hit, active in contacts.items() if i+1 in active), 0)
            reach = scoop = press = 0
            if work:
                reach = curve(frame, [(1, 0), (work-8, .18), (work-3, .88), (work, 1),
                                      (work+6, .60), (end, 0)])
                press = curve(frame, [(1, 0), (work-4, .22), (work, 1),
                                      (work+1, .55), (work+4, 0)])
                scoop = curve(frame, [(1, 0), (work, 0), (work+7, 1), (end, 0)])
            stepping = crawl and not (carry and i < 2)
            if stepping:
                bearing = angle+mirror*.10
                reach_radius = paths[(1-i)%8 if mirror < 0 else i][-1].xy.length
                anchor = reach_radius*Vector((sin(bearing), cos(bearing), 0))
                if abs(sin(angle)) < .8:
                    anchor.x = sign*max(abs(anchor.x), .38*radius)
                # Keep each arm in its own lane. Use a shorter radius on the
                # inside of a pivot so those arms can step under the mantle.
                if yaw:
                    anchor *= 1.04 if anchor.x*yaw > 0 else .75
                else:
                    if abs(sin(angle)) > .8:
                        anchor.x *= 1.18
                    anchor.y *= .96
                step_phase = octopus_foot_phase(cycle, i, yaw)
                recovery_space = .065*radial
                if level == 4 and fast and i < 2:
                    recovery_space.x -= sign*.14
                target, swing = step_target(anchor, step_phase, .75, stride, yaw,
                                            radius*(.22 if fast else .16), radius*recovery_space)
                shoulder = path[2].lerp(movement @ path[2], .64)
                span = target-shoulder
                approach = Vector((span.x, span.y, 0)).normalized()
                tangent = (radial.lerp(approach, .65)-UP*.55).normalized()
                reach_length = max(.18*radius, span.length)
                push_off = shoulder+.32*reach_length*radial.lerp(approach, .45)
                push_off += radius*(.028+.11*swing)*UP
                touchdown = target-.30*reach_length*tangent
            tips = []
            for j, rest in enumerate(path):
                u = j/ARM_BONES
                lag = rhythm-4.9*u
                z = (.017+.061*u)*u*sin(lag)
                out = .048*u*u*cos(lag+.4)
                across = .064*u*u*sin(lag+.6)
                front = 0
                if wait and i < 2:
                    tap = .5+.5*sin(phase*2-i*pi-4*u)
                    z += (.12+.25*tap)*u**2
                    out -= (.08+.115*tap)*u**2
                    across -= sign*.095*u**2
                if transfer and i in (0, 1):
                    z += u**3*(.22*gather+.39*gush)
                    out -= u**3*(.56*gather+.36*gush)
                    across -= sign*u**3*(.19*gather+.10*gush)
                    front += u*u*(.20*gush+.055*gather)
                if settled:
                    z += .30*u*u*settled+.052*u
                    out -= .24*u*u*settled
                point = rest+radius*(out*radial+across*cross+Vector((0, front, z)))
                if carry and i < 2:
                    cargo = radius*Vector((sign*(.08*u+.35*sin(pi*u*.91)), .06+.68*u,
                                           .26+(.26+.02*sin(phase-.4))*u+.06*sin(pi*u)))
                    point = point.lerp(cargo, smooth(.20, .64, u))
                if swim:
                    target = sign*(1.76+.46*abs(angle))
                    bank = .14*sin(pi*u)**2 if level == 4 and i == 2 else 0
                    if bank:
                        target -= .105
                    sweep = float(smooth(.02, .92, u))
                    a = angle+(target-angle)*sweep
                    a += u*u*.035*sin(lag)
                    radial_span = path[-1].xy.length-path[0].xy.length
                    length = (path[0].xy.length+u*radial_span)*(1-.10*u*(1-pulse))
                    point = Vector((sin(a)*length, cos(a)*length,
                                    rest.z+radius*(.10*u+.09*u*u*sin(lag)+.035*u*pulse+bank)))
                point += (movement @ rest-rest)*(1-u)**2
                if stepping and j >= 2:
                    # A smooth arch distributes the pull over the arm. The
                    # terminal tangent angles down into the planted pad.
                    t = (j-2)/(ARM_BONES-2)
                    s = 1-t
                    point = s**3*shoulder+3*s*s*t*push_off+3*s*t*t*touchdown+t**3*target
                floor = radius*(.022+.105*(1-u)**1.2)
                if stepping:
                    floor = radius*.16*(1-u)**.72
                point.z = max(floor, point.z)
                tips.append(point)
            if work:
                target_angle = angle + (.14 if i == 0 else -.14 if i == 1 else 0)
                target_range = 1.25 if clip == "MultiDig8" else 1.13
                forward = Vector((sin(target_angle), cos(target_angle), 0))
                hit = target_range*radius*forward
                hit.z = radius*(.00045+.108*(1-press)+.185*scoop)
                tip = tips[-1].lerp(hit, reach)
                shovel = (forward+UP*(.45*scoop-.78*press)).normalized()
                rest_span = rig.data.bones[names[i][-1]].length
                joint = hit-rest_span*shovel

                # Blend segment directions before reconstructing the chain.
                # Spread the placement correction upstream so the tip keeps its
                # length and tangent through the strike and recovery.
                neutral = with_tip(rig, names[i], tips, tips[-1])
                shoulder = neutral[2]
                length = (joint-shoulder).length
                out = shoulder+length*.34*forward+radius*.087*UP
                into = joint-length*.28*shovel
                into.z = max(radius*.061, into.z)
                guide = [*neutral[:3]]
                for j in range(3, ARM_BONES-1):
                    t = (j-2)/(ARM_BONES-3)
                    s = 1-t
                    guide.append(s**3*shoulder+3*s*s*t*out+3*s*t*t*into+t**3*joint)
                guide.extend((joint, hit))

                tips = [*neutral[:3]]
                for j in range(2, ARM_BONES):
                    a = neutral[j+1]-neutral[j]
                    b = guide[j+1]-guide[j]
                    axis = a.normalized().slerp(b.normalized(), reach)
                    length = a.length+(b.length-a.length)*reach
                    tips.append(tips[-1]+length*axis)
                correction = tip-tips[-1]
                for j in range(3, ARM_BONES+1):
                    tips[j] += correction*float(smooth(2, ARM_BONES-1, j))
            elif stepping:
                # Fit the last segment to its original length for exact pad
                # placement. Distribute the correction into the taper.
                correction = target-rig.data.bones[names[i][-1]].length*tangent-tips[-2]
                for j in range(6, ARM_BONES):
                    tips[j] += correction*smooth(5, ARM_BONES-1, j)
            elif not swim:
                tips = with_tip(rig, names[i], tips, tips[-1])
            solve(poses, tips, parent, keep_up=swim)
        return poses

    return sample


def tip_name(index):
    return f"ArmTip.{index}"


def metrics(rig, level):
    tips = [rig.matrix_world @ rig.pose.bones[tip_name(i)].head for i in range(1, 9)]
    span = max((a.xy-b.xy).length for a in tips for b in tips)
    assert abs(span-SIZES[level-1]) < .012*SIZES[level-1], (level, span)
    mantle = MANTLES[level-1]*(.70, .76, .81, .86, 1.0)[level-1]
    lengths = [sum(rig.data.bones[name].length for name in arm_names(i)) for i in range(1, 9)]
    return (f"idle_span={span:.6f} mantle={mantle:.6f} "
            f"arm_length={min(lengths):.6f}-{max(lengths):.6f} "
            f"arm_to_mantle={min(lengths)/mantle:.3f}-{max(lengths)/mantle:.3f}")


def asset_name(species, level):
    return f"Creature_{species}" + (f"_L{level}" if level != 1 else "")


def output_dir(species):
    return CONTENT / "Creatures" / species


def lod_mesh(mesh):
    proxy = mesh.copy()
    proxy.data = mesh.data.copy()
    proxy.name = mesh.name + "_LOD1"
    bpy.context.collection.objects.link(proxy)
    decimate = proxy.modifiers.new("Triangle reduction", "DECIMATE")
    decimate.ratio = .478
    decimate.use_collapse_triangulate = True
    proxy.modifiers.move(1, 0)
    bpy.context.view_layer.objects.active = proxy
    bpy.ops.object.modifier_apply(modifier=decimate.name)
    # Collapse can combine several skinned vertices. Retain their strongest four weights.
    for v in proxy.data.vertices:
        weights = sorted(((g.weight, g.group) for g in v.groups if g.weight > .000001), reverse=True)
        total = sum(w for w, _ in weights[:4])
        for _, group in weights[4:]:
            proxy.vertex_groups[group].remove([v.index])
        for weight, group in weights[:4]:
            proxy.vertex_groups[group].add([v.index], weight/total, "REPLACE")
    proxy.hide_render = True
    return proxy


def points_world(mesh, evaluated=False):
    if evaluated:
        mesh = mesh.evaluated_get(bpy.context.evaluated_depsgraph_get())
    v = np.empty(len(mesh.data.vertices)*3, dtype=np.float32)
    mesh.data.vertices.foreach_get("co", v)
    return v.reshape(-1, 3) @ np.array(mesh.matrix_world.to_3x3()).T + np.array(mesh.matrix_world.translation)


def studio_for(size, wide=False):
    target = Vector((0, 0, .22*size))
    camera, floor = studio(target, 0)
    for obj in bpy.context.scene.objects:
        if obj.type == "LIGHT":
            obj.location = Vector((0, 0, 0)) + obj.location*(2.75*size)
            obj.data.energy *= (2.75*size)**2
            obj.data.size *= 2.75*size
            point_at(obj, target)
    scene = bpy.context.scene
    scene.render.resolution_x = 2200 if wide else 1024
    scene.render.resolution_y = 850 if wide else 900
    scene.render.image_settings.color_depth = "8"
    scene.cycles.samples = 16
    return camera, floor


def frame_mesh(camera, mesh, direction=(.68, 1, .52), margin=1.16, aim=None, frame_size=None):
    points = points_world(mesh, evaluated=True)
    target = Vector(.5*(points.min(axis=0)+points.max(axis=0))) if aim is None else Vector(aim)
    size = max(np.ptp(points, axis=0))
    aim_camera(camera, "Review", target+Vector(direction)*2.8*size, target, size)
    basis = np.array(camera.rotation_euler.to_matrix())
    local = (points-np.array(target)) @ basis
    if aim is None:
        # The projected silhouette can sit off-centre even when the world bounds are centred.
        centre = .5*(local.max(axis=0)+local.min(axis=0))
        camera.location += Vector(basis @ np.array((centre[0], centre[1], 0)))
    scene = bpy.context.scene
    ratio = scene.render.resolution_x/scene.render.resolution_y
    camera.data.ortho_scale = frame_size or margin*max(np.ptp(local[:, 0]), ratio*np.ptp(local[:, 1]))


def export_fbx(path, rig, mesh, lod):
    bpy.ops.object.select_all(action="DESELECT")
    if lod:
        lod.hide_set(False)
    for obj in (rig, mesh, lod):
        if obj:
            obj.select_set(True)
    bpy.context.view_layer.objects.active = rig
    bpy.ops.export_scene.fbx(
        filepath=str(path), use_selection=True,
        object_types={"ARMATURE", "MESH"}, global_scale=1, apply_unit_scale=True,
        apply_scale_options="FBX_SCALE_UNITS", use_space_transform=True,
        axis_forward="-Z", axis_up="Y", bake_space_transform=False,
        use_mesh_modifiers=True, mesh_smooth_type="FACE", use_tspace=True,
        add_leaf_bones=False, use_armature_deform_only=False, armature_nodetype="NULL",
        bake_anim=True, bake_anim_use_all_bones=True, bake_anim_use_nla_strips=False,
        bake_anim_use_all_actions=True, bake_anim_force_startend_keying=True,
        bake_anim_step=1, bake_anim_simplify_factor=0, path_mode="STRIP")
    if lod:
        lod.hide_set(True)


def fbx_tangent_basis(root):
    objects = next(node for node in root.elems if node.id == b"Objects")
    return {
        node.props[1]: {
            layer.id: next(item.props[0] for item in layer.elems if item.id == field)
            for layer in node.elems if (field := {
                b"LayerElementTangent": b"Tangents", b"LayerElementBinormal": b"Binormals",
            }.get(layer.id))
        }
        for node in objects.elems if node.id == b"Geometry"
    }


def export_locomotion_fbx(path, rig, mesh, lod, basis):
    from io_scene_fbx import encode_bin

    # MikkTSpace may round a few values differently after a .blend reload.
    # Keep the shipped tangent space exactly when only animation was edited.
    write = encode_bin.write

    def write_with_basis(filename, root, version):
        objects = next(node for node in root.elems if node.id == b"Objects")
        for geometry in (node for node in objects.elems if node.id == b"Geometry"):
            for layer in geometry.elems:
                values = basis[geometry.props[1][4:]].get(layer.id)
                if values is None:
                    continue
                field = b"Tangents" if layer.id == b"LayerElementTangent" else b"Binormals"
                data = next(node for node in layer.elems if node.id == field)
                data.props.clear()
                data.props_type.clear()
                data.add_float64_array(values)
        write(filename, root, version)

    encode_bin.write = write_with_basis
    try:
        export_fbx(path, rig, mesh, lod)
    finally:
        encode_bin.write = write


def bake_action(rig, clip, spec, sample):
    end, loop, contacts, transfer = spec
    markers = [(f"Sand contact {','.join(map(str, active))}", frame)
               for frame, active in contacts.items()]
    markers.extend(zip(("Transfer start", "Transfer peak", "Transfer end"), transfer))
    previous = {}

    def sample_frame(frame):
        poses = sample(clip, frame)
        if clip in GAITS:
            # Equivalent Euler representations can be a full revolution
            # apart. Keep adjacent keys on the same rotation branch.
            for name, (rotation, translation, scale) in poses.items():
                euler = Euler(tuple(angle*pi/180 for angle in rotation))
                if name in previous:
                    euler = euler.to_quaternion().to_euler("XYZ", previous[name])
                previous[name] = euler
                poses[name] = pose(tuple(angle*180/pi for angle in euler), translation, scale)
        return poses

    action = make_action(rig, clip, end, sample_frame, markers)
    channelbag = action.layers[0].strips[0].channelbag(action.slots[0])
    for fc in channelbag.fcurves:
        for key in fc.keyframe_points:
            key.interpolation = "LINEAR"
    action.use_cyclic = loop
    return action


def bake_locomotion(species, level, build_model, sample_poses):
    # Read the same centreline recipe used by the rig builder without
    # assembling replacement meshes, bones or textures.
    creature = Creature(f"Creature_{species}", 4)
    data = build_model(creature, level)
    rig = bpy.data.objects[creature.name]
    sample = sample_poses(rig, level, data)
    actions = {}
    for clip, spec in gait_specs(species, level).items():
        if old := bpy.data.actions.get(clip):
            bpy.data.actions.remove(old)
        actions[clip] = bake_action(rig, clip, spec, sample)
    return rig, actions


def revise_locomotion(species, level, build_model, sample_poses):
    from io_scene_fbx.parse_fbx import parse

    name = asset_name(species, level)
    path = SOURCE/(name+".blend")
    bpy.ops.wm.open_mainfile(filepath=str(path))
    bpy.context.preferences.filepaths.save_version = 0
    active = bpy.data.objects[f"Creature_{species}"].animation_data.action.name
    frame = bpy.context.scene.frame_current
    rig, _ = bake_locomotion(species, level, build_model, sample_poses)
    mesh = bpy.data.objects[rig.name+"_Mesh"]
    pose_at(rig, bpy.data.actions[active], frame)
    fbx = output_dir(species)/(name+".fbx")
    basis = fbx_tangent_basis(parse(str(fbx))[0])
    export_locomotion_fbx(fbx, rig, mesh, bpy.data.objects[mesh.name+"_LOD1"], basis)
    bpy.ops.wm.save_as_mainfile(filepath=str(path), relative_remap=False, compress=True)


def export_level(species, level, build_model, charts, specs, sample_poses):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.context.preferences.filepaths.save_version = 0
    bpy.context.preferences.filepaths.file_preview_type = "NONE"
    name = asset_name(species, level)
    folder = output_dir(species)
    folder.mkdir(parents=True, exist_ok=True)
    (SOURCE/"textures").mkdir(exist_ok=True)
    # These rigs have their own budgets. The shared L5 assembly tier has
    # a legacy 60-bone cap for the crab and snail.
    creature = Creature(f"Creature_{species}", min(max(level, 2), 4))
    data = build_model(creature, level)
    rig, mesh = creature.assemble(make_atlas(name, folder, charts(level)))
    assert triangle_count(mesh) <= BUDGET[level-1], (species, level, triangle_count(mesh))
    assert max(map(len, creature.weights)) <= 4
    lod = lod_mesh(mesh) if level >= 4 else None
    sample = sample_poses(rig, level, data)
    actions = {clip: bake_action(rig, clip, spec, sample) for clip, spec in specs(level).items()}

    size = max(np.ptp(points_world(mesh), axis=0))
    camera, _ = studio_for(size)
    scene = bpy.context.scene
    scene.frame_start, scene.frame_end = 1, specs(level)["Idle"][0]
    set_pose(rig, actions["Idle"], 1)
    frame_mesh(camera, mesh)
    export_fbx(folder/(name+".fbx"), rig, mesh, lod)
    for screen in bpy.data.screens:
        for view in screen.areas:
            if view.type == "VIEW_3D":
                viewport = view.spaces.active
                viewport.region_3d.view_perspective = "CAMERA"
                viewport.shading.type = "MATERIAL"
                viewport.shading.use_scene_lights = True
                viewport.shading.use_scene_world = True
                viewport.overlay.show_overlays = False
    scene.render.filepath = f"//../Renders/{species}/{species}_L{level}_ThreeQuarter.png"
    bpy.ops.wm.save_as_mainfile(filepath=str(SOURCE/(name+".blend")),
                                relative_remap=False, compress=True)
    return rig, mesh, actions


def pose_at(rig, action, frame):
    rig.animation_data.action = action
    rig.animation_data.action_slot = action.slots[0]
    bpy.context.scene.frame_set(int(frame), subframe=frame%1)


def triangle_count(mesh):
    mesh.data.calc_loop_triangles()
    return len(mesh.data.loop_triangles)


def fmt(values):
    return ",".join(f"{value:.6f}" for value in values)


def octopus_surfaces(mesh):
    """Tag LOD0 faces for the overlap check by their skinning influences."""
    names = [group.name for group in mesh.vertex_groups]
    tags = []
    for vertex in mesh.data.vertices:
        weights = [(names[g.group], g.weight) for g in vertex.groups]
        arms = {name.split(".")[1] for name, _ in weights if name.startswith("Arm.")}
        if len(arms) == 1 and all(name.startswith("Arm.") for name, _ in weights):
            segment = sum(int(name.rsplit(".", 1)[1])*weight for name, weight in weights)
            # The first four segments emerge through the head and web seam.
            tags.append(int(arms.pop()) if segment >= 4.15 else None)
        elif all(name in ("Head", "Mantle") for name, _ in weights):
            tags.append(0)
        else:
            tags.append(None)
    surfaces = [[] for _ in range(9)]
    for polygon in mesh.data.polygons:
        ids = {tags[index] for index in polygon.vertices}
        if len(ids) == 1 and None not in ids:
            surfaces[ids.pop()].append(tuple(polygon.vertices))
    assert all(surfaces)
    return surfaces


def octopus_overlaps(vertices, surfaces):
    points = vertices.tolist()
    trees = [BVHTree.FromPolygons(points, faces) for faces in surfaces]
    return {(i, j): len(matches) for i, a in enumerate(trees)
            for j, b in enumerate(trees[i+1:], i+1) if (matches := a.overlap(b))}


def distal_vertex_arms(mesh, species):
    """Identify the distal skin that is allowed to touch down with its foot."""
    indices = {}
    for group in mesh.vertex_groups:
        fields = group.name.split(".")
        if species == "Octopus" and fields[0] == "Arm" and int(fields[2]) >= 7:
            indices[group.index] = int(fields[1])-1
        if species == "Lobster" and fields[0] == "Leg" and fields[-1] in ("Shin", "Foot"):
            indices[group.index] = (4 if fields[1] == "R" else 0)+int(fields[2])-1
    return np.array([indices.get(max(v.groups, key=lambda weight: weight.weight).group, -1)
                     for v in mesh.data.vertices])


def gait_contacts(species, rig, guides):
    if species == "Octopus":
        feet = [(rig.pose.bones[tip_name(i)], Vector((0, 0, 0))) for i in range(1, 9)]
        return feet, octopus_foot_phase, .75
    from build_lobster import lobster_foot_phase

    feet = []
    for names, path in guides["legs"].items():
        bone = rig.pose.bones[names[-1]]
        feet.append((bone, bone.bone.matrix_local.inverted() @ path[-1]))
    return feet, lobster_foot_phase, .5


def contact_drift(rig, action, feet, phase_at, stance, indices, timing):
    intervals, stride, yaw = timing
    drift = []
    for i in indices:
        bone, local = feet[i]
        phase0 = (-phase_at(0, i, yaw))%1
        trace = []
        for tick in range(81):
            cycle = phase0+stance*tick/80
            pose_at(rig, action, 1+(cycle%1)*intervals)
            point = rig.matrix_world @ bone.matrix @ local
            trace.append(Quaternion(UP, yaw*cycle*pi/180) @ point + Vector((0, stride*cycle, 0)))
        drift.append(max((point-trace[0]).length for point in trace))
    return drift


def verify(species, level, specs, tip, measure, build_model):
    name = asset_name(species, level)
    expected = None
    socket_positions = None
    failures = []
    guides = build_model(Creature(f"Creature_{species}", 4), level) if level >= 4 else None

    for kind in ("BLEND", "FBX"):
        if kind == "BLEND":
            bpy.ops.wm.open_mainfile(filepath=str(SOURCE/(name+".blend")))
        else:
            bpy.ops.wm.read_factory_settings(use_empty=True)
            bpy.ops.import_scene.fbx(filepath=str(output_dir(species)/(name+".fbx")), anim_offset=1)
        rig = bpy.data.objects[f"Creature_{species}"]
        mesh = bpy.data.objects[rig.name+"_Mesh"]
        lod = bpy.data.objects.get(mesh.name+"_LOD1")
        candidates = [action for action in bpy.data.actions if action.slots]
        actions = {action.name.rsplit("|", 1)[-1]: action for action in candidates}
        assert set(actions) == set(specs(level)), (kind, level, list(actions))
        if kind == "FBX":
            assert all(a.name.startswith(rig.name+"|") for a in candidates), [a.name for a in candidates]
        assert bpy.context.scene.render.fps/bpy.context.scene.render.fps_base == 30
        counts = tuple(triangle_count(obj) for obj in (mesh, lod) if obj)
        assert counts[0] <= BUDGET[level-1] and bool(lod) == (level >= 4)
        if lod:
            lod.hide_set(False)
            assert .45 <= counts[1]/counts[0] <= .50, counts
            assert lod.data.materials[0] == mesh.data.materials[0]
        for obj in (mesh, lod):
            if obj is None:
                continue
            skin, = [mod for mod in obj.modifiers if mod.type == "ARMATURE"]
            assert skin.object == rig and len(obj.data.materials) == len(obj.data.uv_layers) == 1
            deform = {g.index for g in obj.vertex_groups if g.name in rig.data.bones}
            assert all(1 <= len(v.groups) <= 4 and all(g.group in deform for g in v.groups)
                       and abs(sum(g.weight for g in v.groups)-1) < .001 for v in obj.data.vertices)
        bones = rig.data.bones
        count = len(bones)
        sockets = {"Grip", "Grip_L", "Grip_R", "MouthTip"}
        sockets |= {tip(i) for i in (range(1, 9) if species == "Octopus" else range(1, 3))}
        if species == "Lobster":
            sockets |= {"TailLength", "RostrumLength"}
        if level == 5:
            sockets.add("Seat")
        assert all(s in bones for s in sockets)
        assert ("Seat" in bones) == (level == 5)
        assert bones["Grip"].parent is None and all(bones[s].parent for s in sockets-{"Grip"})
        if kind == "BLEND":
            assert {b.name for b in bones if not b.use_deform} == sockets
        bound = np.ptp(points_world(mesh), axis=0)
        report = (counts, set(bones.keys()), bound)
        positions = {key: rig.matrix_world @ bones[key].head_local for key in sockets}
        if expected is None:
            expected, socket_positions = report, positions
        else:
            assert expected[:2] == report[:2] and np.max(abs(expected[2]-bound)) < .0001
            assert max((p-socket_positions[key]).length for key, p in positions.items()) < .0001
        print(f"ASSET {kind} L{level} triangles={'/'.join(map(str, counts))} bones={count} "
              f"bind={fmt(bound)}", flush=True)
        for key, point in sorted(positions.items()):
            print(f"SOCKET {kind} L{level} {key} {fmt(point)}")
        if kind == "BLEND":
            images = {node.label: node.image for node in mesh.data.materials[0].node_tree.nodes
                      if node.type == "TEX_IMAGE"}
            for label, image in images.items():
                filename = f"{name}_{label}.png"
                assert tuple(image.size) == (2048, 2048)
                assert image.colorspace_settings.name == ("sRGB" if label == "BaseColor" else "Non-Color")
                assert image.filepath.replace(chr(92), "/") == "//textures/"+filename
                packed = image.packed_file.data
                checksum = sha256(packed).hexdigest()
                for path in (SOURCE/"textures"/filename, output_dir(species)/filename):
                    assert sha256(path.read_bytes()).hexdigest() == checksum
                print(f"ATLAS L{level} {label} {len(packed)} {checksum}")

        pose_at(rig, actions["Idle"], 1)
        print(f"MEASURE {kind} L{level} {measure(rig, level)}")
        check_surfaces = octopus_surfaces(mesh) if kind == "BLEND" and species == "Octopus" else None
        if guides:
            feet, phase_at, stance = gait_contacts(species, rig, guides)
            vertex_arms = [distal_vertex_arms(obj, species) for obj in (mesh, lod)]
        for clip, (end, loop, contacts, transfer) in specs(level).items():
            action = actions[clip]
            assert np.allclose(tuple(action.frame_range), (1, end), atol=.001), (clip, action.frame_range[:])
            if kind == "BLEND":
                expected_markers = set(contacts) | set(transfer)
                assert {marker.frame for marker in action.pose_markers} == expected_markers
            pose_at(rig, action, 1)
            origin = {p.name: np.array(rig.matrix_world @ p.matrix) for p in rig.pose.bones}
            assert np.linalg.norm(origin["Grip"][:3, 3]) < .00001
            floors = []
            reaches = []
            contact_z = []
            overlaps = []
            gait = clip in GAITS
            if gait:
                timing = gait_timing(species, level, clip)
                intervals, stride, yaw = timing
                active_feet = range(2 if species == "Octopus" and clip == "Carry" else 0, 8)
            for tick in range(2, 2*end+1):
                frame = tick/2
                pose_at(rig, action, frame)
                grip = np.array(rig.matrix_world @ rig.pose.bones["Grip"].matrix)
                assert np.max(abs(grip-origin["Grip"])) < .0001, (kind, level, clip, frame)
                vertices = points_world(mesh, True)
                skins = [vertices]
                if lod:
                    skins.append(points_world(lod, True))
                if gait:
                    planted = [i for i in active_feet if phase_at((frame-1)/intervals, i, yaw) <= stance]
                    assert len(planted) >= 4
                    z_values = [float(skin[~np.isin(arms, planted), 2].min()) for skin, arms in zip(skins, vertex_arms)]
                else:
                    z_values = [float(skin[:, 2].min()) for skin in skins]
                if check_surfaces and (frame == 1 or frame % 3 == 0 or frame in contacts or frame in transfer):
                    pairs = octopus_overlaps(vertices, check_surfaces)
                    if pairs:
                        overlaps.append((frame, pairs))
                if frame in contacts:
                    active = contacts[frame]
                    ids = range(1, 9) if species == "Octopus" else range(1, 3)
                    heads = {i: rig.matrix_world @ rig.pose.bones[tip(i)].head for i in ids}
                    reach = [point.xy.length for point in heads.values()]
                    live_z = [heads[i].z for i in active]
                    tol = max(.0008, .001*max(bound))
                    if max(map(abs, live_z)) >= tol:
                        failures.append((kind, level, clip, frame, "contact", live_z))
                    contact_z.append(f"{frame:g}:{fmt(live_z)}")
                    reaches.append(f"{frame:g}:{fmt(reach)}")
                else:
                    floors.append((min(z_values), frame, *z_values))
            if check_surfaces:
                print(f"OVERLAP L{level} {clip} frames={len(overlaps)} first={overlaps[:3]}", flush=True)
            worst = min(floors)
            loop_error = 0
            if loop:
                loop_error = max(np.max(abs(np.array(rig.matrix_world @ p.matrix)-origin[p.name]))
                                 for p in rig.pose.bones)
                assert loop_error < .0001, (kind, level, clip, loop_error)
            if gait:
                drift = contact_drift(rig, action, feet, phase_at, stance, active_feet, timing)
                tolerance = .030 if species == "Octopus" else .015
                if max(drift) > tolerance:
                    failures.append((kind, level, clip, "stance drift", drift))
                print(f"GAIT {kind} L{level} {clip} stride={stride:.6f} speed={30*stride/intervals:.6f} "
                      f"steps={intervals} yaw={yaw:+g} drift_mm={fmt(1000*d for d in drift)}")
            print(f"CLIP {kind} L{level} {clip} 1-{end} loop={int(loop)} err={loop_error:.2g} "
                  f"minZ={worst[0]:.6f}@{worst[1]:g} contactZ={';'.join(contact_z) or '-'} "
                  f"reach={';'.join(reaches) or '-'} transfer={transfer or '-'}", flush=True)
            if worst[0] < -.0001:
                failures.append((kind, level, clip, worst[1], "floor", worst))
    return failures


def sand_color(floor):
    ramp = next(node.color_ramp for node in floor.data.materials[0].node_tree.nodes if node.type == "VALTORGB")
    ramp.elements[0].color = (.27, .184, .118, 1)
    ramp.elements[1].color = (.47, .328, .194, 1)


def sand_spray(rig, anchors, radius, transfer):
    """Render-only sediment so the contact and release direction can be read in a still."""
    radius = float(radius)
    rng = Random(2427)
    mat = bpy.data.materials.new("Suspended sand")
    mat.diffuse_color = (.67, .435, .235, 1)
    mat.use_nodes = True
    shader = mat.node_tree.nodes["Principled BSDF"]
    shader.inputs["Base Color"].default_value = mat.diffuse_color
    shader.inputs["Roughness"].default_value = .85
    particles = []
    for anchor in anchors:
        pivot = rig.matrix_world @ rig.pose.bones[anchor].head
        for i in range(60 if transfer else 18):
            t = rng.random()
            if transfer:
                spread = (.019+.113*t)*radius
                offset = Vector((rng.uniform(-spread, spread), (.05+.44*t)*radius,
                                 radius*(.038+.16*sin(pi*t)-.09*t)+rng.uniform(-spread, spread)*.54))
            else:
                angle = rng.uniform(0, TAU)
                offset = radius*Vector((cos(angle)*t*.082, sin(angle)*t*.082, rng.uniform(.006, .063)))
            center = pivot+offset
            center.z = max(radius*.005, center.z)
            bpy.ops.mesh.primitive_ico_sphere_add(subdivisions=1,
                radius=radius*rng.uniform(.0022, .011)*(1.2-.55*t), location=center)
            particle = bpy.context.object
            particle.data.materials.append(mat)
            particles.append(particle)
    return particles


def carry_bundle(rig, species, size):
    """Stage a small sand bundle between the two carrying appendages for review."""
    scene = bpy.context.scene
    anchor = bpy.data.objects.new("Sand bundle anchor", None)
    scene.collection.objects.link(anchor)
    sockets = ("ArmTip.1", "ArmTip.2") if species == "Octopus" else ("ClawTip_R", "ClawTip_L")
    for i, socket in enumerate(sockets):
        constraint = anchor.constraints.new("COPY_LOCATION")
        constraint.target, constraint.subtarget = rig, socket
        constraint.influence = 1/(i+1)
    material = bpy.data.materials.new("Packed sand")
    material.diffuse_color = (.49, .30, .14, 1)
    material.use_nodes = True
    shader = material.node_tree.nodes["Principled BSDF"]
    shader.inputs["Base Color"].default_value = material.diffuse_color
    shader.inputs["Roughness"].default_value = .88
    texture = material.node_tree.nodes.new("ShaderNodeTexNoise")
    texture.inputs["Scale"].default_value = 32
    bump = material.node_tree.nodes.new("ShaderNodeBump")
    bump.inputs["Distance"].default_value = .012*size
    bump.inputs["Strength"].default_value = .36
    material.node_tree.links.new(texture.outputs["Fac"], bump.inputs["Height"])
    material.node_tree.links.new(bump.outputs["Normal"], shader.inputs["Normal"])
    objects = []
    for offset, radii in (((0, -.042, .019), (.098, .054, .043)),
                          ((-.040, -.053, .028), (.052, .043, .043)),
                          ((.037, -.048, .025), (.050, .046, .041))):
        bpy.ops.mesh.primitive_ico_sphere_add(subdivisions=2)
        grain = bpy.context.object
        grain.name = "Packed sand"
        grain.parent = anchor
        grain.location, grain.scale = Vector(offset)*size, Vector(radii)*size
        grain.data.materials.append(material)
        for polygon in grain.data.polygons:
            polygon.use_smooth = True
        objects.append(grain)
    return [*objects, anchor]


def prepare_render(scene, preview):
    import gpu

    gpu.init()
    print("REVIEW GPU", gpu.platform.renderer_get(), flush=True)
    scene.render.engine = "BLENDER_EEVEE"
    scene.eevee.taa_render_samples = 8 if preview else 32
    scene.render.resolution_percentage = 55 if preview else 100


def level_stills(species, level, rig, mesh, actions, specs, tip, preview):
    folder = ART/"Renders"/species
    folder.mkdir(parents=True, exist_ok=True)
    scene, floor = bpy.context.scene, bpy.data.objects["Backdrop"]
    camera = scene.camera
    prepare_render(scene, preview)
    prefix = f"{species}_L{level}"
    set_pose(rig, actions["Idle"], 1)
    review_direction = (1, .64, .55) if species == "Lobster" else (.68, 1, .52)
    frame_mesh(camera, mesh, direction=review_direction)
    render_still(scene, folder/(prefix+"_ThreeQuarter.png"))
    # L3 shows the hand-scale work poses, L5 shows the world-scale repertoire.
    if level not in (3, 4, 5):
        return
    sand_color(floor)
    size = max(np.ptp(points_world(mesh), axis=0))
    selected = ("DigStrike", "MultiDig4", "MultiDig8", "DualDig", "Transfer", "Walk", "Swim", "Turn", "Carry", "Wait")
    for clip in selected:
        if clip not in actions:
            continue
        end, _, contacts, transfer = specs(level)[clip]
        frame = next(iter(contacts), transfer[1] if transfer else round(end*.31))
        set_pose(rig, actions[clip], frame)
        anchors = [tip(i) for i in contacts.get(frame, ())]
        if transfer:
            anchors = ["MouthTip"] if species == "Octopus" else ["ClawTip_R", "ClawTip_L"]
        particles = sand_spray(rig, anchors, size, bool(transfer)) if anchors else []
        if clip == "Carry":
            particles = carry_bundle(rig, species, size)
        view = (1, .64, .68 if contacts else .56) if species == "Lobster" else (.66, 1, .71 if contacts else .48)
        frame_mesh(camera, mesh, direction=view,
                   margin=1.40 if transfer else 1.19)
        render_still(scene, folder/f"{prefix}_{clip}_F{frame:02d}.png")
        for particle in particles:
            bpy.data.objects.remove(particle, do_unlink=True)
    if level == 5:
        set_pose(rig, actions["Idle"], 1)
        seat = rig.matrix_world @ rig.pose.bones["Seat"].head
        frame_mesh(camera, mesh, direction=(.70, .70, 1.00), aim=seat-UP*.17, frame_size=1.72)
        render_still(scene, folder/(prefix+"_Seat.png"))


def video_output(render, path):
    render.image_settings.media_type = "VIDEO"
    render.ffmpeg.format = "MPEG4"
    render.ffmpeg.codec = "H264"
    render.ffmpeg.constant_rate_factor = "HIGH"
    render.filepath = str(path.with_suffix(""))


def preview_camera(scene, mesh, species):
    size = float(max(np.ptp(points_world(mesh), axis=0)))
    direction = (1, .72, .58) if species == "Lobster" else (.62, 1, .69)
    aim = (0, .06*size, .15*size) if species == "Lobster" else (0, 0, .17*size)
    frame_mesh(scene.camera, mesh, direction=direction, aim=aim, frame_size=1.49*size)


def clip_video(scene, rig, action, path, end, loop):
    """Bake the review timing in an NLA strip while leaving the source take untouched."""
    animation = rig.animation_data
    animation.action = None
    track = animation.nla_tracks.new()
    strip = track.strips.new(action.name, 1, action)
    strip.action_slot = action.slots[0]
    duration = end-1
    strip.extrapolation = "HOLD"
    if loop:
        strip.repeat = max(1, 105/duration)
    scene.frame_start, scene.frame_end = 1, max(105, duration)
    scene.frame_step = 2
    scene.render.fps = 15
    render = scene.render
    video_output(render, path)
    try:
        bpy.ops.render.render(animation=True)
        path.with_name(f"{path.stem}0001-{scene.frame_end:04d}.mp4").replace(path)
    finally:
        animation.nla_tracks.remove(track)
        scene.frame_step = 1
        render.fps = 30
        render.image_settings.media_type = "IMAGE"
        render.image_settings.file_format = "PNG"


def prepare_clip_stage(scene, mesh, species):
    prepare_render(scene, True)
    scene.render.resolution_x, scene.render.resolution_y = 640, 480
    scene.render.resolution_percentage = 100
    scene.render.use_persistent_data = True
    preview_camera(scene, mesh, species)

def locomotion_grid(scene, cell):
    floor = bpy.data.objects["Backdrop"]
    material = floor.data.materials[0].copy()
    floor.data.materials[0] = material
    reference = bpy.data.objects.new("Moving ground coordinates", None)
    scene.collection.objects.link(reference)
    reference.scale = (cell,)*3
    nodes, links = material.node_tree.nodes, material.node_tree.links
    tex = nodes.new("ShaderNodeTexCoord")
    tex.object = reference
    grid = nodes.new("ShaderNodeTexBrick")
    grid.offset = 0
    for name, value in (
        ("Scale", 1), ("Brick Width", 1), ("Row Height", 1), ("Mortar Size", .012),
        ("Mortar Smooth", .006), ("Color1", (.32, .24, .14, 1)),
        ("Color2", (.27, .20, .12, 1)), ("Mortar", (.095, .075, .055, 1)),
    ):
        grid.inputs[name].default_value = value
    links.new(tex.outputs["Object"], grid.inputs["Vector"])
    links.new(grid.outputs["Color"], nodes.get("Principled BSDF").inputs["Base Color"])
    return reference


def locomotion_video(scene, rig, ground, segments, path):
    """Review a cyclic action against the inverse of its advertised ground motion."""
    animation = rig.animation_data
    animation.action = None
    track = animation.nla_tracks.new()
    start, travel, angle = 1, 0, 0
    for action, intervals, stride, yaw, length, rate in segments:
        strip = track.strips.new(action.name, start, action)
        strip.action_slot = action.slots[0]
        strip.repeat = length*rate/intervals
        strip.scale = 1/rate
        strip.extrapolation = "NOTHING"
        for frame, distance, bearing in ((start, travel, angle),
                                        (start+length, travel+stride*length*rate/intervals,
                                         angle+yaw*length*rate/intervals)):
            ground.location.y = -distance
            ground.rotation_euler.z = -bearing*pi/180
            ground.keyframe_insert("location", index=1, frame=frame)
            ground.keyframe_insert("rotation_euler", index=2, frame=frame)
        travel, angle = distance, bearing
        start += length
    action = ground.animation_data.action
    for fc in action.layers[0].strips[0].channelbag(action.slots[0]).fcurves:
        for key in fc.keyframe_points:
            key.interpolation = "LINEAR"
    # Keep the 30 fps action and ground speeds in real time in the 15 fps review.
    scene.frame_start, scene.frame_end, scene.frame_step = 1, start-1, 2
    scene.render.fps = 15
    video_output(scene.render, path)
    try:
        bpy.ops.render.render(animation=True)
        path.with_name(f"{path.stem}0001-{scene.frame_end:04d}.mp4").replace(path)
    finally:
        animation.nla_tracks.remove(track)
        bpy.data.actions.remove(action)
        ground.location.y = ground.rotation_euler.z = 0
        scene.frame_step = 1
        scene.render.fps = 30
        scene.render.image_settings.media_type = "IMAGE"
        scene.render.image_settings.file_format = "PNG"


def render_locomotion(species, level, clips, before=False):
    name = asset_name(species, level)
    bpy.ops.wm.open_mainfile(filepath=str(SOURCE/(name+".blend")))
    rig = bpy.data.objects[f"Creature_{species}"]
    mesh = bpy.data.objects[rig.name+"_Mesh"]
    scene = bpy.context.scene
    size = float(max(np.ptp(points_world(mesh), axis=0)))
    prepare_clip_stage(scene, mesh, species)
    scene.eevee.taa_render_samples = 8
    aim = (0, .04*size, .14*size)
    view = (1, .62, .54) if species == "Octopus" else (1, .66, .43)
    frame_mesh(scene.camera, mesh, direction=view, aim=aim, frame_size=1.37*size)
    ground = locomotion_grid(scene, size/8)
    folder = ART/"Renders"/species/"R02_Locomotion"
    folder.mkdir(parents=True, exist_ok=True)
    prefix = f"{species}_L{level}"
    ink = review_ink("Locomotion caption", (.91, .91, .81))
    label = review_label(scene.camera, ink, "Locomotion caption", size*.032)
    label.location = (0, -.449, -1)
    label.location.y *= size
    if before:
        stride, field_speed, intervals = (4, 3.2, 48) if species == "Octopus" else (.5632, 2.6, 60)
        assert bpy.data.actions["Walk"].frame_range[1] == intervals+1, "Load the R01 source for the before video"
        label.data.body = f"R01 Walk   |   {field_speed:.2f} m/s field playback"
        rate = field_speed*intervals/(30*stride)
        segment = (bpy.data.actions["Walk"], intervals, stride, 0, 144, rate)
        locomotion_video(scene, rig, ground, [segment], folder/f"{prefix}_Before_Walk.mp4")
        return

    def segment(clip, length):
        return (bpy.data.actions[clip], *gait_timing(species, level, clip), length, 1)

    for clip in clips:
        if clip == "After":
            walk = gait_timing(species, level, "Walk")[0]
            split = round(72/walk)*walk
            label.data.body = "R02   |   Walk to Run"
            locomotion_video(scene, rig, ground, [segment("Walk", split), segment("Run", 144-split)],
                             folder/f"{prefix}_After_Walk_Run.mp4")
            continue
        intervals, stride, yaw = gait_timing(species, level, clip)
        movement = f"{yaw:+g}° / cycle" if yaw else f"{stride*30/intervals:.2f} m/s"
        label.data.body = f"{prefix.replace('_', ' ')}   |   {clip}   |   {movement}"
        props = carry_bundle(rig, species, size) if clip == "Carry" else []
        locomotion_video(scene, rig, ground, [segment(clip, 144)], folder/f"{prefix}_{clip}.mp4")
        for prop in props:
            bpy.data.objects.remove(prop, do_unlink=True)
        if clip in ("Walk", "Run"):
            side_scale = 1.64 if species == "Octopus" else 1.43
            frame_mesh(scene.camera, mesh, direction=(1, 0, .14), aim=aim, frame_size=side_scale*size)
            scene.eevee.taa_render_samples = 24
            for phase in (.125, .625):
                pose_at(rig, bpy.data.actions[clip], 1+phase*intervals)
                ground.location.y = -stride*phase
                label.data.body = f"{prefix.replace('_', ' ')}   |   {clip}   |   phase {phase:.1%}"
                render_still(scene, folder/f"{prefix}_{clip}_Side_{phase*1000:03.0f}.png")
            scene.eevee.taa_render_samples = 8
            ground.location.y = 0
            frame_mesh(scene.camera, mesh, direction=view, aim=aim, frame_size=1.37*size)


COMPARE_FRAMES = {"Idle": 38, "Walk": 15, "Swim": 18, "MultiDig8": 22}


def render_clips(species, level, rig, mesh, actions, specs):
    scene = bpy.context.scene
    prepare_clip_stage(scene, mesh, species)
    folder = ART/"Renders"/species/"Clips"
    folder.mkdir(parents=True, exist_ok=True)
    prefix = f"{species}_L{level}"
    for clip, (end, loop, _, _) in specs(level).items():
        action = actions[clip]
        if species == "Octopus" and level == 5 and clip in COMPARE_FRAMES:
            frame = COMPARE_FRAMES[clip]
            set_pose(rig, action, frame)
            render_still(scene, folder/f"{prefix}_{clip}_F{frame:02d}.png")
        props = carry_bundle(rig, species, max(np.ptp(points_world(mesh), axis=0))) if clip == "Carry" else []
        try:
            clip_video(scene, rig, action, folder/f"{prefix}_{clip}.mp4", end, loop)
        finally:
            for prop in props:
                bpy.data.objects.remove(prop, do_unlink=True)


def compare_octopus():
    folder = ART/"Renders"/"Octopus"
    output = folder/"R01_Compare"
    output.mkdir(exist_ok=True)
    for clip, frame in COMPARE_FRAMES.items():
        for video in (False, True):
            bpy.ops.wm.read_factory_settings(use_empty=True)
            scene = bpy.context.scene
            scene.view_settings.view_transform = "Standard"
            scene.render.resolution_x, scene.render.resolution_y = 1280, 480
            scene.render.resolution_percentage = 100
            scene.render.fps = 15
            scene.frame_start = 1
            prefix = f"Octopus_L5_{clip}"
            strips = scene.sequence_editor_create().strips
            scene.render.use_sequencer = True
            filename = f"{prefix}.mp4" if video else f"{prefix}_F{frame:02d}.png"
            durations = []
            for side, (source, caption) in enumerate((("R01_Before", "BEFORE"), ("Clips", "AFTER"))):
                path = folder/source/filename
                if video:
                    strip = strips.new_movie(caption, str(path), side+1, 1)
                    durations.append(round(15*strip.content_duration/strip.fps))
                else:
                    strip = strips.new_image(caption, str(path), side+1, 1)
                strip.blend_type = "ALPHA_OVER"
                strip.transform.offset_x = -320 if side == 0 else 320
                label = strips.new_effect(caption, "TEXT", side+3, 1, length=122)
                label.text = caption
                label.font_size = 22
                label.location = (.052+.50*side, .92)
                label.alignment_x = "LEFT"
                label.use_shadow = True
            path = output/filename
            if video:
                scene.frame_end = min(durations)
                video_output(scene.render, path)
                bpy.ops.render.render(animation=True)
                path.with_name(f"{path.stem}0001-{scene.frame_end:04d}.mp4").replace(path)
            else:
                render_still(scene, path)


def load_idle(species, level):
    name = f"Creature_{species}"
    source = SOURCE/(asset_name(species, level)+".blend")
    with bpy.data.libraries.load(str(source)) as (_, loaded):
        loaded.objects = [name, name+"_Mesh"]
        loaded.actions = ["Idle"]
    rig, mesh = loaded.objects
    for obj in (rig, mesh):
        bpy.context.scene.collection.objects.link(obj)
    set_pose(rig, loaded.actions[0], 1)
    return rig, [mesh]


def render_lineup(species, level, preview):
    from build_whale import import_scale_reference

    folder = ART/"Renders"/species
    folder.mkdir(parents=True, exist_ok=True)

    def new_stage(size):
        bpy.ops.wm.read_factory_settings(use_empty=True)
        camera, floor = studio_for(size, wide=True)
        sand_color(floor)
        scene = bpy.context.scene
        prepare_render(scene, preview)
        return scene, camera

    def compose(scene, camera, pawns, labels, direction, width, filename, height):
        target = Vector((0, 0, height))
        aim_camera(camera, "Lineup", target+Vector(direction)*1.9*width, target, width)
        right = camera.rotation_euler.to_matrix().col[0]
        for root, _ in pawns:
            root.location.x = root.location.y = 0
        bpy.context.view_layer.update()
        bounds = []
        for _, meshes in pawns:
            projection = np.concatenate([points_world(obj, True) @ np.array(right) for obj in meshes])
            bounds.append((float(projection.min()), float(projection.max())))
        gap = width*.037
        total = sum(b-a for a, b in bounds)+gap*(len(pawns)-1)
        assert total < width*.95, (filename, total, width)
        edge = -.5*total
        for (root, _), label, (a, b) in zip(pawns, labels, bounds):
            root.location += right*(edge-a)
            label.location = (edge+(b-a)/2, -width*.153, -.35)
            edge += b-a+gap
        render_still(scene, folder/filename)

    scene, camera = new_stage(12)
    pawns = [load_idle(species, n) for n in range(1, level+1)]
    width = (24 if species == "Lobster" else 16.5) if level == 5 else max(4, level*2.2)
    ink = review_ink("Growth labels", (.020, .043, .052))
    labels = [review_label(camera, ink, f"L{n}", width*.019) for n in range(1, level+1)]
    for label, view in (("Front", (0, 1, .08)), ("Side", (1, 0, .08)),
                        ("ThreeQuarter", (.68, 1, .38))):
        compose(scene, camera, pawns, labels, view, width,
                f"{species}_Growth_Lineup_L1-L{level}_{label}.png", .095*width)
    if level == 5:
        scene, camera = new_stage(23)
        references = (
            ("Characters/Nerisi/Nerisi_Explorer.fbx", "Nerisi_BaseColor.png"),
            ("Creatures/Crab/Creature_DiggerCrab_L5.fbx", "Creature_DiggerCrab_L5_BaseColor.png"),
            ("Creatures/Snail/Creature_SuctionSnail_L5.fbx", "Creature_SuctionSnail_L5_BaseColor.png"),
            ("Creatures/Whale/Creature_Whale_L3.fbx", "Creature_Whale_L3_BaseColor.png"),
        )
        pawns = [import_scale_reference(CONTENT/path, atlas) for path, atlas in references]
        pawns[0][0].rotation_euler.z = 1.95
        bpy.context.view_layer.update()
        for root, meshes in pawns:
            root.location.z -= min(points_world(obj, True)[:, 2].min() for obj in meshes)
        pawns.insert(3, load_idle(species, 5))
        ink = review_ink("Scale labels", (.020, .043, .052))
        captions = ("ATLANTEAN", "CRAB L5", "SNAIL L5", species.upper()+" L5", "WHALE L3")
        labels = [review_label(camera, ink, caption, .50) for caption in captions]
        compose(scene, camera, pawns, labels, (.67, 1, .32), 34, f"{species}_Scale_Comparison.png", 2.4)


def run(species, build_model, charts, specs, sample_poses, tip, measure):
    cli = argparse.ArgumentParser(description=f"Generate and verify {species} growth assets.")
    cli.add_argument("--level", type=int, choices=range(1, 6))
    cli.add_argument("--preview", action="store_true")
    cli.add_argument("--clip", action="append", help="Limit --clips to the named take. Repeat for multiple takes.")
    mode = cli.add_mutually_exclusive_group()
    mode.add_argument("--no-render", action="store_true")
    mode.add_argument("--clips", action="store_true", help="Render MP4 previews from the saved source.")
    mode.add_argument("--compare", action="store_true", help="Compose the octopus before/after previews.")
    mode.add_argument("--verify", action="store_true")
    mode.add_argument("--growth-renders", action="store_true")
    mode.add_argument("--review", action="store_true", help="Render a level from its saved source.")
    mode.add_argument("--locomotion", action="store_true", help="Replace only the five locomotion takes.")
    mode.add_argument("--locomotion-preview", action="store_true", help="Render the R02 moving-grid reviews.")
    mode.add_argument("--locomotion-before", action="store_true", help="Render the L4 R01 Walk before rebaking.")
    args = cli.parse_args(sys.argv[sys.argv.index("--")+1:] if "--" in sys.argv else [])
    if args.clip and not (args.clips or args.locomotion_preview):
        cli.error("--clip requires --clips or --locomotion-preview")
    if args.locomotion_before or args.locomotion_preview:
        if args.level not in ((4,) if args.locomotion_before else (4, 5)):
            cli.error("Before previews require --level 4. R02 previews require --level 4 or 5.")
        clips = args.clip or (*GAITS, *(("After",) if args.level == 4 else ()))
        if set(clips)-set((*GAITS, "After")) or ("After" in clips and args.level != 4):
            cli.error("Choose a locomotion clip, or After for the L4 Walk/Run comparison.")
        render_locomotion(species, args.level, clips, args.locomotion_before)
    elif args.locomotion:
        if args.level not in (4, 5):
            cli.error("--locomotion requires --level 4 or 5")
        revise_locomotion(species, args.level, build_model, sample_poses)
    elif args.verify:
        failures = []
        for level in [args.level] if args.level else range(1, 6):
            failures.extend(verify(species, level, specs, tip, measure, build_model))
        assert not failures, failures
        print(f"PASS {species} source and FBX verification", flush=True)
    elif args.compare:
        if species != "Octopus":
            cli.error("--compare is available in build_octopus.py")
        compare_octopus()
    elif args.growth_renders:
        render_lineup(species, args.level or 5, args.preview)
    else:
        level = args.level or 1
        if args.review or args.clips:
            bpy.ops.wm.open_mainfile(filepath=str(SOURCE/(asset_name(species, level)+".blend")))
            rig = bpy.data.objects[f"Creature_{species}"]
            mesh = bpy.data.objects[rig.name+"_Mesh"]
            actions = {a.name: a for a in bpy.data.actions if a.slots}
        else:
            rig, mesh, actions = export_level(species, level, build_model, charts, specs, sample_poses)
        if args.clips:
            selected = specs(level)
            if args.clip:
                missing = set(args.clip)-selected.keys()
                if missing:
                    cli.error(f"Unknown clips at L{level}: {', '.join(sorted(missing))}")
                selected = {name: selected[name] for name in args.clip}
            render_clips(species, level, rig, mesh, actions, lambda _: selected)
        elif not args.no_render:
            level_stills(species, level, rig, mesh, actions, specs, tip, args.preview)


if __name__ == "__main__":
    run(SPECIES, build, palette, clip_spec, octopus_animation, tip_name, metrics)
