"""Build, measure, and capture an isolated real-GPU P10 painterly cloud experiment."""

import argparse
import json
from pathlib import Path
import time
import numpy as np
from scipy import ndimage
import moderngl
from PIL import Image, ImageDraw, ImageFont

ROOT = Path('D:/AI/Codex/CloudPainterlyTrial_2026-11-05')
HERE = Path(__file__).resolve().parent
NAMES = ['A_Baked_Control', 'B_CoarseLight', 'C_OneDepthPaint', 'D_TwoDepthPaint', 'E_PerStepPaint']


def write_json(path, value):
    """Write portable UTF-8 measurement and reproduction metadata."""
    path.write_text(json.dumps(value, ensure_ascii=False, indent=2), encoding='utf-8')


def tangent_brush(shape, minimum, maximum, shading, metadata):
    """Bake softly overlapping tangent-aligned3D color kernels, without visible brush geometry."""
    guide = np.load(ROOT/'02_Data/stroke_guide.npz')
    vertices = guide['points'][guide['triangles']]
    area = np.linalg.norm(np.cross(vertices[:,1]-vertices[:,0], vertices[:,2]-vertices[:,0]),axis=-1)
    rng = np.random.default_rng(5208)
    count = 3200
    selected = vertices[rng.choice(len(vertices),count,p=area/area.sum())]
    a = np.sqrt(rng.random(count))
    b = rng.random(count)
    centers = selected[:,0]*(1-a[:,None])+selected[:,1]*(a*(1-b))[:,None]+selected[:,2]*(a*b)[:,None]
    shading_minimum = np.array(metadata['shading_minimum'])
    shading_size = np.array(metadata['shading_maximum'])-shading_minimum
    sample = ((centers-shading_minimum)/shading_size*np.array(shading.shape[:3])-.5).T
    normals = np.stack([ndimage.map_coordinates(shading[...,axis],sample,order=1,mode='nearest',prefilter=False) for axis in range(3)],axis=-1)
    normals /= np.maximum(np.linalg.norm(normals,axis=-1)[:,None],1e-6)
    size = (maximum-minimum)/np.array(shape)
    accumulated = np.zeros(shape,dtype=np.float32)
    weights = np.zeros(shape,dtype=np.float32)
    for index in range(count):
        normal = normals[index]
        preferred = np.array([.12*np.sin(centers[index,2]),.12*np.cos(centers[index,0]),1.0])
        tangent = preferred-normal*np.dot(preferred,normal)
        if np.linalg.norm(tangent)<.1:
            preferred = np.array([1.0,0,0])
            tangent = preferred-normal*np.dot(preferred,normal)
        tangent /= np.linalg.norm(tangent)
        bitangent = np.cross(normal,tangent)
        angle = rng.uniform(-.65,.65)
        axis_u = tangent*np.cos(angle)+bitangent*np.sin(angle)
        axis_v = np.cross(normal,axis_u)
        length = rng.uniform(.35,.85)
        width = rng.uniform(.09,.19)
        thickness = .20
        radius = np.abs(axis_u)*length+np.abs(axis_v)*width+np.abs(normal)*thickness
        lower = np.maximum(np.floor((centers[index]-radius-minimum)/size-.5).astype(int),0)
        upper = np.minimum(np.ceil((centers[index]+radius-minimum)/size-.5).astype(int)+1,shape)
        if np.any(upper<=lower):
            continue
        axes = [minimum[axis]+(np.arange(lower[axis],upper[axis])+.5)*size[axis]-centers[index,axis] for axis in range(3)]
        x,y,z = np.meshgrid(*axes,indexing='ij',sparse=True)
        u = (x*axis_u[0]+y*axis_u[1]+z*axis_u[2])/length
        v = (x*axis_v[0]+y*axis_v[1]+z*axis_v[2])/width
        w = (x*normal[0]+y*normal[1]+z*normal[2])/thickness
        kernel = np.maximum(1-u*u-v*v-w*w,0)**2
        slices = tuple(slice(lower[axis],upper[axis]) for axis in range(3))
        accumulated[slices] += kernel*rng.uniform(-1,1)
        weights[slices] += kernel
    brush = .5+.5*accumulated/np.maximum(weights,.35)
    write_json(ROOT/'05_Validation/tangent_stroke_contract.json',{'count':count,'length_range':[.35,.85],'width_range':[.09,.19],
               'thickness':.20,'density_changed':False,'visible_geometry_added':False,
               'method':'Surface-area sampled guide points, projected-up tangent rotated+/-0.65rad, compact3D kernels weighted into a color-only field. Not source addon code or geometric strokes.'})
    return np.clip(brush,0,1)


