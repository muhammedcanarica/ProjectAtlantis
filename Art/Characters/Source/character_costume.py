"""Tailored cloth cages, limb skin, and socket-bound costume accessories."""

from math import cos, pi, sin

from mathutils import Vector

from character_pipeline import Surface, TAU, joint, orb, spline, tube
from character_rig import FINGERS, hand_path

TORSO = ((.490,.092,.062,.004),(.516,.128,.080,.004),(.552,.134,.081,.004),
         (.591,.116,.073,.004),(.632,.111,.075,.003),(.687,.130,.084,.004),
         (.744,.143,.083,.003),(.790,.138,.076,.002),(.821,.103,.062,.001),
         (.850,.068,.053,.001),(.878,.049,.045,.002))
TAILOR = tuple(spline(TORSO,2))


def torso_section(z):
    for a,b in zip(TAILOR,TAILOR[1:]):
        if z <= b[0]:
            t = max(0,min(1,(z-a[0])/(b[0]-a[0])))
            return tuple(a[i]+(b[i]-a[i])*t for i in (1,2,3))
    return tuple(TAILOR[-1][1:])


def trunk_weights(u,v,p):
    z = p[2]
    for start,end,a,b in ((.49,.61,"Hips","Spine"),(.61,.704,"Spine","Chest"),
                          (.704,.799,"Chest","UpperChest")):
        if z < end:
            t=max(0,min(1,(z-start)/(end-start)))
            return {a:1-t*t*(3-2*t),b:t*t*(3-2*t)}
    return {"UpperChest":1}


def garment_point(z,a,lift=0):
    x,y,cy=torso_section(z)
    folds=.003*sin(8*a+11*z)+.002*cos(15*a-21*z)
    return ((x+lift+folds)*sin(a),cy-(y+lift+folds)*cos(a),z)


def ribbon(surface, chart, weights, point, *, steps=32, samples=4, repeat=1, reverse=False):
    rows = [[point(i/steps,j/samples) for j in range(samples+1)] for i in range(steps+1)]
    surface.grid(rows,chart,weights,wrap=False,reverse=reverse,
                 uv=lambda u,v,p:(min(1,v*repeat%1) if repeat!=1 else v,u))


def torso(surface, female):
    rings = [[garment_point(z,j*TAU/28) for j in range(28)] for z,*_ in TAILOR]
    surface.grid(rings,"Skin",trunk_weights)
    # Expose the shoulders above the lavender bodice or the male tunic opening.
    def underlayer(t,w):
        a=t*TAU
        neckline=(.768+.035*sin(a)-.010*max(0,cos(a)) if female else
                  .851-.024*max(0,cos(a))-.009*cos(2*a))
        return garment_point(.503+(neckline-.503)*w,a,.005)
    ribbon(surface,"Lavender" if female else "DarkTeal",trunk_weights,underlayer,
           steps=36,samples=9,reverse=True)
    tube(surface,[(0,.003,.812,.058,.047),(0,.006,.849,.052,.044),(0,.010,.879,.052,.042),
                  (0,.011,.930,.055,.047)],"Skin",joint("UpperChest","Neck",.48,.26),sides=20,steps=3)
    cloth_chart, trim_chart = ("Cream","CreamWave") if female else ("Teal","TealKey")
    def wrap(t,w):
        a=TAU*t
        diagonal=(.716+.077*sin(a+.11) if female else .723-.085*sin(a-.02))
        z=diagonal+(w-.5)*(.107 if female else .112)
        return garment_point(z,a,.014)
    # The woven border occupies the edge of the same fabric, with matched
    # control points at the seam so the trim stays flat through animation.
    ribbon(surface,cloth_chart,trunk_weights,lambda t,w:wrap(t,.28+w*.72),
           steps=40,samples=6,reverse=True)
    for start in (0,.25,.50,.75):
        ribbon(surface,trim_chart,trunk_weights,lambda t,w:wrap(start+t*.25,w*.28),
               steps=10,samples=4,reverse=True)
    belt_rows = [[garment_point(.554+t*.058,j*TAU/36,.015) for j in range(36)] for t in (0,.18,.78,1)]
    surface.grid(belt_rows,"Teal" if female else "Cream","Hips")


