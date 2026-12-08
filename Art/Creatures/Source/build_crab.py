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
from mathutils import Euler, Matrix, Vector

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


def worn_blade(u, v, inside, teeth):
    base, relief, roughness = blade_paint(u, v, inside, teeth)
    scuffs = flecks(u, v, 39, 26, .66)
    wear = smooth(.72, .98, v + .019*np.sin(7*TAU*u))
    base = color(base, (.47, .28, .23), wear*(.55 + .15*scuffs))
    return base, relief + .17*wear*scuffs, roughness + .24*wear


def foot_paint(u, v):
    stipple = flecks(u, v, 28, 12, .76)
    pads = smooth(.08, .95, .5 + .5*np.sin(TAU*u))
    base = color((.32, .15, .19), (.88, .45, .26), pads)
    return color(base, (.96, .64, .39), .28*stipple), .18*stipple, .66


def charts(level):
    if level in (2, 3):
        return None
    paint = worn_blade if level >= 4 else blade_paint
    tiles = {0: carapace, 1: underside, 2: eye_paint, 3: legs, 4: sockets,
             5: lambda u, v: paint(u, v, 1, LOWER_TEETH), 6: eyelid, 7: mouth_paint,
             8: lambda u, v: paint(u, v, -1, UPPER_TEETH)}
    if level >= 4:
        tiles[9] = foot_paint
    return tiles


DIG_WRIST = (.131, .183, .017)
DIG_SCALE = 1.60
SMALL_SCALE = .57 * 1.30
FIXED_TIP = (.003, .157, -.004)
SHOVEL_TIP = (.003, .157, -.045)
RIDE_TIP = (.003, .157, -.050)
BODY_SIZE = (1, 1.10, 1.18, 1.74, 5.0)
WRIST_SPREAD = (0, .018, .037, .045, .076)
SHELL_SPINES = ((), (.45, pi-.45), (.38, .79, pi-.79, pi-.38),
                (.35, .72, pi-.72, pi-.35, 3.68, 5.75), ())
WALK_TRIPODS = (('Leg1.R', 'Leg2.L', 'Leg3.R'), ('Leg1.L', 'Leg2.R', 'Leg3.L'))
PAD_HEIGHT = .009
SOLE_Z = -.056


def claw_dimensions(level, side):
    """Measure pincer growth from the wrist, independently of body growth."""
    wide = side == 1
    if level == 5:
        return ((.198, .225, .135), 2.30) if wide else ((-.194, .184, .119), 1.76)
    wrist = DIG_WRIST if wide else (-.131, .149, .035)
    spread = WRIST_SPREAD[level-1]
    advance = (0, .009, .018, .022)[level-1]
    if level > 1:
        wrist = (wrist[0] + side*spread, wrist[1] + advance, wrist[2])
    if level == 4:
        wrist = (wrist[0], wrist[1], wrist[2]+.057)
    scale = (DIG_SCALE * (1, 1.25, 1.50, 1.85)[level-1] if wide
             else SMALL_SCALE * (1, 1.15, 1.30, 1.86)[level-1])
    return wrist, scale / BODY_SIZE[level-1]


