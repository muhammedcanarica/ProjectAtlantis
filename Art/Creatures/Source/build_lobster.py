"""ATL-C05-A lobster, from hand-held hatchling to mounted digging giant."""

from math import cos, pi, sin, sqrt
from pathlib import Path
import sys

sys.dont_write_bytecode = True
sys.path.insert(0, str(Path(__file__).resolve().parent))

from mathutils import Vector
import numpy as np

from creature_pipeline import TAU, band, chain_weights, color, curve, eye_paint, flecks, smooth, spline
from build_octopus import (
    GAITS, UP, add_chain, blink_pose, chain_solver, dish, ellipsoid, eye,
    gait_specs, gait_timing, local_transform, pose, run, step_target, with_tip,
)

SPECIES = "Lobster"
LENGTHS = (.50, .62, .75, 1.60, 5.50)
CRUSHER = (.265, .300, .338, .391, .443)
CUTTER = (.230, .267, .301, .354, .404)
ANTENNA = (1.34, 1.26, 1.19, 1.10, .99)
COLORS = (
    ((.25, .49, .59), (.81, .53, .38), (.44, .72, .68)),
    ((.24, .45, .56), (.83, .49, .33), (.38, .73, .68)),
    ((.22, .41, .54), (.86, .46, .30), (.33, .70, .68)),
    ((.18, .37, .47), (.88, .46, .29), (.30, .70, .66)),
    ((.14, .30, .44), (.92, .46, .29), (.27, .68, .66)),
)
CLIPS = {
    "Idle": (121, True, {}, ()),
    "Wait": (109, True, {}, ()),
    "Equip": (25, False, {}, ()),
    "DigStrike": (53, False, {24: (1,)}, ()),
    "DigHold": (45, True, {20: (1,)}, ()),
    "DualDig": (55, True, {25: (1, 2)}, ()),
    "Transfer": (58, False, {}, (26, 35, 45)),
    "Swim": (55, True, {}, ()),
}


def clip_spec(level):
    return {k: v for k, v in CLIPS.items() if level >= 4 or k != "Swim"} | gait_specs(SPECIES, level)


def palette(level):
    navy, coral, jade = COLORS[level-1]
    intensity = .42+.13*(level-1)

    def shell(u, v):
        bands = band(.34+.07*np.cos(TAU*u*2), .021, v)+band(.75+.045*np.cos(TAU*u*4), .036, v)
        spots = flecks(u, v, 18, 18, .66)
        glow = .5+.5*np.sin(TAU*u)
        base = color(navy, jade, .27*glow + .38*intensity*bands)
        base = color(base, coral, intensity*spots*.74)
        return base, .096*spots+.105*bands, .60-.17*glow+.11*spots

    def tail(u, v):
        ridges = band(.73, .078, v)+.50*band(.23, .048, v)
        spots = flecks(u, v, 13, 4, .74)
        base = color(navy, jade, (.23+.34*intensity)*ridges + .41*band(.25, .24, u))
        base = color(base, coral, intensity*(.53*spots+.37*band(.87, .08, v)))
        return base, .10*ridges+.06*spots, .53+.085*spots

    def claw(u, v):
        heat = smooth(.42, .94, v)
        freckles = flecks(u, v, 10, 11, .92)
        seam = band(.44+.050*np.cos(TAU*u*2), .026, v)
        base = color(navy, coral, .08+.78*heat+.10*seam)
        base = color(base, jade, intensity*freckles*(.80-.30*heat))
        base = color(base, (.94, .72, .47), band(.92, .19, v)*.28)
        return base, .10*freckles+.078*seam, .55+.065*freckles

    def fan(u, v):
        ribs = band(0, .31, np.sin(TAU*(4*u+.25*v)))
        fade = smooth(.40, 1.0, v)
        base = color(navy, jade, .19+.36*fade+.17*ribs)
        return color(base, coral, intensity*band(.83, .14, v)*(.42+.28*ribs)), .11*ribs, .58-.08*ribs

    def joint(u, v):
        edge = band(.22, .15, v)+.67*band(.86, .17, v)
        ribs = band(0, .36, np.sin(TAU*(3*u+.15*v)))
        base = color(navy, jade, .19+.36*edge+.16*ribs)
        return color(base, coral, intensity*edge*.57), .10*edge+.05*ribs, .56

    def saddle(u, v):
        lines = .5+.5*np.cos(TAU*u*11+v*11)
        base = color(navy, jade, .45+.34*band(.78, .25, v))
        base = color(base, (.65, .70, .53), lines*.18+band(.59, .08, v)*.22)
        return base, .10*lines, .62

    def feeler(u, v):
        joints = band(0, .55, np.sin(pi*(v*12+u*.6)))
        base = color(navy, coral, .30+.53*v+.12*joints)
        return base, .054*joints, .54

    return {0: shell, 1: tail, 2: eye_paint, 3: claw, 4: fan, 5: joint, 6: shell, 7: saddle, 8: feeler}