def arm_and_hand(surface, side, female):
    s = 1 if side == "Left" else -1
    def p(x,y,z,w,d):
        return s*x,y,z,w,d
    weights = joint(side+"UpperArm",side+"LowerArm",.51,.14)
    arm=[p(.100,.000,.805,.050,.048),p(.143,.000,.802,.050,.047),
         p(.197,-.002,.784,.042,.040),p(.254,-.003,.761,.033,.035),
         p(.292,-.002,.753,.033,.035),p(.338,-.001,.740,.027,.028),
         p(.379,-.003,.729,.021,.023),p(.400,-.005,.724,.020,.020)]
    tube(surface,arm,"Forearm",joint(side+"UpperArm",side+"LowerArm",.51,.14),
         sides=14,steps=2)
    if female:
        band=[p(.163,-.001,.793,.049,.047),p(.170,-.001,.791,.052,.049),
              p(.190,-.002,.785,.050,.048),p(.207,-.003,.780,.046,.044)]
        tube(surface,band,"TealWave",side+"UpperArm",sides=24,steps=2,
             uv=lambda u,v,p:(u,1-v))
    else:
        sleeve=[p(.093,.001,.812,.056,.054),p(.126,.000,.807,.057,.054),
                p(.157,-.001,.797,.055,.051),p(.186,-.001,.786,.050,.047),
                p(.209,-.003,.779,.045,.044)]
        tube(surface,sleeve,"CreamSpiral",side+"UpperArm",sides=16,steps=3)
        tube(surface,[p(.187,-.002,.787,.050,.048),p(.196,-.002,.784,.050,.048),
                      p(.209,-.003,.779,.046,.045),p(.211,-.003,.778,.043,.042)],
             "CreamKey",side+"UpperArm",sides=20,steps=2)
    tube(surface,[p(.367,-.003,.731,.020,.021),p(.384,-.005,.728,.023,.026),
                  p(.410,.001,.721,.027,.035),p(.433,.002,.715,.023,.035),
                  p(.451,.006,.710,.014,.028)],"Skin",
         joint(side+"LowerArm",side+"Hand",.23,.23),sides=14,steps=3)
    for finger in FINGERS:
        path=hand_path(side,finger)
        sizes=(.010,.010,.009,.008,.012) if female else (.011,.011,.010,.009,.013)
        width=sizes[FINGERS.index(finger)]
        sections=[(*path[0],width,width*.92)]
        for i in range(1,4):
            radius=width*(.94 if i==1 else .82 if i==2 else .40)
            sections.append((*path[i],radius,radius*.92))
        def finger_weights(u,v,p):
            for start,end,a,b in ((0,.20,side+"Hand",side+finger+"1"),
                                   (.20,.54,side+finger+"1",side+finger+"2"),
                                   (.54,.81,side+finger+"2",side+finger+"3")):
                if v<end:
                    t=(v-start)/(end-start)
                    return {a:1-t,b:t}
            return {side+finger+"3":1.}
        tube(surface,sections,"Skin",finger_weights,sides=8,steps=2)
        tip=Vector(path[-1])
        direction=(tip-Vector(path[-2])).normalized()
        tip -= direction*.008
        tip.y += width*.72
        orb(surface,tip,(width*.64,.0024,.0055),"Shell",side+finger+"3",
            segments=8,rows=4,angle=-s*.64)