def claw_frame(wrist, side, world=False, mount=False):
    forward = Vector((side*.20, .999, .064) if mount else
                     (0, .999, .045) if world else (0, .987, -.16)).normalized()
    jaw_up = Vector((side*.10, 0, .995) if world else (side*.70, .115, .706)).normalized()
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
    mount = creature.level == 5
    world = creature.level >= 4
    if world and wide:
        lower = [
            (-.008, 0, 0, .021, .021), (.009, 0, .003, .037, .028),
            (.030, 0, .006, .049, .039), (.052, -.004, -.003, .055, .040),
            (.076, -.006, -.020, .058, .032), (.099, -.007, -.034, .058, .026),
            (.123, -.006, -.036, .054, .022), (.141, -.004, -.037, .046, .016),
            (.153, .001, -.042, .033, .009),
            (SHOVEL_TIP[1], SHOVEL_TIP[0], -.041, .022, .004),
        ]
        upper[1:4] = [(.051, .001, .030, .033, .025), (.070, .001, .039, .034, .023),
                      (.092, .001, .031, .030, .019)]
        upper[5:] = [(.133, .003, .001, .018, .012), (.149, .004, -.014, .014, .009),
                     (.155, .004, -.023, .009, .004)]
    elif world:
        lower[5:9] = [(.094, -.012, -.030, .025, .022), (.116, -.009, -.036, .018, .018),
                      (.138, -.003, -.026, .012, .013), (.152, .002, -.011, .006, .007)]
    if mount and wide:
        lower = [
            (-.010, 0, 0, .027, .025), (.010, 0, .003, .043, .036),
            (.030, 0, .003, .059, .049), (.052, -.004, -.010, .066, .047),
            (.076, -.006, -.039, .071, .035), (.099, -.007, -.061, .073, .028),
            (.123, -.006, -.066, .068, .024), (.141, -.004, -.068, .060, .017),
            (.153, .001, -.070, .049, .010), (.157, .003, -.065, .035, .005),
        ]
        upper[1:4] = [(.051, .001, .034, .041, .032), (.070, .001, .041, .042, .026),
                      (.092, .001, .027, .036, .022)]
        upper[5:] = [(.133, .003, -.011, .026, .016), (.149, .004, -.032, .019, .013),
                     (.155, .004, -.047, .013, .008)]
    elif mount:
        lower = [(y, x, z, 1.22*w, 1.19*h) for y, x, z, w, h in lower]
        upper = [(y, x, z, 1.23*w, 1.20*h) for y, x, z, w, h in upper]
    growth = creature.level - 1
    for sections, bone, inside in ((lower, scoop, 1), (upper, hinge, -1)):
        steps = (3 if wide else 2) + growth
        rings = list(spline(sections, steps))
        teeth = LOWER_TEETH if inside == 1 else UPPER_TEETH
        if growth:
            extra = (.88, .94) if inside == 1 else (.82, .90)
            teeth += extra[:growth]

        def shape(row, a, v):
            y, x, z, width, thickness = rings[row]
            cross = cos(a)
            face = max(0, inside*sin(a))
            cup = .007*float(band(.67, .20, v))*(1-cross*cross)*face**2
            nubs = sum(float(band(t, .046 + .003*growth, v)) for t in teeth)
            rim = float(band(.54, .35, inside*sin(a)))
            bump = nubs*rim*.012
            if growth:
                # Thicken the propodus under the hinge and cup the cutting edge.
                palm = float(band(.35, .30, v))
                edge = float(band(.65, .21, v))
                strength = growth * (1 if wide else .52)
                width *= 1 + strength*(.10*palm + .13*edge)
                if inside == 1:
                    depth = (.005 if world else .012)*strength*palm
                    z -= depth/2
                    thickness += depth/2
                    cup += .006*strength*edge*face**3
                bump *= 1 + .27*strength
            if world and wide and inside == 1:
                scoop_edge = float(smooth(.38, .62, v))
                cup += (.029 if mount else .021)*scoop_edge*(1-cross*cross)*face**2
                y -= .013*scoop_edge*cross**4
            if world:
                # Preserve wall thickness even at the thin cutting lip.
                cup = min(cup, 1.25*thickness*face)
                bump *= .62
            if mount:
                return chela_point(frame, scale, x+.83*(width+.26*bump)*cross, y,
                                   .72*(z+thickness*sin(a)+inside*(bump-cup)))
            return chela_point(frame, scale, x+(width+.26*bump)*cross, y,
                               z+thickness*sin(a)+inside*(bump-cup))

        sides = (24 if inside == 1 else 22) if wide else (16 if inside == 1 else 14)
        creature.surface(5 if inside == 1 else 8, sides, len(rings), shape, bone)


