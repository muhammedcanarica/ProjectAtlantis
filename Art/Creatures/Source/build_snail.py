"""Build and export Emici Salyangoz using Blender 5.3."""

from functools import lru_cache
from math import cos, exp, pi, sin
from pathlib import Path
import sys

sys.dont_write_bytecode = True
sys.path.insert(0, str(Path(__file__).resolve().parent))

import numpy as np

from creature_pipeline import (TAU, band, chain_weights, color, curve, eye_paint, flecks,
                               make_action, run, smooth, spline)


SHELL_CHART = (0, 0, 2, 1, "V")
SHELL_RINGS = (76, 92, 112, 138, 171)
SHELL_SIDES = (28, 32, 36, 40, 42)
BODY_SIZE = (1, 1.13, 1.24, 1.80, 7.45)
MOUTH_WIDTH = (1, 1.25, 1.50, 2.20, 12.20)
NECK = .40
SOLE_Z = -.024
INTAKE_RING = .748
MOUNT_SHELL_SETBACK = .021
FOOT_SECTIONS = (
    ("Foot.01", .063, -.175, "Spine.04"),
    ("Foot.02", .114, -.116, "Spine.03"),
    ("Foot.03", .175, -.066, "Spine.03"),
    ("Foot.04", .238, -.015, "Spine.01"),
    ("Foot.05", .300, .036, "Spine.01"),
)


def shell_position(row, angle, level):
    growth = level - 1
    if row < 6:
        t = 0
        y_offset = (-.018, -.012, -.007, -.003, -.001, 0)[row]
        lip = (.71, .76, .83, .97, 1.04, 1.03)[row]
    else:
        t = ((row - 5) / (SHELL_RINGS[growth] - 6)) ** 1.24
        y_offset, lip = 0, 1
    theta = -.82 + (2.37 + .50*growth)*TAU*t
    age = t * (1 + .16*growth)
    radius = .097*exp(-2.58*age)
    c, s = cos(theta), sin(theta)
    cross = max(.004, .059*max(0, 1-age)**1.4 + .002)
    breadth = max(.003, .069*max(0, 1-age)**1.57 + .002)
    if growth:
        taper = float(smooth(.63, .91, t))
        tip = 1 - .62*float(smooth(.89, 1, t))
        cross = (cross + taper*(min(cross, .58*radius)-cross))*tip
        breadth = (breadth + taper*(min(breadth, .72*radius)-breadth))*tip
    a = angle + pi
    ridges = 1 + .009*cos(TAU*15*t) + .015*cos(6*a + 1.3*sin(t*17))
    if growth:
        # Low growth ribs circle each whorl. The L3 bead ridge follows the coil.
        ribs = (.5 + .5*cos(TAU*(14*t + .10*cos(a))))**3
        ridges += (.055 + .012*growth)*ribs*float(smooth(.018, .06, t))
        if level >= 3:
            ridge = exp(-((1-cos(a-.40))/.056))
            knobs = (.5+.5*cos(TAU*17*t))**4
            raised = {3: .12+.22*knobs, 4: .19+.32*knobs, 5: .29+.31*knobs}[level]
            ridges += raised*ridge*float(smooth(.014, .06, t))
    radial = radius + cross*sin(a)*ridges*lip
    lift = .009*exp(-((t/.15)**2))
    x = .009 + .088*(1-exp(-3.6*age)) + breadth*cos(a)*ridges*lip
    y = -.043 + radial*c - y_offset*s
    z = .121 + radial*s + y_offset*c + lift
    if growth:
        x += (.012*growth)*float(smooth(.13, .84, t))
        z += .010*growth*float(smooth(.009, .20, z)) + .018*growth*float(smooth(.22, .96, t))
        if level >= 4:
            z -= .023*float(smooth(.066, .254, z))
        if level == 5:
            x = .89*x - .006
            y -= MOUNT_SHELL_SETBACK
            z -= .050*float(smooth(.09, .25, z))
    return x, y, z


