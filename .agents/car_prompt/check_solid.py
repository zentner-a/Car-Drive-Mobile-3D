"""Run in a NEW background process with Blender. No files are written."""
import bpy, json, re, sys
from mathutils import Vector
from pathlib import Path
from collections import Counter

if not bpy.app.background or "--" not in sys.argv:
    raise RuntimeError("Run in a new Blender background process with -- model.fbx")
path = Path(sys.argv[sys.argv.index("--")+1]).resolve(strict=True)
args=sys.argv[sys.argv.index("--")+2:]
if args not in ([],["--lod0"]):
    raise RuntimeError("Expected model.fbx [--lod0]")
preview=bool(args)
errors, warnings = [], []
def check(ok, msg):
    if not ok:
        errors.append(msg)
check(re.fullmatch(r"[a-z][a-z0-9_]*\.fbx",path.name), "Filename")
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=str(path),use_image_search=False)
objects=list(bpy.context.scene.objects)
roots=[o for o in objects if o.parent is None]
check(len(roots)==1 and roots[0].type=="EMPTY","Expected one empty root")
root=roots[0] if len(roots)==1 else None
if root:
    check(root.location.length<1e-5 and (root.scale-Vector((1,1,1))).length<1e-5,"Root position or scale")
check(not bpy.data.actions,"Animation data")
check(not any(i.source=="FILE" or i.packed_file for i in bpy.data.images),"Embedded or external image")
levels={}
lights={}
bounds={}
base=None
limits=[(1800,2400,3000),(500,800,900),(150,250,300)]
for o in objects:
    if o==root:
        continue
    check(o.parent==root,o.name+": parent")
    check(min(o.scale)>0,o.name+": scale")
    if o.name in ("headlight_l","headlight_r"):
        check(o.type=="EMPTY" and (o.scale-Vector((1,1,1))).length<1e-5,o.name+": type or scale")
        M=o.matrix_world.to_3x3()
        check((M@Vector((0,0,1))).normalized().y<-.999 and (M@Vector((0,1,0))).normalized().z>.999,o.name+": axes in Blender")
        lights[o.name]=list(o.matrix_world.translation)
        continue
    match=re.fullmatch(r"(.+)_LOD([012])",o.name)
    if not match or o.type!="MESH":
        errors.append(o.name+": unexpected node")
        continue
    i=int(match[2])
    check(i not in levels,"Duplicate LOD")
    check(o.data.name.endswith("_LOD"+str(i)),o.name+": mesh suffix")
    mesh=o.data
    mesh.calc_loop_triangles()
    tris=mesh.loop_triangles
    n=len(tris)
    lo,hi,cap=limits[i]
    check(0<n<=cap,o.name+": triangle count")
    if not lo<=n<=hi:
        warnings.append(o.name+": outside target")
    names=[m.name if m else "" for m in mesh.materials]
    check(1<=len(names)<=5 and len(set(names))==len(names) and all(names),o.name+": slots")
    check("BodyPaint" in names and "Brake_Lights" in names,o.name+": required materials")
    check(any(a.endswith("_Dark") for a in names) and any(a.endswith("_Silver") for a in names),o.name+": dark/silver")
    check(len(names) in (4,5) and names[0]=="BodyPaint" and names[1].endswith("_Dark") and names[2]=="Brake_Lights" and names[3].endswith("_Silver") and (len(names)==4 or names[4]=="Rear_Reflectors"),o.name+": material slot order")
    if base is None:
        base=names
    check(names==base,o.name+": material order or names differ")
    used=Counter(t.material_index for t in tris)
    check(set(used)==set(range(len(names))),o.name+": unused or invalid slot")
    for m in mesh.materials:
        if not m:
            continue
        nodes=list(m.node_tree.nodes) if m.use_nodes else []
        check(not any(a.type=="TEX_IMAGE" for a in nodes),m.name+": texture node")
        p=next((a for a in nodes if a.type=="BSDF_PRINCIPLED"),None)
        if p is None:
            warnings.append(m.name+": inspect material manually")
            continue
        check(p.inputs["Alpha"].default_value>.999,m.name+": alpha")
        rgb=p.inputs["Emission Color"].default_value[:3]
        strength=p.inputs["Emission Strength"].default_value
        if m.name=="Brake_Lights":
            check(strength>0 and rgb[0]>max(rgb[1:]),m.name+": missing red emission")
        else:
            check(max(rgb)*strength<1e-6,m.name+": unexpected emission")
    pts=[o.matrix_world@v.co for v in mesh.vertices]
    if not pts:
        errors.append(o.name+": empty mesh")
        continue
    mn=[min(v[j] for v in pts) for j in range(3)]
    mx=[max(v[j] for v in pts) for j in range(3)]
    bounds[i]=mn+mx
    w,l,h=[b-a for a,b in zip(mn,mx)]
    check(1.45-1e-5<=w<=1.95001 and 3.39999<=l<=5.00001 and 1.04999<=h<=1.85001,o.name+": dimensions")
    check(abs(mn[2])<=.01001,o.name+": ground")
    if any(abs(mx[j]+mn[j])>.04001 for j in (0,1)):
        warnings.append(o.name+": check body pivot excluding asymmetric details")
    seen=set()
    for t in tris:
        key=tuple(sorted(tuple(round(x,6) for x in pts[k]) for k in t.vertices))
        if key in seen:
            errors.append(o.name+": duplicate triangles")
        seen.add(key)
        if t.area<1e-10:
            errors.append(o.name+": zero area")
    levels[i]=dict(mesh=o.name,triangles=n,dimensions_m=[round(x,5) for x in (l,w,h)],materials=names)
if preview:
    check(set(levels)=={0},"Preview expects only LOD0")
else:
    check(0 in levels and 1 in levels,"Missing LOD0 or LOD1")
check(len({a["mesh"].rsplit("_LOD",1)[0] for a in levels.values()})==1,"Different mesh prefixes")
for i in levels:
    if i and i-1 in levels:
        check(levels[i]["triangles"]<levels[i-1]["triangles"],"LOD cost not decreasing")
    if i and 0 in bounds and max(abs(x-y) for x,y in zip(bounds[0],bounds[i]))>.001:
        warnings.append("LOD bounds differ by >1 mm")
check((preview and not lights) or len(lights)==2,"Missing headlight node")
if len(lights)==2:
    a,b=lights["headlight_l"],lights["headlight_r"]
    check(a[0]>0>b[0] and max(a[1],b[1])<0 and min(a[2],b[2])>0,"Check left/right or headlight positions in reference coordinate system")
print(json.dumps(dict(mode="LOD0" if preview else "FINAL",file=path.name,blender=bpy.app.version_string,levels=levels,lights_blender_m=lights,errors=sorted(set(errors)),warnings=sorted(set(warnings))),indent=2))
if errors:
    raise RuntimeError("Solid FBX checks failed")
print("PASS: structural checks only")
