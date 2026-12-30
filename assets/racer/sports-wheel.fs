#version 300 es
precision highp float;
precision highp int;
precision highp sampler2D;
in vec3 vLocal;
in vec3 vWorld;
in vec3 vNormal;
flat in int vPart;

uniform vec3 eye;
uniform vec4 handShadow[2];
uniform float cabinDim;
uniform float wheelAlpha; // 1.0 = solid opaque, 0.26 = transparent x-ray collision inspection!
uniform float sliceY;     // > -1.0 clips wheel at local Y > sliceY for cross-section inspection!

out vec4 color;

const float PI = 3.14159265359;

float hash31(vec3 p) {
    p = fract(p * 0.1031);
    p += dot(p, p.yzx + 33.33);
    return fract((p.x + p.y) * p.z);
}

float noise3(vec3 p) {
    vec3 i = floor(p), f = fract(p);
    f = f * f * (3.0 - 2.0 * f);
    float n000 = hash31(i + vec3(0,0,0)), n100 = hash31(i + vec3(1,0,0));
    float n010 = hash31(i + vec3(0,1,0)), n110 = hash31(i + vec3(1,1,0));
    float n001 = hash31(i + vec3(0,0,1)), n101 = hash31(i + vec3(1,0,1));
    float n011 = hash31(i + vec3(0,1,1)), n111 = hash31(i + vec3(1,1,1));
    return mix(mix(mix(n000, n100, f.x), mix(n010, n110, f.x), f.y),
               mix(mix(n001, n101, f.x), mix(n011, n111, f.x), f.y), f.z);
}

vec3 perturbNormal(vec3 N, vec3 pos, float height, float scale) {
    vec3 dpdx = dFdx(pos), dpdy = dFdy(pos);
    float dhdx = dFdx(height), dhdy = dFdy(height);
    vec3 r1 = cross(dpdy, N), r2 = cross(N, dpdx);
    float det = dot(dpdx, r1);
    if (abs(det) < 1e-10) return N;
    return normalize(abs(det) * N - scale * sign(det) * (dhdx * r1 + dhdy * r2));
}

vec2 carbonWeave(vec2 uv) {
    vec2 p = uv * 0.51;
    vec2 cell = floor(p), f = fract(p);
    bool warp = (mod(cell.x + cell.y, 4.0) < 2.0);
    float along = warp ? f.x : f.y;
    float across = warp ? f.y : f.x;
    float crown = sin(across * PI) * (0.78 + 0.22 * sin(along * PI));
    float visibility=1.-smoothstep(.38,1.1,length(fwidth(p)));
    return mix(vec2(.5),vec2((warp ? .90 : .34)*(.52+.48*crown),crown),visibility);
}

vec2 microPerf(vec2 q) {
    vec2 g = q; g.x += 0.5 * mod(floor(g.y), 2.0);
    vec2 f = fract(g) - 0.5;
    float r = length(f);
    return vec2(1.0 - smoothstep(0.16, 0.24, r), -0.65 * (1.0 - smoothstep(0.14, 0.34, r)));
}

float D_GGX(float NdotH, float rough) {
    float a = rough * rough, a2 = a * a;
    float d = NdotH * NdotH * (a2 - 1.0) + 1.0;
    return a2 / max(PI * d * d, 1e-5);
}

float G_Schlick(float NdotV, float NdotL, float rough) {
    float k = (rough + 1.0); k = (k * k) / 8.0;
    return (NdotV / max(NdotV * (1.0 - k) + k, 1e-5)) * (NdotL / max(NdotL * (1.0 - k) + k, 1e-5));
}

vec3 evalLight(vec3 N, vec3 V, vec3 L, vec3 lightCol, vec3 albedo, float rough, float metal, float clearcoat) {
    float NdotL = max(dot(N, L), 0.0);
    if (NdotL <= 0.0) return vec3(0.0);
    float NdotV = max(dot(N, V), 0.02);
    vec3 H = normalize(V + L);
    float NdotH = max(dot(N, H), 0.0), VdotH = max(dot(V, H), 0.0);
    vec3 F0 = mix(vec3(0.040), albedo, metal);
    vec3 F = F0 + (1.0 - F0) * pow(1.0 - VdotH, 5.0);
    vec3 spec = (D_GGX(NdotH, rough) * G_Schlick(NdotV, NdotL, rough) * F) / max(4.0 * NdotV * NdotL, 0.04);
    vec3 diff = (1.0 - F) * (1.0 - metal) * albedo / PI;
    vec3 coat = vec3(0.0);
    if (clearcoat > 0.01) {
        float Dc = D_GGX(NdotH, 0.24), Gc = G_Schlick(NdotV, NdotL, 0.24);
        float Fc = 0.04 + 0.96 * pow(1.0 - VdotH, 5.0);
        coat = vec3(min((Dc * Gc * Fc) / max(4.0 * NdotV * NdotL, 0.08), 0.80) * clearcoat);
    }
    return (diff + spec + coat) * lightCol * NdotL;
}