def build_carapace(creature, level, size):
    width = size*(.161+.010*(level-1))
    # The carapace narrows to a shallow rostrum between the eye stalks.
    profile = [(-.125, .203, .38, .068), (-.092, .211, .76, .114),
               (-.029, .224, .94, .137), (.122, .227, 1, .143),
               (.250, .217, .92, .126), (.341, .214, .60, .085),
               (.390, .229, .28, .048), (.430, .206, .015, .011)]
    cage = [(0, y*size, z*size, w*width, h*size) for y,z,w,h in profile]

    def relief(angle, v):
        scallop = .031*cos(6*angle) + .018*cos(11*angle+v*4)
        armor = .024*level*float(band(.58, .16, v))*max(0, sin(angle))**3
        return 1+scallop+armor

    creature.tube(0, (26 if level <= 3 else 32+2*level), cage, "Carapace", steps=2 if level <= 3 else 4, sculpt=relief)
    ellipsoid(creature, 5, (0, .096*size, .153*size), (.87*width, .236*size, .084*size),
              "Carapace", 24, 12)
    for sign in (-1, 1):
        plate = [(sign*width*x, size*y, size*z, size*r, size*r*.66) for x,y,z,r in
                 ((.75, -.083, .245, .01), (.94, .016, .256, .020),
                  (.96, .180, .256, .019), (.73, .285, .258, .012),
                  (.45, .350, .253, .005))]
        creature.tube(5, 10, plate, "Carapace", steps=2, across=UP)
        for i in range(level-1):
            t = (i+.95)/(level-.15)
            loc = (sign*width*(.54+.18*sin(pi*t)), size*(-.006+.281*t), size*(.345+.019*sin(pi*t)))
            ellipsoid(creature, 0, loc, (.018*size, (.035+.010*t)*size, (.019+.005*level)*size),
                      "Carapace", 10, 7)
    if level >= 3:
        ridge = [(0, size*y, size*z, size*w, size*h) for y,z,w,h in
                 ((-.078, .320, .020, .010), (-.035, .360, .035, .021), (.061, .376, .044, .023),
                  (.190, .364, .035, .020), (.283, .338, .023, .011), (.322, .307, .006, .004))]
        creature.tube(0, 14, ridge, "Carapace", steps=3)


def build_tail(creature, level, size):
    # Six overlapping exoskeletal segments, each with its own hinged central bone.
    tail_joints = [-.081, -.164, -.235, -.301, -.359, -.415, -.466]
    names = tuple(f"Tail.{i}" for i in range(1, 7))
    chain = [Vector((0, size*y, size*(.206-.011*j+.0013*j*j))) for j,y in enumerate(tail_joints)]
    add_chain(creature, names, chain, "Carapace")
    for i, (a,b) in enumerate(zip(chain, chain[1:])):
        length = a.y-b.y
        w = size*(.155+.006*(level-1))*(1-.108*i)
        h = size*(.106+.002*(level-1))*(1-.105*i)
        sections = [(0, a.y-length*t, a.z+(b.z-a.z)*t, w*x, h*z) for t,x,z in
                    ((-.23, .71, .73), (.05, .92, .93), (.35, .99, 1.0),
                     (.58, 1, .93), (.82, .94, .84), (.96, .84, .76), (1.15, .62, .65))]
        creature.tube(1, 12 if level <= 3 else 20, sections, names[i], steps=2 if level <= 3 else 3)

    base = chain[-1]
    end = Vector((0, -.570*size, .153*size))
    creature.bone("TailFan", base, end, names[-1], UP)
    for side in (-2, -1, 0, 1, 2):
        lateral = side*size
        width = size*(.050+.003*(level-1))*(1-.09*abs(side))
        tip_y = -.570 + .009*abs(side)
        points = [(lateral*x, size*y, size*z, width*w, size*h) for x,y,z,w,h in
                  ((.015, -.450, .177, .50, .021), (.041, -.482, .162, .86, .021),
                   (.062, -.529, .154, 1.0, .015), (.073, tip_y+.008, .156, .52, .009),
                   (.074, tip_y, .163, .042, .004))]
        creature.tube(4, 10 if level <= 3 else 14, points, "TailFan", steps=2 if level <= 3 else 3)
    creature.socket("TailLength", end, "TailFan")


