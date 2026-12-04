"""Sculpted head, expressive facial surfaces, ears and combed hair cages."""

from math import cos, exp, pi, sin, sqrt
from random import Random

from mathutils import Vector

from character_pipeline import TAU, joint, orb, spline, tube
from character_rig import EYE_Z

HEAD = (
    (.892,.036,.038,.022),(.910,.065,.069,.002),(.935,.108,.097,-.004),
    (.963,.138,.117,-.001),(.991,.160,.127,.002),(1.021,.162,.129,.009),
    (1.061,.158,.126,.010),(1.108,.149,.125,.012),(1.153,.130,.109,.016),
    (1.190,.089,.078,.023),(1.211,.042,.041,.025),(1.218,.004,.005,.021),
)
PROFILE = tuple(spline(HEAD,3))


def profile(z):
    for a,b in zip(PROFILE,PROFILE[1:]):
        if z <= b[0]:
            t = min(1,max(0,(z-a[0])/(b[0]-a[0])))
            return tuple(a[i]+(b[i]-a[i])*t for i in (1,2,3))
    return tuple(PROFILE[-1][1:])


def facial_relief(x,z):
    # Form the bridge, tip, muzzle, and cheekbone in the same skin surface.
    bridge = .016*exp(-(x/.024)**2-((z-1.032)/.049)**2)
    tip = .025*exp(-(x/.023)**2-((z-1.000)/.019)**2)
    wings = .010*exp(-((abs(x)-.020)/.014)**2-((z-.994)/.013)**2)
    cheek = .023*exp(-((abs(x)-.105)/.049)**2-((z-.986)/.042)**2)
    socket = .012*exp(-((abs(x)-.073)/.045)**2-((z-1.063)/.042)**2)
    muzzle = .010*exp(-(x/.065)**2-((z-.965)/.021)**2)
    return bridge+tip+wings+cheek+muzzle-socket


def head_front(x,z):
    rx,ry,y = profile(z)
    return y-ry*sqrt(max(.015,1-(x/rx)**2))-facial_relief(x,z)


def face_motion(name,p,u,v):
    x,y,z = p
    front = max(0,min(1,(-y+.015)*12))
    cheek = exp(-((abs(x)-.095)/.055)**2-((z-.985)/.065)**2)*front
    chin = exp(-(x/.115)**2-((z-.925)/.055)**2)*front
    if name == "AngryPuff":
        p.x += .014*cheek*(1 if x>0 else -1)
        p.y -= .015*cheek
        p.z += .007*cheek
    if name in ("Joy","Surprise","StarEyes","Mouth_A"):
        p.z -= chin*{"Surprise":.018,"Mouth_A":.016,"Joy":.012,"StarEyes":.010}[name]
    if name in ("Joy","StarEyes","Smile"):
        p.z += .010*cheek
    if name == "Frown":
        p.z -= .005*cheek
    return p


def facial_skin(surface):
    # A nonuniform loft preserves the cheeks and the integrated nose.
    rings = []
    for z,rx,ry,center in PROFILE:
        ring = []
        for i in range(48):
            angle = TAU*i/48
            x = rx*sin(angle)
            front = max(0,cos(angle))
            y = center-ry*cos(angle) - facial_relief(x,z)*front**2
            ring.append((x,y,z))
        rings.append(ring)
    def projected(u,v,p):
        _,y,z = p
        if y > .023:
            return (.40+.20*u, .13+.10*v)
        return (max(.01,min(.99,.5+p[0]/.34)),max(0,min(1,(z-.893)/.326)))
    def weights(u,v,p):
        amount = max(0,min(.52,(.978-p[2])*13))*max(0,min(1,-p[1]*12))
        return {"Head":1-amount,"Jaw":amount}
    surface.grid(rings,"Face",weights,uv=projected,morph=face_motion)
    for s in (-1,1):
        x,z = s*.017,.990
        y = head_front(x,z)
        orb(surface,(x,y+.001,z),(.0039,.0015,.0018),"Lip","Head",segments=10,rows=4,angle=s*.36)


