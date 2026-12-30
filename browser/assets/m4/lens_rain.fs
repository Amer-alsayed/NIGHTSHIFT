#version 300 es
precision highp float;
precision highp int;
precision highp sampler2D;
in vec2 fragTexCoord;
uniform sampler2D texture0;
uniform sampler2D glowMap;
uniform vec4 rainParams; // x: time, y: speedNorm (0..1), z: intensity (0..1), w: stormFlash (0..1)
uniform vec4 rainMotion; // x: lateralPush (-1..1), y: aspect (w/h), z: hasGlow (0/1), w: density (0.35..2.0)
out vec4 finalColor;

float hash12(vec2 p) {
    vec3 p3 = fract(vec3(p.xyx) * vec3(.1031, .1030, .0973));
    p3 += dot(p3, p3.yzx + 33.33);
    return fract((p3.x + p3.y) * p3.z);
}

vec3 hash32(vec2 p) {
    vec3 p3 = fract(vec3(p.xyx) * vec3(.1031, .1030, .0973));
    p3 += dot(p3, p3.yxz + 33.33);
    return fract((p3.xxy + p3.yzz) * p3.zyx);
}

float noise2(vec2 p) {
    vec2 i = floor(p), f = fract(p);
    f = f * f * (3. - 2. * f);
    return mix(mix(hash12(i), hash12(i + vec2(1, 0)), f.x),
               mix(hash12(i + vec2(0, 1)), hash12(i + 1.), f.x), f.y);
}

// Fine, physically restrained running droplet that slides organically with wind & cornering G.
vec4 fineRunner(vec2 uv, float t, vec2 grid, float seedOff, float speedNorm, float lateral) {
    vec2 p = uv;
    p.x += p.y * lateral * .22;
    float drift = t * (.18 + .38 * speedNorm);
    vec2 st = p * grid;
    vec2 colId = floor(st);
    float colR = hash12(vec2(colId.x, seedOff));
    st.y += drift * (.65 + .60 * colR) + colR * 23.1;

    vec2 cell = floor(st);
    vec2 gv = fract(st) - .5;
    vec3 rnd = hash32(cell + vec2(seedOff * 5.7, seedOff * 11.3));
    if (rnd.z < .54)
        return vec4(0.);

    float life = fract(t * (.18 + .16 * rnd.x + .14 * speedNorm) + rnd.y);
    float vol = smoothstep(0., .10, life) * (1. - smoothstep(.55, 1., life));
    if (vol <= .01)
        return vec4(0.);

    float stepPhase = life * 6.2831 + rnd.y * 6.2831;
    float slideY = .32 - life * .66 - .035 * sin(stepPhase * 2.);
    float meander = (rnd.x - .5) * .54 + .06 * sin(st.y * 2.8 + rnd.y * 6.28);
    meander = clamp(meander, -.36, .36);

    vec2 d = gv - vec2(meander, slideY);
    vec2 dIso = d * vec2(grid.y / grid.x, 1.);

    float r = (.020 + .015 * rnd.y) * (.55 + .45 * vol);
    float taper = 1. + clamp(dIso.y * 1.9, -.22, .85);
    vec2 tear = vec2(dIso.x * taper, dIso.y * .78);
    float dist = length(tear);
    float head = smoothstep(r, r * .60, dist) * vol;
    vec2 nHead = (dist < r) ? (tear / max(r, 1e-4)) * head : vec2(0.);

    float behind = smoothstep(.0, .04, d.y) * smoothstep(.38, .03, d.y);
    float pinchIdx = floor(gv.y * 16. + rnd.x * 7.);
    float pinchRnd = hash12(cell + vec2(pinchIdx, seedOff));
    vec2 subD = vec2(dIso.x + (pinchRnd - .5) * .009, (fract(gv.y * 16. + rnd.x * 7.) - .5) * .065);
    float rSub = (.005 + .006 * pinchRnd) * (1. - clamp(d.y * 2.4, 0., 1.));
    float distSub = length(subD);
    float sub = smoothstep(rSub, rSub * .55, distSub) * behind * step(.34, pinchRnd) * vol;
    vec2 nSub = (distSub < rSub) ? (subD / max(rSub, 1e-4)) * sub : vec2(0.);

    float film = smoothstep(.007, .001, abs(dIso.x)) * behind * .24 * vol;
    return vec4(nHead + nSub * .75, clamp(max(head, sub), 0., 1.), clamp(film + sub * .2, 0., 1.));
}

vec3 fineBeads(vec2 uv, float t, float scale, float seedOff, float speedNorm) {
    vec2 st = uv * scale;
    vec2 id = floor(st);
    vec2 gv = fract(st) - .5;
    vec3 rnd = hash32(id + vec2(seedOff * 17.1, seedOff * 9.3));
    if (rnd.z < .52)
        return vec3(0.);

    float life = fract(t * (.22 + .26 * rnd.x + .20 * speedNorm) + rnd.y);
    float env = smoothstep(0., .06, life) * (1. - smoothstep(.52, 1., life));
    if (env <= .01)
        return vec3(0.);

    vec2 center = (rnd.xy - .5) * .68;
    center.y -= life * .04;
    vec2 d = gv - center;
    vec2 sag = vec2(d.x * (1. + clamp(d.y * .9, -.1, .3)), d.y * .92);
    float r = (.020 + .028 * rnd.z * rnd.z) * (.65 + .35 * env);
    float dist = length(sag);
    if (dist >= r)
        return vec3(0.);

    float mask = smoothstep(r, r * .58, dist) * env;
    vec2 norm = (sag / max(r, 1e-4)) * mask;
    return vec3(norm, mask);
}

