"""Build three Atlantean head studies in Blender 5.3."""
import argparse
from collections import defaultdict
from math import atan2, cos, exp, pi, sin
from pathlib import Path
import sys

import bpy
import bmesh
from mathutils import Vector

SOURCE = Path(__file__).resolve().parent
sys.dont_write_bytecode = True
sys.path.insert(0, str(SOURCE))

from portrait_textures import FACE_X, FACE_Z, SKIN, MARK, ear_map, face_map, linear_color
from portrait_lineups import build_lineups

ROOT = SOURCE.parent
RENDERS = ROOT / "Renders"
N = 32
EAR_LO, EAR_HI = 8, 12
VIEWS = {"Front": 0, "ThreeQuarter": 34, "Side": 90}

# Each row defines height, half width, front Y and rear Y. The neck meets the jaw
# over three rows, then evenly spaced face rows carry ear roots and the nose bump.
PROFILE = (
    (0.04, 0.33, -0.28, 0.33), (0.05, 0.39, -0.34, 0.39),
    (0.16, 0.40, -0.34, 0.41), (0.37, 0.43, -0.36, 0.46),
    (0.461, 0.50, -0.68, 0.57), (0.55, 0.67, -0.83, 0.68),
    (0.65, 0.75, -0.84, 0.75), (0.78, 0.84, -0.825, 0.80),
    (0.89, 0.92, -0.82, 0.85), (0.99, 0.963, -0.815, 0.89),
    (1.09, 0.981, -0.801, 0.92), (1.19, 0.981, -0.795, 0.94),
    (1.29, 0.962, -0.787, 0.94), (1.40, 0.945, -0.788, 0.925),
    (1.52, 0.906, -0.771, 0.885), (1.64, 0.841, -0.729, 0.817),
    (1.76, 0.732, -0.634, 0.716), (1.86, 0.596, -0.510, 0.580),
    (1.95, 0.407, -0.327, 0.391), (2.00, 0.205, -0.145, 0.224),
)

PRESETS = {
    "A": dict(label="Minimal", width=0.932, jaw=-0.035, length=-0.135, crown=-0.040,
              square=0.975, nose=(0.170, 0.220, 0.109), span=0.96, lift=-0.028, sweep=-0.058),
    "B": dict(label="Round", width=1.000, jaw=0.158, length=-0.013, crown=0.005,
              square=0.858, nose=(0.202, 0.303, 0.111), span=1.0, lift=0.0, sweep=0.0),
    "C": dict(label="Swept", width=0.950, jaw=-0.145, length=0.103, crown=0.145,
              square=0.925, nose=(0.233, 0.253, 0.129), span=1.08, lift=0.166, sweep=0.117),
}


def lerp(a, b, weight):
    return a + (b - a) * weight


def smooth(start, end, value):
    t = max(0.0, min(1.0, (value-start)/(end-start)))
    return t*t*(3-2*t)


def bell(value, center, width):
    return exp(-((value-center)/width)**2)