def prepare_data():
    """Quantize runtime fields and build footprint-conservative block maximum occupancy."""
    data = np.load(ROOT / '02_Data/P10_reduced.npz')
    density = data['density'].astype(np.float32)
    color = np.clip(data['color'].astype(np.float32), 0, 1)
    shading = np.load(ROOT / '02_Data/coarse_shading.npz')['shading'].astype(np.float32)
    # The coarse shading field is independent of the higher-resolution density grid.
    shading = ndimage.zoom(shading, (.5, .5, .5, 1), order=1, prefilter=False)
    shading[..., :3] /= np.maximum(np.linalg.norm(shading[..., :3], axis=-1)[..., None], 1e-6)
    shape = density.shape
    axes = np.meshgrid(np.linspace(0, 1, shape[0]), np.linspace(0, 1, shape[1]), np.linspace(0, 1, shape[2]), indexing='ij', sparse=True)
    metadata = json.loads((ROOT / '02_Data/fields.json').read_text())
    minimum = np.array(metadata['minimum'])
    size = np.array(metadata['maximum']) - minimum
    x, y, z = [axes[i] * size[i] + minimum[i] for i in range(3)]
    # Anisotropic continuous cubic noise, warped in local space; no visible cards or lattice cuts.
    coordinates = np.broadcast_arrays(x * 1.8 + .65 * np.sin(z * 1.1) + 20,
                                      y * 4.3 + .4 * np.sin(x * .8) + 20,
                                      z * 5.2 + .6 * np.sin(x * 1.4) + 20)
    rng = np.random.default_rng(2961)
    lattice = rng.random((96, 96, 96), dtype=np.float32)
    brush = ndimage.map_coordinates(lattice, coordinates, order=3, mode='wrap', prefilter=True)
    brush = np.clip((brush - .5) * 1.6 + .5, 0, 1)
    if (ROOT/'02_Data/stroke_guide.npz').exists():
        brush = tangent_brush(shape,minimum,minimum+size,shading,metadata)
    arrays = {'density': density.astype(np.float16), 'color': np.round(color * 255).astype(np.uint8),
              'shading': shading.astype(np.float16), 'brush': np.round(brush * 255).astype(np.uint8)}
    expanded = ndimage.maximum_filter(density, size=3, mode='constant', cval=0)
    for number, block in enumerate([8, 16, 32]):
        padding = [(0, (-n) % block) for n in shape]
        padded = np.pad(expanded, padding)
        block_shape = tuple(padded.shape[i] // block for i in range(3))
        maximum = padded.reshape(block_shape[0], block, block_shape[1], block, block_shape[2], block).max(axis=(1, 3, 5))
        arrays['occupancy' + str(number)] = (maximum > 0).astype(np.uint8) * 255
    np.savez_compressed(ROOT / '02_Data/runtime_fields.npz', **arrays)
    metadata['runtime_arrays'] = {name: {'shape': list(a.shape), 'dtype': str(a.dtype), 'bytes': a.nbytes} for name, a in arrays.items()}
    metadata['runtime_texture_bytes'] = sum(a.nbytes for a in arrays.values())
    metadata['production_texture_bytes_without_baseline_color'] = metadata['runtime_texture_bytes'] - arrays['color'].nbytes
    metadata['occupancy_contract'] = 'Exact-zero occupancy over maximum-filtered3x3x3 trilinear footprint, block sizes8/16/32. No density threshold, no average mip. Sample lattice phase preserved.'
    write_json(ROOT / '02_Data/runtime.json', metadata)
    return metadata


class Renderer:
    """Render the same source density with isolated lighting modes and GPU timer queries."""

    def __init__(self, width=960, height=768, fragment_path=None):
        """Compile the common GLSL and upload real source-volume fields."""
        self.context = moderngl.create_standalone_context(require=330)
        self.metadata = json.loads((ROOT / '02_Data/runtime.json').read_text())
        data = np.load(ROOT / '02_Data/runtime_fields.npz')
        vertex = '''#version 330
        in vec2 in_position; out vec2 uv;
        void main() { uv = in_position * .5 + .5; gl_Position = vec4(in_position, 0, 1); }'''
        if fragment_path is None:
            fragment_path = HERE / 'painterly_trial.frag'
        fragment = '#version 330\n' + Path(fragment_path).read_text()
        self.program = self.context.program(vertex_shader=vertex, fragment_shader=fragment)
        buffer = self.context.buffer(np.array([-1, -1, 3, -1, -1, 3], dtype='f4').tobytes())
        self.vao = self.context.simple_vertex_array(self.program, buffer, 'in_position')
        self.textures = {}
        names = ['density', 'color', 'shading', 'brush', 'occupancy0', 'occupancy1', 'occupancy2']
        for unit, name in enumerate(names):
            array = data[name]
            components = 1
            if array.ndim == 4:
                components = array.shape[3]
                raw = np.ascontiguousarray(array.transpose(2, 1, 0, 3)).tobytes()
            else:
                raw = np.ascontiguousarray(array.transpose(2, 1, 0)).tobytes()
            dtype = 'f1'
            if array.dtype == np.float16:
                dtype = 'f2'
            texture = self.context.texture3d(tuple(array.shape[:3]), components, raw, alignment=1, dtype=dtype)
            texture.repeat_x = False
            texture.repeat_y = False
            texture.repeat_z = False
            texture.filter = (moderngl.LINEAR, moderngl.LINEAR)
            if name.startswith('occupancy'):
                texture.filter = (moderngl.NEAREST, moderngl.NEAREST)
            texture.use(unit)
            self.textures[name] = texture
            sampler = name + 'Tex'
            if name.startswith('occupancy'):
                sampler = name
            self.program[sampler].value = unit
        self.width = width
        self.height = height
        self.outputs = [self.context.texture((width, height), 4, dtype='f4') for _ in range(2)]
        self.framebuffer = self.context.framebuffer(color_attachments=self.outputs)
        self.framebuffer.use()
        self.context.viewport = (0, 0, width, height)
        self.program['resolution'].value = (width, height)
        for name, key in [('boxMin', 'minimum'), ('boxMax', 'maximum'), ('shadingMin', 'shading_minimum'), ('shadingMax', 'shading_maximum')]:
            self.program[name].value = tuple(self.metadata[key])
        self.program['stepSize'].value = .02475
        self.program['brushStrength'].value = .12
        self.program['debugView'].value = 0
        self.set_camera()
        self.set_sun()

    def set_camera(self, direction=(0, -1, .18), target=(0, 0, 4.2), scale=14.2, position=None, perspective=False):
        """Use fixed registered orthographic views or an explicit perspective flight position."""
        target = np.array(target, dtype=float)
        if position is None:
            direction = np.array(direction, dtype=float)
            position = target + direction / np.linalg.norm(direction) * 26
        position = np.array(position, dtype=float)
        forward = target - position
        forward /= np.linalg.norm(forward)
        right = np.cross(forward, np.array([0, 0, 1.0]))
        right /= np.linalg.norm(right)
        up = np.cross(right, forward)
        for name, value in [('cameraPosition', position), ('cameraForward', forward), ('cameraRight', right), ('cameraUp', up)]:
            self.program[name].value = tuple(value)
        self.program['orthoScale'].value = scale
        self.program['perspective'].value = int(perspective)

    def set_sun(self, direction=(-.72, -.05, .69)):
        """Change artistic illumination at runtime without changing or rebaking density."""
        direction = np.array(direction, dtype=float)
        self.program['sunDirection'].value = tuple(direction / np.linalg.norm(direction))

    def draw(self, mode=0, skipping=True, read=True):
        """Execute one cloud pass and optionally retrieve float color and per-pixel counters."""
        self.program['mode'].value = mode
        self.program['useSkipping'].value = int(skipping)
        self.vao.render(moderngl.TRIANGLES)
        if not read:
            return None
        color = np.frombuffer(self.outputs[0].read(), dtype='f4').reshape(self.height, self.width, 4)[::-1].copy()
        counters = np.frombuffer(self.outputs[1].read(), dtype='f4').reshape(self.height, self.width, 4)[::-1].copy()
        return color, counters

    def benchmark(self, mode, skipping, batches=9, draws=8):
        """Measure GPU elapsed queries after warmup, excluding upload, readback, and CPU wall time."""
        for _ in range(12):
            self.draw(mode, skipping, False)
        self.context.finish()
        samples = []
        for _ in range(batches):
            query = self.context.query(time=True)
            with query:
                for _ in range(draws):
                    self.draw(mode, skipping, False)
            self.context.finish()
            samples.append(query.elapsed / draws / 1e6)
        return {'median_ms': float(np.median(samples)), 'p10_ms': float(np.percentile(samples, 10)),
                'p90_ms': float(np.percentile(samples, 90)), 'samples_ms': samples,
                'draws_per_query': draws, 'timer': 'OpenGL GL_TIME_ELAPSED query, after12warmup, nativeGPU cloud pass including MRT counters; noUnity orWebGL extrapolation'}


def save_image(name, rgba):
    """Composite linear cloud color on a constant sky without modifying optical alpha."""
    alpha = np.clip(rgba[..., 3:4], 0, 1)
    sky = np.array([.085, .17, .25], dtype=np.float32)
    color = rgba[..., :3] * alpha + sky * (1 - alpha)
    color = np.where(color <= .0031308, color * 12.92, 1.055 * np.maximum(color, 0) ** (1 / 2.4) - .055)
    image = Image.fromarray(np.uint8(np.clip(color, 0, 1) * 255 + .5))
    image.save(ROOT / '03_Renders' / (name + '.png'))
    return image


def capture():
    """Create controlled ablations, multi-angle evidence, and exact alpha/skip comparisons."""
    renderer = Renderer()
    views = {'Front': {}, 'Close': {'target': (-1.1, -.5, 5.8), 'scale': 4.5},
             'Edge': {'target': (-.7, 0, 8), 'scale': 4.8}, 'Side': {'direction': (.85, -.45, .2)}}
    stats = []
    for view, options in views.items():
        renderer.set_camera(**options)
        baseline = None
        for mode, label in enumerate(NAMES):
            rgba, counters = renderer.draw(mode)
            assert np.isfinite(rgba).all()
            if baseline is None:
                baseline = rgba
            stats.append({'view': view, 'mode': label, 'alpha_max_abs_diff_from_A': float(np.max(np.abs(rgba[..., 3] - baseline[..., 3]))),
                          'density_samples': float(counters[..., 0].sum()), 'occupancy_reads': float(counters[..., 1].sum()),
                          'shade_texture_reads': float(counters[..., 2].sum()), 'max_loops': float(counters[..., 3].max())})
            save_image(label + '_' + view, rgba)
        slow, slow_counters = renderer.draw(3, False)
        fast, fast_counters = renderer.draw(3, True)
        stats.append({'view': view, 'skip_validation': True, 'rgba_max_abs_diff': float(np.max(np.abs(slow - fast))),
                      'alpha_max_abs_diff': float(np.max(np.abs(slow[..., 3] - fast[..., 3]))),
                      'density_reads_off': float(slow_counters[..., 0].sum()), 'density_reads_on': float(fast_counters[..., 0].sum())})
        np.savez_compressed(ROOT / '05_Validation' / (view + '_alpha.npz'), reference=baseline[..., 3], skipping_off=slow[..., 3], skipping_on=fast[..., 3])
    renderer.set_camera()
    for number, sun in enumerate([(-.72, -.05, .69), (.72, -.05, .69), (.1, .9, .25)]):
        renderer.set_sun(sun)
        rgba, _ = renderer.draw(3)
        save_image('D_Light_' + str(number), rgba)
    write_json(ROOT / '05_Validation/ablation.json', stats)
    write_json(ROOT / '05_Validation/GPU_environment.json', {key: renderer.context.info.get(key) for key in ['GL_VENDOR', 'GL_RENDERER', 'GL_VERSION', 'GL_SHADING_LANGUAGE_VERSION']})
    print('CAPTURED', len(stats), flush=True)


def benchmark():
    """Compare shader modes at the same1080p density, camera, step size, and render targets."""
    renderer = Renderer(1920, 1080)
    measurements = []
    for view, kwargs in [('external', {}), ('interior', {'position': (0, -.2, 4.2), 'target': (0, 4, 4.5), 'perspective': True})]:
        renderer.set_camera(**kwargs)
        for mode in [0, 1, 2, 3, 4]:
            for skip in [False, True]:
                result = renderer.benchmark(mode, skip)
                result.update({'view': view, 'mode': NAMES[mode], 'skipping': skip, 'resolution': [1920, 1080], 'step': .02475})
                measurements.append(result)
                print(view, mode, skip, round(result['median_ms'], 3), flush=True)
    write_json(ROOT / '05_Validation/GPU_benchmark.json', measurements)


if __name__ == '__main__':
    parser = argparse.ArgumentParser()
    parser.add_argument('action', choices=['prepare', 'capture', 'benchmark'])
    args = parser.parse_args()
    if args.action == 'prepare':
        prepare_data()
    if args.action == 'capture':
        capture()
    if args.action == 'benchmark':
        benchmark()
