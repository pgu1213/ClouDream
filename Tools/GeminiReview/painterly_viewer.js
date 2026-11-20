// This viewer reads only its embedded trial data. It uses no service, key, or network resource.
const canvas = document.getElementById('cloud');
const status = document.getElementById('status');
const controls = ['variant', 'sun', 'paint', 'angle', 'elevation', 'zoom', 'skip', 'alpha', 'flight'];
const state = { playing: false, flightPlaying: false, angle: 0, phase: 0, last: 0 };
let gl;
let program;

// Report failures in the visible review page rather than leaving an unexplained empty canvas.
function fail(error)
{
    status.textContent = String(error);
    status.style.color = '#ffb6a8';
    console.error(error);
}

// Decode a compressed embedded binary without downloading any dependency.
async function decodeArray(item)
{
    const binary = atob(item.data);
    const bytes = new Uint8Array(binary.length);
    for (let index = 0; index < binary.length; index++)
    {
        bytes[index] = binary.charCodeAt(index);
    }
    const stream = new Blob([bytes]).stream().pipeThrough(new DecompressionStream('deflate'));
    const raw = await new Response(stream).arrayBuffer();
    if (item.dtype === 'float16')
    {
        return new Uint16Array(raw);
    }
    return new Uint8Array(raw);
}

// Compile the exact shared fragment logic used for the native OpenGL trial captures.
function compile(kind, source)
{
    const shader = gl.createShader(kind);
    gl.shaderSource(shader, source);
    gl.compileShader(shader);
    if (!gl.getShaderParameter(shader, gl.COMPILE_STATUS))
    {
        throw new Error(gl.getShaderInfoLog(shader));
    }
    return shader;
}

// Normalize a camera or light direction while keeping its length independent of UI input.
function normalize(vector)
{
    const length = Math.hypot(...vector);
    return vector.map(function(value) { return value / length; });
}

// Supply camera axes explicitly so the viewer supports both orbit and inside-volume flight.
function camera(position, target, scale, perspective)
{
    const forward = normalize(target.map(function(value, index) { return value - position[index]; }));
    const right = normalize([forward[1], -forward[0], 0]);
    const up = [right[1] * forward[2], -right[0] * forward[2], right[0] * forward[1] - right[1] * forward[0]];
    vector('cameraPosition', position);
    vector('cameraForward', forward);
    vector('cameraRight', right);
    vector('cameraUp', up);
    scalar('orthoScale', scale);
    integer('perspective', perspective);
}

// Set a floating-point uniform only when the shader retained it after optimization.
function scalar(name, value)
{
    gl.uniform1f(gl.getUniformLocation(program, name), value);
}

// Set an integer control, including the sampler bindings and explicit ablation mode.
function integer(name, value)
{
    gl.uniform1i(gl.getUniformLocation(program, name), value);
}

// Set a three-component camera, bounding-box, or illumination vector.
function vector(name, value)
{
    gl.uniform3fv(gl.getUniformLocation(program, name), value);
}

// Render one frame from the chosen ablation without modifying its density or optical alpha.
function render()
{
    if (!program) { return; }
    const angle = Number(document.getElementById('angle').value) * Math.PI / 180;
    const elevation = Number(document.getElementById('elevation').value) * Math.PI / 180;
    const scale = Number(document.getElementById('zoom').value);
    const flight = Number(document.getElementById('flight').value);
    let position = [26 * Math.cos(elevation) * Math.sin(angle), -26 * Math.cos(elevation) * Math.cos(angle), 4.2 + 26 * Math.sin(elevation)];
    if (flight > 0)
    {
        position = [.2, -18 + flight * .30, 4.2];
        camera(position, [.2, position[1] + 8, 4.3], scale, 1);
    }
    else
    {
        camera(position, [0, 0, 4.2], scale, 0);
    }
    const sun = Number(document.getElementById('sun').value) * Math.PI / 180;
    vector('sunDirection', normalize([Math.cos(sun) * .72, -.05, Math.sin(sun) * .72]));
    integer('mode', Number(document.getElementById('variant').value));
    integer('useSkipping', Number(document.getElementById('skip').checked));
    integer('debugView', Number(document.getElementById('alpha').checked));
    scalar('brushStrength', Number(document.getElementById('paint').value));
    gl.drawArrays(gl.TRIANGLES, 0, 3);
    document.getElementById('sunValue').textContent = document.getElementById('sun').value + '°';
    document.getElementById('paintValue').textContent = document.getElementById('paint').value;
    document.getElementById('flightValue').textContent = flight.toFixed(0) + '%';
    window.trialReady = true;
}

// Animate a deterministic orbit or flight; no temporal history hides rendering artifacts.
function animate(now)
{
    const delta = Math.min((now - state.last) / 1000, .05);
    state.last = now;
    if (state.playing)
    {
        const control = document.getElementById('angle');
        control.value = String((Number(control.value) + delta * 16) % 360);
    }
    if (state.flightPlaying)
    {
        state.phase += delta * .12;
        document.getElementById('flight').value = String((.5 - .5 * Math.cos(state.phase)) * 100);
    }
    if (state.playing || state.flightPlaying) { render(); }
    requestAnimationFrame(animate);
}