@lru_cache(maxsize=4)
def shell_metrics(level):
    rows, sides = SHELL_RINGS[level-1], SHELL_SIDES[level-1]
    points = np.array([[shell_position(row, i*TAU/sides, level) for i in range(sides+1)]
                       for row in range(rows)])
    centers = points[:, :-1].mean(axis=1)
    length = np.r_[0, np.cumsum(np.linalg.norm(np.diff(centers, axis=0), axis=1))]
    rings = np.linalg.norm(np.diff(points, axis=1), axis=2)
    circumference = rings.sum(axis=1)
    around = np.column_stack((np.zeros(rows), np.cumsum(rings, axis=1)))
    return length, circumference, around / circumference[:, None]


def shell_paint(u, v, level):
    length, width, _ = shell_metrics(level)
    along = u*length[-1]
    bend = .16*np.cos(TAU*v) + .07*np.sin(2*TAU*v)
    threads = (.5+.5*np.cos(TAU*(along/.014+bend)))**8
    growth = .5+.5*np.sin(TAU*(along/.093+bend))
    rows = round(length[-1]/.014)
    spotted_u = np.clip(u+.004*np.sin(3*TAU*v),0,1)
    row_center = (np.floor(spotted_u*rows)+.5)/rows
    columns = np.maximum(4, np.rint(np.interp(row_center, length/length[-1], width)/.014))
    stagger = .19*np.sin(7*TAU*row_center)+.08*np.sin(17*TAU*row_center)
    spots = flecks((v+stagger)%1, spotted_u, columns, rows, .57)*(1-smooth(.91, .99, u))
    pink = .39+.20*growth+.12*np.sin(TAU*v) + .18*u
    base = color((.33, .14, .20), (.79, .41, .27), pink)
    base = color(base, (.89, .64, .45), .105*threads + .38*spots)
    base = color(base, (.43, .67, .53), .23*spots*growth)
    return base, .065*threads+.026*spots, .56+.045*spots


def skin(u, v):
    dorsal = .5 + .5 * np.sin(TAU*u)
    bumps = flecks(u, v, 59, 44, .54)
    base = color((.15, .48, .53), (.64, .81, .65), 1-smooth(.04, .94, dorsal))
    base = color(base, (.28, .67, .60), .29*band(.71, .37, v))
    return base, bumps*.054, .51


def eyelid(u, v):
    lift = .48 + .19*np.cos(TAU*u) + .18*v
    return color((.15, .41, .43), (.50, .76, .62), lift), np.zeros_like(u), .48


def gills(u, v):
    ruffles = (.5 + .5 * np.cos(TAU*10*v + 2*np.sin(TAU*u))) ** 6
    base = color((.14, .39, .45), (.42, .74, .56), .49 + .29*np.sin(TAU*u) + .19*v)
    base = color(base, (.81, .85, .52), ruffles*.29 + .40*band(.74, .12, u))
    return base, ruffles*.23 + flecks(u, v, 38, 30, .58)*.15, .45


def feelers(u, v):
    shade = .5 + .5*np.sin(TAU*u)
    dots = flecks(u, v, 22, 19, .73)
    base = color((.16, .48, .49), (.53, .83, .61), .66*v + .31*shade)
    base = color(base, (.95, .71, .38), .68*band(.72, .095, v) + dots*.20)
    base = color(base, (.23, .39, .42), .60*band(.90, .05, v))
    return base, .15*dots + .17*band(.74, .09, v), .39


def lip_folds(level):
    if level == 5:
        return ((.558, 0), (.482, .8), (.426, 1.6))
    return ((.562, 0), (.486, .8))[:level-1]


def body_paint(u, v, level):
    base, bumps, _ = skin(u, v)
    fold = sum(band(center, .019, v)*(.70 + .30*np.cos(9*TAU*u+phase))
               for center, phase in lip_folds(level))
    if level >= 4:
        skirt = band(.20, .18, v)*band(-.40, .24, np.sin(TAU*u))
        base = color(base, (.70, .83, .58), .52*skirt)
    inner_ring = band(INTAKE_RING, .014, v)
    v = np.clip((v-NECK)/(1-NECK), 0, 1)
    lobes = .5 + .5*np.cos(TAU*7*u)
    pleats = (.5 + .5*np.cos(TAU*17*u + .32*np.sin(v*17)))**6
    gradient = color(base, (.76, .43, .46), smooth(.20, .43, v))
    lip = band(.43 + .012*lobes, .082, v)
    gradient = color(gradient, (.94, .68, .56), .63*lip + .15*lip*lobes)
    gradient = color(gradient, (.37, .16, .30), smooth(.47, .71, v))
    gradient = color(gradient, (.063, .034, .078), smooth(.72, 1, v))
    throat = smooth(.52, .68, v) * (1 - smooth(.85, 1, v))
    gradient = color(gradient, (.53, .27, .39), .30*pleats*throat)
    if level > 1:
        gradient = color(gradient, (.94, .70, .61), .43*fold)
    if level >= 4:
        gradient = color(gradient, (.90, .64, .55), .87*inner_ring)
        bumps = bumps + .15*inner_ring
    rings = (.5+.5*np.cos(v*TAU*10+.6*lobes))**8
    return gradient, bumps*(1-smooth(.12,.33,v))+.07*throat*(pleats+rings), .51-.14*lip


