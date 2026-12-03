"""Headless smoke check for exported Atlantis character assets."""

from collections import defaultdict
from pathlib import Path
from struct import unpack
import sys

import bpy
import numpy as np

sys.dont_write_bytecode = True
sys.path.insert(0, str(Path(__file__).resolve().parent))
from character_pipeline import EXPORT, RENDERS, SOURCE
from character_rig import CLIPS, DIG_CONTACT, EYE_Z, MORPHS, SOCKETS, skeleton

from io_scene_fbx.parse_fbx import parse
from io_scene_fbx.fbx_utils import FBX_KTIME

PRIMARY = {"Head_Facial", "Head_Ears", "Head_Hair", "Body_Clothing_Hands"}
TEXTURES = ("BaseColor", "Normal", "Roughness", "Emission", "TintMask", "PatternMask")
VIEWS = ("Front", "Side", "Back", "ThreeQuarter", "Face", "Face_Joy", "Face_Surprise",
         "Face_AngryPuff", "Face_StarEyes", "Accessories", "Bubble", "Concept_Comparison",
         "Expressions", "FirstPerson_HoldCrab", "FirstPerson_HoldSnail",
         "FirstPerson_HoldCrab_PitchMinus60", "FirstPerson_HoldCrab_PitchPlus60")


def children(element, label):
    return [child for child in element.elems if child.id == label]


def child(element, label):
    return next(part for part in element.elems if part.id == label)


def fbx_name(element):
    return element.props[1].split(b"\x00\x01")[0].decode()


def read_fbx(path):
    root, version = parse(str(path))
    assert version == 7400, (path, version)
    objects = {obj.props[0]:obj for obj in child(root,b"Objects").elems}
    connections = tuple(conn.props for conn in child(root,b"Connections").elems)
    return objects, connections


def take_name(element):
    return fbx_name(element).split("|")[-1]


def anim_takes(objects, connections):
    upstream = defaultdict(list)
    for entry in connections:
        upstream[entry[2]].append(entry[1])
    target_names = {entry[1]:fbx_name(objects[entry[2]]) for entry in connections
                    if len(entry)==4 and entry[3]==b"DeformPercent"}
    takes = {}
    for uid, obj in objects.items():
        if obj.id != b"AnimationStack":
            continue
        channels = defaultdict(list)
        for layer in upstream[uid]:
            for curve_node in upstream[layer]:
                for curve in upstream[curve_node]:
                    anim_curve = objects[curve]
                    if anim_curve.id != b"AnimationCurve":
                        continue
                    if curve_node in target_names:
                        channels[target_names[curve_node]].extend(child(anim_curve,b"KeyValueFloat").props[0])
        takes[take_name(obj)] = channels
    return takes


def topology(objects, connections):
    bones = {uid:fbx_name(obj) for uid,obj in objects.items()
             if obj.id==b"Model" and obj.props[2]==b"LimbNode"}
    rig_nodes = {uid for uid,obj in objects.items() if obj.id==b"Model" and fbx_name(obj)=="AtlanteanRig"}
    hierarchy_nodes = set(bones) | rig_nodes
    parents = {uid:parent for kind,uid,parent,*_ in connections
               if kind==b"OO" and uid in bones and parent in hierarchy_nodes}
    return {bone:bones.get(parents.get(uid)) for uid,bone in bones.items()}


def properties(element):
    return {prop.props[0]:prop.props[4:] for prop in child(element,b"Properties70").elems}


def local_rest(objects):
    names = set(skeleton())
    transform = (b"Lcl Translation",b"Lcl Rotation",b"Lcl Scaling",b"PreRotation",b"PostRotation")
    result = {}
    for obj in objects.values():
        if obj.id==b"Model" and fbx_name(obj) in names:
            props = properties(obj)
            result[fbx_name(obj)] = tuple(tuple(props.get(key,(1,1,1) if key==b"Lcl Scaling" else (0,0,0)))
                                          for key in transform)
    return result

def png_size(path):
    with path.open("rb") as stream:
        header = stream.read(24)
    assert header[:8] == b"\x89PNG\r\n\x1a\n", path
    return unpack(">II",header[16:24])


