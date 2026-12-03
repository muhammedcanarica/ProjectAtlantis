"""Rebuild both Atlanteans and the shared animation library in Blender 5.3."""

import argparse
from math import radians, sin, cos
from pathlib import Path
import sys

import bpy
from mathutils import Vector
import numpy as np

sys.dont_write_bytecode=True
sys.path.insert(0,str(Path(__file__).resolve().parent))
from character_pipeline import (ART, EXPORT, PROJECT, RENDERS, SOURCE, Surface, area,
                                export_fbx, make_atlas, orb, point_at, rgb, write_png)
from character_costume import accessories, arm_and_hand, cloth, leg_and_sandal, torso
from character_head import ears, eyes, facial_skin, hair, mouth
from character_rig import (CLIPS, DIG_CONTACT, EYE_Z, MORPHS, SOCKETS, make_rig, motion_actions,
                           set_motion, shape_actions, skeleton)


def bubble(rig):
    mesh=Surface()
    orb(mesh,(0,.019,1.079),(.322,.213,.244),"Glint","Head",segments=64,rows=38)
    mat=bpy.data.materials.new("OxygenBubble_Fresnel")
    mat.use_nodes=True
    nodes=mat.node_tree.nodes
    links=mat.node_tree.links
    nodes.remove(nodes.get("Principled BSDF"))
    transparent=nodes.new("ShaderNodeBsdfTransparent")
    glass=nodes.new("ShaderNodeBsdfGlossy")
    glass.inputs["Roughness"].default_value=.145
    layer=nodes.new("ShaderNodeLayerWeight")
    layer.inputs["Blend"].default_value=.46
    tint=nodes.new("ShaderNodeValToRGB")
    tint.color_ramp.elements[0].position=.10
    tint.color_ramp.elements[0].color=(.36,.74,.85,1)
    tint.color_ramp.elements[1].position=.90
    tint.color_ramp.elements[1].color=(.82,.67,.90,1)
    shell=nodes.new("ShaderNodeEmission")
    shell.inputs["Strength"].default_value=.36
    color_mix=nodes.new("ShaderNodeMixShader")
    color_mix.inputs[0].default_value=.52
    edge=nodes.new("ShaderNodeMath")
    edge.operation="POWER"
    edge.inputs[1].default_value=3.7
    mix=nodes.new("ShaderNodeMixShader")
    links.new(layer.outputs["Facing"],tint.inputs[0])
    links.new(tint.outputs["Color"],glass.inputs["Color"])
    links.new(tint.outputs["Color"],shell.inputs["Color"])
    links.new(glass.outputs[0],color_mix.inputs[1])
    links.new(shell.outputs[0],color_mix.inputs[2])
    links.new(layer.outputs["Facing"],edge.inputs[0])
    links.new(edge.outputs[0],mix.inputs[0])
    links.new(transparent.outputs[0],mix.inputs[1])
    links.new(color_mix.outputs[0],mix.inputs[2])
    links.new(mix.outputs[0],nodes.get("Material Output").inputs["Surface"])
    obj=mesh.object("Oxygen_Bubble",mat,rig,socket="Head")
    obj.hide_render=True
    obj.hide_set(True)
    return obj


def solid_material(name,hex_color):
    m=bpy.data.materials.new(name)
    m.use_nodes=True
    m.node_tree.nodes.get("Principled BSDF").inputs["Base Color"].default_value=(
        *(c/12.92 if c<=.04045 else ((c+.055)/1.055)**2.4 for c in rgb(hex_color)),1)
    m.node_tree.nodes.get("Principled BSDF").inputs["Roughness"].default_value=.83
    return m


