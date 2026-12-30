#version 300 es
precision highp float;
precision highp int;
precision highp sampler2D;
in vec3 local;
out vec4 finalColor;
void main(){
    // Red stores caster height, green is coverage for the ground filter.
    finalColor=vec4(local.y*.5,1.,0.,1.);
}
