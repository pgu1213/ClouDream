import bpy, numpy as np, sys, time, json, os, math
from mathutils import kdtree, Vector
argv = sys.argv[sys.argv.index('--') + 1:]
OUT = argv[0]; RUNS = argv[1].split(',')   # e.g. coarse:diffuse,fractal:volume
RES = int(argv[2]) if len(argv) > 2 else 960
SPP = int(argv[3]) if len(argv) > 3 else 96
HERE = os.path.dirname(os.path.abspath(__file__))
E = os.environ.get
rng = np.random.default_rng(int(E('SEED', '7')))
SC = 5.0
L0 = []
for line in open(os.path.join(HERE, 'lobes0.txt')):
    x, y, z, r = [float(v) for v in line.replace(',', ' ').split()]
    L0.append((x * SC, z * SC, y * SC, r * SC))   # unity y-up -> blender z-up
L0 = np.array(L0)
zbase = L0[:, 2].min() - 0.15 * SC


def children(par, ratio, dens, depth_keep=0.55):
    out = []
    tree = kdtree.KDTree(len(par))
    for i, p in enumerate(par):
        tree.insert(Vector(p[:3]), i)
    tree.balance(); rmax = par[:, 3].max()
    for pi, p in enumerate(par):
        c = p[:3]; r = p[3]
        n = int(dens * 14 * (1 + rng.random()))
        d = rng.normal(size=(n, 3)); d /= np.linalg.norm(d, axis=1, keepdims=True)
        d[:, 2] = np.abs(d[:, 2]) * 0.6 + d[:, 2] * 0.4      # bias upward (convective tops)
        d /= np.linalg.norm(d, axis=1, keepdims=True)
        for k in range(n):
            cr = r * rng.uniform(*ratio); cc = c + d[k] * r * rng.uniform(0.80, 1.0)
            if cc[2] - cr * 0.3 < zbase:
                continue
            buried = False
            for (co, j, dist) in tree.find_range(Vector(cc), rmax):
                if j == pi:
                    continue
                if dist < par[j][3] - cr * depth_keep:
                    buried = True; break
            if not buried:
                out.append((*cc, cr))
    return np.array(out)


def build_points(kind):
    if kind == 'coarse':
        return L0.copy()
    lv = [L0]
    levels = [((0.32, 0.50), 1.4), ((0.30, 0.48), 1.0), ((0.30, 0.46), 0.8)]
    nlev = int(E('LEVELS', '3'))
    for ratio, dens in levels[:nlev]:
        lv.append(children(lv[-1], ratio, dens))
    pts = np.concatenate(lv); print('fractal points per level', [len(x) for x in lv], flush=True)
    return pts


def make_obj(name, pts):
    me = bpy.data.meshes.new(name); me.from_pydata([tuple(p[:3]) for p in pts], [], [])
    a = me.attributes.new('radius', 'FLOAT', 'POINT'); a.data.foreach_set('value', pts[:, 3].astype(np.float32))
    ob = bpy.data.objects.new(name, me); bpy.context.scene.collection.objects.link(ob); return ob


def gn(ob, surface, voxel, material):
    ng = bpy.data.node_groups.new('cloud', 'GeometryNodeTree')
    ng.interface.new_socket('Geometry', in_out='INPUT', socket_type='NodeSocketGeometry')
    ng.interface.new_socket('Geometry', in_out='OUTPUT', socket_type='NodeSocketGeometry')
    N = ng.nodes; Lk = ng.links
    i = N.new('NodeGroupInput'); o = N.new('NodeGroupOutput')
    m2p = N.new('GeometryNodeMeshToPoints'); na = N.new('GeometryNodeInputNamedAttribute'); na.data_type = 'FLOAT'; na.inputs['Name'].default_value = 'radius'
    p2v = N.new('GeometryNodePointsToVolume')
    Lk.new(i.outputs[0], m2p.inputs['Mesh']); Lk.new(na.outputs[0], m2p.inputs['Radius'])
    Lk.new(m2p.outputs[0], p2v.inputs['Points']); Lk.new(na.outputs[0], p2v.inputs['Radius'])
    p2v.inputs['Density'].default_value = 1.0
    if hasattr(p2v, 'resolution_mode'):
        p2v.resolution_mode = 'VOXEL_SIZE'
    for s in p2v.inputs:
        if s.name == 'Resolution Mode':
            try: s.default_value = 'Size'
            except Exception as e: print('resmode', e)
        if s.name == 'Voxel Size':
            s.default_value = voxel
    last = p2v.outputs[0]
    if surface:
        v2m = N.new('GeometryNodeVolumeToMesh'); Lk.new(last, v2m.inputs[0])
        for s in v2m.inputs:
            if s.name == 'Threshold': s.default_value = 0.5
        sm = N.new('GeometryNodeSetShadeSmooth'); Lk.new(v2m.outputs[0], sm.inputs[0]); last = sm.outputs[0]
    smat = N.new('GeometryNodeSetMaterial'); smat.inputs['Material'].default_value = material
    Lk.new(last, smat.inputs['Geometry']); Lk.new(smat.outputs[0], o.inputs[0])
    md = ob.modifiers.new('cloud', 'NODES'); md.node_group = ng
    print('p2v inputs', [(s.name, getattr(s, 'default_value', None)) for s in p2v.inputs if s.name not in ('Points',)], flush=True)