def studio(preview):
    scene=bpy.context.scene
    stage=bpy.data.collections.new("Review Studio")
    scene.collection.children.link(stage)
    mesh=bpy.data.meshes.new("Paper Sweep")
    mesh.from_pydata([(-200,-200,.004),(200,-200,.004),(200,200,.004),(-200,200,.004)],[],[(0,1,2,3)])
    floor=bpy.data.objects.new("Paper Sweep",mesh)
    stage.objects.link(floor)
    paper=solid_material("Warm Concept Paper","F1DBC6")
    paper_shader=paper.node_tree.nodes.get("Principled BSDF")
    paper_shader.inputs["Emission Color"].default_value=paper_shader.inputs["Base Color"].default_value
    paper_shader.inputs["Emission Strength"].default_value=.5
    mesh.materials.append(paper)
    target=(0,0,.77)
    area("Soft key",(-1.4,-2.1,2.5),target,130,1.47,(1,.88,.78),stage)
    area("Cool fill",(1.4,-1.1,1.51),target,53,1.25,(.72,.84,1),stage)
    area("Rim",(.42,1.29,1.89),target,114,1.03,(1,.85,.70),stage)
    area("Eye light",(-.08,-1.39,1.39),(0,0,1.04),12,.55,(1,.97,.92),stage)
    scene.world=bpy.data.worlds.new("Warm Studio")
    scene.world.use_nodes=True
    world=scene.world.node_tree.nodes.get("Background")
    world.inputs["Color"].default_value=(.53,.51,.53,1)
    world.inputs["Strength"].default_value=.52
    camera=bpy.data.objects.new("Review Camera",bpy.data.cameras.new("Review Camera"))
    stage.objects.link(camera)
    scene.camera=camera
    scene.render.engine="CYCLES"
    scene.cycles.samples=10 if preview else 12
    scene.cycles.use_denoising=True
    scene.cycles.adaptive_threshold=.065
    scene.cycles.max_bounces=5
    scene.cycles.transparent_max_bounces=8
    scene.render.image_settings.file_format="PNG"
    scene.render.image_settings.color_mode="RGB"
    scene.render.resolution_x=scene.render.resolution_y=1024
    scene.render.resolution_percentage=42 if preview else 100
    scene.view_settings.view_transform="AgX"
    scene.view_settings.look="AgX - Medium High Contrast"
    scene.render.fps=30
    scene.unit_settings.system="METRIC"
    camera.data.clip_start=.014
    camera.data.clip_end=500
    return camera


def frame_view(camera,position,aim,framing,*,perspective=False):
    camera.location=position
    camera.data.type="PERSP" if perspective else "ORTHO"
    if perspective:
        camera.data.lens=framing
    else:
        camera.data.ortho_scale=framing
    point_at(camera,aim)


def pixels(path):
    image=bpy.data.images.load(str(path),check_existing=False)
    width,height=image.size
    image.colorspace_settings.name="Non-Color"
    data=np.empty(width*height*4,dtype=np.float32)
    image.pixels.foreach_get(data)
    bpy.data.images.remove(image)
    return data.reshape(height,width,4)[...,:3]


def resize_crop(image, region, width, height):
    x0,y0,x1,y1=region
    x=np.clip(np.round(np.linspace(x0,x1-1,width)).astype(int),0,image.shape[1]-1)
    y=np.clip(np.round(np.linspace(y0,y1-1,height)).astype(int),0,image.shape[0]-1)
    return image[y[:,None],x[None,:]]


def review_plate(name, female, preview):
    out=430 if preview else 1024
    canvas=np.full((out,out,3),[.953,.904,.853],np.float32)
    concept=pixels(PROJECT/"docs/references/Atlantean_Character_Concept_v1.png")
    render=pixels(RENDERS/f"{name}_Bubble.png")
    half=out//2
    left=(414,207,791,1012) if female else (21,207,406,1012)
    panel_h=round(out*.92)
    panel_w=round(panel_h*(left[2]-left[0])/(left[3]-left[1]))
    y0=(out-panel_h)//2
    x0=(half-panel_w)//2
    canvas[y0:y0+panel_h,x0:x0+panel_w]=resize_crop(concept,left,panel_w,panel_h)
    h,w,_=render.shape
    crop_w=round(w*.50)
    start=(w-crop_w)//2
    canvas[y0:y0+panel_h,half:half*2]=resize_crop(render,(start,0,start+crop_w,h),half,panel_h)
    write_png(RENDERS/f"{name}_Concept_Comparison.png",np.uint8(np.clip(canvas,0,1)*255+.5))


def expression_plate(name,preview):
    out=430 if preview else 1024
    canvas=np.zeros((out,out,3),np.float32)
    half=out//2
    for index, expression in enumerate(("Joy","Surprise","AngryPuff","StarEyes")):
        image=pixels(RENDERS/f"{name}_Face_{expression}.png")
        h,w,_=image.shape
        col=index%2
        row=1-index//2
        canvas[row*half:(row+1)*half,col*half:(col+1)*half]=resize_crop(image,(0,0,w,h),half,half)
    write_png(RENDERS/f"{name}_Expressions.png",np.uint8(np.clip(canvas,0,1)*255+.5))


def stand_in(snail,position):
    mesh=Surface()
    if snail:
        orb(mesh,(0,.015,.022),(.061,.061,.057),"Glint","Head",segments=24,rows=12)
        orb(mesh,(0,-.033,-.013),(.058,.080,.025),"Glint","Head",segments=24,rows=12)
    else:
        orb(mesh,(0,0,.015),(.093,.051,.038),"Glint","Head",segments=24,rows=12)
        for s in (-1,1):
            orb(mesh,(s*.080,-.045,.019),(.033,.047,.023),"Glint","Head",segments=18,rows=10)
    data=bpy.data.meshes.new("Grip review proxy")
    data.from_pydata(mesh.vertices,[],mesh.faces)
    for polygon in data.polygons:
        polygon.use_smooth=True
    obj=bpy.data.objects.new("Snail grip proxy" if snail else "Crab grip proxy",data)
    bpy.context.collection.objects.link(obj)
    obj.location=position
    obj.data.materials.append(solid_material("Grip proxy","B5AEA3" if snail else "BA9883"))
    return obj


