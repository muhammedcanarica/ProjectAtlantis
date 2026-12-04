"""Shared humanoid rest pose, socket definitions and sampled animation."""

from math import cos, pi, sin
import bpy
from mathutils import Matrix, Quaternion, Vector

from character_pipeline import TAU

EYE_Z = 1.055
EYE_Y = -.117
MORPHS = ("Blink_L", "Blink_R", "Joy", "Surprise", "AngryPuff", "StarEyes",
          "Mouth_A", "Smile", "Frown")
DIG_CONTACT = 13
CLIPS = {
    "Idle": (121, True), "Swim": (61, True), "SwimIdle": (91, True), "Walk": (41, True),
    "HoldCrab": (31, True), "DigCrab": (31, False), "HoldSnail": (31, True),
    "SuckSnail": (49, True), "Equip": (25, False), "Carry": (41, True), "Wave": (61, False),
}
SOCKETS = ("Earring_L", "Earring_R", "Necklace", "Bracelet_L", "Bracelet_R",
           "Head_Top", "Hair_Ornament", "Belt", "Hand_R_Grip", "Hand_L_Grip")
FINGERS = ("Index", "Middle", "Ring", "Little", "Thumb")


def hand_path(side, finger):
    s = 1 if side == "Left" else -1
    index = FINGERS.index(finger)
    if index == 4:
        return [(s*.394,-.019,.747),(s*.402,-.036,.739),
                (s*.410,-.048,.727),(s*.417,-.052,.716)]
    y = (-.018, -.001, .015, .028)[index]
    length = (.046, .053, .048, .039)[index]
    x = (.440, .447, .448, .444)[index]
    return [(s*(x+length*t*.82),y+(.003*t if index > 1 else -.002*t),
             .716 - length*t*.67) for t in (0,.40,.72,1)]


def skeleton():
    bones = {}
    def add(name, head, tail, parent=None, deform=True):
        bones[name] = (head,tail,parent,deform)
    add("Hips", (0,0,.512),(0,0,.593))
    add("Spine", (0,0,.593),(0,0,.684),"Hips")
    add("Chest", (0,0,.684),(0,0,.754),"Spine")
    add("UpperChest", (0,0,.754),(0,0,.836),"Chest")
    add("Neck", (0,0,.836),(0,0,.929),"UpperChest")
    add("Head", (0,0,.929),(0,0,1.213),"Neck")
    add("Jaw", (0,.024,1.005),(0,-.106,.947),"Head")
    add("Necklace",(0,-.065,.835),(0,-.090,.795),"UpperChest",False)
    add("Belt",(0,0,.573),(0,0,.619),"Hips",False)
    add("Head_Top",(0,.028,1.233),(0,.028,1.27),"Head",False)
    add("Hair_Ornament",(.074,-.019,1.169),(.074,-.019,1.204),"Head",False)
    for side,s in (("Left",1),("Right",-1)):
        label = side[0]
        def p(x,y,z):
            return (x*s,y,z)
        add(side+"Eye",p(.070,EYE_Y,EYE_Z),p(.070,EYE_Y-.039,EYE_Z),"Head")
        add("Ear_"+label+"_01",p(.149,.012,1.015),p(.204,.007,1.022),"Head")
        add("Ear_"+label+"_02",p(.204,.007,1.022),p(.257,.020,1.057),"Ear_"+label+"_01")
        add("Earring_"+label,p(.199,-.009,.997),p(.199,-.009,.976),"Ear_"+label+"_01",False)
        add(side+"Shoulder",p(.046,0,.821),p(.123,0,.809),"UpperChest")
        arm = [p(.123,0,.809),p(.255,0,.761),p(.379,-.003,.729),p(.442,0,.715)]
        for i,(part,parent) in enumerate((("UpperArm","Shoulder"),("LowerArm","UpperArm"),("Hand","LowerArm"))):
            add(side+part,arm[i],arm[i+1],side+parent)
        add("Bracelet_"+label,p(.348,-.002,.737),p(.373,-.002,.730),side+"LowerArm",False)
        add("Hand_"+label+"_Grip",p(.435,-.025,.708),p(.435,-.062,.708),side+"Hand",False)
        for finger in FINGERS:
            path = hand_path(side,finger)
            parent = side+"Hand"
            for index in range(3):
                name = side+finger+str(index+1)
                add(name,path[index],path[index+1],parent)
                parent = name
        leg = [p(.079,.003,.537),p(.084,-.014,.326),p(.088,.004,.107),p(.088,-.079,.053),p(.088,-.130,.045)]
        for i,part in enumerate(("UpperLeg","LowerLeg","Foot","Toes")):
            parent = "Hips" if i == 0 else side+("UpperLeg","LowerLeg","Foot")[i-1]
            add(side+part,leg[i],leg[i+1],parent)
        for section, points in (
            ("FrontHair",(p(.109,-.083,1.178),p(.164,-.098,1.074),p(.163,-.088,.956))),
            ("BackHair",(p(.109,.079,1.182),p(.148,.112,1.055),p(.139,.090,.921))),
            ("SideBraid",(p(.108,.052,1.152),p(.172,.054,1.014),p(.169,.006,.883))),
            ("Cloth",(p(.094,-.061,.572),p(.121,-.073,.451),p(.132,-.079,.343))),
        ):
            parent = "Hips" if section == "Cloth" else "Head"
            for i in range(2):
                name = f"{section}_{label}_{i+1:02}"
                add(name, points[i], points[i+1], parent)
                parent = name
    return bones


