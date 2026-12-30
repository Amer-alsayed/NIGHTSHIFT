#version 300 es
precision highp float;
precision highp int;
precision highp sampler2D;
in vec3 vWorld;
in vec3 vNormal;
in vec3 vRest;
in vec4 vMeta;   // x: digitId, y: digitV, z: partId, w: bakedAO
in vec4 vState;  // x: liveFlex, y: restNormZ, z: contactPressure, w: relaxedCrease

uniform vec3 eye;
uniform float daylight;
uniform float flash;
uniform int insideView;
uniform vec4 screens[2];
uniform vec3 sunDir;
uniform vec3 carRight;
uniform vec3 carForward;
out vec4 color;

const float PI = 3.14159265359;

// ---------------------------------------------------------------------------
// Deterministic 3D rest-space procedural noise & fine leather pebble grain
// (Locked 100% to rest-space 3D geometry - zero texture swimming or shimmer!)
// ---------------------------------------------------------------------------
float hash31(vec3 p) {
    p = fract(p * 0.1031);
    p += dot(p, p.yzx + 33.33);
    return fract((p.x + p.y) * p.z);
}

vec3 hash33(vec3 p) {
    p = fract(p * vec3(0.1031, 0.1030, 0.0973));
    p += dot(p, p.yxz + 33.33);
    return fract((p.xxy + p.yxx) * p.zyx);
}

float noise3(vec3 p) {
    vec3 i = floor(p);
    vec3 f = fract(p);
    f = f * f * (3.0 - 2.0 * f);
    float n000 = hash31(i + vec3(0,0,0)), n100 = hash31(i + vec3(1,0,0));
    float n010 = hash31(i + vec3(0,1,0)), n110 = hash31(i + vec3(1,1,0));
    float n001 = hash31(i + vec3(0,0,1)), n101 = hash31(i + vec3(1,0,1));
    float n011 = hash31(i + vec3(0,1,1)), n111 = hash31(i + vec3(1,1,1));
    return mix(
        mix(mix(n000, n100, f.x), mix(n010, n110, f.x), f.y),
        mix(mix(n001, n101, f.x), mix(n011, n111, f.x), f.y),
        f.z
    );
}

float fbm3(vec3 p) {
    return noise3(p) * 0.62 + noise3(p * 2.07 + 13.7) * 0.38;
}

// Fine supple motorsport goatskin/calfskin leather pebble grain
float leatherGrain(vec3 p) {
    vec3 i = floor(p);
    vec3 f = fract(p);
    float d1 = 8.0, d2 = 8.0;
    for (int z = -1; z <= 1; ++z) {
        for (int y = -1; y <= 1; ++y) {
            for (int x = -1; x <= 1; ++x) {
                vec3 g = vec3(float(x), float(y), float(z));
                vec3 o = hash33(i + g) * 0.66 + 0.17;
                vec3 r = g + o - f;
                float d = dot(r, r);
                if (d < d1) { d2 = d1; d1 = d; }
                else if (d < d2) { d2 = d; }
            }
        }
    }
    float edge = smoothstep(0.0, 0.24, sqrt(d2) - sqrt(d1));
    float dome = 1.0 - smoothstep(0.0, 0.62, d1);
    return edge * (0.70 + 0.30 * dome);
}

// Reflection-invariant Mikkelsen bump mapping
vec3 perturbNormal(vec3 N, vec3 pos, float height, float scale) {
    vec3 dpdx = dFdx(pos);
    vec3 dpdy = dFdy(pos);
    float dhdx = dFdx(height);
    float dhdy = dFdy(height);
    vec3 r1 = cross(dpdy, N);
    vec3 r2 = cross(N, dpdx);
    float det = dot(dpdx, r1);
    if (abs(det) < 1e-10) return N;
    vec3 surfGrad = sign(det) * (dhdx * r1 + dhdy * r2);
    return normalize(abs(det) * N - scale * surfGrad);
}

float seamGroove(float d, float w) {
    return 1.0 - smoothstep(w * 0.45, w * 1.15, abs(d));
}

float stitchMask(float d, float along, float pitch, float dash) {
    float line = 1.0 - smoothstep(0.16, 0.40, abs(d));
    float t = fract(along / pitch);
    float seg = smoothstep(0.10, 0.20, t) * (1.0 - smoothstep(dash, dash + 0.10, t));
    return line * seg;
}