def render_review(name,rig,actions,head,hair_obj,ear_obj,objects,bubble_obj,tiara,camera,preview):
    scene=bpy.context.scene
    def render(label):
        scene.render.filepath=str(RENDERS/f"{name}_{label}.png")
        bpy.ops.render.render(write_still=True)
    set_motion(rig,actions,"Idle",1)
    for label,pos in (("Front",(0,-2.8,.81)),("Side",(2.8,0,.80)),("Back",(0,2.8,.82)),
                      ("ThreeQuarter",(1.50,-2.8,.91))):
        frame_view(camera,pos,(0,0,.650),1.49)
        render(label)
    frame_view(camera,(.60,-2.8,1.10),(0,0,1.075),.65)
    render("Face")
    keys=head.data.shape_keys.key_blocks
    for expression in ("Joy","Surprise","AngryPuff","StarEyes"):
        keys[expression].value=1
        render("Face_"+expression)
        keys[expression].value=0
    tiara.hide_set(False)
    tiara.hide_render=False
    frame_view(camera,(-1,-2.8,1.20),(0,-.012,.978),.76)
    render("Accessories")
    tiara.hide_set(True)
    tiara.hide_render=True
    bubble_obj.hide_set(False)
    bubble_obj.hide_render=False
    frame_view(camera,(.89,-2.8,.92),(0,0,.666),1.50)
    render("Bubble")
    bubble_obj.hide_render=True
    bubble_obj.hide_set(True)
    fp_hidden=(head,hair_obj,ear_obj,*(obj for obj in objects if obj.parent_bone in ("Earring_L","Earring_R","Hair_Ornament")))
    for obj in fp_hidden:
        obj.hide_render=True
    for name_clip in ("HoldCrab","HoldSnail"):
        set_motion(rig,actions,name_clip,1)
        bpy.context.view_layer.update()
        eye=(rig.pose.bones["LeftEye"].head+rig.pose.bones["RightEye"].head)*.5
        left=rig.pose.bones["Hand_L_Grip"].head
        right=rig.pose.bones["Hand_R_Grip"].head
        midpoint=(left+right)*.5
        proxy=stand_in(name_clip=="HoldSnail",midpoint+Vector((0,-.029,.023)))
        for label,pitch in ((name_clip,None),(name_clip+"_PitchMinus60",-60),
                            (name_clip+"_PitchPlus60",60)):
            if pitch is not None and name_clip!="HoldCrab":
                continue
            aim=midpoint if pitch is None else eye+Vector((0,-cos(radians(pitch)),sin(radians(pitch))))
            frame_view(camera,eye,aim,16.6,perspective=True)
            render("FirstPerson_"+label)
        bpy.data.objects.remove(proxy,do_unlink=True)
    for obj in fp_hidden:
        obj.hide_render=False
    review_plate(name,name.endswith("Female"),preview)
    expression_plate(name,preview)


def export_expressions(rig,head,model_name,objects,shape_clips):
    # Blender FBX takes iterate object NLA strips, so drive the Key datablock from
    # temporary rig properties. Remove drivers/tracks after the FBX takes are sampled.
    animation=rig.animation_data_create()
    animation.action=None
    keys=head.data.shape_keys.key_blocks
    for shape in MORPHS:
        prop="_Expression_"+shape
        rig[prop]=0.
        driver=keys[shape].driver_add("value").driver
        driver.type="AVERAGE"
        variable=driver.variables.new()
        variable.type="SINGLE_PROP"
        variable.targets[0].id=rig
        variable.targets[0].data_path=f'["{prop}"]'
    actions=[]
    for name, source in shape_clips.items():
        action=bpy.data.actions.new("FBX Take "+name)
        actions.append(action)
        animation.action=action
        animation.action_slot=action.slots.new("OBJECT",rig.name)
        key_slot=source.slots[0]
        curves=source.layers[0].strips[0].channelbag(key_slot).fcurves
        for fc in curves:
            shape=fc.data_path.split('"')[1]
            prop="_Expression_"+shape
            for point in fc.keyframe_points:
                frame,value=point.co
                rig[prop]=value
                rig.keyframe_insert(data_path=f'["{prop}"]',frame=frame,group="Expressions")
        animation.action=None
        track=animation.nla_tracks.new()
        track.name=name
        strip=track.strips.new(name,1,action)
        strip.name=name
        strip.blend_type="REPLACE"
        strip.extrapolation="NOTHING"
    bpy.context.scene.frame_set(1)
    export_fbx(model_name+".fbx",rig,objects,expressions=True)
    for track in tuple(animation.nla_tracks):
        animation.nla_tracks.remove(track)
    for action in actions:
        bpy.data.actions.remove(action)
    for shape in MORPHS:
        keys[shape].driver_remove("value")
        keys[shape].value=0
        del rig["_Expression_"+shape]