def walking_leg(creature, side, suffix, index, breadth):
    mount = creature.level == 5
    front = index / 3
    hip = Vector((side*(.114-.018*front**3)*breadth, .062-.114*front, .032))
    knee = Vector((side*(.196-.022*front**2), .083-.146*front, .029+.014*sin(index)))
    pad = Vector((side*(.235-.020*front), .077-.178*front, SOLE_Z+PAD_HEIGHT))
    if index == 3:
        # The rear pair tuck behind the six walking legs and paddle during Swim.
        knee = Vector((side*.143, -.086, .023))
        pad = Vector((side*.152, -.117, -.017))
    if mount:
        hip.x *= 1.13
        knee.x *= 1.34
        knee.z += .014
        pad.x *= 1.32
        pad.y *= 1.22
    key = f"Leg{index+1}"
    upper = creature.bone(f"{key}.Upper.{suffix}", hip, knee, "Body", (0, 0, 1))
    lower = creature.bone(f"{key}.Lower.{suffix}", knee, pad, upper, (0, 0, 1))
    foot = creature.bone(f"{key}.Foot.{suffix}", pad, pad + Vector((0, .028, 0)), lower, (0, 0, 1))
    mid = hip.lerp(knee, .45)
    shin = knee.lerp(pad, .58)
    sections = [(*hip, .017, .016), (*mid, .022, .021), (*knee, .018, .017),
                (*shin, .015, .012), (*pad, .010, .009)]
    if mount:
        sections = [(x, y, z, 1.42*w, 1.38*h) for x, y, z, w, h in sections]
    creature.tube(3, 16 if mount else 14, sections,
                  chain_weights((upper, lower), (.50,), .16), steps=3, across=(0, 1, 0))
    pad_width = .019 if index < 3 else .013
    sections = list(spline([(-.022, .003, .003), (-.016, pad_width*.80, .007),
                           (-.005, pad_width, PAD_HEIGHT), (.010, pad_width*.97, PAD_HEIGHT),
                           (.020, pad_width*.71, .006), (.025, .002, .002)], 2))

    def shape(row, angle, _v):
        y, width, height = sections[row]
        if mount:
            y *= 1.25
            width *= 1.42
        return (pad.x + width*cos(angle), pad.y + y,
                pad.z + max(-PAD_HEIGHT, height*sin(angle)))

    creature.surface(9, 16, len(sections), shape, foot)