def face_disk(surface, cx, cz, width, height, chart, bone, depth, morph, *,
              rings=5, segments=26, squint=0, limit=None, flip=False):
    cage = []
    for row in range(rings+1):
        radius = .001+.999*row/rings
        loop = []
        for i in range(segments):
            a = i*TAU/segments*(-1 if flip else 1)
            x = radius*cos(a)
            z = radius*sin(a)
            if limit:
                x,z = limit(x,z,row/rings,a)
            px,pz = cx+width*x,cz+height*z+squint*x
            loop.append((px,head_front(px,pz)-depth(radius,x,z),pz))
        cage.append(loop)
    surface.grid(cage,chart,bone,caps=False,morph=morph,reverse=not flip)


def eyes(surface, female):
    for s,label in ((1,"L"),(-1,"R")):
        eye_geometry(surface,female,s,label)


def eye_geometry(surface,female,s,label):
    cx,cz = s*.070,EYE_Z+.001
    width,height = (.0465,.0325) if female else (.045,.031)
    tilt = s*.006
    eye = "LeftEye" if s==1 else "RightEye"
    def eye_motion(name,p,u,v):
        x = (p.x-cx)/width
        z = p.z-cz
        lid = .005*s*x - .006*(1-min(1,x*x))
        if name in ("Blink_"+label,"Joy","AngryPuff"):
            p.z = cz+lid+z*({"AngryPuff":.10,"Joy":.035}.get(name,.014))
            if name == "Joy":
                p.z += .010*(1-min(1,x*x))
            if name == "AngryPuff":
                p.z -= .011*s*x
            p.y += .042
        elif name in ("Surprise","StarEyes"):
            p.z = cz+z*1.13+.004
        elif name == "Smile":
            p.z += .004*(1-min(1,x*x))
        p.y += head_front(p.x,p.z)-head_front(p.x,cz+z)
        return p

    def aperture(x,z,r,a):
        return x,z*(.70+.30*abs(sin(a)))* (1 if z>=0 else .81)

    def depth_at(px,pz):
        x=(px-cx)/width
        z=(pz-cz-tilt*x)/height
        z /= 1 if z>=0 else .81
        return .002+.011*max(0,1-x*x-z*z)

    face_disk(surface,cx,cz,width,height,"White","Head",
              lambda r,x,z:depth_at(cx+x*width,cz+z*height+tilt*x),
              eye_motion,squint=tilt,limit=aperture,rings=4)
    ix,iz = cx+.009,cz+.003

    def iris_patch(chart, x0,z0,rx,rz, lift, rings, segments):
        def inside(x,z):
            q=(x-cx)/width
            if abs(q)>=1:
                return False
            ry=sqrt(1-q*q)
            span=height*ry*(.70+.30*ry)
            return -.79*span+.0009 < z-cz-tilt*q < span-.0011

        def crop(x,z,r,a):
            dx,dz = cos(a),sin(a)
            low,high = 0.,1.
            for _ in range(14):
                t=(low+high)*.5
                if inside(x0+rx*dx*t,z0+rz*dz*t):
                    low=t
                else:
                    high=t
            return x*low,z*low

        face_disk(surface,x0,z0,rx,rz,chart,eye,
                  lambda r,x,z:depth_at(x0+x*rx,z0+z*rz)+lift,
                  eye_motion,rings=rings,segments=segments,limit=crop)

    iris_patch("Iris",ix,iz,.033,.034,.0017,4,30)
    iris_patch("Pupil",ix+.0015,iz+.001,.023,.025,.0029,3,28)
    iris_patch("Glint",ix-.008,iz+.010,.0044,.0054,.0042,2,12)
    iris_patch("Glint",ix+.010,iz-.009,.0017,.0019,.0042,2,10)

    def lid_motion(name,p,u,v):
        p = eye_motion(name,p,u,v)
        if name in ("Blink_"+label,"Joy","AngryPuff"):
            p.y = head_front(p.x,p.z)+.030
        return p

    for upper in (True,False):
        path = [(cx+width*cos(a),cz+height*sin(a)*(.70+.30*abs(sin(a)))*
                 (1 if upper else .81)+tilt*cos(a))
                for a in ((pi*i/20*(1 if upper else -1)) for i in range(21))]
        cage = [(x,head_front(x,z)-.004,z,
                 (.0015 + (.0038 if upper else .00035)*sin(pi*i/20)**.55),
                 .0032 if upper else .0015) for i,(x,z) in enumerate(path)]
        tube(surface,cage,"Brow" if upper else "Lip","Head",sides=7,steps=1,morph=lid_motion)
        if upper and female:
            for i in range(2):
                x = cx+s*(width-.005-i*.009)
                z = cz+.011+i*.009+tilt*s
                y = head_front(x,z)-.007
                tube(surface,[(x,y,z,.0028,.0019),
                              (x+s*.010,y-.004,z+.003,.0023,.0015),
                              (x+s*.015,y-.002,z+.009+i*.001,.0003,.0005)],
                     "Brow","Head",sides=7,steps=3,morph=lid_motion)
    # Park hidden features inside the head with real triangle area. Importers
    # can discard a collapsed base triangle before the morph ever activates.
    def closed_lid(name,p,u,v):
        if name not in ("Blink_"+label,"Joy","AngryPuff"):
            center=Vector((cx,head_front(cx,cz),cz))
            return center+(p-center)*.18+Vector((0,.048,0))
        x=(p.x-cx)/width
        arc=max(0,1-x*x)
        p.z += (.008 if name=="Joy" else -.003)*arc
        if name=="AngryPuff":
            p.z -= .012*s*x
        p.y += head_front(p.x,p.z)-head_front(p.x,cz)
        return p

    seam=[]
    for i in range(12):
        t=i/11
        x=cx+width*(2*t-1)*.94
        thickness=.0009+.0024*sin(pi*t)
        seam.append((x,head_front(x,cz)-.007,cz,thickness,.0021))
    start=len(surface.vertices)
    tube(surface,seam,"Brow","Head",sides=7,steps=1,morph=closed_lid)
    for index in range(start,len(surface.vertices)):
        original=surface.vertices[index]
        _,u,v=surface.transforms[index]
        surface.transforms[index]=(lambda name,p,u,v,q=original:closed_lid(name,Vector(q),u,v),u,v)
        surface.vertices[index]=tuple(closed_lid("Basis",Vector(original),u,v))

    brow = []
    for i in range(7):
        t=i/6
        x=s*(.025+.094*t)
        z=1.100 + (.020 if female else .018)*sin(pi*t**.73)-.004*t
        brow.append((x,head_front(x,z)-.011,z,
                     (.0035+.0075*sin(pi*t)**.52)*(1 if female else 1.27),
                     .001+.004*sin(pi*t)**.55))
    def brow_motion(name,p,u,v):
        before = p.z
        inner = 1-v
        if name in ("Surprise","StarEyes"):
            p.z += .012+.004*sin(pi*v)
        elif name == "AngryPuff":
            p.z += .009-.029*inner
        elif name in ("Joy","Smile"):
            p.z += .003+.005*sin(pi*v)
        elif name == "Frown":
            p.z += .012*inner-.007*v
        p.y += head_front(p.x,p.z)-head_front(p.x,before)
        return p
    tube(surface,brow,"Brow","Head",sides=10,steps=3,morph=brow_motion)

    def star_motion(name,p,u,v):
        if name != "StarEyes":
            center=Vector((ix,head_front(ix,iz),iz))
            return center+(p-center)*.18+Vector((0,.05,0))
        p = eye_motion(name,p,u,v)
        p.y -= .008
        return p
    def star(x,z,r,a):
        f = .53+.47*(abs(cos(a*2.5))**5)
        return x*f,z*f
    start = len(surface.vertices)
    face_disk(surface,ix,iz,.024,.024,"Star",eye,
              lambda r,x,z:depth_at(ix+x*.024,iz+z*.024)+.005,
              star_motion,rings=4,segments=30,limit=star)
    for idx in range(start,len(surface.vertices)):
        original=surface.vertices[idx]
        _,u,v=surface.transforms[idx]
        surface.transforms[idx]=(lambda name,p,u,v,q=original:star_motion(name,Vector(q),u,v),u,v)
        surface.vertices[idx]=tuple(star_motion("Basis",Vector(original),u,v))