def reset():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.context.preferences.filepaths.save_version=0
    bpy.context.preferences.filepaths.file_preview_type="NONE"
    bpy.context.scene.render.fps=30
    bpy.context.scene.unit_settings.system="METRIC"


def build(female, args, write_animations):
    reset()
    name="Atlantean_"+("Female" if female else "Male")
    rig=make_rig()
    material=make_atlas(female)
    mesh=Surface()
    facial_skin(mesh)
    eyes(mesh,female)
    mouth(mesh)
    head=mesh.object("Head_Facial",material,rig,MORPHS)
    mesh=Surface()
    ears(mesh)
    ear_obj=mesh.object("Head_Ears",material,rig)
    mesh=Surface()
    hair(mesh,female)
    hair_obj=mesh.object("Head_Hair",material,rig)
    mesh=Surface()
    torso(mesh,female)
    for side in ("Left","Right"):
        arm_and_hand(mesh,side,female)
        leg_and_sandal(mesh,side,female)
    cloth(mesh,female)
    body=mesh.object("Body_Clothing_Hands",material,rig)
    primary=(head,ear_obj,hair_obj,body)
    modules=accessories(rig,material,female)
    tiara=modules[-1]
    bubble_obj=bubble(rig)
    shapes=shape_actions(head)
    actions=motion_actions(rig)
    rig.animation_data.action=None
    for bone in rig.pose.bones:
        bone.matrix_basis.identity()
    bpy.context.scene.frame_set(1)
    bubble_obj.hide_set(False)
    all_objects=(*primary,*modules,bubble_obj)
    export_expressions(rig,head,name,all_objects,shapes)
    bubble_obj.hide_set(True)
    tiara.hide_render=True
    tiara.hide_set(True)
    if write_animations:
        export_fbx("Atlantean_Animations.fbx",rig,(),animation=True)
    camera=studio(args.preview)
    frame_view(camera,(1.5,-2.8,.91),(0,0,.65),1.49)
    set_motion(rig,actions,"Idle",1)
    scene=bpy.context.scene
    scene.frame_start,scene.frame_end=1,121
    scene.render.filepath=f"//../Renders/{name}_ThreeQuarter.png"
    for screen in bpy.data.screens:
        for editor in screen.areas:
            if editor.type=="VIEW_3D":
                viewport=editor.spaces.active
                viewport.region_3d.view_perspective="CAMERA"
                viewport.overlay.show_overlays=False
                viewport.shading.color_type="MATERIAL"
    face_animation=head.data.shape_keys.animation_data
    face_animation.action=shapes["IdleBlink"]
    face_animation.action_slot=shapes["IdleBlink"].slots[0]
    scene.frame_set(1)
    bpy.ops.wm.save_as_mainfile(filepath=str(SOURCE/(name+".blend")),relative_remap=False,compress=True)
    face_animation.action=None
    tris={obj.name:len(obj.data.loop_triangles) for obj in all_objects}
    base=sum(tris[obj.name] for obj in primary)
    height=max(v.co.z for obj in primary for v in obj.data.vertices)
    print(f"ASSET {name}: base_triangles={base}; height={height:.3f} m; eye={EYE_Z:.3f} m; "
          f"bones={len(skeleton())}; render_materials=2; sections={tris}",flush=True)
    assert 15000<=base<=40000, (name,base)
    print("SOCKETS", ", ".join(SOCKETS),flush=True)
    print("MORPHS", ", ".join(MORPHS),flush=True)
    print("CLIPS", ", ".join(f"{clip}:1-{end}" for clip,(end,_) in CLIPS.items()),
          f"DigCrab.Contact={DIG_CONTACT}",flush=True)
    if not args.no_render:
        render_review(name,rig,actions,head,hair_obj,ear_obj,all_objects,bubble_obj,tiara,camera,args.preview)


def main():
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--no-render",action="store_true")
    parser.add_argument("--preview",action="store_true")
    parser.add_argument("--keep-animations",action="store_true",
                        help="Keep the existing shared animation FBX during an art-only rebuild.")
    parser.add_argument("--character",choices=("male","female","both"),default="both")
    args=parser.parse_args(sys.argv[sys.argv.index("--")+1:] if "--" in sys.argv else [])
    for path in (EXPORT,RENDERS):
        path.mkdir(parents=True,exist_ok=True)
    if args.character!="female":
        build(False,args,not args.keep_animations)
    if args.character!="male":
        build(True,args,args.character=="female" and not args.keep_animations)


if __name__=="__main__":
    main()






