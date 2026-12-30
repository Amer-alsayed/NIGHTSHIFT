#version 300 es
precision highp float;
precision highp int;
precision highp sampler2D;
in vec3 vertexPosition;
in vec2 vertexTexCoord;
in vec3 vertexNormal; // (fwd.x, fwd.y, stretch)
in vec4 vertexColor;  // (plumpness, seed, sliding, alpha)
uniform vec2 paneSize;
out vec2 localUv;
out vec3 axisStretch;
out vec4 meta;
void main(){
    localUv=vertexTexCoord;
    axisStretch=vertexNormal;
    meta=vertexColor;
    vec2 ndc=(vertexPosition.xy/paneSize)*2.-1.;
    gl_Position=vec4(ndc,0.,1.);
}