void main() {
    vec2 uv = fragTexCoord;
    vec3 baseCol = textureLod(texture0, uv, 0.).rgb;

    float intensity = rainParams.z;
    if (intensity <= .003) {
        finalColor = vec4(baseCol, 1.);
        return;
    }

    float t = rainParams.x;
    float speedNorm = rainParams.y;
    float stormFlash = rainParams.w;
    float lateral = rainMotion.x;
    float aspect = rainMotion.y;
    float hasGlow = rainMotion.z;
    float density = clamp(rainMotion.w, .35, 2.0);

    // Dynamic, non-circular spray distribution that shifts organically with steering, wind & speed
    // instead of forming a fixed circular ring around screen center!
    vec2 p = (uv - .5) * vec2(aspect, 1.);
    vec2 driftCenter = vec2(lateral * .28 + sin(t * .42) * .08, -.06 + .06 * cos(t * .31));
    vec2 rel = p - driftCenter;
    float organicWave = noise2(p * 1.65 + vec2(t * .18, -t * .12)) * .36;
    // Gentle non-radial bias: favors upper-sky and outer windward margins without any circular curve.
    float sideBias = smoothstep(.18, .95, abs(rel.x) * .78 + max(0., rel.y) * .42 + organicWave);
    float sparseCenter = .16 * smoothstep(.52, .85, noise2(p * 3.1 + vec2(-t * .15, t * .22)));
    float sprayMask = clamp(max(sideBias * .85, sparseCenter), 0., 1.);
    if (sprayMask <= .008) {
        finalColor = vec4(baseCol, 1.);
        return;
    }

    // Wind & speed shear sweeps droplets diagonally across the lens (not radially from center).
    vec2 windP = p + vec2(-lateral * .09 * speedNorm, speedNorm * .045 * p.y);

    vec4 runA = fineRunner(windP, t, vec2(12.5, 6.4), 1.3, speedNorm, lateral);
    vec4 runB = fineRunner(windP + vec2(.43, .27), t * 1.15 + 5.1, vec2(17.5, 9.0), 6.2, speedNorm, lateral);
    vec3 beadA = fineBeads(windP, t, 15.5, 3.4, speedNorm);
    vec3 beadB = fineBeads(p + vec2(.29, .51), t * 1.25 + 11.2, 25.0, 12.8, speedNorm);

    float densScale = smoothstep(.20, 1.0, density);
    float mRun = max(runA.z, runB.z * densScale);
    float mBead = max(beadA.z, beadB.z * densScale * .85);
    float dropMask = clamp(max(mRun, mBead) * sprayMask, 0., 1.);
    float trailMask = clamp((runA.w + runB.w * densScale * .7) * sprayMask, 0., 1.);

    if (max(dropMask, trailMask) * intensity <= .003) {
        finalColor = vec4(baseCol, 1.);
        return;
    }

    vec2 Nxy = runA.xy * step(.01, runA.z)
             + runB.xy * (step(.01, runB.z) * densScale * .85)
             + beadA.xy * step(.01, beadA.z)
             + beadB.xy * (step(.01, beadB.z) * densScale * .75);
    float nLen2 = dot(Nxy, Nxy);
    if (nLen2 > .94)
        Nxy *= inversesqrt(nLen2 / .94);
    float Nz = sqrt(max(.06, 1. - dot(Nxy, Nxy)));
    vec3 N = vec3(Nxy, Nz);

    vec2 pxAspect = vec2(1. / aspect, 1.);
    vec2 refrOff = -N.xy * pxAspect * (.018 * intensity);
    vec2 uvG = clamp(uv + refrOff, .002, .998);
    vec3 refrCol;
    refrCol.r = textureLod(texture0, clamp(uv + refrOff * .95, .002, .998), 0.).r;
    refrCol.g = textureLod(texture0, uvG, 0.).g;
    refrCol.b = textureLod(texture0, clamp(uv + refrOff * 1.05, .002, .998), 0.).b;

    vec3 lensGlow = hasGlow > .5 ? textureLod(glowMap, uvG, 0.).rgb : vec3(0.);
    float rim = pow(1. - Nz, 2.6);

    vec3 lightBloom = lensGlow * (.35 + .55 * pow(max(0., -N.y), 1.6)) * .52;
    vec3 skyGlint = vec3(.52, .68, .88) * (.10 + .55 * stormFlash) *
                    (pow(max(0., N.y * .9 + N.x * .2), 3.2) * (.22 + .78 * rim));
    vec3 dropCol = refrCol + lightBloom + skyGlint;

    vec3 outCol = mix(baseCol, mix(baseCol, refrCol + lensGlow * .08, .32), trailMask * intensity);
    outCol = mix(outCol, dropCol, clamp(dropMask * intensity * .76, 0., 1.));
    finalColor = vec4(outCol, 1.);
}