def shell(creature):
    level = creature.level
    rows, sides = SHELL_RINGS[level-1], SHELL_SIDES[level-1]
    coil, _, ring_v = shell_metrics(level)
    coil_u = coil / coil[-1]

    def fitted_position(row, angle, _v):
        x, y, z = shell_position(row, angle, level)
        # Tuck the low edge of the aperture into the foot without shifting its UVs.
        aperture = 1 - float(smooth(5, 11, row))
        lower_edge = float(smooth(.55, .90, sin(angle + pi)))
        return x, y, z + .006 * aperture * lower_edge

    def arc_uv(angle, length):
        row = length*(rows-1)
        low = min(int(row), rows-2)
        blend = row-low
        along = (1-blend)*coil_u[low]+blend*coil_u[low+1]
        ring = (1-blend)*ring_v[low]+blend*ring_v[low+1]
        s = angle*sides
        col = min(int(s), sides-1)
        around = ring[col] + (ring[col+1]-ring[col])*(s-col)
        return along, around

    creature.surface(SHELL_CHART, sides, rows,
                     fitted_position, "Shell", uv_map=arc_uv)


def body(creature):
    """Loft the foot, head, lips and inward throat as one continuous skin."""
    growth = creature.level - 1
    mount = creature.level == 5
    world = creature.level >= 4
    mouth_widen = MOUTH_WIDTH[growth]/BODY_SIZE[growth] - 1
    sections = list(spline([
        (-.207, .014, .003, .003), (-.188, .019, .026, .014),
        (-.149, .025, .042, .026), (-.100, .032, .052, .033),
        (-.047, .034, .057, .030), (.004, .038, .059, .032),
        (.048, .047, .057, .041), (.075, .054, .051, .043),
        (.097, .056, .049, .041), (.119, .055, .056, .046),
        (.144, .054, .068, .055), (.169, .053, .078, .060),
        (.185, .052, .082, .060), (.195, .053, .076, .054),
        (.182, .054, .061, .042), (.160, .055, .050, .035),
        (.137, .057, .039, .027), (.119, .059, .028, .019),
        (.105, .061, .019, .013), (.098, .061, .009, .006),
        (.095, .061, .0015, .0013),
    ], (3, 4, 4, 5, 6)[growth]))
    lip_names = [f"Lip.{i+1:02}" for i in range(8)]
    spine = chain_weights(("Spine.04", "Spine.03", "Spine.01", "Spine.02", "Head"),
                          (.116, .199, .282, .346), .039)

    def shape(row, a, v):
        y, z, width, height = sections[row]
        lip = float(band(.63, .14, v))
        inner = float(smooth(.69, .87, v))
        scallop = .052*lip*cos(7*a+.29) + .026*cos(2*a-.53)
        pleat = .012*inner*cos(17*a)
        foot = float(smooth(.008, .085, v)*(1-smooth(.28,.43,v)))
        skirt = .022*foot*float(band(-.39, .33, sin(a)))
        skirt *= 1+.25*cos(TAU*y/.048 + .65*cos(a))
        tail = -.008*float(band(.078, .081, v))
        if growth:
            aperture = float(band(.637, .15, v)*smooth(.43, .56, v))
            full_neck = float(band(.52, .13, v))
            width *= 1 + .055*growth*foot + mouth_widen*aperture + .026*growth*full_neck
            height *= 1 + ((.08, .19, .18, .36)[growth-1]*aperture +
                           .033*growth*full_neck)
            # Staggered, rounded folds behind the flared lip.
            for center, phase in lip_folds(creature.level):
                frill = float(band(center, .020, v)) * (.70 + .30*cos(9*a+phase))
                width += (.020 if world else .016)*frill
                height += (.013 if world else .011)*frill
            scallop += .021*growth*aperture*cos(7*a+.29)
            y += .010*growth*aperture
        if world:
            wave = cos(TAU*y/.056 + .65*cos(a))
            skirt += (.019+.005*wave)*foot*float(band(-.50, .31, sin(a)))
            width += .009*foot
            ring = (.012 if mount else .007)*float(band(INTAKE_RING, .018, v))
            width -= ring
            height -= ring*.65
            y += .006*float(band(.65, .081, v))
        if mount:
            shoulder = float(band(.37, .17, v))
            width += .024*foot + .011*shoulder
            height += .012*shoulder
            skirt *= 1.22
            y -= .025*(1-float(smooth(0, .19, v)))
            z += .023*float(smooth(.42, .61, v))
        vertical = z + height*sin(a)*(1+scallop+pleat)-.26*skirt
        if world:
            sole = float(smooth(.036, .105, v)*(1-smooth(.267, .354, v)))
            underside = float(smooth(.48, .92, -sin(a)))
            vertical = max(SOLE_Z, vertical-.040*sole*underside) if v < NECK else vertical+.011*lip
        return (tail + cos(a)*(width*(1+scallop+pleat)+skirt),
                y + lip*(.0033*cos(7*a+.29) + .008*sin(a)), vertical)

    def weights(v, u):
        if v < NECK:
            weights = spine(v, u)
            if world:
                underside = -sin(TAU*u)
                share = .92*float(smooth(.15, .70, underside)*(1-smooth(.30, .39, v)))
                for before, after in zip(FOOT_SECTIONS, FOOT_SECTIONS[1:]):
                    if v <= after[1] or after == FOOT_SECTIONS[-1]:
                        blend = float(smooth(before[1], after[1], v))
                        weights = {bone: weight*(1-share) for bone, weight in weights.items()}
                        weights.update({before[0]: share*(1-blend), after[0]: share*blend})
                        break
            return weights
        contact = float(band(.64, .128, v)*smooth(.42,.58,v))*.88
        throat = (1-contact)*float(smooth(.75, .98, v))
        head = (1-contact-throat)*(1-float(smooth(NECK, .57, v)))
        index = u*len(lip_names)
        nearest = int(index)
        blend = float(smooth(0, 1, index % 1))
        return {"Head": head, "Mouth": 1-contact-throat-head, "Throat": throat,
                lip_names[nearest]: contact*(1-blend),
                lip_names[(nearest+1)%len(lip_names)]: contact*blend}

    creature.surface(5, (42, 44, 48, 56, 60)[growth], len(sections), shape, weights)