def mouth(surface):
    cx,cz = 0,.956
    def volume(name, x):
        t = min(1,abs(x))
        return {
            "Joy":(.048,.026,-.003+.021*t*t), "Surprise":(.023,.030,-.006+.002*t),
            "AngryPuff":(.031,.006,-.012*t*t), "StarEyes":(.045,.021,-.002+.014*t*t),
            "Mouth_A":(.034,.030,-.007), "Smile":(.052,.009,.019*t*t),
            "Frown":(.035,.005,-.015*t*t),
        }.get(name,(.041,.0032,.013*t*t+.002*x))

    def position(name,x,z,delta):
        width,height,arc = volume(name,x)
        px,pz = width*x,cz+height*z+arc
        point = face_motion(name,Vector((px,head_front(px,pz),pz)),.5,.5)
        point.y -= delta + .002
        return point

    def mouth_motion(delta, visible=None):
        def deform(name,p,u,v):
            if visible and name not in visible:
                return Vector((p.x*.005,head_front(0,cz)+.045,cz+p.z*.005))
            world=position(name,p.x,p.z,delta)
            world.y += p.y*.012
            return world
        return deform

    # Author the aperture in local coordinates and map both rest and targets onto the sculpt.
    for chart,scale,offset,depth,visible in (
            ("Mouth",(1,1),0,.004,None),("White",(.82,.24),.55,.007,("Joy","StarEyes","Mouth_A")),
            ("Tongue",(.68,.25),-.53,.007,("Joy","Surprise","StarEyes","Mouth_A"))):
        cage = []
        start = len(surface.vertices)
        for row in range(5):
            r=.001+.999*row/4
            cage.append([(scale[0]*r*cos(TAU*i/30),0,
                          offset+scale[1]*r*sin(TAU*i/30)) for i in range(30)])
        surface.grid(cage,chart,"Head",caps=False,morph=mouth_motion(depth,visible),reverse=True)
        for idx in range(start,len(surface.vertices)):
            local = surface.vertices[idx]
            transform, u, v = surface.transforms[idx]
            surface.transforms[idx] = (lambda name,p,u,v,f=transform,q=local:f(name,Vector(q),u,v),u,v)
            surface.vertices[idx] = tuple(transform("Basis",Vector(local),u,v))
    for upper in (True,False):
        start = len(surface.vertices)
        points = [(cos(pi*i/18),0,sin(pi*i/18)*(1 if upper else -1),.020,.075)
                  for i in range(19)]
        tube(surface,points,"Lip" if upper else "Skin","Head",sides=8,steps=1,orient=(0,-1,0),
             morph=mouth_motion(.0045))
        for idx in range(start,len(surface.vertices)):
            q=surface.vertices[idx]
            transform,u,v=surface.transforms[idx]
            surface.transforms[idx]=(lambda name,p,u,v,f=transform,local=q:f(name,Vector(local),u,v),u,v)
            surface.vertices[idx]=tuple(transform("Basis",Vector(q),u,v))