def build_face(creature, level, size):
    for side, part in ((-1, "L"), (1, "R")):
        base = Vector((side*.081*size, .292*size, .263*size))
        center = Vector((side*.107*size, .343*size, (.333+.005*level)*size))
        stalk = "EyeStalk."+part
        creature.bone(stalk, base, center, "Carapace", UP)
        creature.tube(5, 13, [(*base, .039*size, .032*size),
                            (side*.112*size, .317*size, .295*size, .030*size, .026*size),
                            (*center, .039*size, .032*size)], stalk, steps=3, across=(1, 0, 0))
        eye(creature, center, (.051-.002*(level-1))*size, stalk, part, 1.06)
        start = Vector((side*.078*size, .323*size, .238*size))
        reach = ANTENNA[level-1]*size
        # Point both antennas away from the jaw and legs, then flare into wispy tips.
        coords = [start, start+Vector((side*.22, .23, .14))*reach,
                  start+Vector((side*.52, .45, .24))*reach,
                  start+Vector((side*.77, .59, .18))*reach]
        names = tuple(f"Antenna.{part}.{i}" for i in range(1, 4))
        add_chain(creature, names, coords, "Carapace")
        heft = (.016+.0022*(level-1))*size
        sections = [(*p, heft*w, heft*w*.84) for p,w in zip(coords, (1, .67, .40, .022))]
        creature.tube(8, 10, sections, chain_weights(names, (1/3, 2/3), .101), steps=7, across=UP)
        antennule = "Antennule."+part
        creature.bone(antennule, (side*.045*size, .348*size, .210*size),
                      (side*.120*size, .520*size, .246*size), "Carapace", UP)
        for offset in (0, .020):
            short = [(side*size*x, size*y, size*(z+offset), size*r, size*r) for x,y,z,r in
                     ((.045, .348, .210, .012), (.062, .425, .223, .010),
                      (.098+offset, .483, .255, .006), (.120+offset, .520, .246, .001))]
            creature.tube(8, 8, short, antennule, steps=3, across=UP)
        lip = (side*.027*size, .369*size, .175*size)
        palp = "Mouthpart."+part
        creature.bone(palp, (side*.045*size, .345*size, .183*size), lip, "Carapace", UP)
        ellipsoid(creature, 3, lip, (.030*size, .036*size, .026*size), palp, 14, 9)
    creature.socket("MouthTip", (0, .398*size, .174*size), "Carapace")
    creature.socket("RostrumLength", (0, .430*size, .206*size), "Carapace")


def build_legs(creature, level, size):
    result = {}
    radius = size*(.021+.0028*(level-1))
    for side, suffix in ((-1, "L"), (1, "R")):
        for j in range(4):
            y = .183-.081*j
            cage = [(.136+.009*(level-1), y, .175), (.242+.010*(level-1), y-.019*j, .219),
                    (.337+.009*(level-1), y-.037*j-.019, .079),
                    (.368+.011*(level-1), y-.040*j+.008, .009)]
            path = [Vector((side*x*size, y*size, z*size)) for x,y,z in cage]
            names = tuple(f"Leg.{suffix}.{j+1}.{part}" for part in ("Hip", "Shin", "Foot"))
            add_chain(creature, names, path, "Carapace", translating=True)
            base, knee, ankle, toe = path
            guides = [base, base.lerp(knee, .25), knee, knee.lerp(ankle, .53), ankle,
                      ankle.lerp(toe, .77), toe]
            sections = [(*p, radius*w, radius*h) for p,(w,h) in zip(
                guides, ((.80, .84), (1, .91), (.79, .69), (.70, .56), (.48, .48), (.39, .38), (.06, .055)))]
            creature.tube(5, 8 if level <= 3 else 11, sections, chain_weights(names, (2/6, 4/6), .13),
                          steps=2 if level <= 3 else 3, across=(0, 1, 0))
            result[names] = path
    return result