// Hexagonal micro-perforations for breathable motorsport leather
vec2 microPerf(vec2 q) {
    vec2 g = q;
    g.x += 0.5 * mod(floor(g.y), 2.0);
    vec2 f = fract(g) - 0.5;
    float r = length(f);
    float hole = 1.0 - smoothstep(0.16, 0.24, r);
    float dimple = -0.70 * (1.0 - smoothstep(0.14, 0.34, r));
    return vec2(hole, dimple);
}

// Silicone micro-grip chevron/diamond print for palm & fingertip contact zones
vec2 siliconeGrip(vec2 q) {
    vec2 g = q;
    g.x += 0.5 * mod(floor(g.y), 2.0);
    vec2 f = fract(g) - 0.5;
    float r = max(abs(f.x) * 1.15 + abs(f.y) * 0.85, length(f));
    float pad = 1.0 - smoothstep(0.22, 0.32, r);
    return vec2(pad, pad * 0.65);
}

// 3K diagonal twill carbon fiber beneath clear protective resin
vec2 carbonWeave(vec2 uv) {
    vec2 p = uv * 0.94;
    vec2 cell = floor(p);
    vec2 f = fract(p);
    float diag = mod(cell.x + cell.y, 4.0);
    bool warp = (diag < 2.0);
    float along = warp ? f.x : f.y;
    float across = warp ? f.y : f.x;
    float crown = sin(across * PI) * (0.78 + 0.22 * sin(along * PI));
    float sheen = warp ? 0.92 : 0.34;
    return vec2(sheen * (0.52 + 0.48 * crown), crown * (warp ? 0.82 : 0.60));
}

float D_GGX(float NdotH, float rough) {
    float a = rough * rough;
    float a2 = a * a;
    float d = NdotH * NdotH * (a2 - 1.0) + 1.0;
    return a2 / max(PI * d * d, 1e-5);
}

float G_Schlick(float NdotV, float NdotL, float rough) {
    float k = (rough + 1.0);
    k = (k * k) / 8.0;
    float g1 = NdotV / max(NdotV * (1.0 - k) + k, 1e-5);
    float g2 = NdotL / max(NdotL * (1.0 - k) + k, 1e-5);
    return g1 * g2;
}

// Physically conserved Cook-Torrance GGX + properly normalized softbox clearcoat
// (Fixes the frame-196 pure-white flat-face clearcoat flash permanently!)
vec3 evalLight(vec3 N, vec3 V, vec3 L, vec3 lightCol, vec3 albedo, float rough, float metal, float clearcoat) {
    float NdotL = max(dot(N, L), 0.0);
    if (NdotL <= 0.0) return vec3(0.0);
    float NdotV = max(dot(N, V), 0.02);
    vec3 H = normalize(V + L);
    float NdotH = max(dot(N, H), 0.0);
    float VdotH = max(dot(V, H), 0.0);

    vec3 F0 = mix(vec3(0.040), albedo, metal);
    vec3 F = F0 + (1.0 - F0) * pow(1.0 - VdotH, 5.0);
    float D = D_GGX(NdotH, rough);
    float G = G_Schlick(NdotV, NdotL, rough);
    vec3 spec = (D * G * F) / max(4.0 * NdotV * NdotL, 0.04);
    vec3 kD = (1.0 - F) * (1.0 - metal);
    vec3 diff = kD * albedo / PI;

    vec3 coat = vec3(0.0);
    if (clearcoat > 0.01) {
        float roughCoat = 0.24; // Realistic studio-softbox resin clearcoat (never a delta mirror spike!)
        float Dc = D_GGX(NdotH, roughCoat);
        float Gc = G_Schlick(NdotV, NdotL, roughCoat);
        float Fc = 0.04 + 0.96 * pow(1.0 - VdotH, 5.0);
        float coatSpec = min((Dc * Gc * Fc) / max(4.0 * NdotV * NdotL, 0.08), 0.85);
        coat = vec3(coatSpec * clearcoat);
    }
    return (diff + spec + coat) * lightCol * NdotL;
}

vec3 acesToneMap(vec3 x) {
    const float a = 2.51, b = 0.03, c = 2.43, d = 0.59, e = 0.14;
    return clamp((x * (a * x + b)) / (x * (c * x + d) + e), 0.0, 1.0);
}