def build(creature):
    growth = creature.level - 1
    mount = creature.level == 5
    world = creature.level >= 4
    size = BODY_SIZE[growth]
    flare = MOUTH_WIDTH[growth]/size
    b = creature.bone
    tube = creature.tube
    b("Grip", (0, 0, 0), (0, .065, 0), roll_up=(0, 0, 1))
    b("Spine.01", (0, -.024, .030), (0, .027, .038), "Grip", (0, 0, 1))
    b("Spine.02", (0, .027, .038), (0, .076, .057), "Spine.01", (0, 0, 1))
    b("Spine.03", (0, -.024, .030), (0, -.102, .016), "Spine.01", (0, 0, 1))
    b("Spine.04", (0, -.102, .016), (0, -.214 if mount else -.189, .013), "Spine.03", (0, 0, 1))
    b("Head", (0, .076, .057), (0, .134, .055), "Spine.02", (0, 0, 1))
    rise = .023 if mount else 0
    b("Mouth", (0, .097, .050+rise), (0, .177+.010*growth, .050+rise), "Head", (0, 0, 1))
    b("Throat", (0, .125, .058+rise), (0, .151, .058+rise), "Mouth", (0, 0, 1))
    setback = MOUNT_SHELL_SETBACK if mount else 0
    b("Shell", (0, -.066-setback, .073), (0, -.028-setback, .141), "Spine.01", (0, 0, 1))
    if world:
        for name, _, y, parent in FOOT_SECTIONS:
            b(name, (0, y, -.012), (0, y+.026, -.012), parent, (0, 0, 1))
    for i in range(8):
        a = TAU * i / 8
        lip = (.073*flare*cos(a), .179+.010*growth, .052+rise+.052*(1+.081*growth)*sin(a))
        b(f"Lip.{i+1:02}", lip, (lip[0], lip[1]+.017, lip[2]), "Mouth", (0, 0, 1))

    for side, suffix in ((1, "R"), (-1, "L")):
        start = (side*.034, .081, .081)
        joint = (side*.061, .090, .121)
        end = (side*.078, .109, .164)
        eye = (side*.079, .116, .170)
        stalk = b("Tentacle.Base." + suffix, start, joint, "Head", (0, 0, 1))
        tip = b("Tentacle.Tip." + suffix, joint, end, stalk, (0, 0, 1))
        blink = b("Blink." + suffix, eye, (eye[0], eye[1]+.028, eye[2]), tip, (0, 0, 1))
        tube(4, 16, [
            (*start, .021, .018), (side*.049, .083, .101, .016, .014),
            (*joint, .012, .011), (side*.070, .100, .145, .011, .010),
            (*end, .020, .017), (side*.079, .113, .167, .018, .016),
        ], chain_weights((stalk, tip), (.38,), .14), steps=3)
        creature.eye(eye, (.026, .028), tip, blink)
        tube(4, 13, [
            (side*.048, .103, .063, .014, .012), (side*.070, .119, .074, .013, .010),
            (side*.089, .140, .084, .010, .008), (side*.096, .162, .096, .004, .005),
            (side*.090, .172, .104, .0016, .0016),
        ], chain_weights(("Head", "Mouth"), (.57,), .29), steps=3, across=(0, 0, 1))
        tube(3, 10, [
            (side*.041, .067, .084, .006, .005), (side*.061, .059, .094, .012, .005),
            (side*.074, .033, .108, .012, .004), (side*.075, .009, .118, .004, .003),
        ], chain_weights(("Head", "Spine.02"), (.47,), .29), steps=2)

    shell(creature)
    body(creature)
    if mount:
        creature.rider_seat(3, (0, .104, .136), (.046, .034), "Spine.02")
    grip_width = .050*(1+.071*growth)
    creature.socket("Grip_L", (-grip_width, -.034, .013), "Spine.01")
    creature.socket("Grip_R", (grip_width, -.034, .013), "Spine.01")
    intake = (0, .234, .090) if mount else (0, .223, .064) if world else (0, .195+.010*growth, .053)
    creature.socket("MouthTip", intake, "Mouth")
    if growth:
        creature.rescale(size, -SOLE_Z*size if world else 0)