def polar_angle(index):
    return 2*pi*((index + N//2) % N - N//2)/N


def skull(row, angle, preset):
    z, width, front, rear = row
    face = bell(z, 1.04, 0.62)
    cheek = bell(z, 0.92, 0.34)
    jaw = bell(z, 0.68, 0.23)
    stack = smooth(0.30, 0.53, z)
    crown = smooth(1.35, 2.0, z)
    width *= 1 + stack*(preset["width"]-1) + preset["jaw"]*jaw
    # The square preset has broad cheeks and a flatter chin, fading into the scalp.
    power = lerp(1.0, preset["square"], face)
    x = width * abs(sin(angle))**power * (1 if sin(angle) >= 0 else -1)
    half = (rear - front)*0.5
    y = (rear + front)*0.5 - half * abs(cos(angle))**power * (1 if cos(angle) >= 0 else -1)
    forward = smooth(1.33, 0.72, abs(angle))
    y -= 0.078 * cheek * bell(abs(x), 0.56, 0.23) * forward
    amplitude, spread, height = preset["nose"]
    y -= amplitude * bell(x, 0, spread) * bell(z, 1.067, height) * forward
    # Pull the lower chin back slightly as the jaw tapers on C.
    y += 0.65 * max(0, -preset["jaw"]) * jaw * forward
    y += preset["crown"] * crown * 0.72
    z += preset["length"] * (z-1.21) * bell(z, 0.8, 0.59) * stack
    z += preset["crown"] * crown - 0.012*cheek*forward
    return Vector((x, y, z))


def head_mesh(letter):
    preset = PRESETS[letter]
    points, faces, fields = [], [], []
    grid = {}

    def point(position, face_weight, ear_uv=(0, 0), ear_weight=0):
        fields.append((face_weight, ear_uv, ear_weight))
        points.append(position)
        return len(points)-1

    def bridge(first, second):
        for i in range(len(first)):
            nxt = (i+1) % len(first)
            faces.append((first[i], first[nxt], second[nxt], second[i]))

    def cap(ring, center):
        for i in range(0, len(ring), 2):
            faces.append((center, ring[i], ring[i+1], ring[(i+2) % len(ring)]))

    def in_ear(index, strict):
        half_width = 1 if strict else 2
        return any(abs(index - side*N//4) <= half_width for side in (1, 3))

    for j, row in enumerate(PROFILE):
        for i in range(N):
            if EAR_LO < j < EAR_HI and in_ear(i, strict=True):
                continue
            angle = polar_angle(i)
            grid[j, i] = point(skull(row, angle, preset), smooth(1.48, 0.84, abs(angle)))

    for j in range(len(PROFILE)-1):
        for i in range(N):
            nxt = (i+1) % N
            if EAR_LO <= j < EAR_HI and in_ear(i, False) and in_ear(nxt, False):
                continue
            faces.append((grid[j,i], grid[j,nxt], grid[j+1,nxt], grid[j+1,i]))
    cap([grid[0,i] for i in range(N)], point(Vector((0, 0.025, 0.04)), 0))
    cap([grid[len(PROFILE)-1,i] for i in range(N)],
        point(Vector((0, 0.06 + 0.72*preset["crown"], 2.021 + preset["crown"])), 0))

    # One side opening for each leaf ear. Angular order is front, top, back, bottom.
    border = (
        (0,-2), (1,-2), (2,-2), (2,-1), (2,0), (2,1), (2,2), (1,2),
        (0,2), (-1,2), (-2,2), (-2,1), (-2,0), (-2,-1), (-2,-2), (-1,-2),
    )
    # span, projected center, upper/lower edge, thickness and initial root blend
    sections = (
        (0.10, 0.947, 0.045, 1.075, 0.173, 0.158, 0.153, 0.66),
        (0.23, 1.039, 0.074, 1.071, 0.208, 0.192, 0.145, 0.30),
        (0.39, 1.172, 0.144, 1.091, 0.250, 0.227, 0.148, 0.04),
        (0.56, 1.334, 0.222, 1.144, 0.227, 0.183, 0.123, 0.00),
        (0.72, 1.473, 0.316, 1.225, 0.159, 0.122, 0.074, 0.00),
        (0.85, 1.584, 0.399, 1.291, 0.103, 0.068, 0.048, 0.00),
        (0.95, 1.659, 0.458, 1.343, 0.049, 0.030, 0.024, 0.00),
        (0.99, 1.692, 0.484, 1.367, 0.020, 0.013, 0.010, 0.00),
    )
    for side in (-1, 1):
        root = [grid[10+j, (side*(N//4+i)) % N] for j, i in border]
        previous = root
        for t, x, y, z, top, bottom, depth, root_blend in sections:
            current = []
            for k, root_index in enumerate(root):
                angle = 2*pi*k/len(root)
                u, v = cos(angle), sin(angle)
                front = smooth(0.12, 0.8, u)
                bowl = front*bell(t, 0.49, 0.30)*bell(v, 0.01, 0.65)
                d = depth*u - bowl*0.146
                rotation = 0.52 + 0.31*t + preset["sweep"]
                span = 0.95 + (x-0.95)*preset["span"]
                position = Vector((side*(span + sin(rotation)*d),
                                   y + t*preset["sweep"] - cos(rotation)*d,
                                   z + preset["lift"] * t + v*(top if v >= 0 else bottom)))
                position = position.lerp(points[root_index], root_blend)
                weight = smooth(0.08, 0.68, u)*smooth(0.11, 0.38, t)
                current.append(point(position, 0, (t, 0.5+0.5*v), weight))
            bridge(previous, current)
            previous = current
        tip = Vector((side*(0.95+0.761*preset["span"]), 0.499+preset["sweep"],
                      1.382+preset["lift"]))
        cap(previous, point(tip, 0, (1, 0.5), 0))

    mesh = create_mesh(f"{letter} | Head, neck and ears", points, faces)
    face_uv = mesh.uv_layers.new(name="Face projection")
    ear_uv = mesh.uv_layers.new(name="Ear bowl")
    for loop in mesh.loops:
        i = loop.vertex_index
        x, y, z = points[i]
        face_uv.data[loop.index].uv = ((x-FACE_X[0])/(FACE_X[1]-FACE_X[0]),
                                      (z-FACE_Z[0])/(FACE_Z[1]-FACE_Z[0]))
        ear_uv.data[loop.index].uv = fields[i][1]
    for name, index in (("Face paint coverage", 0), ("Ear paint coverage", 2)):
        attr = mesh.attributes.new(name, "FLOAT", "POINT")
        attr.data.foreach_set("value", [field[index] for field in fields])
    obj = bpy.data.objects.new(mesh.name, mesh)
    subdivide(obj, 2)
    return obj


def create_mesh(name, points, faces):
    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata(points, [], faces, shade_flat=False)
    if mesh.validate(verbose=True):
        raise ValueError(f"Invalid mesh: {name}")
    bm = bmesh.new()
    bm.from_mesh(mesh)
    bmesh.ops.recalc_face_normals(bm, faces=list(bm.faces))
    bm.to_mesh(mesh)
    bm.free()
    mesh.update()
    return mesh


def subdivide(obj, level):
    modifier = obj.modifiers.new("Soft silhouette", "SUBSURF")
    modifier.levels = level
    modifier.render_levels = level
    modifier.uv_smooth = "NONE"


def matte(name, color, roughness):
    material = bpy.data.materials.new(name)
    material.diffuse_color = linear_color(color)
    shader = material.node_tree.nodes.get("Principled BSDF")
    shader.inputs["Base Color"].default_value = material.diffuse_color
    shader.inputs["Roughness"].default_value = roughness
    shader.inputs["Specular IOR Level"].default_value = 0.145
    shader.inputs["Subsurface Weight"].default_value = 0
    shader.inputs["Coat Weight"].default_value = 0
    return material, shader


def painted_skin(letter, ears):
    material, shader = matte(f"{letter} | Warm tan, painted features and sea marks", SKIN, 0.76)
    tree = material.node_tree
    shader.location = (550, 130)
    tree.nodes.get("Material Output").location = (845, 130)
    last_color = linear_color(SKIN)
    glow = []
    for i, (label, uv_name, image) in enumerate((
            ("Face", "Face projection", face_map(letter)), ("Ear", "Ear bowl", ears))):
        y = 160 - i*430
        uv = tree.nodes.new("ShaderNodeUVMap")
        uv.uv_map, uv.location = uv_name, (-780, y)
        texture = tree.nodes.new("ShaderNodeTexImage")
        texture.label, texture.image, texture.extension = label, image, "EXTEND"
        texture.location = (-565, y)
        tree.links.new(uv.outputs["UV"], texture.inputs["Vector"])
        effect = tree.nodes.new("ShaderNodeAttribute")
        effect.attribute_name = f"{label} paint coverage"
        effect.location = (-790, y-167)
        blend = tree.nodes.new("ShaderNodeMixRGB")
        blend.label, blend.location = f"{label} pigment", (0, y)
        tree.links.new(effect.outputs["Fac"], blend.inputs[0])
        if i:
            tree.links.new(last_color, blend.inputs[1])
        else:
            blend.inputs[1].default_value = last_color
        tree.links.new(texture.outputs["Color"], blend.inputs[2])
        last_color = blend.outputs[0]
        multiply = tree.nodes.new("ShaderNodeMath")
        multiply.operation, multiply.location = "MULTIPLY", (0, y-170)
        tree.links.new(effect.outputs["Fac"], multiply.inputs[0])
        tree.links.new(texture.outputs["Alpha"], multiply.inputs[1])
        glow.append(multiply.outputs[0])
    lamp = tree.nodes.new("ShaderNodeMath")
    lamp.operation, lamp.location = "MAXIMUM", (245, -100)
    for output, socket in zip(glow, lamp.inputs):
        tree.links.new(output, socket)
    soft = tree.nodes.new("ShaderNodeMath")
    soft.operation, soft.location = "MULTIPLY", (396, -105)
    soft.inputs[1].default_value = 0.31
    tree.links.new(lamp.outputs[0], soft.inputs[0])
    tree.links.new(soft.outputs[0], shader.inputs["Emission Strength"])
    shader.inputs["Emission Color"].default_value = linear_color(MARK)
    tree.links.new(last_color, shader.inputs["Base Color"])
    return material


def hair_cap(material, collection):
    """One shared scalp cap with a soft asymmetric hairline."""
    points, faces = [], []
    rows = 12
    size = 40
    for j in range(rows):
        t = j/(rows-1) * 0.964
        for i in range(size):
            a = 2*pi*i/size - pi
            temples = abs(a)
            hairline = (1.56 - 0.27*smooth(0.59, 1.22, temples)
                        - 0.25*smooth(1.46, 2.75, temples)
                        + 0.045*sin(2*a) + 0.039*bell(a, 0.18, 0.25))
            b = t*pi*0.5
            taper = lerp(1.0, 0.88, bell(t, 0, 0.04))
            # Keep the cap inside the skull at its first row to bury the edge.
            radius = (0.998 + 0.082*smooth(0, 0.26, t))*cos(b)*taper
            point = (radius*sin(a), 0.104 - radius*cos(a)*0.94 + 0.135*t,
                     hairline + (2.209-hairline)*sin(b))
            points.append(point)
    for j in range(rows-1):
        for i in range(size):
            nxt = (i+1) % size
            low, high = j*size, (j+1)*size
            faces.append((low+i, low+nxt, high+nxt, high+i))
    points.append((0, 0.239, 2.209))
    top = (rows-1)*size
    for i in range(size):
        faces.append((top+i, top+(i+1) % size, len(points)-1))
    mesh = create_mesh("Shared | Hair cap", points, faces)
    obj = bpy.data.objects.new(mesh.name, mesh)
    collection.objects.link(obj)
    obj.data.materials.append(material)
    subdivide(obj, 1)


def lock_tube(name, sections, material, collection, rings=12, fluting=0.067):
    """Loft a chunky lock or a bead band along the same center path."""
    points, faces = [], []
    positions = [Vector(section[:3]) for section in sections]
    for i, (position, section) in enumerate(zip(positions, sections)):
        radius = section[3]
        tang = (positions[min(i+1, len(positions)-1)] - positions[max(0,i-1)]).normalized()
        axis = tang.cross(Vector((0, -1, 0))).normalized()
        other = tang.cross(axis).normalized()
        for j in range(rings):
            a = 2*pi*j/rings
            turn = 1 + fluting*cos(3*a + i*0.81)
            points.append(position + radius*turn*(cos(a)*axis + sin(a)*other))
    for i in range(len(sections)-1):
        for j in range(rings):
            nxt = (j+1) % rings
            faces.append((i*rings+j, i*rings+nxt, (i+1)*rings+nxt, (i+1)*rings+j))
    faces += [tuple(reversed(range(rings))), tuple(range(len(points)-rings, len(points)))]
    mesh = create_mesh(name, points, faces)
    obj = bpy.data.objects.new(name, mesh)
    collection.objects.link(obj)
    obj.data.materials.append(material)
    subdivide(obj, 1)


def bead_band(name, lock, start, material, collection):
    a, b = Vector(lock[start][:3]), Vector(lock[start+1][:3])
    r1, r2 = lock[start][3], lock[start+1][3]
    sections = []
    for t, edge in ((0.27, -0.005), (0.35, 0.019), (0.43, 0.031),
                    (0.59, 0.031), (0.66, 0.018), (0.73, -0.005)):
        sections.append((*a.lerp(b, t), lerp(r1, r2, t)+edge))
    lock_tube(name, sections, material, collection, rings=12, fluting=0)


def shared_hair(collection):
    roots = matte("Hair | Chestnut shadow", "#593026", 0.82)[0]
    mids = matte("Hair | Warm chestnut", "#75432E", 0.79)[0]
    warm = matte("Hair | Toasted brown", "#8B5238", 0.80)[0]
    bead = matte("Beads | Warm cream", "#E5CBA6", 0.71)[0]
    hair_cap(roots, collection)
    locks = [
        ((0.44, 0.18, 2.09, .07), (0.36, -.17, 2.22, .17), (0.15, -.48, 2.15, .187),
         (-.18, -.677, 2.00, .184), (-.53, -.725, 1.83, .167),
         (-.782, -.641, 1.56, .135), (-.865, -.513, 1.372, .102), (-.862, -.459, 1.331, .035)),
        ((0.59, 0.41, 2.02, .06), (0.39, 0.23, 2.27, .153), (0.07, .047, 2.32, .167),
         (-.286, -.175, 2.213, .170), (-.612, -.395, 2.055, .158), (-.839, -.460, 1.829, .147),
         (-.992, -.42, 1.566, .133), (-1.016, -.332, 1.442, .079), (-1.002, -.29, 1.43, .027)),
        ((0.34, 0.63, 2.025, .06), (0.055, .50, 2.233, .148),
         (-.274, .345, 2.222, .173), (-.631, .192, 2.077, .167),
         (-.889, .061, 1.872, .144), (-1.019, -.040, 1.639, .143),
         (-1.007, -.072, 1.520, .081), (-.988, -.061, 1.48, .029)),
        ((0.29, 0.35, 2.17, .07), (0.39, -.01, 2.245, .137), (0.525, -.352, 2.139, .163),
         (0.659, -.568, 1.99, .153), (0.774, -.626, 1.822, .137),
         (0.869, -.563, 1.658, .107), (0.891, -.495, 1.600, .046)),
        ((0.17, .69, 2.07, .06), (0.42, .54, 2.143, .137),
         (0.70, .31, 2.025, .170), (0.878, .102, 1.853, .164),
         (0.998, -.03, 1.632, .129), (1.038, -.028, 1.494, .079), (1.014, .055, 1.438, .029)),
        ((-.24, .63, 2.07, .064), (-.54, .719, 1.982, .172), (-.79, .701, 1.793, .16),
         (-.954, .598, 1.539, .129), (-.995, .565, 1.279, .13),
         (-.951, .64, 1.132, .099), (-.922, .684, 1.084, .045)),
        ((.45, .689, 2.063, .063), (.72, .719, 1.953, .165), (.889, .63, 1.728, .147),
         (.970, .542, 1.484, .134), (.993, .605, 1.240, .12),
         (.933, .677, 1.106, .085), (.904, .689, 1.067, .042)),
        ((-.26, .801, 1.879, .07), (-.41, .875, 1.711, .168), (-.59, .913, 1.453, .158),
         (-.789, .899, 1.135, .132), (-.88, .841, .905, .114), (-.855, .821, .766, .043)),
        ((.15, .775, 1.93, .073), (.37, .891, 1.742, .162), (.52, .973, 1.483, .167),
         (.742, .939, 1.196, .147), (.854, .871, .938, .116), (.838, .824, .797, .042)),
    ]
    for i, (path, material) in enumerate(zip(locks, (warm, mids, roots, mids, warm, mids, roots,
                                                    roots, mids)), start=1):
        lock_tube(f"Shared | Lock {i:02}", path, material, collection)
    bead_band("Shared | Cream band at temple", locks[0], 4, bead, collection)
    bead_band("Shared | Cream band at crown", locks[3], 2, bead, collection)


def aim(obj, target):
    obj.rotation_euler = (Vector(target)-obj.location).to_track_quat("-Z", "Y").to_euler()


def studio():
    collection = bpy.data.collections.new("Shared | Cameras and softboxes")
    focus = (0, 0.05, 1.184)
    cameras = {}
    for view, degrees in VIEWS.items():
        angle = degrees*pi/180
        camera = bpy.data.cameras.new(view)
        camera.type, camera.ortho_scale, camera.passepartout_alpha = "ORTHO", 3.79, 1
        obj = bpy.data.objects.new(view, camera)
        collection.objects.link(obj)
        obj.location = (7*sin(angle), -7*cos(angle), 1.50)
        aim(obj, focus)
        cameras[view] = obj

    lights = (
        ("Warm key", (-3.6, -4.7, 5.7), 610, 4.3, (1.0, 0.83, 0.73)),
        ("Near-camera fill", (1.35, -5.40, 1.85), 550, 5.9, (0.97, 0.95, 1.0)),
        ("Faint rim", (-1.1, 3.4, 4.60), 322, 3.5, (0.90, 0.95, 1.0)),
    )
    for name, position, power, size, color in lights:
        data = bpy.data.lights.new(name, "AREA")
        data.energy, data.shape, data.size, data.color = power, "DISK", size, color
        light = bpy.data.objects.new(name, data)
        collection.objects.link(light)
        light.location = position
        aim(light, (0, 0, 1.15))

    world = bpy.data.worlds.new("Shared | Blue-grey studio")
    nodes = world.node_tree.nodes
    links = world.node_tree.links
    light = nodes.get("Background")
    light.inputs["Color"].default_value = linear_color("#9AABBA")
    light.inputs["Strength"].default_value = 0.30
    backdrop = nodes.new("ShaderNodeBackground")
    backdrop.inputs["Color"].default_value = linear_color("#34434C")
    backdrop.inputs["Strength"].default_value = 0.9
    mixer = nodes.new("ShaderNodeMixShader")
    path = nodes.new("ShaderNodeLightPath")
    links.new(path.outputs["Is Camera Ray"], mixer.inputs[0])
    links.new(light.outputs[0], mixer.inputs[1])
    links.new(backdrop.outputs[0], mixer.inputs[2])
    links.new(mixer.outputs[0], nodes.get("World Output").inputs[0])
    return collection, cameras, world


def verify_topology(head):
    mesh = head.data
    edges = defaultdict(int)
    adjacent = defaultdict(set)
    for polygon in mesh.polygons:
        assert len(polygon.vertices) == 4
        for a, b in polygon.edge_keys:
            edges[tuple(sorted((a, b)))] += 1
            adjacent[a].add(b)
            adjacent[b].add(a)
    assert len(edges) == len(mesh.edges) and set(edges.values()) == {2}
    visited, todo = set(), [0]
    while todo:
        index = todo.pop()
        if index not in visited:
            visited.add(index)
            todo.extend(adjacent[index] - visited)
    assert len(visited) == len(mesh.vertices)
    assert len(visited) - len(edges) + len(mesh.polygons) == 2


def triangles(obj, graph=None):
    evaluated = obj if graph is None else obj.evaluated_get(graph)
    return sum(len(p.vertices)-2 for p in evaluated.data.polygons)


def configure_device(mode):
    if mode == "CPU":
        return "CPU"
    prefs = bpy.context.preferences.addons["cycles"].preferences
    for kind in ("OPTIX", "CUDA") if mode == "AUTO" else (mode,):
        available = [device for device in prefs.get_devices_for_type(kind) if device.type == kind]
        if available:
            prefs.compute_device_type = kind
            chosen = available[0]
            for device in prefs.devices:
                device.use = device.id == chosen.id
            print(f"CYCLES {kind}: {chosen.name}", flush=True)
            return "GPU"
    if mode != "AUTO":
        raise RuntimeError(f"No Cycles {mode} device found")
    return "CPU"


def args():
    parser = argparse.ArgumentParser(description=__doc__)
    output = parser.add_mutually_exclusive_group()
    output.add_argument("--preview", action="store_true", help="Render 512 px views and contact sheets")
    output.add_argument("--blend-only", action="store_true", help="Build and verify the editable source")
    parser.add_argument("--device", choices=("AUTO", "OPTIX", "CUDA", "CPU"), default="AUTO")
    return parser.parse_args(sys.argv[sys.argv.index("--")+1:] if "--" in sys.argv else [])


def main():
    options = args()
    bpy.ops.wm.read_factory_settings(use_empty=True)
    device = configure_device(options.device)
    if device == "CPU":
        print("CYCLES CPU", flush=True)
    rig, cameras, world = studio()
    hair = bpy.data.collections.new("Shared | Hair blockout")
    shared_hair(hair)
    ears = ear_map()
    window = bpy.context.window
    initial_scene = window.scene
    studies = {}
    topology = None
    for letter, preset in PRESETS.items():
        scene = bpy.data.scenes.new(f"{letter} | {preset['label']}")
        scene.collection.children.link(rig)
        scene.collection.children.link(hair)
        head = head_mesh(letter)
        verify_topology(head)
        polygons = tuple(tuple(p.vertices) for p in head.data.polygons)
        if topology is not None:
            assert topology == polygons, f"Topology changed for {letter}"
        topology = polygons
        head.data.materials.append(painted_skin(letter, ears))
        scene.collection.objects.link(head)
        scene.world, scene.camera = world, cameras["ThreeQuarter"]
        scene.render.engine = "CYCLES"
        scene.cycles.device = device
        scene.cycles.samples = 40
        scene.cycles.adaptive_threshold = 0.025
        scene.cycles.use_denoising = True
        scene.cycles.seed = 17
        scene.cycles.max_bounces = 4
        scene.cycles.glossy_bounces = 2
        scene.render.resolution_x = scene.render.resolution_y = 1600
        scene.render.resolution_percentage = 100
        scene.render.image_settings.file_format = "PNG"
        scene.render.image_settings.color_mode = "RGB"
        scene.render.filepath = f"//../Renders/{letter}_ThreeQuarter.png"
        scene.view_settings.view_transform = "AgX"
        scene.view_settings.look = "AgX - Medium Low Contrast"
        scene.view_settings.exposure = 0.40
        window.scene = scene
        graph = bpy.context.evaluated_depsgraph_get()
        base, smooth_count = triangles(head), triangles(head, graph)
        hair_base = sum(triangles(obj) for obj in hair.objects)
        hair_smooth = sum(triangles(obj, graph) for obj in hair.objects)
        print(f"{letter} | HEAD {len(head.data.vertices)} verts, {len(polygons)} quads, "
              f"{base}/{smooth_count} tris | HAIR {hair_base}/{hair_smooth} tris | "
              f"TOTAL {base+hair_base}/{smooth_count+hair_smooth} tris", flush=True)
        assert smooth_count == base*16
        studies[letter] = scene

    window.scene = studies["B"]
    bpy.data.scenes.remove(initial_scene)
    for screen in bpy.data.screens:
        for area in screen.areas:
            if area.type == "VIEW_3D":
                area.spaces.active.region_3d.view_perspective = "CAMERA"
                area.spaces.active.shading.color_type = "MATERIAL"
    if not options.preview:
        bpy.context.preferences.filepaths.save_version = 0
        bpy.context.preferences.filepaths.file_preview_type = "NONE"
        bpy.ops.wm.save_as_mainfile(filepath=str(SOURCE / "Atlantean_Male_Head_Prototypes.blend"))
        if options.blend_only:
            return

    output = RENDERS / "_Preview" if options.preview else RENDERS
    output.mkdir(parents=True, exist_ok=True)
    for letter, scene in studies.items():
        if options.preview:
            scene.render.resolution_percentage = 32
            scene.cycles.samples = 12
        for view, camera in cameras.items():
            scene.camera = camera
            scene.render.filepath = str(output / f"{letter}_{view}.png")
            bpy.ops.render.render(scene=scene.name, write_still=True)
    build_lineups(output, ROOT.parents[2] / "docs/references/Atlantean_Character_Concept_v1.png")


if __name__ == "__main__":
    main()