void main() {
    // Outward world normal on BOTH hands (MatrixScale(-1,1,1) mirrors normals properly via mat3(matModel))
    vec3 N = normalize(vNormal);
    vec3 V = normalize(eye - vWorld);

    float digitId  = floor(vMeta.x + 0.5);
    float digitV   = vMeta.y;
    float partId   = floor(vMeta.z + 0.5);
    float bakedAO  = vMeta.w;
    float flex     = vState.x;
    float restNZ   = vState.y;
    float pressure = vState.z; // Live fingertip / palm contact pressure (0..1)
    float relCrease = vState.w; // Delayed elastic fabric relaxation crease (0..1)
    float dorsal   = smoothstep(-0.22, 0.22, restNZ);

    vec3 rp = vRest;

    // Preserved NIGHTSHIFT motorsport palette — rich, physically plausible racing glove materials
    vec3 colObsidian  = vec3(0.024, 0.027, 0.033); // Supple full-grain racing leather
    vec3 colCharcoal  = vec3(0.042, 0.048, 0.058); // Breathable dorsal panel leather
    vec3 colAlcantara = vec3(0.056, 0.062, 0.072); // Premium matte charcoal Alcantara palm
    vec3 colClarino   = vec3(0.046, 0.052, 0.061); // Tailored Clarino palm reinforcement overlay
    vec3 colStitch    = vec3(0.44,  0.48,  0.54);  // Reinforced titanium-grey saddle thread
    vec3 colCyan      = vec3(0.11,  0.58,  0.70);  // NIGHTSHIFT ice-cyan motorsport accent

    // Subtle organic hide tonal variation (real leather is never uniform plastic!)
    float hideVar = 0.94 + 0.12 * fbm3(rp * 0.055);
    // Band-limited procedural grain AA (zero temporal sparkle at any distance!)
    float fw = length(fwidth(rp));
    float grainAA = 1.0 - smoothstep(0.26, 0.80, fw);
    float fineAA  = 1.0 - smoothstep(0.14, 0.40, fw);

    // Guard 27-cell 3D Voronoi + 3D FBM so sleeves, carbon shells, buckles & distant pixels skip unused work!
    float grain = 0.0;
    if (grainAA > 0.01 && (partId < 0.5 || (partId > 1.5 && partId < 3.5) || partId > 6.5)) {
        float grainCoarse = leatherGrain(rp * 0.84);
        float grainFine   = fineAA > 0.01 ? noise3(rp * 2.0) : 0.0;
        grain = (grainCoarse * 0.80 + grainFine * 0.20 * fineAA) * grainAA;
    }
    float suedeNap = (partId < 0.5 && grainAA > 0.01 && dorsal < 0.99) ? (fbm3(rp * 1.45) * grainAA) : 0.0;

    vec3 albedo = colObsidian * hideVar;
    float rough = 0.50;
    float metal = 0.0;
    float clearcoat = 0.0;
    float bump = 0.0;
    float bumpScale = 0.00013;
    float seam = 0.0;
    float stitch = 0.0;
    float ao = bakedAO;

    if (partId < 0.5) {
        // MAIN SEAMLESS RACING GLOVE (Supple full-grain dorsal leather + velvety Alcantara palm)
        albedo = mix(colAlcantara, colObsidian, dorsal) * hideVar;
        rough  = mix(0.82, 0.49, dorsal);
        bump   = mix(suedeNap * 0.24, grain * 0.40, dorsal);

        if (digitId < 0.5) {
            if (dorsal > 0.5) {
                // Dorsal tailored V-cut breathable perforated leather panel
                float vCut = rp.y - (26.0 + 0.34 * abs(rp.x + 2.0));
                float kCut = rp.y - (68.0 - 0.008 * rp.x * rp.x - 0.14 * max(0.0, rp.x));
                float inVPanel = smoothstep(-0.8, 0.8, vCut) * (1.0 - smoothstep(-0.8, 0.8, kCut));
                albedo = mix(colObsidian, colCharcoal, inVPanel) * hideVar;

                // Subtle dorsal leather tension micro-lines across metacarpals when hand spreads/curls
                float tension = sin(rp.x * 0.52 + fbm3(rp * 0.12) * 2.5) * smoothstep(22.0, 58.0, rp.y) * (1.0 - smoothstep(64.0, 80.0, rp.y));
                bump += tension * 0.18 * (0.35 + 0.65 * flex) * grainAA;

                seam += seamGroove(vCut, 0.78);
                stitch += stitchMask(vCut + 2.1, rp.x, 3.1, 0.60) * smoothstep(-35.0, -29.0, rp.x) * (1.0 - smoothstep(29.0, 35.0, rp.x));
                seam += seamGroove(kCut, 0.78);
                stitch += stitchMask(kCut - 2.1, rp.x, 3.1, 0.60) * smoothstep(-33.0, -27.0, rp.x) * (1.0 - smoothstep(27.0, 33.0, rp.x));

                // Micro-perforations inside dorsal breathable panel
                float perfZone = smoothstep(3.0, 5.5, vCut) * (1.0 - smoothstep(-5.5, -3.0, kCut)) * (1.0 - smoothstep(26.0, 32.0, abs(rp.x)));
                if (perfZone > 0.01) {
                    vec2 pf = microPerf(rp.xy * 0.38);
                    albedo *= 1.0 - 0.58 * pf.x * perfZone;
                    bump += pf.y * 1.05 * perfZone * grainAA;
                    rough = mix(rough, 0.70, pf.x * perfZone);
                }

                // Preserved NIGHTSHIFT 3-bar motorsport emblem on lower dorsal leather
                float slantX = (rp.x + 2.0) - 0.38 * (rp.y - 16.0);
                float inBox = step(abs(rp.y - 16.0), 4.5) * step(abs(slantX), 9.0);
                float bar = step(0.32, fract((slantX + 9.0) / 6.0)) * (1.0 - step(0.82, fract((slantX + 9.0) / 6.0)));
                if (inBox * bar > 0.5) {
                    albedo = mix(albedo, colCyan * 0.80, 0.90);
                    rough = 0.28;
                    bump += 0.42;
                }
            } else {
                // PALMAR SIDE: Clean, luminous Alcantara suede + tailored Clarino grip panel
                // (No artificial dark horizontal band! Balanced grip contrast + organic palm creases!)
                float gripLine = rp.y - (53.5 - 0.14 * rp.x);
                float inUpperGrip = smoothstep(-1.0, 1.0, gripLine);

                // Curved anatomical thenar reinforcement seam (follows real thumb-base lifeline)
                float thenarR = length((rp.xy - vec2(-32.0, 26.0)) * vec2(0.82, 0.70));
                float thenarEdge = thenarR - 23.5;
                float inThenar = 1.0 - smoothstep(-1.0, 1.0, thenarEdge);
                float thenarRange = smoothstep(4.0, 12.0, rp.y) * (1.0 - smoothstep(49.0, 56.0, rp.y));

                seam += seamGroove(gripLine, 0.78) * 0.80;
                stitch += stitchMask(gripLine + 2.0, rp.x, 3.0, 0.58) * 0.70;
                seam += seamGroove(thenarEdge, 0.78) * 0.76 * thenarRange;
                stitch += stitchMask(thenarEdge - 2.0, rp.y * 1.2, 3.0, 0.58) * 0.65 * thenarRange;

                // Subtle, classy suede-on-Clarino material contrast (never muddy black!)
                float overlayMask = clamp(inUpperGrip * 0.85 + inThenar * 0.65, 0.0, 1.0);
                albedo = mix(colAlcantara, colClarino, overlayMask) * hideVar;
                rough = mix(0.84, 0.72, overlayMask);

                // Tactile embossed rubberized silicone grip print on distal palm & thenar contact zone
                float silZone = clamp(
                    smoothstep(57.0, 62.5, rp.y) * (1.0 - smoothstep(77.0, 82.0, rp.y)) * (1.0 - smoothstep(32.0, 38.0, abs(rp.x)))
                    + inThenar * 0.65 * smoothstep(14.0, 24.0, rp.y),
                    0.0, 1.0
                );
                if (silZone > 0.01) {
                    vec2 sg = siliconeGrip(rp.xy * 0.36);
                    albedo = mix(albedo, vec3(0.032, 0.036, 0.043), sg.x * silZone * 0.45);
                    rough = mix(rough, 0.32, sg.x * silZone);
                    bump += sg.y * 0.52 * silZone * grainAA;
                }

                // Organic anatomical palmar creases (delicate when open; deepen naturally with cupping & delayed relaxation!)
                float bendSignal = max(flex, relCrease * 0.75);
                float distalCrease = exp(-pow((rp.y - (61.5 - 0.13 * rp.x + sin(rp.x * 0.11) * 1.6)) / 2.2, 2.0))
                                   * smoothstep(-28.0, -14.0, rp.x) * (1.0 - smoothstep(24.0, 34.0, rp.x));
                float thenarFold   = exp(-pow((thenarEdge + 1.5) / 2.4, 2.0)) * thenarRange;
                float organicCrease = (distalCrease * 0.75 + thenarFold * 0.65) * (0.14 + 0.86 * bendSignal);
                bump -= organicCrease * 0.85;
                ao *= 1.0 - 0.14 * organicCrease;
            }
        } else {
            // FINGERS (1..4) AND THUMB (5)
            float sideDist = abs(restNZ) * 10.0;
            seam += seamGroove(sideDist - 1.6, 0.68) * 0.78;
            stitch += stitchMask(sideDist - 2.9, digitV * 80.0, 3.0, 0.56) * 0.64;

            float pipPos = (digitId > 4.5) ? 0.42 : 0.49;
            float dipPos = (digitId > 4.5) ? 0.74 : 0.78;
            float dPip = abs(digitV - pipPos);
            float dDip = abs(digitV - dipPos);
            float bendSignal = max(flex, relCrease * 0.70);

            if (dorsal > 0.5) {
                albedo = mix(colObsidian, colCharcoal, smoothstep(0.10, 0.22, digitV) * (1.0 - smoothstep(0.68, 0.80, digitV))) * hideVar;

                // Natural organic fabric stretch/gathering over PIP & DIP (non-repetitive, modulated by irregular leather noise!)
                float irreg = 0.72 + 0.56 * noise3(rp * 0.28);
                float pipFold = exp(-pow(dPip / 0.052, 2.0)) * sin((digitV - pipPos) * 95.0 + noise3(rp * 0.22) * 1.8) * irreg;
                float dipFold = exp(-pow(dDip / 0.044, 2.0)) * sin((digitV - dipPos) * 105.0 + noise3(rp * 0.25) * 1.8) * irreg;
                // Subtle when straight, smooth tautness when flexed!
                float dorsalFolds = (pipFold * 0.65 + dipFold * 0.40) * (0.45 + 0.40 * (1.0 - bendSignal * 0.5));
                bump += dorsalFolds * 0.68 * grainAA;

                // Breathable micro-perforations on dorsal middle phalanx
                float midPerf = smoothstep(pipPos + 0.06, pipPos + 0.10, digitV) * (1.0 - smoothstep(dipPos - 0.08, dipPos - 0.04, digitV));
                if (midPerf > 0.01 && digitId < 4.5) {
                    vec2 pf = microPerf(vec2(rp.x * 0.44, digitV * 32.0));
                    albedo *= 1.0 - 0.52 * pf.x * midPerf;
                    bump += pf.y * 0.85 * midPerf * grainAA;
                }

                // Preserved NIGHTSHIFT ice-cyan micro-band on Index middle phalanx
                if (digitId > 0.5 && digitId < 1.5 && abs(digitV - 0.63) < 0.016 && restNZ > 0.45) {
                    albedo = mix(albedo, colCyan * 0.82, 0.88);
                    rough = 0.28;
                }
            } else {
                // Palmar Alcantara finger pads + organic compression folds + rubberized silicone grip tips
                albedo = colAlcantara * 0.96 * hideVar;
                rough = 0.80;
                float irreg = 0.78 + 0.44 * noise3(rp * 0.35);
                float palmarCrease = (exp(-pow(dPip / 0.017, 2.0)) + 0.80 * exp(-pow(dDip / 0.016, 2.0))) * irreg;
                // Add secondary subtle compression fold just beside the primary crease when tightly bent!
                float secFold = exp(-pow((dPip - 0.032) / 0.012, 2.0)) * bendSignal * 0.55;
                float foldStrength = 0.14 + 0.86 * bendSignal;
                seam += palmarCrease * foldStrength * 0.62;
                bump -= (palmarCrease * foldStrength + secFold) * 1.15;
                ao *= 1.0 - 0.20 * (palmarCrease * foldStrength + secFold * 0.6);

                // Rubberized tactile silicone grip dots on fingertip pads & proximal steering contact zone
                float tipGrip = smoothstep(0.75, 0.83, digitV);
                float midGrip = smoothstep(0.18, 0.24, digitV) * (1.0 - smoothstep(0.42, 0.48, digitV)) * 0.55;
                float gripMask = clamp(tipGrip + midGrip, 0.0, 1.0);
                if (gripMask > 0.01) {
                    vec2 sg = siliconeGrip(vec2(rp.x * 0.44, digitV * 36.0));
                    albedo = mix(albedo, vec3(0.030, 0.034, 0.041), sg.x * gripMask * 0.50);
                    rough = mix(rough, 0.30, sg.x * gripMask);
                    bump += sg.y * 0.52 * gripMask * grainAA;
                }
            }
        }
        // Subtle live contact-pressure shadow & leather compression micro-sheen
        ao *= 1.0 - 0.16 * pressure;
    } else if (partId < 1.5) {
        // Bias-cut black twill with a longitudinal flat-felled seam.
        float phase=atan(rp.z,rp.x);
        vec2 cloth=vec2(phase*34.,-rp.y);
        float edge=(abs(phase)-1.13)*34.;
        float tape=1.-smoothstep(4.3,4.8,abs(edge));
        float thread=1.-smoothstep(.6,1.1,abs(mod(cloth.y,3.4)-1.7));
        stitch=thread*(1.-smoothstep(.12,.48,abs(abs(edge)-3.1)))*.29;
        seam=.8*(1.-smoothstep(.08,.49,abs(abs(edge)-4.75)));
        albedo=mix(vec3(.015,.016,.018),vec3(.026,.027,.029),tape);
        albedo*=.75+.50*fbm3(rp*.076);
        float welt=exp(-edge*edge*.32);
        bump=welt+.21*sin(cloth.y*3.2)*tape;
        ao*=.56+.44*smoothstep(53.,69.,-rp.y);
        rough=.98;
    } else if (partId < 2.5) {
        // 2: LAYERED MOTORSPORT GAUNTLET CUFF + ELASTIC WRIST GATHERS
        albedo = colCharcoal * 0.76 * hideVar;
        rough = 0.52;
        bump = grain * 0.36;
        float topEdge = rp.y + 6.6;
        float botEdge = rp.y + 51.5;
        float ang = atan(rp.z-1.1, rp.x) * (194./(2.*PI));
        float innerHem=smoothstep(-7.,-4.,rp.y);
        float raised=exp(-pow(abs(rp.y+4.3)/1.15,2.));
        albedo*=1.-.45*innerHem+.34*raised;
        float inset=abs(rp.y+25.5)-11.;
        float panel=1.-smoothstep(-.6,.6,inset);
        float rib=sin(ang*2.+.28*sin(rp.y*.65));
        albedo*=1.+panel*(.17*rib-.18);
        seam+=.88*seamGroove(inset,.58);
        stitch+=.43*stitchMask(inset+1.45,ang,2.6,.67);
        bump+=panel*.52*rib;
        bump+=.93*raised;
        ao*=1.-.28*seamGroove(rp.y+6.6,1.3);
        seam += seamGroove(topEdge, 0.78) + seamGroove(botEdge, 0.78);
        stitch += stitchMask(topEdge - 2.0, ang, 3.1, 0.58) + stitchMask(botEdge - 2.1, ang, 3.1, 0.58);
        float pipe = 1.0 - smoothstep(0.60, 1.10, abs(rp.y + 44.5));
        if (pipe > 0.01) {
            albedo = mix(albedo, colCyan * 0.78, pipe * 0.88);
            rough = mix(rough, 0.28, pipe);
            bump += pipe * 0.35;
        }
        // Realistic elastic wrist fabric gathers on palmar side of cuff
        if (dorsal < 0.35) {
            float pleat = sin(ang * 1.2 + noise3(rp * 0.18)) * smoothstep(-42.0, -32.0, rp.y) * (1.0 - smoothstep(-16.0, -9.0, rp.y));
            bump += pleat * 0.60 * grainAA;
            rough = mix(rough, 0.74, 0.5);
        }
    } else if (partId < 3.5) {
        // 3: ADJUSTABLE VELCRO WRIST STRAP & MOLDED RUBBER PULL-TAB
        albedo = vec3(0.032, 0.036, 0.044) * hideVar;
        rough = 0.46;
        bump = grain * 0.24;
        float edgeY = abs(rp.y + 26.7) - 5.4;
        seam += seamGroove(edgeY, 0.55) * 0.75;
        stitch += stitchMask(edgeY + 1.2, rp.x, 2.8, 0.56) * 0.85;
        if (rp.x < -14.0 && rp.x > -28.0 && abs(rp.y + 26.7) < 4.5 && restNZ > 0.25) {
            float rib = sin(rp.x * 2.2);
            bump += rib * 0.75;
            if (rp.x < -19.0 && rp.x > -25.5 && abs(rp.y + 26.7) < 2.2) {
                albedo = mix(albedo, colCyan * 0.80, 0.82 * smoothstep(0.1, 0.6, rib));
                rough = 0.28;
            }
        }
    } else if (partId < 4.5) {
        // 4: MATTE ANODIZED GUNMETAL KEEPER BUCKLE
        albedo = vec3(0.18, 0.21, 0.25);
        rough = 0.34;
        metal = 0.86;
        bump = noise3(rp * vec3(1.2, 5.0, 1.2)) * 0.14 * grainAA;
        bumpScale = 0.00010;
    } else if (partId < 6.5) {
        // 5 & 6: MOLDED 3K CARBON-FIBER KNUCKLE SHELL & CURVED FINGER SLIDERS
        vec2 cw = carbonWeave(vec2(rp.x + rp.z * 0.35, rp.y));
        // Realistic resin-coated carbon depth (rich dark weave + smooth clearcoat, ZERO white flash!)
        albedo = mix(vec3(0.013, 0.015, 0.019), vec3(0.064, 0.072, 0.085), cw.x);
        rough = mix(0.32, 0.24, cw.x);
        metal = 0.10;
        clearcoat = (partId < 5.5) ? 0.78 : 0.62;
        bump = cw.y * 0.38 * grainAA;
        bumpScale = 0.00010;
    } else {
        // 7: SCAPHOID / HYPOTHENAR PALM HEEL SLIDER (Molded textured TPU safety pad)
        vec2 sg = siliconeGrip(rp.xy * 0.48);
        albedo = vec3(0.036, 0.041, 0.049) * (0.90 + 0.18 * sg.x);
        rough = 0.42;
        clearcoat = 0.22;
        bump = (sg.y * 0.45 + grain * 0.18) * grainAA;
        bumpScale = 0.00012;
    }

    // Apply seam grooves & 3D raised titanium-grey contrast stitching
    seam = clamp(seam, 0.0, 1.0);
    stitch = clamp(stitch, 0.0, 1.0);
    bump -= seam * 1.40;
    bump += stitch * 1.10;
    albedo = mix(albedo, vec3(0.007, 0.009, 0.012), seam * 0.84);
    albedo = mix(albedo, colStitch, stitch * 0.88);
    rough  = mix(rough, 0.72, stitch * 0.75);
    ao *= 1.0 - 0.25 * seam;

    // Spatially filtered textile detail in the undeformed glove coordinates.
    bool shell=partId>4.5 && partId<6.5;
    bool sleeve=partId>.5 && partId<1.5;
    float nap=fbm3(rp*1.21)-.5;
    float pile=noise3(rp*.53)-.5;
    vec2 warp=sleeve ? vec2(atan(rp.z,rp.x)*34.,rp.y) :
        vec2(rp.x+.63*rp.z,rp.y-.34*rp.z);
    vec2 yarn=vec2(warp.x+.51*warp.y,warp.y-.45*warp.x);
    vec2 aa=1.-smoothstep(vec2(.30),vec2(.85),fwidth(yarn));
    float weave=sin(5.2*yarn.x+.44*sin(3.3*yarn.y))*aa.x
               +.52*cos(5.3*yarn.y)*aa.y;
    float yarnMask=shell?0.:1.;
    float surface=1.+yarnMask*(.14*weave+.46*nap+.20*pile);
    vec3 restFace=abs(cross(dFdx(rp),dFdy(rp)));
    vec3 blend=pow(restFace/max(.000001,max(restFace.x,max(restFace.y,restFace.z))),vec3(5.));
    blend/=max(.00001,blend.x+blend.y+blend.z);
    if(!sleeve && !shell){
        // Filter diagonal knit at distance. Use local arc length around the cuff.
        bool cuff=partId>1.5 && partId<2.5;
        vec2 st=cuff?vec2(atan(rp.z-1.1,rp.x)*30.876,rp.y):warp;
        vec2 bias=vec2(st.x+.47*st.y,st.y-.51*st.x);
        vec2 vis=1.-smoothstep(vec2(.42),vec2(1.02),fwidth(bias));
        float cord=cos(3.5*bias.x+.45*sin(3.6*bias.y))*vis.x;
        float crossThread=sin(4.15*bias.y)*vis.y;
        float twill=cord*(.79+.21*crossThread)+.43*crossThread;
        float fleck=fbm3(rp*.93)-.5;
        float grainShade=1.+.22*twill+.52*fleck+.24*(noise3(rp*.23)-.5);
        surface=mix(surface,grainShade,.78);
        bump+=.55*twill+.67*fleck;
        bumpScale*=1.38;
        if(partId<.5){
            float binding=rp.y-6.+.0018*rp.x*rp.x;
            float stress=exp(-abs(binding)*.095);
            float curl=sin(.99*binding+1.5*noise3(rp*.105));
            ao*=1.-.45*(1.-smoothstep(-3.,3.,rp.y));
            surface*=1.+stress*curl*.22;
            bump+=stress*curl*.84;
            if(digitId>.5){
                float edge=abs(restNZ)-.34;
                float seamLine=seamGroove(edge,.068);
                surface*=1.-.36*seamLine;
                bump-=seamLine*.82;
                float zone=smoothstep(.12,.2,digitV)*(1.-smoothstep(.81,.89,digitV));
                vec2 vents=blend.x*microPerf(rp.yz*.39)+blend.y*microPerf(rp.zx*.39)+blend.z*microPerf(rp.xy*.39);
                float net=zone*smoothstep(.39,.65,abs(restNZ));
                surface*=1.-.59*net*vents.x;
                bump+=net*vents.y;
            }
        }
    }
    // Coarser textile relief stays visible when individual threads are subpixel.
    vec2 biasUV=vec2(warp.x+.58*warp.y,warp.y-.58*warp.x);
    vec2 textileAA=1.-smoothstep(vec2(.72),vec2(1.8),fwidth(biasUV));
    float twillRidge=sin(1.72*biasUV.x+.52*sin(1.39*biasUV.y))*textileAA.x;
    float threadVal=cos(1.48*biasUV.y)*textileAA.y;
    float clothRelief=.74*twillRidge+.36*threadVal;
    float pebble=(noise3(rp*.31)-.5)*(1.-smoothstep(2.,5.,length(fwidth(rp))));
    surface*=1.+yarnMask*((sleeve?.27:.15)*clothRelief+.54*pebble);
    bump+=yarnMask*(.34*clothRelief+.46*pebble);
    float accent=smoothstep(.035,.16,albedo.g-albedo.r);
    float trim=max(accent,stitch);
    albedo*=mix(sleeve?1.12:.67,1.,trim)*surface;
    // Low diffuse highlights from suede and cloth, satin carbon with no clear coat.
    vec3 Nb=perturbNormal(N,vWorld,bump*.56+.18*weave*yarnMask,bumpScale*.72);
    // Matte cloth lit in car coordinates, with cluster spill and storm flashes.
    vec3 up=vec3(0.,1.,0.);
    vec3 key=normalize(.72*up-.27*carRight+.64*carForward);
    vec3 fill=normalize(.75*carRight+.42*up+.36*carForward);
    vec3 strip=normalize(-.55*carForward+.65*up-.45*carRight);
    vec3 light=vec3(.32,.37,.46)+vec3(1.05,1.20,1.44)*max(dot(Nb,key),0.)
        +vec3(.55,.65,.79)*max(dot(Nb,fill),0.)
        +vec3(.56,.78,1.04)*max(dot(Nb,strip),0.);
    // The dash shades the driver's arms. Keep fabric highlights and trim
    // under the same exposure as the surrounding dark cabin.
    bool nightCabin = insideView==1 && daylight<.5;
    if(nightCabin) light*=vec3(.145,.142,.139);
    // Subtle forward wet-road headlight bounce across the knuckles & top cuff (keeps gloves dark & tactile).
    if(nightCabin){
        float fwdBounce=max(0.,dot(Nb,normalize(carForward+.32*up)));
        light+=vec3(.048,.062,.082)*fwdBounce*(1.+flash*2.2);
    }
    light*=1.+flash*1.75;
    if(daylight>.5) light+=vec3(1.7,1.6,1.5)*max(0.,dot(Nb,sunDir));
    if(insideView==1){
        for(int i=0;i<2;i++){
            vec3 toScreen=screens[i].xyz-vWorld;
            vec3 tint=i==0?vec3(.4+.36*screens[0].w,.66,.98):vec3(.59,.76,.97);
            light+=tint*(nightCabin?.011:.092)*max(0.,dot(Nb,normalize(toScreen)))/(.045+dot(toScreen,toScreen));
        }
    }
    float grazing=pow(1.-max(0.,dot(Nb,V)),3.);
    float fiber=(.0025+.010*grazing)*(.79+.35*nap);
    float soft=pow(max(0.,dot(Nb,normalize(V+key))),shell?8.:3.);
    vec3 reflection=vec3(.72,.83,1.)*fiber+vec3(soft*(shell?.012:.0017));
    vec3 radiance=(albedo*light+(nightCabin?.16:1.)*reflection)*clamp(ao,.22,1.);
    radiance+=accent*vec3(.008,.10,.15)*(nightCabin?.08:1.);
    color=vec4(pow(clamp(radiance*.64,0.,1.),vec3(.455)),1.);
}