def build(creature):
    level = creature.level
    growth = level - 1
    mount = level == 5
    world = level >= 4
    breadth = (1, 1.015, 1.045, 1.04, 1.24)[growth]
    b = creature.bone
    tube = creature.tube
    b("Grip", (0, 0, 0), (0, .075, 0), roll_up=(0, 0, 1))
    b("Body", (0, .014, .046), (0, .104, .046), "Grip", (0, 0, 1))
    shell_sections = list(spline([
        (.025, .072, .060), (.033, .111, .074), (.047, .138, .086),
        (.056, .144, .091), (.067, .136, .086), (.074, .138, .084),
        (.090, .129, .081), (.109, .111, .072), (.124, .081, .055),
        (.135, .040, .033), (.139, .0015, .0015),
    ], 3 + growth))

    def shell(row, a, v):
        z, x, y = shell_sections[row]
        flank = .022 * cos(6 * a) + .015 * sin(10 * a)
        dome = (.0025 * cos(7 * a + v * 2) + .0023 * sum(
            float(band(c + .019 * cos(6*a), .032, v)) for c in (.57, .71))) * sin(pi*v)
        dome *= 1 - float(smooth(.72, .96, v))
        rim = float(band(.31, .08, v))
        lobes = sum(float(band(c, .12, a)) for c in (1.19, 1.57, 1.95))
        flare = 1 + flank + .018*rim*cos(a)**4
        if growth:
            # Rolled edge over the softer belly, then overlapping dorsal scutes.
            edge = float(band(.32 + .014*cos(6*a), .043, v))
            flare += (.052 + .010*growth)*edge
            dome += .0045*edge
            if level >= 3:
                for seam in ((.43, .54, .64, .74, .84) if mount else (.51, .65, .78)):
                    s = seam + .027*cos(2*a) + .013*cos(7*a)
                    plate = float(smooth(s-.088, s-.014, v)*(1-smooth(s, s+.036, v)))
                    dome += (.013 if mount else .009)*plate
                    flare += .047*plate
                crest = max(0, -sin(a))**5 * float(band(.73, .16, v))
                dome += .011*crest
            if world:
                armour = float(band(.29+.018*cos(4*a), .064, v))
                flare += .034*armour
                dome += .008*armour + .012*max(0, -sin(a))**4*float(band(.77, .13, v))
            x *= breadth
            y *= 1 + .018*growth
        px = x*cos(a)*flare
        py = .024 + y*sin(a)*flare - .014*v + .014*rim*lobes
        pz = z+dome+.0045*rim*lobes
        if mount:
            # Leave the central cap low while the scutes rise around the rider.
            centre = float(smooth(.75, .96, v))
            pz = pz*(1-centre) + .144*centre
        return px, py, pz

    creature.surface(0, 48, len(shell_sections), shell, "Body")
    if mount:
        seat = (0, .002, .160)
        creature.rider_seat(1, seat, (.059, .063), "Body")
    belly = [
        (0, -.055, .028, .034, .009), (0, -.034, .023, .095, .018),
        (0, .016, .020, .126, .025), (0, .067, .023, .108, .022),
        (0, .099, .037, .069, .015), (0, .105, .043, .023, .008),
    ]
    tube(1, 20, [(x, y, z, w*breadth, h) for x, y, z, w, h in belly], "Body", steps=2)

    for angle in SHELL_SPINES[growth]:
        row = round(.49*(len(shell_sections)-1))
        x, y, z = shell(row, angle, row/(len(shell_sections)-1))
        length = .021 if level == 2 else .019 if world else .034
        width = .012 if level == 2 else .017 if world else .014
        direction = Vector((.50*cos(angle), .37*sin(angle), .78))
        root = Vector((x, y, z-.007))
        tube(0, 12, [(*root, width, width*.84),
                     (*(root+direction*length*.55), width*.82, width*.72),
                     (*(root+direction*length), width*.35, width*.34),
                     (*(root+direction*length*1.08), .0015, .0014)],
             "Body", steps=3, across=(0, 1, 0))

    for side, suffix in ((1, "R"), (-1, "L")):
        base = (side * .062, .070, .086)
        tip = (side * .081, .102, .150)
        eye = (side * .086, .114, .164)
        if mount:
            base = (side*.066, .070, .100)
            tip = (side*.085, .104, .207)
            eye = (side*.088, .116, .221)
        stalk = b("Stalk." + suffix, base, tip, "Body", (0, 0, 1))
        blink = b("Blink." + suffix, eye, (eye[0], eye[1] + .026, eye[2]), stalk, (0, 0, 1))
        stalk_sections = [
            (*base, .019, .016), (side*.073, .083, .106, .014, .012),
            (side*.079, .091, .135, .011, .010), (*tip, .020, .016),
            (side*.086, .109, .158, .023, .021),
        ]
        if mount:
            stalk_sections[1] = (side*.075, .083, .138, .014, .012)
            stalk_sections[2] = (side*.081, .093, .174, .011, .010)
            stalk_sections[-1] = (eye[0], .111, .215, .023, .021)
        tube(4, 16, stalk_sections, stalk, steps=3)
        creature.eye(eye, (.025, .027), stalk, blink)

        for i in range(4):
            if world:
                walking_leg(creature, side, suffix, i, breadth)
                continue
            front = i / 3
            hip = (side*(.113 - .018*front**3)*breadth, .056 - .103*front, .033)
            knee = (side*(.179 - .020*front**2 + .006*growth), .068 - .135*front, .005 + .014*sin(i))
            tip = (side*(.213 - .028*front + .010*growth), .047 - .150*front, -.046 + .010*front)
            upper = b(f"Leg{i+1}.Upper.{suffix}", hip, knee, "Body", (0, 0, 1))
            lower = b(f"Leg{i+1}.Lower.{suffix}", knee, tip, upper, (0, 0, 1))
            leg = [
                (*hip, .014, .014), (side*(abs(hip[0])+.027), hip[1]+.008, .029, .016, .014),
                (*knee, .0135, .013), (knee[0]+side*.022, knee[1]-.002, knee[2]-.017, .013, .010),
                (tip[0]+side*.004, tip[1]+.007, tip[2]+.012, .008, .007),
                (*tip, .0025, .0025),
            ]
            tube(3, 11, [(x, y, z, w*(1+.085*growth), h*(1+.085*growth)) for x, y, z, w, h in leg],
                 chain_weights((upper, lower), (.40,), .12), steps=2, across=(0, 1, 0))

        wide = side == 1
        shoulder = (side * .091, .082, .033)
        elbow = (side * ((.155 if wide else .131) + .012*growth), .122, .024)
        wrist, size = claw_dimensions(level, side)
        wrist_scale = (1 if wide else .57) * (1+.085*growth)
        frame = claw_frame(wrist, side, world, mount)
        end = chela_point(frame, wrist_scale, 0, .085, 0)
        pivot = chela_point(frame, size, 0, .047, .02448 if mount else .030)
        arm = b("Arm." + suffix, shoulder, elbow, "Body", (0, 0, 1))
        wrist_bone = b("Wrist." + suffix, elbow, wrist, arm, (0, 0, 1))
        scoop = b("Scoop." + suffix, wrist, end, wrist_bone, frame[3])
        hinge = b("Hinge." + suffix, pivot, pivot + .040*frame[2], scoop, frame[3])
        sections = [
            (*shoulder, .020, .019), (side*.125, .099, .041, .024, .022),
            (*elbow, .020, .018),
            (side*((.145 if wide else .137) + WRIST_SPREAD[growth]), wrist[1]-.019, wrist[2]+.007,
             .027*wrist_scale, .023*wrist_scale),
            (wrist[0]+side*.001, wrist[1]-.008, wrist[2]+.003, .023*wrist_scale, .020*wrist_scale),
            (*wrist, .015*wrist_scale, .014*wrist_scale),
        ]
        if mount:
            sections[1] = (side*.142, .101, .049, .032, .028)
            sections = [(x, y, z, 1.28*w, 1.30*h) for x, y, z, w, h in sections]
        tube(3, 16, sections, chain_weights((arm, wrist_bone, scoop), (.43, .94), .085), steps=3)
        build_chela(creature, frame, size, scoop, hinge, wide)

        # Small palps tuck against the cheeks and frame the mouth.
        tube(4, 10, [(side*.034, .091, .043, .008, .007),
                     (side*.032, .101, .037, .007, .005),
                     (side*.020, .107, .035, .004, .003),
                     (side*.013, .108, .038, .002, .002)], "Body", steps=2)
    tube(7, 10, [(-.025, .111, .048, .0009, .001), (-.016, .112, .044, .0016, .0025),
                 (0, .114, .042, .0014, .0032), (.016, .112, .044, .0016, .0025),
                 (.025, .111, .048, .0009, .001)], "Body", steps=3, across=(0, 1, 0))
    creature.socket("Grip_L", (-.062*breadth, -.025-.003*growth, .010), "Body")
    creature.socket("Grip_R", (.062*breadth, -.025-.003*growth, .010), "Body")
    wrist, size = claw_dimensions(level, 1)
    frame = claw_frame(wrist, 1, world, mount)
    tip = RIDE_TIP if mount else SHOVEL_TIP if world else FIXED_TIP
    creature.socket("ClawTip", chela_point(frame, size, *tip), "Scoop.R", frame[2], frame[3])
    if growth:
        size = BODY_SIZE[growth]
        creature.rescale(size, -SOLE_Z*size if world else 0)


