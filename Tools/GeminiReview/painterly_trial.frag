// Shared native-OpenGL/WebGL2 experiment. This is an independently designed renderer.
uniform sampler3D densityTex;
uniform sampler3D colorTex;
uniform sampler3D shadingTex;
uniform sampler3D brushTex;
uniform sampler3D occupancy0;
uniform sampler3D occupancy1;
uniform sampler3D occupancy2;
uniform vec3 boxMin;
uniform vec3 boxMax;
uniform vec3 shadingMin;
uniform vec3 shadingMax;
uniform vec3 cameraPosition;
uniform vec3 cameraRight;
uniform vec3 cameraUp;
uniform vec3 cameraForward;
uniform vec3 sunDirection;
uniform vec2 resolution;
uniform float orthoScale;
uniform float stepSize;
uniform float brushStrength;
uniform int mode;
uniform int useSkipping;
uniform int perspective;
uniform int debugView;
in vec2 uv;
layout(location = 0) out vec4 cloudOutput;
layout(location = 1) out vec4 counterOutput;

// Convert local cloud position to the density texture's voxel-face coordinates.
vec3 densityCoordinates(vec3 point)
{
    return (point - boxMin) / (boxMax - boxMin);
}

// Evaluate the same three-color palette used by the unaccented control.
vec3 palette(float light)
{
    vec3 low = vec3(.065, .105, .25);
    vec3 middle = vec3(.18, .27, .52);
    vec3 high = vec3(.98, .82, .60);
    float first = smoothstep(.08, .54, light);
    float second = smoothstep(.54, .89, light);
    return mix(mix(low, middle, first), high, second);
}

// Use coarse artist normals/cavity, not a physical shadow or multiple-scattering model.
vec3 shadePoint(vec3 point, bool paint, float edgeMask)
{
    vec3 coord = (point - shadingMin) / (shadingMax - shadingMin);
    vec4 data = texture(shadingTex, coord);
    vec3 normal = normalize(data.xyz + vec3(1e-8));
    float directional = dot(normal, sunDirection) * .5 + .5;
    float sky = normal.z * .5 + .5;
    float light = (.72 * directional + .28 * sky) * (.82 * data.w + .18);
    if (paint)
    {
        float brush = texture(brushTex, densityCoordinates(point)).r * 2.0 - 1.0;
        float terminator = 1.0 - smoothstep(.08, .32, abs(light - .60));
        light += brush * brushStrength * terminator * edgeMask;
    }
    return palette(light) * .98;
}

// Intersect an axis-aligned volume; an inside origin starts at distance zero.
vec2 intersectBox(vec3 origin, vec3 direction)
{
    vec3 signDirection = step(vec3(0), direction) * 2.0 - 1.0;
    vec3 inverse = signDirection / max(abs(direction), vec3(1e-8));
    vec3 a = (boxMin - origin) * inverse;
    vec3 b = (boxMax - origin) * inverse;
    return vec2(max(max(min(a.x, b.x), min(a.y, b.y)), min(a.z, b.z)),
                min(min(max(a.x, b.x), max(a.y, b.y)), max(a.z, b.z)));
}

// Find a conservative cell exit. Occupancy includes the entire trilinear footprint.
float cellExit(vec3 point, vec3 direction, ivec3 cell, float block)
{
    vec3 fineCell = (point - boxMin) / (boxMax - boxMin) * vec3(textureSize(densityTex, 0));
    vec3 face = (vec3(cell) + step(vec3(0), direction)) * block;
    vec3 worldFace = boxMin + face / vec3(textureSize(densityTex, 0)) * (boxMax - boxMin);
    vec3 distances = (worldFace - point) / (direction + step(abs(direction), vec3(1e-8)) * 1e-8);
    if (abs(direction.x) < 1e-8) { distances.x = 1e20; }
    if (abs(direction.y) < 1e-8) { distances.y = 1e20; }
    if (abs(direction.z) < 1e-8) { distances.z = 1e20; }
    return max(min(min(distances.x, distances.y), distances.z), 0.0);
}

// Return a proven-empty cell exit distance, using max occupancy rather than mean mipmaps.
float emptyDistance(vec3 point, vec3 direction, inout float reads)
{
    vec3 fineCell = densityCoordinates(point) * vec3(textureSize(densityTex, 0));
    ivec3 cell = ivec3(floor(fineCell / 32.0));
    reads += 1.0;
    if (texelFetch(occupancy2, cell, 0).r == 0.0)
    {
        return cellExit(point, direction, cell, 32.0);
    }
    cell = ivec3(floor(fineCell / 16.0));
    reads += 1.0;
    if (texelFetch(occupancy1, cell, 0).r == 0.0)
    {
        return cellExit(point, direction, cell, 16.0);
    }
    cell = ivec3(floor(fineCell / 8.0));
    reads += 1.0;
    if (texelFetch(occupancy0, cell, 0).r == 0.0)
    {
        return cellExit(point, direction, cell, 8.0);
    }
    return 0.0;
}