def leg_and_sandal(surface, side, female):
    s=1 if side=="Left" else -1
    x=s*.088
    weights=joint(side+"LowerLeg",side+"UpperLeg",.49,.22)
    if female:
        tube(surface,[(x,.008,.051,.029,.031),(x,.000,.125,.033,.033),
                      (x,.000,.177,.037,.035),(x,-.005,.239,.047,.044),
                      (x,-.013,.321,.046,.048),(x,-.011,.384,.052,.050),
                      (x,.002,.472,.067,.068),(x,.003,.527,.051,.052)],
             "Skin",weights,sides=16,steps=2)
    else:
        tube(surface,[(x,.008,.051,.029,.031),(x,.002,.14,.032,.034),
                      (x,-.001,.223,.037,.039)],"Skin",side+"LowerLeg",sides=16,steps=4)
        cage=[(x,-.002,.176,.046,.042),(x,-.003,.195,.052,.049),
              (x*1.08,-.008,.236,.067,.064),(x*1.10,-.004,.287,.073,.071),
              (x*1.06,.000,.355,.074,.074),(x,.003,.443,.069,.073),(x*.86,.004,.527,.056,.058)]
        rings=[]
        for i,(cx,y,z,w,d) in enumerate(spline(cage,3)):
            row=[]
            for j in range(20):
                a=TAU*j/20
                fold=1+.055*cos(6*a+.3*sin(8*z))+.041*cos(10*a-z*12)
                row.append((cx+w*fold*sin(a),y-d*fold*cos(a),z))
            rings.append(row)
        surface.grid(rings,"Teal",weights)
        tube(surface,[(x,0,.172,.041,.036),(x,0,.181,.046,.041),(x,0,.197,.046,.042)],
             "TealKey",side+"LowerLeg",sides=16,steps=2)
    shoe=[(x,.045,.036,.035,.018),(x,.030,.046,.043,.025),
          (x,-.027,.044,.049,.024),(x,-.083,.038,.053,.019),
          (x,-.122,.034,.046,.014),(x,-.137,.033,.032,.010)]
    tube(surface,shoe,"Skin",joint(side+"Foot",side+"Toes",.72,.13),sides=16,steps=3,orient=(0,0,1))
    sole=[(px,y,z-.022,w*1.075,.011) for px,y,z,w,d in shoe]
    tube(surface,sole,"Sole",joint(side+"Foot",side+"Toes",.72,.13),sides=14,steps=2,orient=(0,0,1))
    for y,w in ((-.093,.045),(-.061,.048)):
        sections=[(x+w*cos(a),y+.013*sin(a),.025+.041*sin(a),.010,.006)
                  for a in (i*pi/8 for i in range(9))]
        tube(surface,sections,"Leather",side+"Foot",sides=8,steps=2,orient=(0,-1,0))
    for i in range(5):
        toe_x=x+s*(-.035+i*.015)
        y=-.111-.014*sin(pi*(i+1)/6)
        orb(surface,(toe_x,y,.041),(.0094,.017-.001*i,.0093),"Skin",side+"Toes",segments=10,rows=6)
    ankle=side+"LowerLeg"
    cuff_ease=.004 if female else 0
    cuff=[(x,.007,.078,.030,.030),(x,.004,.089,.035,.035),
          (x,.003,.111,.037,.038),(x,.002,.140,.038,.040),
          (x,.001,.158,.036+cuff_ease,.037+cuff_ease),
          (x,.001,.167,.040 if female else .033,.040 if female else .034)]
    tube(surface,cuff,"Wrap",ankle,sides=20,steps=2,flutes=.036)
    for i in range(2):
        z=.096+i*.042
        def binding(t,w):
            a=t*TAU
            return (x+.0385*sin(a),.003-.041*cos(a),z+.016*sin(a+i*pi)+(w-.5)*.021)
        ribbon(surface,"Cream" if i else "Wrap",ankle,binding,steps=22,samples=2,reverse=True)
    for start in (0,pi):
        tie=[(x+.041*sin(a),.001-.043*cos(a),.115+.019*sin(a+start),.0034,.0034)
             for a in (i*TAU/18 for i in range(19))]
        tube(surface,tie,"Leather",ankle,sides=7,steps=1,orient=(0,0,1))
    for direction in (-1,1):
        tail=[(x,-.046,.112,.0032,.0032),(x+direction*.013,-.049,.104,.003,.003),
              (x+direction*.021,-.046,.092,.0025,.0025)]
        tube(surface,tail,"Gold",ankle,sides=7,steps=2)
        orb(surface,tail[-1][:3],(.0048,.0043,.006),"Gold",ankle,segments=8,rows=4)
    orb(surface,(x,-.051,.115),(.008,.006,.008),"SeaBead" if female else "Pearl",
        ankle,segments=10,rows=6)