vec3 acesToneMap(vec3 x) {
    const float a = 2.51, b = 0.03, c = 2.43, d = 0.59, e = 0.14;
    return clamp((x * (a * x + b)) / (x * (c * x + d) + e), 0.0, 1.0);
}

float angleDiff(float a, float b) {
    float d = mod(a - b + PI, 2.0 * PI) - PI;
    return abs(d);
}

void main() {
    if (sliceY > -0.9 && vLocal.y > sliceY) discard;
    vec3 N = normalize(vNormal);
    vec3 V = normalize(eye - vWorld);
    vec3 mm = vLocal * 1000.0; // mm for crisp procedural detail

    float fw = length(fwidth(mm));
    float grainAA = 1.0 - smoothstep(0.8, 2.4, fw);

    vec3 albedo = vec3(0.032, 0.036, 0.042);
    float rough = 0.55;
    float metal = 0.0;
    float clearcoat = 0.0;
    float bump = 0.0;
    float bumpScale = 0.00013;
    float ao = 1.0;

    float ang = atan(vLocal.y, vLocal.x); // wheel angle in radians

    if (vPart == 0) {
        // SCULPTED ALCANTARA & PERFORATED LEATHER RIM
        float rCyl = length(vLocal.xy) - 0.171;
        float secAng = atan(vLocal.z - 0.003, rCyl); // cross-section angle around rim tube
        // 9-and-3 perforated leather grip zones (within ±48° of 0 and PI)
        float near3 = 1.0 - smoothstep(0.68, 0.86, angleDiff(ang, 0.0));
        float near9 = 1.0 - smoothstep(0.68, 0.86, angleDiff(ang, PI));
        float gripZone = max(near3, near9);

        // Two scales of nap, fixed to the moving hide. Keep broad mottling at driving distance.
        float nap=(noise3(mm*.49)-.5)*grainAA;
        float mottling=(noise3(mm*.16)-.5)*(1.-smoothstep(2.,6.,fw));
        float hide=clamp(1.+.74*nap+.42*mottling,.62,1.36);
        albedo=mix(vec3(.037,.039,.042),vec3(.029,.031,.034),gripZone)*hide;
        rough=clamp(mix(.93,.76,gripZone)+.13*nap,.69,.98);
        bump=.84*nap+.48*mottling;
        bumpScale=.00029;
        // Staggered leather pores, fading before they become smaller than a pixel.
        vec2 pf=microPerf(vec2(ang*288.,secAng*36.)/(2.*PI));
        float holes=gripZone*(1.-smoothstep(1.1,2.7,fw));
        albedo*=1.-.61*pf.x*holes;
        bump+=pf.y*holes;
        ao*=1.-.24*pf.x*holes;

        // Crisp motorsport contrast inner saddle stitching (along inner rim circumference!)
        float innerSeam = angleDiff(secAng, PI);
        float stLine = (1.0 - smoothstep(0.06, 0.16, abs(innerSeam - 0.22))) * smoothstep(0.35, 0.65, cos(ang * 140.0));
        albedo = mix(albedo, vec3(0.075, 0.16, 0.18), stLine * 0.80);
        bump += stLine * 0.65;

        // Leather panel seam where Alcantara meets 9-and-3 perforated leather
        float panelSeam = exp(-pow(abs(angleDiff(ang, 0.0) - 0.78) / 0.012, 2.0))
                        + exp(-pow(abs(angleDiff(ang, PI) - 0.78) / 0.012, 2.0));
        albedo *= 1.0 - 0.55 * clamp(panelSeam, 0.0, 1.0);
        bump -= clamp(panelSeam, 0.0, 1.0) * 0.90;

        // Dynamic soft contact shadows under both hands gripping/approaching the rim!
        for (int h = 0; h < 2; ++h) {
            if (handShadow[h].w > 0.5) {
                float dA = angleDiff(ang, handShadow[h].x);
                float sh = exp(-pow(dA / 0.36, 2.0)) * handShadow[h].y;
                ao *= 1.0 - 0.52 * sh;
            }
        }
    } else if (vPart == 1) {
        // 12 O'CLOCK NIGHTSHIFT CYAN CENTER ALIGNMENT MARKER
        albedo = vec3(.047,.22,.26)*(.8+.4*noise3(mm*.35));
        rough = 0.62;
        bump = noise3(mm * 1.4) * 0.18 * grainAA;
    } else if (vPart == 2) {
        // 3K DIAGONAL TWILL CARBON FIBER 3-SPOKE CORE
        vec2 cw = carbonWeave(mm.xy);
        albedo = mix(vec3(0.013, 0.015, 0.019), vec3(0.062, 0.070, 0.084), cw.x);
        rough = mix(.62,.48,cw.x);
        metal = 0.10;
        clearcoat = 0.0;
        bump = cw.y * 0.36 * grainAA;
        bumpScale = 0.00010;
        // Subtle recessed contact AO where spokes meet rim
        ao *= 0.85 + 0.15 * smoothstep(0.04, 0.12, length(vLocal.xy));
    } else if (vPart == 3) {
        // BRUSHED BILLET GUNMETAL HUB, 6 BOLTS & ROTARY DIALS
        float rHub = length(vLocal.xy - vec2(0.0, -0.004));
        float brush = noise3(vec3(rHub*615.,cos(ang)*3.,sin(ang)*3.))*grainAA;
        brush+=.28*sin(rHub*3200.)*(1.-smoothstep(.35,1.1,fwidth(rHub)*1000.));
        albedo = vec3(0.14, 0.16, 0.19) * (0.78 + 0.44 * brush);
        rough = 0.62;
        metal = 0.82;
        bump = brush * 0.20;
        // NIGHTSHIFT 3-bar emblem in center horn cap
        if (rHub < 0.028 && vLocal.z > 0.004) {
            float sx = mm.x - 0.36 * (mm.y + 4.0);
            float inB = step(abs(mm.y + 4.0), 6.2) * step(abs(sx), 11.5);
            float bar = step(0.32, fract((sx + 11.5) / 7.66)) * (1.0 - step(0.82, fract((sx + 11.5) / 7.66)));
            if (inB * bar > 0.5) {
                albedo = vec3(.055,.22,.26);
                metal = 0.1;
                rough = 0.59;
            }
        }
    } else {
        // 4: ARTICULATED CARBON / ANODIZED PADDLE SHIFTERS
        vec2 cw = carbonWeave(mm.xy * 1.1);
        albedo = mix(vec3(0.035, 0.040, 0.048), vec3(0.11, 0.125, 0.145), cw.x);
        rough = 0.54;
        metal = 0.45;
        clearcoat = 0.0;
        bump = cw.y * 0.28 * grainAA;
        // Subtle cyan +/- indicator near outer top of paddle
        if (abs(mm.x) > 116.0 && abs(mm.x) < 126.0 && mm.y > 18.0 && mm.y < 30.0) {
            albedo = vec3(.065,.24,.27);
            metal = 0.0;
            rough = 0.59;
        }
    }

    vec3 Nb = perturbNormal(N, vWorld, bump, bumpScale);

    // Broad windshield light and weak instrument bounce in the driver's frame.
    vec3 sky=normalize(vec3(-.38,.86,.34));
    vec3 side=normalize(vec3(.92,.31,.21));
    vec3 Lo=evalLight(Nb,V,sky,vec3(1.73,1.87,2.05),albedo,rough,metal,clearcoat)
           +evalLight(Nb,V,side,vec3(.54,.59,.65),albedo,rough,metal,clearcoat);
    vec3 R=reflect(-V,Nb);
    float windowLobe=pow(max(0.,dot(R,sky)),mix(24.,3.,rough));
    float sideLobe=pow(max(0.,dot(R,side)),mix(30.,4.,rough));
    float satin=vPart==0 ? .003 : (vPart==3 ? .036 : .015);
    vec3 reflected=vec3(.83,.91,1.)*satin*(windowLobe+.42*sideLobe);
    vec3 ambient=albedo*vec3(.32,.35,.39)*(.85+.15*Nb.y);
    vec3 linearCol=(Lo+ambient+reflected)*ao;
    vec3 mapped=acesToneMap(linearCol*.88);
    vec3 srgb = pow(mapped, vec3(1.0 / 2.2)) * (1.0-cabinDim);
    if (wheelAlpha < 0.99) {
        // Fresnel glass-rim x-ray look so steering-wheel boundary stays razor-clear while exposing interior!
        float edge = pow(1.0 - abs(dot(Nb, V)), 2.0);
        srgb = mix(srgb, vec3(0.32, 0.78, 0.92), edge * 0.55);
        color = vec4(srgb, clamp(wheelAlpha + edge * 0.35, 0.14, 0.80));
    } else {
        color = vec4(srgb, 1.0);
    }
}