def pose(rotation=(0, 0, 0), translation=(0, 0, 0), scale=(1, 1, 1)):
    return rotation, translation, scale


def plant_legs(rig):
    """Solve the six walking chains against world-space pad targets."""
    body = rig.data.bones["Body"].matrix_local
    legs = {}
    for tripod in WALK_TRIPODS:
        for leg in tripod:
            joint, side = leg.split(".")
            names = [f"{joint}.{part}.{side}" for part in ("Upper", "Lower", "Foot")]
            upper, lower, foot = (rig.data.bones[name] for name in names)
            legs[leg] = (names, upper.length, lower.length, foot.head_local,
                         foot.matrix_local.to_quaternion(),
                         body.inverted() @ upper.matrix_local,
                         upper.matrix_local.inverted() @ lower.matrix_local,
                         lower.matrix_local.inverted() @ foot.matrix_local)

    def solve(poses, steps):
        rotation, position, _ = poses["Body"]
        tilt = Euler(tuple(angle*pi/180 for angle in rotation)).to_quaternion()
        torso = body @ Matrix.LocRotScale(Vector(position), tilt, None)
        poses["Body"] = pose(rotation, position)
        for leg, (stride, lift) in steps.items():
            names, thigh, shin, pad, flat, hip_matrix, knee_matrix, ankle_matrix = legs[leg]
            upper = torso @ hip_matrix
            hip = upper.translation
            goal = pad + Vector((stride, 0, lift))
            axis = (goal-hip).normalized()
            reach = min((goal-hip).length, thigh+shin-.00001)
            along = (thigh*thigh - shin*shin + reach*reach) / (2*reach)
            bent = upper.to_3x3().col[1]
            pole = (bent-axis*bent.dot(axis)).normalized()
            knee = hip + along*axis + (max(0, thigh*thigh-along*along)**.5)*pole

            def align(name, matrix, target):
                rest = matrix.to_quaternion()
                swing = matrix.to_3x3().col[1].rotation_difference(target-matrix.translation)
                local = rest.inverted() @ swing @ rest
                poses[name] = pose(tuple(angle*180/pi for angle in local.to_euler()))
                return matrix @ local.to_matrix().to_4x4()

            upper = align(names[0], upper, knee)
            lower = align(names[1], upper @ knee_matrix, goal)
            ankle = (lower @ ankle_matrix).to_quaternion()
            poses[names[2]] = pose(tuple(angle*180/pi for angle in (ankle.inverted() @ flat).to_euler()))
        return poses

    return solve