def make_rig():
    data = bpy.data.armatures.new("AtlanteanHumanoid")
    rig = bpy.data.objects.new("AtlanteanRig",data)
    bpy.context.collection.objects.link(rig)
    bpy.context.view_layer.objects.active = rig
    rig.show_in_front = True
    data.display_type = "OCTAHEDRAL"
    bpy.ops.object.mode_set(mode="EDIT")
    for name,(head,tail,parent,deform) in skeleton().items():
        bone = data.edit_bones.new(name)
        bone.head, bone.tail = head, tail
        bone.use_deform = deform
        if parent:
            bone.parent = data.edit_bones[parent]
            bone.use_connect = (bone.parent.tail-bone.head).length < .00001 and name not in ("LeftUpperArm","RightUpperArm")
        bone.align_roll(Vector((0,-1,0)) if abs((bone.tail-bone.head).normalized().y) < .94 else Vector((0,0,1)))
    bpy.ops.object.mode_set(mode="OBJECT")
    for bone in rig.pose.bones:
        bone.rotation_mode = "QUATERNION"
    return rig


def axis_rotation(axis, degrees):
    return Quaternion(Vector(axis), degrees*pi/180)


def world_rotation(bone, desired):
    """Express a rest-space rotation in Blender's local bone coordinates."""
    rest = bone.bone.matrix_local.to_quaternion()
    return rest.inverted() @ desired @ rest


def aim_world(bone, target, up=(0,0,1)):
    """Assign a pose-space direction and keep the anatomical palm/foot roll stable."""
    y = Vector(target).normalized()
    z = Vector(up) - y*y.dot(Vector(up))
    if z.length < .01:
        z = Vector((1, 0, 0))-y*y.x
    z.normalize()
    x = y.cross(z).normalized()
    world = Matrix((x,y,x.cross(y))).transposed().to_quaternion()
    parent = bone.parent
    if not parent:
        return bone.bone.matrix_local.to_quaternion().inverted() @ world
    rest = parent.bone.matrix_local.to_quaternion().inverted() @ bone.bone.matrix_local.to_quaternion()
    return rest.inverted() @ parent.matrix.to_quaternion().inverted() @ world