def build_claws(creature, level, length):
    claws = {}
    for side, suffix, ratio in ((1, "R", CRUSHER[level-1]), (-1, "L", CUTTER[level-1])):
        crusher = side == 1
        growth = level-1
        span = ratio*length
        base = length*Vector((side*(.124+.009*growth), .244, .179))
        elbow = length*Vector((side*(.264+.018*growth), .279, .208))
        wrist = length*Vector((side*(.319+.023*growth), .403, .155+.010*growth))
        axis = Vector((side*(.28-.025*growth), .95, -.13+.011*growth)).normalized()
        cross = axis.cross(UP).normalized()
        up = cross.cross(axis)
        tip = wrist+span*axis
        names = tuple(f"Claw.{suffix}.{part}" for part in ("Arm", "Wrist", "Palm", "Dactyl"))
        add_chain(creature, names[:3], (base, elbow, wrist, tip), "Carapace")
        width = span*((.217+.025*growth) if crusher else (.162+.022*growth))
        depth = width*(.77 if crusher else .67)

        def coord(x, y, z):
            return wrist+cross*(side*x*width)+axis*(y*span)+up*(z*depth)

        def part(chart, sections, bone, steps):
            cage = [(*coord(x,y,z), w*width, h*depth) for x,y,z,w,h in sections]
            creature.tube(chart, (12 if level <= 3 else 18 if crusher else 16), cage, bone, steps=steps-1 if level <= 3 else steps, across=cross)

        elbow_width = length*(.043+.0075*growth)
        creature.tube(5, 10 if level <= 3 else 14, [(*base, elbow_width*.84, elbow_width*.79),
                             (*base.lerp(elbow, .54), elbow_width, elbow_width*.81),
                             (*elbow, elbow_width*.84, elbow_width*.77)],
                      names[0], steps=3 if level <= 3 else 4, across=(0, 1, 0))
        creature.tube(5, 10 if level <= 3 else 14, [(*elbow, elbow_width*.80, elbow_width*.69),
                             (*elbow.lerp(wrist, .53), elbow_width*.92, elbow_width*.83),
                             (*wrist, elbow_width*.96, elbow_width*.84)],
                      names[1], steps=3 if level <= 3 else 4, across=(1, 0, 0))

        # Fixed finger grows in one piece from the shell of the palm.
        palm = [(0, -.040, 0, .53, .58), (.03, .120, 0, .85, .86),
                (.11, .282, 0, 1, 1), (.24, .430, .02, .97, .94),
                (.43, .604, .015, .68, .62), (.51, .777, 0, .47, .41),
                (.38, .902, 0, .31, .27), (.16, .980, 0, .18, .12), (0, 1, 0, .024, .025)]
        part(3, palm, names[2], 3)
        hinge = coord(-.54, .37, .025)
        finger_end = coord(-.20, .949, .07)
        creature.bone(names[3], hinge, finger_end, names[2], UP)
        finger = [(-.55, .327, .021, .37, .50), (-.87, .462, .041, .51, .52),
                  (-.95, .653, .049, .42, .47), (-.67, .817, .058, .32, .38),
                  (-.36, .913, .073, .22, .24), (-.20, .949, .07, .036, .049)]
        part(3, finger, names[3], 4)
        for j in range(2+growth//2):
            y = .56+j*.095
            bump = coord(.13-.053*j, y, -.105)
            ellipsoid(creature, 3, bump, (.116*width, .039*span, .23*depth),
                      names[2], 10, 6)
        creature.socket(f"ClawTip_{suffix}", tip, names[2], axis)
        claws[suffix] = (names, (base, elbow, wrist, tip), span)
    return claws


def build(creature, level):
    size = LENGTHS[level-1]
    creature.socket("Grip", (0, 0, 0), None)
    creature.bone("Carapace", (0, .011*size, .204*size), (0, .280*size, .204*size), "Grip", UP)
    build_carapace(creature, level, size)
    build_tail(creature, level, size)
    build_face(creature, level, size)
    legs = build_legs(creature, level, size)
    claws = build_claws(creature, level, size)
    creature.socket("Grip_L", (-.119*size, -.032*size, .124*size), "Carapace")
    creature.socket("Grip_R", (.119*size, -.032*size, .124*size), "Carapace")
    if level == 5:
        dish(creature, (0, .043*size, .409*size), (.49, .64, .15), "Carapace")
    return {"size": size, "legs": legs, "claws": claws}


def claw_joint(hip, neutral, target, upper, lower):
    """Find the elbow in the neutral bend plane using the two rest lengths."""
    ray = target-hip
    reach = min(max(ray.length, abs(upper-lower)+.00001), upper+lower-.00001)
    axis = ray.normalized()
    pole = neutral-hip
    pole = (pole-axis*pole.dot(axis)).normalized()
    stride = (upper**2-lower**2+reach**2)/(2*reach)
    return hip+axis*stride+pole*sqrt(max(0, upper**2-stride**2)), hip+axis*reach


def lobster_foot_phase(cycle, index, yaw):
    side = (index >= 4) ^ (yaw < 0)
    return (cycle+.25+.5*((index%2)+side))%1


def lobster_animation(rig, level, data):
    length = data["size"]
    legs, claws = data["legs"], data["claws"]
    solve_legs = {n: chain_solver(rig, n, path) for n, path in legs.items()}
    leg_lengths = {n: tuple((b-a).length for a, b in zip(path, path[1:])) for n, path in legs.items()}
    solve_claws = {side: chain_solver(rig, row[0][:3]) for side, row in claws.items()}

    carapace_rest = rig.data.bones["Carapace"].matrix_local.copy()
    carapace_inverse = carapace_rest.inverted()
    specs = clip_spec(level)

    def sample(clip, frame):
        end, loop, contacts, transfer = specs[clip]
        cycle = 0 if loop and frame == end else (frame-1)/(end-1)
        phase = TAU*cycle
        carry, swim, wait = (clip == name for name in ("Carry", "Swim", "Wait"))
        turn = clip in ("Turn", "TurnRight")
        direction = -1 if clip == "TurnRight" else 1
        gait, fast = clip in GAITS, clip == "Run"
        weight = sin(phase)
        effort = max((curve(frame, [(1, 0), (hit-7, -.42), (hit, 1), (hit+9, -.63), (end, 0)])
                      for hit in contacts), default=0)
        dump = curve(frame, [(1, 0), (transfer[0], -.43), (transfer[1], 1),
                             (transfer[2], 0)]) if transfer else 0
        jet = (.5+.5*cos(phase))**4 if swim else 0
        body = pose((1.15*weight-8.5*effort-9.5*dump+7*jet, direction*1.6*weight*wait, 0),
                    length*Vector((direction*.012*weight*wait, .035*effort-.041*jet,
                                   .021*wait+.045*swim+.004*sin(phase)**2-.021*effort)))
        if gait:
            _, stride, yaw = gait_timing(SPECIES, level, clip)
            body = pose((-(4.3 if fast else 1.8)+1.6*sin(2*phase),
                         direction*(4.1 if fast else 3.0)*weight, yaw*.11),
                        length*Vector((direction*.013*weight, .014*sin(2*phase),
                                       .005+(.017 if fast else .014)*weight**2)))
        parent = local_transform(carapace_rest, body)
        movement = parent @ carapace_inverse
        poses = {"Carapace": body}
        for i in range(1, 7):
            flex = 2.5+2.0*sin(phase-i*.31)
            if swim:
                flex += 14*jet+6*sin(phase-i*.37)
            poses[f"Tail.{i}"] = pose((flex, direction*.9*sin(phase+i*.5),
                                      -direction*(1.1 if fast else .65)*weight*gait))
        poses["TailFan"] = pose((2.5*sin(phase-.9)+14*jet, 0, direction*1.2*weight))
        for side, suffix in ((-1, "L"), (1, "R")):
            phase_side = side*direction
            for i in range(1, 4):
                lift = (25, 8, 0)[i-1] if carry else 0
                poses[f"Antenna.{suffix}.{i}"] = pose((lift+3.5*sin(phase-phase_side*.85-i*.28), 0,
                    side*(4.8*sin(phase+phase_side*.45-i*.64)+(9 if wait and i == 1 else 0))))
            poses[f"Antennule.{suffix}"] = pose((12*sin(2*phase+phase_side*.9), 0,
                                                side*(7+4*sin(phase)) if wait else direction*4*weight))
            flick = (.5+.5*cos(3*phase+phase_side*.85))**5
            poses[f"Mouthpart.{suffix}"] = pose((1+18*flick, side*5*flick, 0))
            poses[f"EyeStalk.{suffix}"] = pose((3.8*sin(phase+phase_side*.7), 0, 6.5*weight if wait else direction*2*weight))
            if clip in ("Idle", "Wait"):
                poses[f"Blink.{suffix}"] = pose(blink_pose(frame, 59 if clip == "Idle" else 76))

        for j, (names, path) in enumerate(legs.items()):
            side = -1 if j < 4 else 1
            i = j%4
            if gait:
                anchor = path[-1].copy()
                # The foot centre is just above the sand so its skinned toe
                # cap carries the load at ground level.
                anchor.z = .0022*length
                anchor.x *= (.94 if side == direction else .76) if turn else .85
                if not turn:
                    anchor.y = .36*anchor.y+.64*path[0].y
                foot, _ = step_target(anchor, lobster_foot_phase(cycle, j, yaw), .5, stride, yaw,
                                      length*(.115 if fast else .086), Vector((side*.026*length, 0, 0)))
                hip, knee, ankle = (movement @ p for p in path[:3])
                upper, lower, distal = leg_lengths[names]
                ankle += .60*(foot-path[-1])
                ankle.z = max(ankle.z, foot.z+.053*length)
                ankle = foot+distal*(ankle-foot).normalized()
                if (ankle-hip).length >= upper+lower:
                    # Reorient the distal link at full reach to keep the toe
                    # on the sand without extending the thigh or shin.
                    ankle, _ = claw_joint(hip, ankle, foot, .995*(upper+lower), distal)
                knee, ankle = claw_joint(hip, knee, ankle, upper, lower)
                solve_legs[names](poses, (hip, knee, ankle, foot), parent)
                continue
            elif swim:
                foot = path[-1]+length*Vector((-side*.089, -.047+.037*sin(phase-i*.65),
                                               .081+.030*cos(phase-i*.65)))
            else:
                foot = path[-1]+length*Vector((side*.024*abs(effort), -.016*effort, 0))
            bend = foot-path[-1]
            points = [movement @ path[0], (movement @ path[1]).lerp(path[1], .40)+bend*.23,
                      (movement @ path[2]).lerp(path[2], .72)+bend*.55, foot]
            solve_legs[names](poses, with_tip(rig, names, points, foot), parent)

        for index, suffix in ((1, "R"), (2, "L")):
            sign = 1 if suffix == "R" else -1
            phase_side = sign*direction
            names, (hip, elbow, wrist, tip), span = claws[suffix]
            upper, lower = (elbow-hip).length, (wrist-elbow).length
            hip, elbow, wrist, tip = (movement @ p for p in (hip, elbow, wrist, tip))
            wrist_target = wrist+Vector((0, .011*length*sin(phase+phase_side*.7), .008*length*sin(phase)**2))
            axis = (tip-wrist).normalized()
            open_angle = 3.8+1.9*sin(phase)
            if clip == "Equip":
                rise = curve(frame, [(1, .64), (13, -.13), (end, 0)])
                wrist_target += Vector((-sign*.061*length*rise, -.067*length*rise, .090*length*rise))
                axis = axis.lerp(Vector((sign*.15, .93, .34)).normalized(), max(0, rise))
            if gait:
                wrist_target += length*Vector((0, (.027 if fast else .019)*sin(phase+phase_side*pi/2),
                                               .042+.012*sin(phase+phase_side)))
                axis.z += .11
            if carry or wait:
                wrist_target += length*Vector((-sign*(.108 if carry else .050), .022,
                                               .096 if carry else .139+.022*sin(phase+sign)))
                axis = Vector((-sign*.28, .91, .28 if carry else .53))
                open_angle = -2.5 if carry else 8+1.9*sin(phase+sign)
            if clip == "Swim":
                wrist_target += Vector((-sign*.055*length, -.045*length, .050*length))
                axis = Vector((sign*.10, .92, .37))
            if transfer:
                start, peak, finish = transfer
                gather = curve(frame, [(1, 0), (start, 1), (peak, .47), (finish, 0)])
                dump = curve(frame, [(1, 0), (start, 0), (peak, 1), (finish, 0)])
                wrist_target += length*Vector((-sign*.045*gather, -.055*gather, .071*gather+.09*dump))
                axis = axis.lerp(Vector((-sign*.10, .78, .62)), gather)
                axis = axis.lerp(Vector((-sign*.11, .92, -.39)), dump*.77)
                open_angle += (16 if index == 1 else 22)*dump-4*gather
            close = 0
            for hit, active in contacts.items():
                if index not in active:
                    continue
                load = curve(frame, [(1, 0), (hit-6-(index-1)*2, 1), (hit, 0), (end, 0)])
                dig = curve(frame, [(1, 0), (hit-4, .49), (hit, 1), (hit+3, .63),
                                    (hit+9, .16), (end, 0)])
                lift = curve(frame, [(1, 0), (hit, 0), (hit+10, 1), (end, 0)])
                axis = axis.lerp(Vector((sign*.12, .94, -.12)).normalized(), dig)
                axis = axis.lerp(Vector((sign*.12, .86, .44)).normalized(), .77*lift)
                wrist_target += length*Vector((sign*.015*dig, .023*dig-.037*load, .074*lift+.066*load))
                # Select a reachable, exact ground pose and blend during the impact beat.
                impact_wrist = wrist+length*Vector((sign*.006, .015, 0))
                impact_wrist.z = max(wrist.z, .48*span)
                close = curve(frame, [(1, 0), (hit-3, .16), (hit-1, .21), (hit, 1), (hit+1, .14), (hit+3, .08), (hit+6, 0)])
                wrist_target = wrist_target.lerp(impact_wrist, close)
                open_angle = 7+19*load+9*dig-10*lift
            elbow_at, wrist_at = claw_joint(hip, elbow, wrist_target, upper, lower)
            if close:
                vertical = (.00045*length-wrist_at.z)/span
                planar = Vector((sign*.105, 1, 0)).normalized()*sqrt(max(.02, 1-vertical**2))
                impact_axis = (planar+UP*vertical).normalized()
                axis = axis.lerp(impact_axis, close)
            points = [hip, elbow_at, wrist_at, wrist_at+span*axis.normalized()]
            solve_claws[suffix](poses, points, parent)
            poses[names[3]] = pose((0, 0, -sign*open_angle))
        return poses

    return sample


def tip_name(index):
    return "ClawTip_R" if index == 1 else "ClawTip_L"


def metrics(rig, level):
    bones = rig.data.bones
    rostrum = bones["RostrumLength"].head_local
    fan = bones["TailLength"].head_local
    length = rostrum.y-fan.y
    assert abs(length-LENGTHS[level-1]) < .0001, (level, length)
    claws = [(bones[f"ClawTip_{side}"].head_local-bones[f"Claw.{side}.Palm"].head_local).length
             for side in ("R", "L")]
    ratios = (CRUSHER[level-1], CUTTER[level-1])
    assert max(abs(a/length-b) for a,b in zip(claws, ratios)) < .0001
    antenna = ANTENNA[level-1]*length*sum(Vector(delta).length for delta in
                                      ((.22, .23, .14), (.30, .22, .10), (.25, .14, -.06)))
    return f"body={length:.6f} crusher={claws[0]:.6f} cutter={claws[1]:.6f} antenna={antenna:.6f}"


if __name__ == "__main__":
    run(SPECIES, build, palette, clip_spec, lobster_animation, tip_name, metrics)
