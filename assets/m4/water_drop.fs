#version 300 es
precision highp float;
precision highp int;
precision highp sampler2D;
in vec2 localUv;
in vec3 axisStretch; // xy = unit forward dir in pane space, z = stretch [0..1]
in vec4 meta;        // r = plumpness [0..1], g = organic seed [0..1], b = sliding, a = alpha
out vec4 finalColor;
void main(){
    // Fast quad-corner rejection before any wobble math (wobble <= 1.11 -> r2 <= 1.24).
    float uv2=dot(localUv,localUv);
    if(uv2>1.24)discard;

    // Additive liquid metaball kernel in signed RGBA16F:
    // Nearby droplets bridge and neck together via surface tension into continuous liquid!
    float stretch=clamp(axisStretch.z,0.,1.);
    float plump=meta.r;
    float seed=meta.g;

    // Algebraic double/triple-angle wobble (identical organic shape, zero atan() calls!).
    vec2 u=localUv*inversesqrt(max(1e-6,uv2));
    float c2=u.x*u.x-u.y*u.y, s2=2.*u.x*u.y;
    float c3=u.x*(4.*u.x*u.x-3.), s3=u.y*(3.-4.*u.y*u.y);
    float a2=seed*6.28318, a3=seed*11.31;
    float wobble=1.+.07*(s2*cos(a2)+c2*sin(a2))+.04*(c3*cos(a3)+s3*sin(a3));

    // Bulbous leading nose (+y), sleek tapered liquid tail (-y).
    float tailTaper=mix(1.,1.-.56*smoothstep(.22,-1.,localUv.y),stretch);
    float invW=1./wobble;
    vec2 q=vec2(localUv.x/(tailTaper*wobble),localUv.y*invW);
    float r2=dot(q,q);
    if(r2>=1.)discard;

    float t=1.-r2;
    float peak=mix(.88,1.42,plump)*meta.a;
    float phi=t*t*peak;

    // Exact analytical outward slope (-grad phi) with forward mass bulge on moving drops.
    vec2 outLocal=(q*(3.2*t)-vec2(0.,.42*stretch*t*t))*peak;
    vec2 fwd=normalize(axisStretch.xy+vec2(0.,1e-5));
    vec2 right=vec2(fwd.y,-fwd.x);
    vec2 outPane=right*outLocal.x+fwd*outLocal.y;

    finalColor=vec4(phi,outPane.x,outPane.y,0.);
}