// Initialize WebGL2 textures and expose the reviewer controls after every field is uploaded.
async function initialize()
{
    gl = canvas.getContext('webgl2', { antialias: false, alpha: false, preserveDrawingBuffer: true });
    if (!gl) { throw new Error('WebGL2를 지원하는 브라우저가 필요합니다.'); }
    const vertex = '#version 300 es\nin vec2 in_position; out vec2 uv; void main(){uv=in_position*.5+.5;gl_Position=vec4(in_position,0,1);}';
    const fragment = '#version 300 es\nprecision highp float;\nprecision highp sampler3D;\n' + FRAGMENT.replace('void main()', 'void cloudMain()') + `
    // Display conversion affects RGB only; underlying extinction remains available in alpha view.
    void main()
    {
        cloudMain();
        vec3 color = mix(vec3(.085,.17,.25), cloudOutput.rgb, cloudOutput.a);
        color = mix(12.92*color, 1.055*pow(max(color,vec3(0)),vec3(1.0/2.4))-.055, step(vec3(.0031308),color));
        cloudOutput = vec4(color,1);
    }`;
    program = gl.createProgram();
    gl.attachShader(program, compile(gl.VERTEX_SHADER, vertex));
    gl.attachShader(program, compile(gl.FRAGMENT_SHADER, fragment));
    gl.linkProgram(program);
    if (!gl.getProgramParameter(program, gl.LINK_STATUS)) { throw new Error(gl.getProgramInfoLog(program)); }
    gl.useProgram(program);
    const buffer = gl.createBuffer();
    gl.bindBuffer(gl.ARRAY_BUFFER, buffer);
    gl.bufferData(gl.ARRAY_BUFFER, new Float32Array([-1,-1,3,-1,-1,3]), gl.STATIC_DRAW);
    const attribute = gl.getAttribLocation(program, 'in_position');
    gl.enableVertexAttribArray(attribute);
    gl.vertexAttribPointer(attribute, 2, gl.FLOAT, false, 0, 0);
    gl.pixelStorei(gl.UNPACK_ALIGNMENT, 1);
    let unit = 0;
    for (const [name, item] of Object.entries(FIELDS))
    {
        const data = await decodeArray(item);
        const texture = gl.createTexture();
        gl.activeTexture(gl.TEXTURE0 + unit);
        gl.bindTexture(gl.TEXTURE_3D, texture);
        let internal = gl.R8;
        let format = gl.RED;
        let type = gl.UNSIGNED_BYTE;
        if (name === 'density') { internal = gl.R16F; type = gl.HALF_FLOAT; }
        if (name === 'color') { internal = gl.RGB8; format = gl.RGB; }
        if (name === 'shading') { internal = gl.RGBA16F; format = gl.RGBA; type = gl.HALF_FLOAT; }
        gl.texImage3D(gl.TEXTURE_3D, 0, internal, item.shape[0], item.shape[1], item.shape[2], 0, format, type, data);
        const filter = name.startsWith('occupancy') ? gl.NEAREST : gl.LINEAR;
        gl.texParameteri(gl.TEXTURE_3D, gl.TEXTURE_MIN_FILTER, filter);
        gl.texParameteri(gl.TEXTURE_3D, gl.TEXTURE_MAG_FILTER, filter);
        for (const axis of [gl.TEXTURE_WRAP_S, gl.TEXTURE_WRAP_T, gl.TEXTURE_WRAP_R])
        {
            gl.texParameteri(gl.TEXTURE_3D, axis, gl.CLAMP_TO_EDGE);
        }
        const sampler = name.startsWith('occupancy') ? name : name + 'Tex';
        integer(sampler, unit);
        unit += 1;
    }
    for (const [name, key] of [['boxMin','minimum'],['boxMax','maximum'],['shadingMin','shading_minimum'],['shadingMax','shading_maximum']])
    {
        vector(name, META[key]);
    }
    gl.viewport(0, 0, canvas.width, canvas.height);
    gl.uniform2f(gl.getUniformLocation(program,'resolution'), canvas.width, canvas.height);
    scalar('stepSize', .02475);
    for (const id of controls)
    {
        document.getElementById(id).addEventListener('input', render);
    }
    document.getElementById('orbit').onclick = function() { state.playing = !state.playing; state.flightPlaying = false; document.getElementById('flight').value = 0; render(); };
    document.getElementById('fly').onclick = function() { state.flightPlaying = !state.flightPlaying; state.playing = false; };
    document.getElementById('reset').onclick = function()
    {
        state.playing = false;
        state.flightPlaying = false;
        for (const [name, value] of [['angle',0],['elevation',10.204],['zoom',14.2],['flight',0],['sun',136.22]])
        {
            document.getElementById(name).value = value;
        }
        render();
    };
    const error = gl.getError();
    if (error !== gl.NO_ERROR) { throw new Error('WebGL upload error: ' + error); }
    const extension = gl.getExtension('WEBGL_debug_renderer_info');
    let hardware = gl.getParameter(gl.RENDERER);
    if (extension) { hardware = gl.getParameter(extension.UNMASKED_RENDERER_WEBGL); }
    status.textContent = '준비됨 · 960×768 · ' + hardware + ' · 성능 수치는 보고서의 별도 OpenGL 실험입니다.';
    render();
    requestAnimationFrame(animate);
}

initialize().catch(fail);