def arms(rig, side, target, palm_normal, curl):
    """Two-bone analytic solve with an outward/down anatomical elbow pole."""
    s = 1 if side == "Left" else -1
    upper, forearm, hand = (rig.pose.bones[side+p] for p in ("UpperArm","LowerArm","Hand"))
    bpy.context.view_layer.update()
    shoulder = upper.head.copy()
    step = Vector(target)-shoulder
    length = min(max(step.length,.033), upper.length+forearm.length-.002)
    direction = step.normalized()
    goal = shoulder+direction*length
    pole = Vector((s*.73,.19,-.85))
    pole = (pole-direction*pole.dot(direction)).normalized()
    reach = (upper.length**2-forearm.length**2+length**2)/(2*length)
    elbow = shoulder + direction*reach + pole*max(0,upper.length**2-reach**2)**.5
    upper.rotation_quaternion = aim_world(upper,elbow-shoulder,(0,-1,0))
    bpy.context.view_layer.update()
    forearm.rotation_quaternion = aim_world(forearm,goal-elbow,(0,-1,0))
    bpy.context.view_layer.update()
    hand.rotation_quaternion = aim_world(hand,Vector((-s*.20,-1,-.05)),palm_normal)
    for finger in FINGERS:
        for i in range(1,4):
            bone = rig.pose.bones[side+finger+str(i)]
            bone.rotation_quaternion = axis_rotation((1,0,0),curl*(.55 if finger == "Thumb" else 1)*(1+.15*i))


def pose(rig, clip, t):
    for bone in rig.pose.bones:
        bone.rotation_quaternion.identity()
        bone.location = (0,0,0)

    def rotate(name, axis, degrees):
        bone = rig.pose.bones[name]
        bone.rotation_quaternion = world_rotation(bone,axis_rotation(axis,degrees))

    cycle = TAU*t
    holds = ("HoldCrab","HoldSnail","DigCrab","SuckSnail","Equip","Carry")
    move = sin(cycle)
    spine = (2.2 if clip == "Idle" else 1.1)*move
    if clip == "Swim":
        spine += 66
    if clip in holds:
        spine -= 6 if clip != "DigCrab" else 9
    rotate("Spine",(1,0,0),spine*.66)
    rotate("Chest",(1,0,0),spine*.34)
    rotate("Head",(1,0,0), -34 if clip == "Swim" else -2*sin(cycle))
    hips = rig.pose.bones["Hips"]
    bob = {"Idle":.005,"Swim":.021,"SwimIdle":.024,"Walk":.016,"Carry":.009}.get(clip,.004)
    height = bob*(1-cos(cycle*(2 if clip in ("Walk","Carry") else 1)))/2
    hips.location = hips.bone.matrix_local.to_3x3().inverted() @ Vector((0,0,height))
    for side,s,phase in (("Left",1,0),("Right",-1,pi)):
        label = side[0]
        p = cycle+phase
        swing = sin(p)
        for chain, amplitude in (("FrontHair",4),("BackHair",5),("SideBraid",5),("Cloth",5)):
            if clip in ("Swim","SwimIdle"):
                amplitude *= 2
            for i in (1,2):
                rotate(f"{chain}_{label}_{i:02}",(1,0,0),amplitude*sin(p-i*.55))
        rotate("Ear_"+label+"_01",(0,1,0),s*2.4*sin(p+.25))
        if clip in ("Walk","Carry"):
            rotate(side+"UpperLeg",(1,0,0),swing*(28 if clip=="Walk" else 16))
            rotate(side+"LowerLeg",(1,0,0),-max(0,-cos(p))*29)
            rotate(side+"Foot",(1,0,0),7*cos(p))
        elif clip in ("Swim","SwimIdle"):
            rotate(side+"UpperLeg",(1,0,0),(46 if clip=="Swim" else 0)+swing*21)
            rotate(side+"LowerLeg",(1,0,0),-17-11*cos(p))
            rotate(side+"Foot",(1,0,0),-21)
        if clip in holds:
            snail = clip in ("HoldSnail","SuckSnail")
            pulse = (.5-.5*cos(cycle*2)) if clip == "SuckSnail" else 0
            contact = max(0,1-abs(t-.40)/(.28 if t < .4 else .40)) if clip == "DigCrab" else 0
            contact = contact*contact*(3-2*contact)
            lift = max(0,1-abs(t-.76)/.25)*.057 if clip=="DigCrab" else 0
            equip = (1-t)**2 if clip=="Equip" else 0
            x = s*(.094 if snail else .101) + (.014 if s==-1 and not snail else .008 if s==1 else 0)
            y = -.235-.034*contact+.018*pulse+.081*equip
            z = (.764 if snail else .744) - (.028 if s==-1 and not snail else .004 if s==-1 else 0) - .085*contact + lift-.119*equip
            if clip=="Carry":
                x *= 1.52
                z -= .067
            arms(rig,side,(x,y,z+height),(s*.32,-.09,1),22+8*pulse)
        elif clip == "Swim":
            arms(rig,side,(s*(.19+.10*cos(p)),-.23-.08*sin(p),.675+.19*sin(p)),
                 (0,-.4,-1),9)
        elif clip == "SwimIdle":
            arms(rig,side,(s*(.248+.064*sin(p)),-.12-.05*cos(p),.704+.035*cos(p)),
                 (0,-.4,-1),11)
        elif clip == "Wave" and side == "Right":
            raise_arm = sin(pi*t)**.60
            arms(rig,side,(-.206-.106*raise_arm+sin(7*cycle)*.035*raise_arm,
                           -.064-.055*raise_arm,.646+.372*raise_arm),(0,1,0),7)
        else:
            rotate(side+"UpperArm",(0,1,0),s*(41+2*move))
            rotate(side+"LowerArm",(1,0,0),9+(swing*30 if clip=="Walk" else 0))