def cloth(surface,female):
    def build(chart, detail, side, start, span, hem, rise, outward, tilt, panel=False):
        def cloth_weight(u,v,p):
            s = min(1,max(0,(.567-p[2])/.085))
            w = min(1,max(0,(.438-p[2])/.069))
            return {"Hips":1-s,f"Cloth_{side}_01":s*(1-w),f"Cloth_{side}_02":s*w}
        def points(t,v,edge=0):
            angle=start+span*t+tilt*v
            low=hem+rise*cos(pi*t)+.010*cos(TAU*t)
            z=.581+(low-.581)*v
            drop=(.581-z)/.32 if female else v
            # Evaluate each layer against the same form at this height.
            # A longer inner layer has the same clearance beneath a short hem.
            ease=.028*sin(pi*min(1,drop/.92))**.8 if female else 0
            radius=.129 + (.043 if female else .027)*drop + outward + ease
            fold=.007*cos(7*angle+2*drop)+.004*cos(13*angle+2*drop)
            return ((radius+fold+edge)*sin(angle),
                    .007-(.092+.030*drop+fold+outward+ease+edge)*cos(angle),z)
        # The two faces and connected folded hems share the same drape.
        steps=26 if abs(span)>1 else 10
        if panel:
            rows=[[points(i/10,j/20) for i in range(11)] for j in range(21)]
            surface.grid(rows,chart,cloth_weight,wrap=False,reverse=True,uv=lambda u,v,p:(v,u))
        else:
            ribbon(surface,chart,cloth_weight,points,steps=steps,samples=5,reverse=span<0)
        ribbon(surface,chart,cloth_weight,lambda t,v:points(t,v,-.004),steps=steps,samples=2,reverse=span>0)
        for v in (0,1):
            ribbon(surface,chart,cloth_weight,lambda t,w:points(t,v,-w*.004),
                   steps=steps,samples=1,reverse=(span<0)==(v==1))
        for f in (0,1):
            ribbon(surface,"Gold",cloth_weight,lambda t,v:points(f,t,.001-v*.006),
                   steps=12,samples=2,reverse=f==1)
        for i in range(4):
            ribbon(surface,detail,cloth_weight,lambda t,v:points((i+t)/4,.86+.14*v,.0038),
                   steps=7,samples=2,reverse=span<0)
        if panel:
            for t in (.10,.52,.92):
                x,y,z=points(t,.994,.005)
                tube(surface,[(x,y,z,.0031,.0031),(x*.99,y-.004,z-.013,.0035,.0037),
                              (x*.98,y-.003,z-.019,.0061,.0055),
                              (x*.96,y-.001,z-.036,.0070,.0063)],
                     "Gold",cloth_weight,sides=8,steps=2,flutes=.13)
    if female:
        build("Lavender","TealWave","L",.48,5.55,.280,.041,-.012,.04)
        build("Teal","TealWave","R",.60,5.51,.309,.061,.003,-.10)
        build("Cream","CreamWave","L",-1.45,1.99,.354,-.063,.021,.11)
    else:
        build("Teal","TealKey","R",.40,3.28,.362,.020,.011,-.15)
        build("Cream","CreamKey","L",-.20,-2.77,.379,-.055,.012,.16)
        build("TealKey","CreamKey","R",.07,.53,.316,.010,.031,.15,panel=True)


def shell(surface,center,scale,angle=0):
    cx,cy,cz=center
    rings=[]
    for i in range(15):
        t=i/14
        span=scale*(.13+.94*sin(pi*t*.87)**.88)
        ring=[]
        for j in range(24):
            a=j*TAU/24
            groove=1+.13*cos(5*a)
            x=span*sin(a)
            z=-scale*1.65*t+.16*scale*cos(a)*t
            ring.append((cx+x*cos(angle)-z*sin(angle),cy-.38*span*cos(a)*groove,
                         cz+z*cos(angle)+x*sin(angle)))
        rings.append(ring)
    surface.grid(rings,"Shell","Head",reverse=True)


def bead(surface,p,r,chart="Pearl",aspect=1):
    orb(surface,p,(r,r,r*aspect),chart,"Head",segments=10,rows=6)


def ring(surface,center,radius,width,chart,plane="XZ"):
    cx,cy,cz=center
    points = [(cx+radius*cos(a),cy+(radius*sin(a) if plane=="XY" else 0),
               cz+(radius*sin(a) if plane=="XZ" else 0),width,width)
              for a in (i*TAU/24 for i in range(25))]
    tube(surface,points,chart,"Head",sides=8,steps=1,orient=(0,0,1) if plane=="XY" else (0,-1,0))