def mat(kind):
    m = bpy.data.materials.new(kind); m.use_nodes = True; nt = m.node_tree; nt.nodes.clear()
    out = nt.nodes.new('ShaderNodeOutputMaterial')
    if kind == 'volume':
        v = nt.nodes.new('ShaderNodeVolumePrincipled'); v.inputs['Color'].default_value = (*[float(x) for x in E('ALB','1,1,1').split(',')], 1)
        v.inputs['Density'].default_value = float(E('DENS', '12')); v.inputs['Anisotropy'].default_value = float(E('ANISO', '0.55'))
        nt.links.new(v.outputs[0], out.inputs['Volume'])
    else:
        b = nt.nodes.new('ShaderNodeBsdfPrincipled'); b.inputs['Base Color'].default_value = (0.9, 0.9, 0.9, 1); b.inputs['Roughness'].default_value = 1.0
        if kind == 'sss':
            b.inputs['Subsurface Weight'].default_value = 1.0; b.inputs['Subsurface Radius'].default_value = (1, 1, 1); b.inputs['Subsurface Scale'].default_value = float(E('SSS', '0.35'))
        nt.links.new(b.outputs[0], out.inputs['Surface'])
    return m


bpy.ops.wm.read_factory_settings(use_empty=True)
sc = bpy.context.scene; sc.render.engine = 'CYCLES'
pr = bpy.context.preferences.addons['cycles'].preferences; pr.compute_device_type = 'OPTIX'; pr.get_devices()
for d in pr.devices: d.use = (d.type != 'CPU')
sc.cycles.device = 'GPU'; sc.cycles.samples = SPP; sc.cycles.use_denoising = True
sc.cycles.max_bounces = 64; sc.cycles.volume_bounces = int(E('VB', '48')); sc.cycles.transparent_max_bounces = 16; sc.cycles.diffuse_bounces = 8
sc.render.resolution_x = RES; sc.render.resolution_y = int(RES * 675 / 1200)
sc.view_settings.view_transform = 'AgX'; sc.view_settings.exposure = float(E('EXP', '0.0'))
if E('LOOK'): sc.view_settings.look = E('LOOK')
w = bpy.data.worlds.new('w'); sc.world = w; w.use_nodes = True; nt = w.node_tree; nt.nodes.clear()
tc = nt.nodes.new('ShaderNodeTexCoord'); sep = nt.nodes.new('ShaderNodeSeparateXYZ'); cr = nt.nodes.new('ShaderNodeValToRGB'); bg = nt.nodes.new('ShaderNodeBackground'); wo = nt.nodes.new('ShaderNodeOutputWorld')
nt.links.new(tc.outputs['Generated'], sep.inputs[0]); nt.links.new(sep.outputs['Z'], cr.inputs[0])
cr.color_ramp.elements[0].position = 0.0; cr.color_ramp.elements[0].color = (*[float(x) for x in E('SKYH','0.10,0.25,0.42').split(',')], 1)
cr.color_ramp.elements[1].position = 0.45; cr.color_ramp.elements[1].color = (*[float(x) for x in E('SKYZ','0.012,0.06,0.20').split(',')], 1)
nt.links.new(cr.outputs[0], bg.inputs[0]); bg.inputs[1].default_value = float(E('SKYE', '1.0')); bg2 = nt.nodes.new('ShaderNodeBackground'); nt.links.new(cr.outputs[0], bg2.inputs[0]); bg2.inputs[1].default_value = float(E('CAMSKY', E('SKYE', '1.0')))
lp = nt.nodes.new('ShaderNodeLightPath'); mx = nt.nodes.new('ShaderNodeMixShader')
nt.links.new(lp.outputs['Is Camera Ray'], mx.inputs[0]); nt.links.new(bg.outputs[0], mx.inputs[1]); nt.links.new(bg2.outputs[0], mx.inputs[2]); nt.links.new(mx.outputs[0], wo.inputs[0])
sd = bpy.data.lights.new('sun', 'SUN'); sd.energy = float(E('SUNE', '4.5')); sd.color = tuple(float(v) for v in E('SUNC','1.0,0.80,0.58').split(',')); sd.angle = math.radians(1.5)
so = bpy.data.objects.new('sun', sd); sc.collection.objects.link(so)
so.rotation_euler = (math.radians(float(E('SUNX', '68'))), 0, math.radians(float(E('SUNZ', '-115'))))
cd = bpy.data.cameras.new('cam'); cd.lens = 32; co = bpy.data.objects.new('cam', cd); sc.collection.objects.link(co); sc.camera = co
co.location = (0, -float(E('CAMD','14')), float(E('CAMZ','-3.5'))); co.rotation_euler = (math.radians(float(E('PITCH','100'))), 0, 0)
res = {}
cache = {}
for run in RUNS:
    shape, shade = run.split(':')
    if shape not in cache:
        t = time.time(); cache[shape] = build_points(shape); print('build', shape, time.time() - t, flush=True)
        if E('DUMP'): np.save(os.path.join(OUT, f'pts_{shape}.npy'), cache[shape])
    for ob in [o for o in sc.objects if o.type in ('MESH', 'VOLUME')]:
        bpy.data.objects.remove(ob)
    if E('SKYONLY'):
        sc.render.filepath = os.path.join(OUT, 'skyonly.png'); bpy.ops.render.render(write_still=True); break
    ob = make_obj('cloud', cache[shape]); gn(ob, shade != 'volume', float(E('VOX', '0.03')), mat(shade))
    sc.render.filepath = os.path.join(OUT, f'{shape}_{shade}{E("TAG", "")}.png')
    t = time.time(); bpy.ops.render.render(write_still=True); dt = time.time() - t
    res[run] = {'sec': round(dt, 1), 'points': int(len(cache[shape]))}; print('RUN', run, res[run], flush=True)
print('JSON' + json.dumps(res))