def inspect_asset(name, rest):
    path = EXPORT / f"{name}.fbx"
    objects, connections = read_fbx(path)
    assert topology(objects,connections) == {key:data[2] for key,data in skeleton().items()}
    model_rest = local_rest(objects)
    assert all(np.allclose(model_rest[bone],matrix,atol=1e-6,rtol=0) for bone,matrix in rest.items()), name
    takes = anim_takes(objects,connections)
    assert set(takes) == set(MORPHS) | {"IdleBlink"}, tuple(takes)
    for name_take, targets in takes.items():
        expected = {"Blink_L","Blink_R"} if name_take=="IdleBlink" else {name_take}
        active = {shape for shape,values in targets.items() if max(values)>99}
        assert active == expected, (name, name_take, active, tuple(targets))
    for label in TEXTURES:
        assert png_size(EXPORT/f"{name}_{label}.png")==(2048,2048), label
    if "--skip-renders" not in sys.argv:
        for view in VIEWS:
            assert png_size(RENDERS/f"{name}_{view}.png")==(1024,1024), view

    bpy.ops.wm.read_factory_settings(use_empty=True)
    result = bpy.ops.import_scene.fbx(filepath=str(path), use_anim=True)
    assert result == {"FINISHED"}, result
    armature, = [obj for obj in bpy.context.scene.objects if obj.type=="ARMATURE"]
    meshes = {obj.name:obj for obj in bpy.context.scene.objects if obj.type=="MESH"}
    assert PRIMARY <= meshes.keys(), meshes.keys()
    assert len(armature.data.bones) == 85
    assert all(socket in armature.data.bones for socket in SOCKETS)
    assert len({slot.material.name for mesh in meshes.values() for slot in mesh.material_slots}) == 2
    face_data = meshes["Head_Facial"].data
    assert all(polygon.area>1e-14 for polygon in face_data.polygons), "Collapsed facial polygon"
    keys = face_data.shape_keys.key_blocks
    assert set(keys.keys()) == set(MORPHS) | {"Basis"}, keys.keys()
    eye = armature.matrix_world @ armature.data.bones["LeftEye"].head_local
    assert abs(eye.z-EYE_Z)<.001, eye
    base = 0
    for mesh_name in PRIMARY:
        mesh = meshes[mesh_name]
        mesh.data.calc_loop_triangles()
        base += len(mesh.data.loop_triangles)
        assert mesh.data.uv_layers.active and mesh.modifiers[0].object == armature
        for vertex in mesh.data.vertices:
            assert 0<len(vertex.groups)<=4, (mesh_name,vertex.index)
            assert abs(sum(group.weight for group in vertex.groups)-1)<.001
    assert 15000<=base<=40000, (name,base)
    attachments = {"Oxygen_Bubble":"Head","Optional_Coral_Tiara":"Head_Top",
                   "Hair_Beads_And_Ornament":"Hair_Ornament","Belt_Shell_Pouch_Tassels":"Belt",
                   "Bead_And_Shell_Necklace":"Necklace"}
    for label in ("L","R"):
        attachments["Shell_Earring_"+label] = "Earring_"+label
        attachments["Patterned_Cuff_"+label] = "Bracelet_"+label
    for mesh, socket in attachments.items():
        assert meshes[mesh].parent==armature and meshes[mesh].parent_bone==socket, mesh
    print(f"PASS {name}: {base:,} base triangles; {len(armature.data.bones)} bones; "
          f"{len(takes)} animated facial takes; {len(TEXTURES)} 2K maps"
          + (f"; {len(VIEWS)} 1024px renders" if "--skip-renders" not in sys.argv else ""),flush=True)


def inspect_shared_animation():
    objects,connections=read_fbx(EXPORT/"Atlantean_Animations.fbx")
    takes=anim_takes(objects,connections)
    assert topology(objects,connections)=={key:data[2] for key,data in skeleton().items()}
    assert set(takes)==set(CLIPS), tuple(takes)
    assert not any(obj.id==b"Geometry" for obj in objects.values())
    for obj in objects.values():
        if obj.id==b"AnimationStack":
            name = take_name(obj)
            props = properties(obj)
            ticks = props[b"LocalStop"][0]-props.get(b"LocalStart",(0,))[0]
            assert abs(ticks/FBX_KTIME-(CLIPS[name][0]-1)/30)<1e-6, name
    print(f"PASS Atlantean_Animations: {len(takes)} takes with expected duration and bone hierarchy",flush=True)
    return local_rest(objects)


def inspect_source(name):
    bpy.ops.wm.open_mainfile(filepath=str(SOURCE/f"{name}.blend"))
    rig=bpy.data.objects["AtlanteanRig"]
    scene=bpy.context.scene
    assert scene.render.fps==30
    assert len(rig.data.bones)==85
    assert all(image.packed_file and image.filepath.startswith("//")
               for image in bpy.data.images if image.source=="FILE")
    from character_rig import set_motion
    actions = {name:bpy.data.actions[name] for name in CLIPS}
    set_motion(rig,actions,"Idle",57)
    keys=bpy.data.objects["Head_Facial"].data.shape_keys.key_blocks
    assert keys["Blink_L"].value>.99 and keys["Blink_R"].value>.99
    for key,(end,loop) in CLIPS.items():
        action=actions[key]
        assert tuple(action.frame_range)==(1,end), key
        if loop:
            set_motion(rig,actions,key,1)
            start=[np.array(bone.matrix_basis) for bone in rig.pose.bones]
            set_motion(rig,actions,key,end)
            assert all(np.allclose(matrix,bone.matrix_basis,atol=.0001)
                       for matrix,bone in zip(start,rig.pose.bones)), key
    dig=actions["DigCrab"]
    contact = dig.pose_markers["Contact"].frame
    assert contact==DIG_CONTACT and (contact-1)/(dig.frame_end-1)==.4
    set_motion(rig,actions,"HoldCrab",1)
    hands = [rig.pose.bones[side+"Hand"].head.copy() for side in ("Left","Right")]
    assert all(hand.y<-.16 and .55<hand.z<.85 for hand in hands), hands
    assert hands[1].z < hands[0].z, hands
    print(f"PASS {name}.blend: 30 fps; idle blink; sampled loop endpoints; DigCrab frame {contact} at 40%; "
          "relative packed textures; right crab hand below left",flush=True)


if __name__ == "__main__":
    rest = inspect_shared_animation()
    for character in ("Atlantean_Male","Atlantean_Female"):
        inspect_asset(character,rest)
        inspect_source(character)





