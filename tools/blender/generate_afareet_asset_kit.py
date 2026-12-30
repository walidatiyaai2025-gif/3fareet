#!/usr/bin/env python3
"""Deterministic original procedural asset factory (U3D-ASSET-001/003/005).

Generates REVIEW-CANDIDATE Cairo facade variants + a hero-car aero/detail kit
as OBJ+MTL with LODs and a provenance/budget manifest. Pure stdlib: runs
anywhere, and the OBJs import into Blender/Unity for art review. Passing
generation/validation NEVER promotes these to production/authored art:
reviewState stays "candidate" until owner/art-director + Unity/device gates.

Units meters, +Y up, +Z forward (docs/ASSET_PIPELINE.md). Facade pivot:
bottom-left-front modular snap corner, front face at z=0, body extends -Z.
Hero kit pivot: ground centre of a 4.6x1.9 m car, nose +Z. No brands/logos.
"""
from __future__ import annotations
import argparse, hashlib, json, math, random
from pathlib import Path

VERSION = "1.0.0"
BUDGETS = {"facade": {0: 3500, 1: 1400, 2: 400}, "heroKit": {0: 1800, 1: 700}}
MATERIALS = {  # name: (Kd, Ke)  Ke!=0 -> emissive practicals/windows/signs
 "M_Env_CairoFacade": ((.62,.52,.40),(0,0,0)), "M_Env_CairoTrim": ((.78,.70,.56),(0,0,0)),
 "M_Env_CairoConcrete": ((.45,.44,.42),(0,0,0)), "M_Env_CairoGlassDark": ((.05,.08,.12),(0,0,0)),
 "M_Env_CairoGlassLit": ((.25,.18,.08),(.85,.55,.22)), "M_Env_CairoShutter": ((.20,.32,.30),(0,0,0)),
 "M_Env_CairoSign": ((.10,.10,.12),(.15,.65,.70)), "M_Env_CairoAwning": ((.55,.16,.12),(0,0,0)),
 "M_Env_CairoMetal": ((.35,.37,.40),(0,0,0)), "M_Vehicle_Carbon": ((.06,.06,.07),(0,0,0)),
 "M_Vehicle_Accent": ((.75,.45,.08),(.25,.12,.02)), "M_Vehicle_Lamp": ((.8,.85,.9),(.7,.8,.9)),
}

class Mesh:
    def __init__(self): self.v=[]; self.f=[]  # f: (material, [indices])
    def _quad(self, mat, pts):
        base=len(self.v); self.v.extend(pts)
        self.f.append((mat,[base+1,base+2,base+3])); self.f.append((mat,[base+1,base+3,base+4]))
    def box(self, mat, c, s, rot=(0,0,0)):
        """Axis box centred c size s, optional euler rot (rad, XYZ order)."""
        hx,hy,hz=(s[0]/2,s[1]/2,s[2]/2)
        corners=[(x,y,z) for z in(-hz,hz) for y in(-hy,hy) for x in(-hx,hx)]
        def xf(p):
            x,y,z=p
            for ang,ax in zip(rot,"xyz"):
                if not ang: continue
                co,si=math.cos(ang),math.sin(ang)
                if ax=="x": y,z=y*co-z*si,y*si+z*co
                elif ax=="y": x,z=x*co+z*si,-x*si+z*co
                else: x,y=x*co-y*si,x*si+y*co
            return (x+c[0],y+c[1],z+c[2])
        p=[xf(q) for q in corners]  # 0..3 z-, 4..7 z+ ; within: y-,y+ x x-,x+
        for face in [(4,5,7,6),(1,0,2,3),(5,1,3,7),(0,4,6,2),(6,7,3,2),(0,1,5,4)]:
            self._quad(mat,[p[i] for i in face])
    def cylinder(self, mat, c, r, h, seg=10):
        for i in range(seg):
            a0,a1=2*math.pi*i/seg,2*math.pi*(i+1)/seg
            p=lambda a,y:(c[0]+r*math.cos(a),y,c[2]+r*math.sin(a))
            self._quad(mat,[p(a0,c[1]-h/2),p(a1,c[1]-h/2),p(a1,c[1]+h/2),p(a0,c[1]+h/2)])
        top=[(c[0]+r*math.cos(2*math.pi*i/seg),c[1]+h/2,c[2]+r*math.sin(2*math.pi*i/seg)) for i in range(seg)]
        for i in range(1,seg-1): self._quad(mat,[top[0],top[i],top[i+1],top[i+1]])
    def panel(self, mat, c, w, h):  # flat +Z quad (LOD2 windows/signs)
        self._quad(mat,[(c[0]-w/2,c[1]-h/2,c[2]),(c[0]+w/2,c[1]-h/2,c[2]),
                        (c[0]+w/2,c[1]+h/2,c[2]),(c[0]-w/2,c[1]+h/2,c[2])])
    @property
    def tris(self): return len(self.f)
    def obj(self, name, mtl):
        out=[f"# {name} candidate procedural v{VERSION} - not production art", f"mtllib {mtl}", f"o {name}"]
        out += [f"v {x:.4f} {y:.4f} {z:.4f}" for x,y,z in self.v]
        cur=None
        for mat,idx in self.f:
            if mat!=cur: out.append(f"usemtl {mat}"); cur=mat
            out.append("f "+" ".join(map(str,idx)))
        return "\n".join(out)+"\n"