def ears(surface):
    for s,label in ((1,"L"),(-1,"R")):
        # Outline samples the lobe, helix, sharp tip, and forward tragus.
        edge = list(spline(((.146,.975),(.184,.977),(.222,.988),(.263,1.020),
                            (.303,1.051),(.286,1.057),(.250,1.054),(.212,1.044),
                            (.163,1.028),(.137,1.007),(.146,.975)),3))[:-1]
        center = (.193,1.014)
        def weights(u,v,p):
            first = min(1,max(0,(abs(p[0])-.145)/.042))
            second = min(1,max(0,(abs(p[0])-.191)/.054))
            return {"Head":1-first,"Ear_"+label+"_01":first*(1-second),
                    "Ear_"+label+"_02":first*second}
        rings = []
        for r,depth in ((.015,.018),(.32,.006),(.60,-.006),(.80,-.015),
                        (.96,-.016),(1,-.008),(.98,.007),(.86,.019),(.62,.026),(.25,.029),(.015,.027)):
            rings.append([(s*(center[0]+r*(x-center[0])),
                           depth+.24*(x-.18),center[1]+r*(z-center[1])) for x,z in edge])
        surface.grid(rings,"Ear",weights,reverse=s==-1,
            uv=lambda u,v,p:((abs(p[0])-.134)/.172,(p[2]-.968)/.093) if v<.51 else (.97,.94))


