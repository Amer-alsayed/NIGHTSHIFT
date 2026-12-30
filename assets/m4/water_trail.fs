#version 300 es
precision highp float;
precision highp int;
precision highp sampler2D;
in vec2 localUv;
in vec2 dir;
in vec4 meta; // r=strength, g=seed
out vec4 finalColor;
void main(){
    // Continuous liquid rivulet segment in RGBA16F metaball field:
    // R = liquid thickness phi, GB = analytical outward slope (-grad phi), A = wet film sheen.
    float wave=.18*sin(localUv.y*6.28318+meta.g*21.7);
    float u=localUv.x+wave;
    float w=1.-u*u;
    if(w<=0.)discard;
    float capEnd=1.-smoothstep(.72,1.,abs(localUv.y*2.-1.));
    float env=w*w*(.35+.65*capEnd);
    float phi=env*meta.r*.43;
    vec2 right=vec2(dir.y,-dir.x);
    vec2 outSlope=right*(2.05*w*u*meta.r*(.35+.65*capEnd));
    float sheen=pow(w,.70)*(.35+.65*capEnd)*meta.r*.72;
    finalColor=vec4(phi,outSlope.x,outSlope.y,sheen);
}