def accessories(rig, mat, female):
    parts=[]
    def module(name, socket, make):
        mesh=Surface()
        make(mesh)
        parts.append(mesh.object(name,mat,rig,socket=socket))

    for s,label in ((1,"L"),(-1,"R")):
        def earring(mesh):
            x=s*.201
            ring(mesh,(x,-.018,.995),.009,.0029,"Gold")
            bead(mesh,(x,-.020,.984),.0055,"Gold")
            shell(mesh,(x,-.030,.977),.024 if female else .015,s*.12)
        module("Shell_Earring_"+label,"Earring_"+label,earring)

        def cuff(mesh):
            length=.043 if female else .058
            radius=.031 if female else .037
            start=.348-length*.5
            def at(t,w):
                a=TAU*t
                return (s*(start+length*w),-.002-radius*cos(a),.740-.010*(w-.5)+radius*sin(a))
            for i in range(4):
                ribbon(mesh,"TealWave" if female else "Leather","Head",
                       lambda t,w:at((i+t)/4,w),steps=12,reverse=s==1)
            for j,w in enumerate((0,.91,1.05) if female else (0,1)):
                x=start+length*w
                z=.740-.010*(w-.5)
                trim_radius=radius+.001+(j==2)*.002
                thickness=.005 if female and j==2 else .0037
                cage=[(s*x,-.002-trim_radius*cos(a),z+trim_radius*sin(a),thickness,thickness)
                      for a in (i*TAU/24 for i in range(25))]
                tube(mesh,cage,"Gold" if not female or j!=2 else "Rose","Head",
                     sides=8,steps=1,orient=(1,0,0))
            x,y,z=s*.347,-radius-.007,.747
            orb(mesh,(x,y,z),(.017,.005,.017),"Gold","Head",segments=16,rows=9)
            orb(mesh,(x,y-.004,z),(.013,.004,.013),"Teal","Head",segments=14,rows=8)
            spiral=[]
            for i in range(18):
                t=i/17
                a=6.7*t
                r=.0105*(1-.80*t)
                spiral.append((x+r*cos(a),y-.0080,z+r*sin(a),.00145,.00145))
            tube(mesh,spiral,"Gold","Head",sides=6,steps=1)
        module("Patterned_Cuff_"+label,"Bracelet_"+label,cuff)

    def necklace(mesh):
        cord=[]
        for i in range(22):
            a=i*TAU/21
            front=max(0,cos(a))
            z=.849-.085*front**1.24-.014*max(0,-cos(a))
            rx,ry,cy=torso_section(z)
            x=(rx+.009)*sin(a)
            y=cy-(ry+.008+.036*front**2)*cos(a)
            cord.append((x,y,z,.0024,.0024))
            if i<21:
                bead(mesh,(x,y,z),.006+.002*front,("SeaBead","Pearl","Pearl","Gold")[i%4])
        tube(mesh,cord,"Leather","Head",sides=7,steps=2,orient=(0,0,1))
        bead(mesh,(0,-.122,.763),.008,"Gold")
        shell(mesh,(0,-.132,.754),.021)
    module("Bead_And_Shell_Necklace","Necklace",necklace)

    def belt(mesh):
        for i in range(4):
            def strip(t,w):
                a=(i+t)*TAU/4
                front=max(0,cos(a))
                return ((.160+.004*front)*sin(a),.002-(.114+.018*front)*cos(a),
                        .574+(w-.5)*.036+.005*sin(2*a))
            ribbon(mesh,"Leather","Hips",strip,steps=15,reverse=True)
            for j in range(1,6):
                x,y,z=strip(j/6,.74)
                bead(mesh,(x*1.018,y*1.025,z),.0026,"Gold",.70)
        ring(mesh,(.032,-.139,.573),.019,.0038,"Gold")
        strap=[(.012,-.135,.576,.003,.003),(.033,-.140,.574,.004,.003),(.045,-.137,.581,.003,.003)]
        tube(mesh,strap,"Gold","Hips",sides=8)
        for x in (-.022,-.011,.075):
            tube(mesh,[(x,-.134,.588,.007,.003),(x,-.138,.572,.007,.003),
                       (x,-.133,.554,.007,.003)],"Gold","Hips",sides=9)
        ring(mesh,(-.031,-.143,.555),.009,.0027,"Gold")
        shell(mesh,(-.031,-.151,.547),.036 if female else .034,-.19)
        pouch_x,pouch_y=(-.155,-.026) if female else (.130,0)
        tube(mesh,[(pouch_x,pouch_y-.053,.472,.023,.023),(pouch_x,pouch_y-.058,.485,.040,.030),
                   (pouch_x,pouch_y-.056,.525,.036,.028),(pouch_x,pouch_y-.053,.548,.027,.019)],
             "Leather","Hips",sides=14,steps=3)
        tube(mesh,[(pouch_x,pouch_y-.078,.515,.026,.008),(pouch_x,pouch_y-.083,.531,.034,.010),
                   (pouch_x,pouch_y-.072,.550,.031,.009)],"Leather","Hips",sides=14,steps=4)
        if female:
            tube(mesh,[(pouch_x+.034,pouch_y-.058,.586,.012,.004),
                       (pouch_x+.020,pouch_y-.075,.573,.010,.005),
                       (pouch_x+.003,pouch_y-.077,.542,.010,.004)],
                 "Leather","Hips",sides=8,steps=3)
        bead(mesh,(pouch_x,pouch_y-.092,.520),.0058,"Gold")
        for i,(x,y,z) in enumerate(((.105,-.068,.505),(.129,-.052,.493),(-.081,-.096,.497))):
            front=.035 if female else 0
            tube(mesh,[(x,y,z+.048,.003,.003),(x,y-front-.004,z+.013,.004,.004),
                       (x+.006,y-front-.010,z,.008,.008),(x+.005,y-front-.012,z-.023,.011,.010)],
                 "Gold" if i%2 else "Cream","Hips",sides=10,flutes=.13)
    module("Belt_Shell_Pouch_Tassels","Belt",belt)

    def ornaments(mesh):
        if female:
            for i in range(10):
                a=(i-4)*.235
                bead(mesh,(-.043+.086*sin(a),.046-.088*cos(a),1.216+.023*cos(a)),
                     .0097-i*.00027,"Pearl" if i%4 else "SeaBead")
            x,y,z=-.105,-.104,1.206
            for i in range(5):
                a=i*TAU/5
                orb(mesh,(x+.016*sin(a),y-.005,z+.016*cos(a)),(.0105,.007,.016),
                    "Shell","Head",segments=10,rows=6,angle=-a)
            bead(mesh,(x,y-.016,z),.008,"Gold")
            shell(mesh,(x-.019,y-.006,z-.014),.016,-.49)
        else:
            for i,(x,y,z) in enumerate(((.054,-.107,1.230),(.066,-.119,1.214),
                                        (-.081,-.133,1.202),(-.069,-.124,1.216))):
                bead(mesh,(x,y,z),.007 if i%2 else .008,"Gold" if i%2 else "Cream",.87)
    module("Hair_Beads_And_Ornament","Hair_Ornament",ornaments)

    def tiara(mesh):
        cage=[(.128*sin(a),.008-.125*cos(a),1.174+.028*cos(a),.006,.005)
              for a in (-1.25+i*2.5/14 for i in range(15))]
        tube(mesh,cage,"Gold","Head",sides=10)
        for i in range(-3,4):
            x=i*.028
            y=-.121+.003*i*i
            z=1.197-.004*abs(i)
            height=.058-.010*abs(i)
            tube(mesh,[(x,y,z,.007,.006),(x+i*.002,y,z+height*.57,.009,.007),
                      (x+i*.004,y+.001,z+height,.003,.004)],"Coral","Head",sides=9,steps=3)
            tube(mesh,[(x,y,z+height*.44,.005,.005),(x+.015,y-.001,z+height*.58,.005,.005),
                       (x+.021,y+.003,z+height*.80,.002,.002)],"Coral","Head",sides=8,steps=3)
        bead(mesh,(0,-.124,1.200),.009,"SeaBead")
    module("Optional_Coral_Tiara","Head_Top",tiara)
    return parts