// Integrate density independently from color, with optional representative-depth shading.
void main()
{
    vec2 screen = (uv * 2.0 - 1.0) * vec2(resolution.x / resolution.y, 1.0);
    vec3 origin = cameraPosition;
    vec3 direction = cameraForward;
    if (perspective == 0)
    {
        origin += (cameraRight * screen.x + cameraUp * screen.y) * orthoScale * .5;
    }
    else
    {
        direction = normalize(cameraForward + (cameraRight * screen.x + cameraUp * screen.y) * .41421356);
    }
    vec2 hit = intersectBox(origin, direction);
    float nearDistance = max(hit.x, 0.0);
    if (hit.y <= nearDistance)
    {
        cloudOutput = vec4(0);
        counterOutput = vec4(0);
        return;
    }
    float start = nearDistance + .5 * stepSize;
    float t = start;
    int sampleIndex = 0;
    float transmittance = 1.0;
    vec3 integrated = vec3(0);
    vec3 firstMoment = vec3(0);
    vec3 secondMoment = vec3(0);
    float frontWeight = 0.0;
    float backWeight = 0.0;
    float densityReads = 0.0;
    float occupancyReads = 0.0;
    float shadeReads = 0.0;
    float loops = 0.0;
    for (int iteration = 0; iteration < 2048; iteration++)
    {
        t = start + float(sampleIndex) * stepSize;
        if (t >= hit.y || transmittance < .001) { break; }
        loops += 1.0;
        vec3 point = origin + direction * t;
        if (useSkipping != 0)
        {
            float distance = emptyDistance(point, direction, occupancyReads);
            if (distance > stepSize)
            {
                // Preserve the baseline sample lattice; never reset phase at a cell boundary.
                float nextIndex = ceil((t + distance - start) / stepSize);
                sampleIndex = max(sampleIndex + 1, int(nextIndex));
                continue;
            }
        }
        float density = texture(densityTex, densityCoordinates(point)).r;
        densityReads += 1.0;
        float segmentLength = min(stepSize, hit.y - t);
        float stepAlpha = 1.0 - exp(-density * segmentLength);
        float weight = transmittance * stepAlpha;
        if (weight > 0.0)
        {
            if (mode == 0)
            {
                integrated += weight * texture(colorTex, densityCoordinates(point)).rgb * .98;
                shadeReads += 1.0;
            }
            if (mode == 1 || mode == 3 || mode == 4)
            {
                integrated += weight * shadePoint(point, mode == 4, 1.0);
                shadeReads += 1.0;
                if (mode == 4) { shadeReads += 1.0; }
            }
            float available = max(.5 - frontWeight, 0.0);
            float wFront = min(weight, available);
            float wBack = weight - wFront;
            firstMoment += point * wFront;
            secondMoment += point * wBack;
            frontWeight += wFront;
            backWeight += wBack;
        }
        transmittance *= 1.0 - stepAlpha;
        sampleIndex += 1;
    }
    float alpha = 1.0 - transmittance;
    if (alpha > 1e-7)
    {
        float edgeMask = smoothstep(.10, .80, alpha);
        // Suppress paint in optically dense camera interiors; this does not alter extinction.
        float interior = texture(densityTex, densityCoordinates(cameraPosition)).r;
        bool inside = all(greaterThan(cameraPosition, boxMin)) && all(lessThan(cameraPosition, boxMax));
        if (inside) { edgeMask *= 1.0 - smoothstep(1.0, 12.0, interior); }
        if (mode == 2)
        {
            vec3 representative = (firstMoment + secondMoment) / alpha;
            integrated = shadePoint(representative, true, edgeMask) * alpha;
            shadeReads += 2.0;
        }
        if (mode == 3)
        {
            // Retain integrated base light; approximate only the small paint correction outside the loop.
            vec3 frontPoint = firstMoment / max(frontWeight, 1e-7);
            vec3 correction = (shadePoint(frontPoint, true, edgeMask) - shadePoint(frontPoint, false, edgeMask)) * frontWeight;
            shadeReads += 3.0;
            float confidence = 1.0;
            if (backWeight > 1e-7)
            {
                vec3 backPoint = secondMoment / backWeight;
                confidence = 1.0 - smoothstep(.08, .28, length(backPoint - frontPoint));
                correction += (shadePoint(backPoint, true, edgeMask) - shadePoint(backPoint, false, edgeMask)) * backWeight;
                shadeReads += 3.0;
            }
            integrated += correction * confidence;
        }
    }
    cloudOutput = vec4(integrated / max(alpha, 1e-7), alpha);
    counterOutput = vec4(densityReads, occupancyReads, shadeReads, loops);
    if (debugView == 1)
    {
        cloudOutput = vec4(vec3(alpha), 1.0);
    }
}