def motion_actions(rig):
    result = {}
    scene = bpy.context.scene
    animation = rig.animation_data_create()
    layer = bpy.context.view_layer
    moving = tuple(bone for bone in rig.pose.bones if bone.name not in SOCKETS)
    for clip,(end,_) in CLIPS.items():
        action = bpy.data.actions.new(clip)
        action.use_fake_user = True
        action.use_frame_range = True
        action.frame_start, action.frame_end = 1,end
        animation.action = action
        animation.action_slot = action.slots.new("OBJECT", rig.name)
        if clip == "DigCrab":
            action.pose_markers.new("Contact").frame = DIG_CONTACT
        for frame in range(1,end+1):
            pose(rig,clip,(frame-1)/(end-1))
            layer.update()
            for bone in moving:
                bone.keyframe_insert("rotation_quaternion",frame=frame,group=bone.name)
            rig.pose.bones["Hips"].keyframe_insert("location",frame=frame,group="Hips")
        result[clip] = action
    animation.action = None
    pose(rig,"Idle",0)
    scene.frame_set(1)
    return result


def set_motion(rig, actions, name, frame):
    animation = rig.animation_data
    animation.action = actions[name]
    animation.action_slot = actions[name].slots[0]
    bpy.context.scene.frame_set(frame)


def shape_actions(head):
    keys = head.data.shape_keys
    animation = keys.animation_data_create()
    actions = {}
    names = MORPHS + ("IdleBlink",)
    for name in names:
        action = bpy.data.actions.new(name)
        action.use_fake_user = True
        animation.action = action
        animation.action_slot = action.slots.new("KEY",keys.name)
        driven = ("Blink_L","Blink_R") if name == "IdleBlink" else (name,)
        frames = ((1,0),(54,0),(57,1),(60,0),(121,0)) if name == "IdleBlink" else (
                  (1,0),(5,1),(8,0)) if name.startswith("Blink") else ((1,0),(8,1),(20,1),(30,0))
        for shape in MORPHS:
            for frame,value in frames:
                keys.key_blocks[shape].value = value if shape in driven else 0.
                keys.key_blocks[shape].keyframe_insert("value",frame=frame,group=shape)
        actions[name] = action
    animation.action = None
    for key in keys.key_blocks:
        key.value = 0
    return actions