def facade(seed:int, lod:int) -> Mesh:
    rng=random.Random(seed); m=Mesh()
    W=rng.choice([12.,15.,18.]); floors=rng.choice([4,5,6]); fh=3.1; H=floors*fh; D=8.
    bays=int(W//3)
    m.box("M_Env_CairoFacade",(W/2,H/2,-D/2),(W,H,D))                       # massing
    m.box("M_Env_CairoTrim",(W/2,H+.18,-.15),(W+.3,.36,.5))                 # cornice
    m.box("M_Env_CairoConcrete",(W/2,H+.55,-D/2),(W,.75,.25))               # parapet front
    m.box("M_Env_CairoConcrete",(W/2,.25,.06),(W,.5,.12))                   # plinth
    # ground shopfront: recessed glass, columns, blank sign band, awnings
    if lod==2:
        m.panel("M_Env_CairoGlassLit",(W/2,1.35,.03),W-1.2,2.3)
        m.panel("M_Env_CairoSign",(W/2,2.85,.14),W*.72,.62)
    else:
        m.box("M_Env_CairoGlassLit",(W/2,1.35,.03),(W-1.2,2.3,.06))
        m.box("M_Env_CairoSign",(W/2,2.85,.14),(W*.72,.62,.16))
    for i in range(bays+1 if lod<2 else 0):
        m.box("M_Env_CairoTrim",(i*W/bays,1.5,.10),(.34,3.,.2))
    if lod==0:
        for i in range(bays):
            if rng.random()<.8:
                m.box("M_Env_CairoAwning",((i+.5)*W/bays,2.42,.55),(W/bays-.5,.06,1.15),rot=(-.42,0,0))
    for fl in range(1,floors):
        y=fl*fh+1.55
        if lod<2: m.box("M_Env_CairoTrim",(W/2,fl*fh+.06,.05),(W,.12,.1))   # floor band
        for b in range(bays):
            x=(b+.5)*W/bays; lit=rng.random()<.38; balcony=rng.random()<.55
            glass="M_Env_CairoGlassLit" if lit else "M_Env_CairoGlassDark"
            if balcony:
                (m.panel(glass,(x,y+.1,.03),1.7,2.2) if lod==2 else m.box(glass,(x,y+.1,.03),(1.7,2.2,.06)))                     # balcony door glass
                (m.panel("M_Env_CairoConcrete",(x,fl*fh+.12,.55),2.3,.16) if lod==2 else m.box("M_Env_CairoConcrete",(x,fl*fh+.12,.55),(2.3,.16,1.1))) # slab
                if lod==0:  # rails: top bar + posts + side returns
                    m.box("M_Env_CairoMetal",(x,fl*fh+1.05,1.06),(2.3,.06,.06))
                    for px in(-1.1,-.55,0,.55,1.1):
                        m.box("M_Env_CairoMetal",(x+px,fl*fh+.6,1.06),(.05,.9,.05))
                    for sx in(-1.13,1.13):
                        m.box("M_Env_CairoMetal",(x+sx,fl*fh+1.05,.55),(.06,.06,1.05))
            else:
                (m.panel(glass,(x,y,.03),1.25,1.6) if lod==2 else m.box(glass,(x,y,.03),(1.25,1.6,.06)))
                if lod==0:
                    m.box("M_Env_CairoTrim",(x,y+.86,.05),(1.45,.12,.1))    # lintel
                    m.box("M_Env_CairoTrim",(x,y-.86,.09),(1.45,.1,.18))    # sill
                    if rng.random()<.5:                                     # shutters
                        for sx in(-.85,.85):
                            m.box("M_Env_CairoShutter",(x+sx,y,.05),(.42,1.6,.05))
            if lod==0 and rng.random()<.45:                                 # AC unit + grille
                ax=x+rng.choice([-1.15,1.15])
                m.box("M_Env_CairoMetal",(ax,y-.95,.28),(.85,.62,.5))
                m.box("M_Env_CairoConcrete",(ax,y-.95,.545),(.7,.45,.03))
    if lod==0:  # roof life: water tank, stair bulkhead, dishes (Cairo skyline cues)
        m.cylinder("M_Env_CairoMetal",(W*.22,H+1.15,-D*.55),.95,1.7,12)
        m.box("M_Env_CairoFacade",(W*.72,H+1.05,-D*.6),(2.6,2.1,2.4))
        for dx in(.45,.6):
            m.cylinder("M_Env_CairoTrim",(W*dx,H+1.15,-1.2),.55,.12,10)
            m.box("M_Env_CairoMetal",(W*dx,H+.55,-1.2),(.08,1.1,.08))
    return m

def hero_kit(lod:int) -> Mesh:
    """Original aero/detail add-ons for a generic 4.6x1.9m hero silhouette."""
    m=Mesh(); C="M_Vehicle_Carbon"; A="M_Vehicle_Accent"
    m.box(C,(0,.09,2.32),(1.86,.07,.55))                                    # front splitter
    m.box(A,(0,.14,2.55),(1.5,.05,.08))                                     # splitter lip accent
    for sx in(-1,1):
        m.box(C,(sx*.88,.42,2.05),(.30,.05,.55),rot=(0,sx*.35,sx*.18))      # canards
        m.box(C,(sx*.94,.16,0),(.10,.22,2.5))                               # side skirts
        m.box(C,(sx*1.02,.98,.72),(.30,.16,.10))                            # mirror housings
        m.box(C,(sx*.90,.92,.72),(.16,.05,.05))                             # mirror stalks
        m.box("M_Vehicle_Lamp",(sx*.58,.62,2.31),(.62,.13,.07))             # lamp housings
        m.box(C,(sx*.62,1.02,-2.02),(.07,.42,.30))                          # wing stands
        m.box(C,(sx*.86,1.28,-2.08),(.05,.34,.62))                          # wing endplates
        if lod==0:
            m.box(C,(sx*.34,.78,1.28),(.42,.05,.62),rot=(-.10,0,0))         # hood vents
            for wz in(1.45,-1.45):                                          # arch lip segments
                for k in range(5):
                    a=math.radians(25+k*32)
                    m.box(C,(sx*.95,.36+.40*math.sin(a),wz+.40*math.cos(a)),(.07,.09,.22),rot=(a,0,0))
    m.box(C,(0,1.30,-2.08),(1.78,.06,.58),rot=(.16,0,0))                    # rear wing plane
    m.box(A,(0,1.34,-2.34),(1.78,.05,.07),rot=(.16,0,0))                    # gurney accent
    m.box(C,(0,.24,-2.28),(1.70,.34,.30),rot=(-.25,0,0))                    # diffuser
    if lod==0:
        for fx in(-.6,-.3,0,.3,.6):
            m.box(C,(fx,.20,-2.36),(.04,.30,.34),rot=(-.25,0,0))            # diffuser fins
        m.box(C,(0,1.22,-.55),(.05,.20,.85),rot=(-.18,0,0))                 # roof fin
        m.box("M_Vehicle_Lamp",(0,.72,-2.32),(1.45,.09,.06))                # rear light bar
    return m

def mtl_text():
    out=["# candidate materials - map to shared Unity materials on import"]
    for name,(kd,ke) in MATERIALS.items():
        out += [f"newmtl {name}", "Kd "+" ".join(map(str,kd)), "Ke "+" ".join(map(str,ke)), "d 1.0", ""]
    return "\n".join(out)

def generate(out_root:Path) -> dict:
    assets=[]
    jobs=[]
    for variant,seed in zip("BCD",[101,202,303]):
        for lod in(0,1,2):
            jobs.append((f"SM_Env_CairoFacade_{variant}_LOD{lod}",facade(seed,lod),
                         "02_tracks_environments/cairo_facade_kit_candidate","facade",lod,seed))
    for lod in(0,1):
        jobs.append((f"SM_Vehicle_HeroDetailKit_LOD{lod}",hero_kit(lod),
                     "01_vehicles/hero_detail_kit_candidate","heroKit",lod,None))
    for name,mesh,rel,kind,lod,seed in jobs:
        d=out_root/rel; d.mkdir(parents=True,exist_ok=True)
        (d/"materials.mtl").write_text(mtl_text())
        text=mesh.obj(name,"materials.mtl"); (d/f"{name}.obj").write_text(text)
        budget=BUDGETS[kind][lod]
        assert mesh.tris<=budget, f"{name} {mesh.tris}>{budget}"
        assets.append({"assetId":name,"kind":kind,"lod":lod,"seed":seed,
            "path":f"{rel}/{name}.obj","triangles":mesh.tris,"triangleBudget":budget,
            "sha256":hashlib.sha256(text.encode()).hexdigest(),
            "reviewState":"candidate","provenance":"original procedural generation, no external assets/brands",
            "intendedRuntimePath":"unity_game/Assets/Afareet/Art/"+("TracksEnvironments/CairoStreetKit" if kind=="facade" else "Vehicles")})
    manifest={"schemaVersion":1,"taskIds":["U3D-ASSET-001","U3D-ASSET-003","U3D-ASSET-005"],
      "generator":f"tools/blender/generate_afareet_asset_kit.py v{VERSION}",
      "boundary":"CANDIDATE_ONLY_OWNER_ART_REVIEW_UNITY_IMPORT_DEVICE_GATES_REQUIRED",
      "units":"meters","up":"+Y","forward":"+Z","assets":assets}
    (out_root/"asset_kit_manifest.json").write_text(json.dumps(manifest,indent=2)+"\n")
    return manifest

if __name__=="__main__":
    ap=argparse.ArgumentParser(); ap.add_argument("--out",default="docs/assets")
    man=generate(Path(ap.parse_args().out))
    for a in man["assets"]: print(a["assetId"],a["triangles"],"/",a["triangleBudget"])