def pose(rotation=(0, 0, 0), translation=(0, 0, 0), scale=(1, 1, 1)):
    return rotation, translation, scale


def animate(rig, level):
    world = level >= 4
    motion = 3 if level == 5 else 1

    def muscles(openness, pulse, phase):
        poses = {
            "Spine.01": pose((1+openness*2, 0, 0), scale=(1+.028*openness, 1-.076*openness, 1-.055*openness)),
            "Spine.02": pose((-4*openness, 0, 0), (0, motion*-.012*openness, motion*.004*pulse)),
            "Spine.03": pose((-5*openness, 0, 1.5*pulse)),
            "Spine.04": pose((5*openness, 0, 3*pulse)),
            "Head": pose((2.5*openness, 0, 0), (0, motion*.011*openness, 0)),
            "Shell": pose((4*openness, 3*pulse, -2*openness)),
            "Mouth": pose((-1+4*openness, 0, 0), (0, motion*(.013*openness+.004*pulse), 0),
                          (.84+.18*openness, 1+.069*openness, .59+.45*openness)),
            "Throat": pose(translation=(0, motion*-.009*pulse, 0), scale=(1+.08*pulse, 1, 1+.13*pulse)),
        }
        for i in range(8):
            a = i * TAU / 8
            ripple = motion*(.0030*pulse + .0033*openness*sin(phase+a*2))
            poses[f"Lip.{i+1:02}"] = pose(
                (4*pulse*sin(a), 0, 4*pulse*cos(a)),
                (cos(a)*ripple, motion*.003*pulse*cos(phase-a), sin(a)*ripple))
        for sign, limb in ((1, "R"), (-1, "L")):
            poses["Tentacle.Base."+limb] = pose((9*openness, 2*pulse, sign*(5*openness + 2*pulse)))
            poses["Tentacle.Tip."+limb] = pose((-6*openness + 3*pulse, 0, 1.6*pulse))
        if world:
            for bone in ("Spine.01", "Spine.03", "Spine.04"):
                poses[bone] = pose()
            rotation, (x, y, _), scale = poses["Mouth"]
            poses["Mouth"] = pose(rotation, (x, y, motion*.027*openness), scale)
        return poses

    def idle(frame):
        t = TAU*(frame-1)/132
        blink = curve(frame, [(1, 0), (58, 0), (62, -120), (67, 0), (133, 0)])
        poses = muscles(.10, .22*sin(2*t), 0)
        if world:
            poses["Shell"] = pose((1.2*sin(t), 1.3*cos(t), 0))
        else:
            poses["Spine.01"] = pose((1.15*sin(t), 0, 0), scale=(1+.013*sin(t), 1, 1+.025*sin(t)))
            poses["Spine.04"] = pose((2.7*sin(t), 0, 4*sin(t)))
        for sign, limb in ((1, "R"), (-1, "L")):
            poses["Tentacle.Base."+limb] = pose((4*sin(t+sign*.45), 3*cos(t), sign*3*sin(t)))
            poses["Tentacle.Tip."+limb] = pose((2.5*cos(t), 0, 6*sin(t+sign*.36)))
            poses["Blink."+limb] = pose((blink, 0, 0))
        return poses

    def start(frame):
        openness = curve(frame, [(1, .10), (5, .04), (14, 1.16), (19, 1)])
        pulse = curve(frame, [(1, 0), (7, -.3), (14, .76), (19, 0)])
        return muscles(openness, pulse, 0)

    def loop(frame):
        phase = TAU * (frame-1) / 18
        return muscles(1+.105*sin(phase), .72*sin(phase), phase)

    def stop(frame):
        openness = curve(frame, [(1, 1), (6, .84), (12, .015), (21, .10)])
        pulse = curve(frame, [(1, 0), (9, -.85), (14, .25), (21, 0)])
        poses = muscles(openness, pulse, 0)
        rotation, translation, scale = poses["Mouth"]
        closure = curve(frame, [(1, 0), (7, 0), (12, 1), (21, 0)])
        compression = (.82, .86, .89, .91, .93)[level-1]
        poses["Mouth"] = pose(rotation, translation, (scale[0], scale[1], scale[2]*(1-compression*closure)))
        return poses

    def equip(frame):
        approach = motion*curve(frame, [(1, -.048), (11, .007), (20, 0)])
        tilt = curve(frame, [(1, -28), (11, 5), (20, 0)])
        poses = muscles(.10, tilt*.022, 0)
        poses["Spine.01"] = pose((tilt, -tilt*.2, 0), (0, 0, approach))
        poses["Shell"] = pose((-tilt*.4, tilt*.2, 0))
        return poses

    actions = {
        "Idle": make_action(rig, "Idle", 133, idle),
        "SuckStart": make_action(rig, "SuckStart", 19, start, (("MouthFullyOpen", 14),)),
        "SuckLoop": make_action(rig, "SuckLoop", 37, loop, (("PulsePeak", 6), ("PulsePeak", 24))),
        "SuckStop": make_action(rig, "SuckStop", 21, stop),
        "Equip": make_action(rig, "Equip", 20, equip),
    }
    if world:
        def glide(frame):
            t = TAU*((frame-1) % 48)/48
            sway = sin(t)
            poses = muscles(.10, .16*sin(2*t), t)
            # The foot wave travels tail to front. Only the upper body sways;
            # the sole bones stay level and shift the skirt in the ground plane.
            poses["Spine.02"] = pose((.9*sin(2*t), 0, 1.7*sway), (motion*.005*sway, 0, 0))
            poses["Head"] = pose((1.3*cos(t), 0, 2.3*sway))
            poses["Shell"] = pose((.8*cos(2*t), 3.2*sway, 1.7*sway))
            for i, (name, _, _, _) in enumerate(FOOT_SECTIONS):
                wave = t-i*TAU/len(FOOT_SECTIONS)
                poses[name] = pose(translation=(motion*.010*sin(wave), motion*.005*cos(wave), 0),
                                   scale=(1+.12*cos(wave), 1+.04*sin(wave), 1))
            return poses

        def swim(frame):
            t = TAU*((frame-1) % 42)/42
            poses = muscles(.03, .15*sin(t), t)
            poses["Spine.01"] = pose((4*sin(t), 0, 0), (0, 0, motion*(.031+.012*sin(t))))
            poses["Spine.02"] = pose((6*sin(t-.7), 0, 1.9*cos(t)))
            poses["Spine.03"] = pose((8+6*sin(t-1.4), 0, -4*cos(t)))
            poses["Spine.04"] = pose((12+8*sin(t-2.1), 0, -6*cos(t-.7)))
            for i, (name, _, _, _) in enumerate(FOOT_SECTIONS):
                wave = sin(t-i*.7)
                poses[name] = pose((0, 11*wave, 0), (0, 0, motion*(.025+.010*wave)), (.76, 1, .85))
            return poses

        actions["Walk"] = make_action(rig, "Walk", 49, glide, (("FootContact", 1),))
        actions["Swim"] = make_action(rig, "Swim", 43, swim)
    return actions