def hair(surface, female):
    # Short combed growth under the longer locks.
    rings = []
    for row in range(14):
        t=row/13
        ring=[]
        for j in range(40):
            a=j*TAU/40
            front=max(0,cos(a))
            base=.976+.174*front**.70+.013*sin(a*2+.7)*front
            z=base+(1.222-base)*sin(t*pi*.497)
            rx,ry,y=profile(z)
            fullness=(.009+.010*sin(pi*t))*cos(pi*t*.5)**.5
            strand=1+.015*cos(15*a+4*t)
            ring.append((strand*max(.003,rx+fullness)*sin(a),
                         y-strand*max(.003,ry+fullness)*cos(a),z))
        rings.append(ring)
    surface.grid(rings,"Hair","Head")

    def lock(cage, chart, weights="Head", sides=10, steps=3, flutes=.13):
        tube(surface,cage,chart,weights,sides=sides,steps=steps,flutes=flutes)

    def bound_rope(cage, weights, at, palette):
        # These wraps use the lock's skin weights and follow its tangent.
        samples=list(spline(cage,10))
        for offset,chart in enumerate(palette):
            index=round(len(samples)*at)+offset*3
            segment=samples[index:index+3]
            if len(segment)<3:
                break
            wrapped=[(*point[:3],point[3]*1.16,point[4]*1.16) for point in segment]
            def binding_weight(u,v,p):
                if isinstance(weights,str):
                    return {weights:1.}
                return weights(u,(index+2*v)/(len(samples)-1),p)
            tube(surface,wrapped,chart,binding_weight,sides=12,steps=1)

    if not female:
        # Sixteen individual tapered locks. The four forehead locks sweep
        # across the part, and twelve locks fall down the sides and nape.
        random=Random(17)
        forehead=(
            ((-.026,-.047,1.216),(-.081,-.110,1.199),(-.135,-.128,1.146),(-.164,-.116,1.086)),
            ((.018,-.031,1.222),(-.028,-.087,1.223),(-.086,-.130,1.182),(-.112,-.136,1.130)),
            ((.044,-.013,1.218),(.089,-.066,1.220),(.135,-.096,1.173),(.160,-.090,1.122)),
            ((.007,.023,1.214),(.015,-.042,1.236),(.049,-.102,1.212),(.087,-.124,1.172)),
        )
        for i, path in enumerate(forehead):
            end=Vector(path[-1])
            curve=[(*point,width,depth) for point,(width,depth) in zip(path,
                   ((.016,.014),(.027,.022),(.026,.023),(.020,.017)))]
            curve.append((end.x+(-.013 if i<2 else .010),end.y+.009,end.z-.014,.005,.006))
            label="L" if end.x>0 else "R"
            weight=joint("Head",f"FrontHair_{label}_01",.76,.19)
            lock(curve,"Braid" if i!=3 else "Hair",weight)
            if i in (0,2):
                bound_rope(curve,weight,.46,("Gold","Cream","Cream") if i==0 else ("Cream","Gold"))
        for i in range(12):
            a=.91+i*(TAU-1.82)/11
            dx,dy=sin(a),-cos(a)
            side="L" if dx>0 else "R"
            radius=.020+random.random()*.006
            shoulder=max(0,1-abs(dy))
            end_z=.945+.041*shoulder+random.uniform(-.015,.012)
            if i in (0,11):
                end_z+=.035
            end_x=dx*(.165+.014*shoulder)
            end_y=.013+dy*(.133+.011*shoulder)
            curve=[(.057*sin(a-.43),.020-.046*cos(a-.43),1.200,radius*.68,radius*.66),
                   (.111*sin(a-.34),.022-.094*cos(a-.34),1.191+.020*shoulder,radius,radius*.91),
                   (.152*dx+.013*dy,.021+.125*dy,1.144+.020*shoulder,radius*1.11,radius),
                   (end_x+.009*dy,end_y,1.052+.023*shoulder,radius*.91,radius*.87),
                   (end_x,end_y+.003,end_z+.019,radius*.74,radius*.67),
                   (end_x-.013*dx,end_y-.014*dy,end_z,radius*.20,radius*.24)]
            root=f"BackHair_{side}_01" if dy>.10 else f"SideBraid_{side}_01"
            tail=root[:-2]+"02"
            weight=joint(root,tail,.61,.24)
            lock(curve,"Braid" if i%3 else "Hair",weight)
            if i in (1,4,8,10):
                bound_rope(curve,weight,.64 if i%2 else .48,
                           ("Gold","Cream","Cream") if i in (1,8) else ("Cream","Gold"))
        return

    # Overlapping swept coils keep the bun irregular, brown and rope-textured.
    bun=(-.047,.062,1.221)
    orb(surface,bun,(.103,.085,.083),"Hair","Head",segments=18,rows=11)
    for i in range(8):
        a=i*TAU/8
        turn=.43+.13*sin(i*2)
        lock([(bun[0]+.052*sin(a),bun[1]-.042*cos(a),1.163,.014,.014),
              (bun[0]+.088*sin(a),bun[1]-.072*cos(a),1.197,.026,.020),
              (bun[0]+.094*sin(a-turn),bun[1]-.079*cos(a-turn),1.248,.024,.023),
              (bun[0]+.062*sin(a-turn-.30),bun[1]-.052*cos(a-turn-.30),1.278+.009*cos(i),.021,.019),
              (bun[0]+.018*sin(a-turn-.70),bun[1]-.017*cos(a-turn-.70),1.301,.005,.006)],
             ("Braid","Hair","LavenderHair","Braid","Hair","SeaHair","Braid","Hair")[i],
             sides=10,steps=3,flutes=.067)
    for s,label in ((1,"L"),(-1,"R")):
        for i,chart in enumerate(("Braid","LavenderHair","SeaHair")):
            root=f"FrontHair_{label}_01"
            w=.023-i*.004
            points=[(s*(.004+.013*i),-.046+i*.014,1.205,w,.017),
                    (s*(.058+.011*i),-.109+i*.020,1.174,w*1.24,.023),
                    (s*(.126+.009*i),-.106+i*.019,1.141,w*1.29,.024),
                    (s*(.153+.010*i),-.083+i*.018,1.082,w*.91,.017),
                    (s*(.174+.011*i),-.097+i*.019,1.017,w*.70,.013),
                    (s*(.150+.010*i),-.125+i*.018,.969,w*.59,.010),
                    (s*(.142+.011*i),-.119+i*.023,.923,w*.45,.008),
                    (s*(.169+.010*i),-.084+i*.027,.885+i*.017,w*.29,.006),
                    (s*(.160+.009*i),-.078+i*.024,.856+i*.025,.0035,.0038)]
            lock(points,chart,joint(root,f"FrontHair_{label}_02",.49,.25),sides=9,steps=2,flutes=.047)
        for i in range(2):
            x=s*(.103+i*.024)
            lock([(x*.73,.074,1.177,.025,.022),(x,.124,1.119,.026,.021),
                  (x*1.11,.136,1.057,.024,.020),(x*1.08,.125,.995,.018,.016),
                  (x*.96,.105,.947+i*.016,.006,.007)],
                 "Braid" if i==0 else "Hair",
                 joint(f"BackHair_{label}_01",f"BackHair_{label}_02",.58,.23),sides=9,flutes=.075)

        def braid_center(t):
            return Vector((s*(.090+.086*sin(pi*t*.78)),.088-.037*t,1.177-.285*t))
        weight=joint(f"SideBraid_{label}_01",f"SideBraid_{label}_02",.56,.21)
        for strand,chart in enumerate(("Hair","Braid","LavenderHair")):
            points=[]
            for i in range(29):
                t=i/28
                phase=TAU*(strand/3+t*5.25)
                center=braid_center(t)
                radius=.0083*(1-.44*t)
                points.append((center.x+1.10*radius*cos(phase),center.y+radius*sin(phase),
                               center.z+.004*cos(phase),radius,radius*.9))
            lock(points,chart,weight,sides=7,steps=1,flutes=.02)
        for i,(t,chart,radius) in enumerate(((.56,"Pearl",.013),(.75,"SeaBead",.011),
                                              (.88,"Gold",.011),(.98,"Gold",.010))):
            p=braid_center(t)
            orb(surface,p,(radius,radius,.0065 if i<3 else .011),chart,weight,
                segments=10,rows=5)
        p=braid_center(1)
        lock([(*p,.008,.008),(p.x+s*.004,p.y-.003,p.z-.012,.007,.006),
              (p.x+s*.007,p.y-.008,p.z-.023,.003,.003)],"Braid",weight,sides=7,steps=2)