def animate(rig, level):
    mount = level == 5
    world = level >= 4
    motion = 2.5 if mount else 1
    if world:
        plant = plant_legs(rig)
        standing = dict.fromkeys(WALK_TRIPODS[0] + WALK_TRIPODS[1], (0, 0))

    def idle(frame):
        t = TAU * (frame-1) / 120
        gaze = 7*sin(t) - 3*sin(2*t)
        blink = curve(frame, [(1, 0), (55, 0), (58, -120), (62, 0), (121, 0)])
        poses = {"Body": pose((1.2*sin(t), 0, 0), scale=(1+.009*sin(t), 1, 1+.019*sin(t)))}
        for sign, suffix in ((1, "R"), (-1, "L")):
            poses["Stalk." + suffix] = pose((3*sin(t+sign*.4), sign*3*cos(t), gaze))
            poses["Blink." + suffix] = pose((blink, 0, 0))
            opening = (13 if mount else 19) if suffix == "R" else 13
            poses["Hinge." + suffix] = pose((opening + 3*sin(2*t + sign*.7), 0, 0))
            for i in range(4):
                twitch = 1.65*sin(2*t+i*.8)*sin(t)**4
                poses[f"Leg{i+1}.Lower.{suffix}"] = pose((twitch, 0, sign*twitch))
        return plant(poses, standing) if world else poses

    def dig(frame, hold):
        end = 21 if hold else 29
        open_frame, contact, shut, lift = (5, 9, 11, 15) if hold else (7, 12, 15, 22)
        e = lambda values: curve(frame, list(zip((1, open_frame, contact, shut, lift, end), values)))
        pitch = e((0, 10, -31, -34, 17, 0))
        pinch = e((19, 61, 52, -3, 9, 19))
        weight_shift = motion*e((0, 0, -.004, -.009, -.006, 0))
        poses = {
            "Body": pose((e((0, 4, -8, -9, -4, 0)), e((0, 0, -2, -3, -5, 0)), 0),
                         (weight_shift, motion*e((0, 0, .004, .003, -.008, 0)), weight_shift)),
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
        if world:
            poses["Arm.R"] = pose((e((0, 16, 14, 14, 22, 0)), 0, e((0, -4, 3, 3, -4, 0))))
            poses["Wrist.R"] = pose((e((0, 9, 3, 3, 7, 0)), 0, 0))
            poses["Scoop.R"] = pose((e((0, 10, -9, -6, 8, 0)), 0, 0))
            poses["Hinge.R"] = pose((e((19, 46, 37, -5, 9, 19)), 0, 0))
            if mount:
                poses["Scoop.R"] = pose((e((0, 13, -12.4, -10.5, 13, 0)), 0, 0))
                poses["Hinge.R"] = pose((e((13, 46, 37, -5, 9, 13)), 0, 0))
            return plant(poses, standing)
        return poses

    def equip(frame):
        spread = curve(frame, [(1, 1), (9, -.18), (17, 0)])
        approach = motion*curve(frame, [(1, -.038), (10, .006), (17, 0)])
        return {
            "Body": pose((-25*spread, 8*spread, 0), (0, 0, approach)),
            "Hinge.R": pose((6 + 24*spread, 0, 0)),
            "Wrist.R": pose((-22*spread, 0, 0)),
            "Stalk.R": pose((18*spread, 0, -8*spread)),
            "Stalk.L": pose((18*spread, 0, 8*spread)),
            **{f"Leg{i}.Lower.{suffix}": pose((40 * spread, 0, 0))
               for i in range(1, 5) for suffix in ("L", "R")},
        }

    actions = {
        "Idle": make_action(rig, "Idle", 121, idle),
        "DigStrike": make_action(rig, "DigStrike", 29, lambda f: dig(f, False), (("SandContact", 12),)),
        "DigHold": make_action(rig, "DigHold", 21, lambda f: dig(f, True), (("SandContact", 9),)),
        "Equip": make_action(rig, "Equip", 17, equip),
    }
    if world:
        def walk(frame):
            progress = (frame-1) % 30 / 30
            cycle = TAU*progress
            poses = {"Body": pose((.9*cos(cycle), 1.6*sin(cycle), 2.1*sin(cycle)),
                                  (motion*.009*sin(cycle), 0, motion*.006*(1-cos(2*cycle))))}
            for side, sign in (("R", 1), ("L", -1)):
                poses["Arm."+side] = pose((5+3*cos(cycle*2+sign*.9), 0, -sign*4))
                poses["Hinge."+side] = pose((15+3*sin(cycle+sign), 0, 0))
                poses["Stalk."+side] = pose((-1.6*sin(cycle), 0, -6+2*cos(cycle+sign)))
            steps = {}
            for index, tripod in enumerate(WALK_TRIPODS):
                phase = ((frame-1 + index*15) % 30)
                if phase <= 17:
                    stride, lift = .031*cos(pi*phase/17), 0
                else:
                    swing = pi*(phase-17)/13
                    stride, lift = -.031*cos(swing), .055*sin(swing)**2
                steps.update(dict.fromkeys(tripod, (motion*stride, motion*lift)))
            return plant(poses, steps)

        def swim(frame):
            t = TAU*((frame-1) % 36)/36
            poses = {"Body": pose((7+3*sin(t), 2.7*sin(t), 0), (0, 0, motion*(.024+.012*sin(t))))}
            for side, sign in (("R", 1), ("L", -1)):
                poses["Arm."+side] = pose((15, 0, sign*9))
                poses["Hinge."+side] = pose((6, 0, 0))
                poses["Stalk."+side] = pose((-8+2*sin(t+sign), 0, 0))
                for i in range(1, 5):
                    paddle = sin(t+i*.73+sign*.65)
                    poses[f"Leg{i}.Upper.{side}"] = pose((14+7*paddle, 0, -sign*(8+7*paddle)))
                    poses[f"Leg{i}.Lower.{side}"] = pose((38+10*paddle, 0, -sign*9))
                    poses[f"Leg{i}.Foot.{side}"] = pose((11*paddle, 0, 0))
            return poses

        actions["Walk"] = make_action(rig, "Walk", 31, walk, (
            ("TripodAPlant", 1), ("TripodBRelease", 3), ("TripodBPlant", 16),
            ("TripodARelease", 18), ("TripodAPlant", 31)))
        actions["Swim"] = make_action(rig, "Swim", 37, swim)
    return actions


def dig_review(rig, mesh, floor, actions, level):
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
    wrist, scale = claw_dimensions(level, 1)
    scale *= BODY_SIZE[level-1]
    frame = claw_frame(tuple(v*BODY_SIZE[level-1] for v in wrist), 1)
    for _ in range(520):
        angle = rng.uniform(0, TAU)
        radius = rng.random() ** .52
        y = .104 + .022*radius*sin(angle)
        x = -.007 + .020*radius*cos(angle)
        z = -.009 + .019*(1-radius**2) - rng.uniform(0, .008)
        size = rng.uniform(.0010, .0025) * scale
        bmesh.ops.create_icosphere(grains, subdivisions=1, radius=size,
                                  matrix=Matrix.Translation(chela_point(frame, scale, x, y, z)))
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

GROWTH_VIEWS = (
    ("FirstPerson", "Idle", 1, (.203, -.334, .460), (.047, .139, .057), 24),
    ("Dig_Contact", "DigStrike", 12, (-.458, .838, .335), (.056, .208, -.060), .93),
)

WORLD_VIEWS = (
    ("Walk_a", "Walk", 9, (.94, .78, .47), (.037, .245, .17), 1.15),
    ("Walk_b", "Walk", 24, (.94, .78, .47), (.037, .245, .17), 1.15),
    ("Dig_Contact", "DigStrike", 12, (-.53, .98, .42), (.082, .239, .13), 1.33),
)

MOUNT_VIEWS = (
    ("Walk_a", "Walk", 9, (-3.42, 4.76, 2.25), (.18, 1.17, .63), 5.15),
    ("Walk_b", "Walk", 24, (-3.42, 4.76, 2.25), (.18, 1.17, .63), 5.15),
    ("Dig_Contact", "DigStrike", 12, (4.8, 3.65, 1.80), (.19, 1.15, .53), 4.45),
    ("Seat", "Idle", 1, (-2.45, 3.24, 3.8), (.15, 1.02, .82), 5.10),
)
MOUNT_TARGET = (0, .72, .54)

if __name__ == "__main__":
    run("Creature_DiggerCrab", "Crab", build, charts,
        animate, VIEWS, (0, .067, .035), -.065,
        growth_views=GROWTH_VIEWS, lineup_scale=2.30, world_views=WORLD_VIEWS,
        world_lineup_scale=3.65, mount_views=MOUNT_VIEWS, mount_target=MOUNT_TARGET,
        review=dig_review)