VIEWS = (
    ("Front", "Idle", 1, (.00, .87, .24), (0, .047, .102), .365),
    ("Side", "Idle", 1, (.93, .021, .24), (.014, -.012, .103), .50),
    ("Back", "Idle", 1, (.020, -.89, .32), (.017, -.020, .100), .387),
    ("ThreeQuarter", "Idle", 1, (.73, .63, .39), (.010, -.005, .102), .46),
    ("FirstPerson", "Idle", 1, (.336, -.357, .352), (.024, .023, .070), 38),
    ("Suck_14_Start", "SuckStart", 14, (.42, .75, .26), (.010, .042, .093), .43),
    ("Suck_06_Pulse", "SuckLoop", 6, (.42, .75, .26), (.010, .042, .093), .43),
    ("Suck_15_Recoil", "SuckLoop", 15, (.42, .75, .26), (.010, .042, .093), .43),
    ("Suck_12_Stop", "SuckStop", 12, (.42, .75, .26), (.010, .042, .093), .43),
    ("Mouth_Closeup", "SuckLoop", 6, (.31, .68, .213), (0, .168, .075), .245),
)

GROWTH_VIEWS = (
    ("FirstPerson", "Idle", 1, (.47, -.278, .413), (.029, .030, .081), 32),
    ("Suck_Open", "SuckStart", 14, (.42, .75, .26), (.010, .042, .093), .568),
)

