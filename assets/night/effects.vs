#version 300 es
precision highp float;
precision highp int;
precision highp sampler2D;
in vec3 vertexPosition;
in vec4 vertexColor;
in vec2 vertexTexCoord;
uniform mat4 mvp;
out vec3 point;
out vec2 uv;
out vec3 info;
flat out int kind;
void main(){
    point=vertexPosition;uv=vertexTexCoord;
    kind=int(vertexColor.r*255.+.5);
    info=vertexColor.gba;
    gl_Position=mvp*vec4(point,1.);
}