WORLD_VIEWS = (
    ("Glide", "Walk", 13, (.76, .79, .38), (.054, .015, .211), 1.02),
    ("Suck_Open", "SuckStart", 14, (.44, .83, .36), (.036, .062, .224), 1.00),
)

MOUNT_VIEWS = (
    ("Walk_a", "Walk", 13, (4.6, 3.4, 2.25), (.13, .08, .89), 4.20),
    ("Walk_b", "Walk", 37, (4.6, 3.4, 2.25), (.13, .08, .89), 4.20),
    ("Suck_Open", "SuckStart", 14, (1.90, 4.9, 1.65), (.10, .42, .86), 3.95),
    ("Seat", "Idle", 1, (3.10, 3.45, 3.60), (.13, .10, .91), 4.30),
)
MOUNT_TARGET = (0, .13, .91)

if __name__ == "__main__":
    run("Creature_SuctionSnail", "Snail", build,
        lambda level: {SHELL_CHART: lambda u, v: shell_paint(u, v, level),
                       2: eye_paint, 3: gills, 4: feelers,
                       5: lambda u, v: body_paint(u, v, level), 6: eyelid},
        animate, VIEWS, (0, .004, .073), -.023,
        growth_views=GROWTH_VIEWS, lineup_scale=1.70, world_views=WORLD_VIEWS,
        world_lineup_scale=2.71, mount_views=MOUNT_VIEWS, mount_target=MOUNT_TARGET)
