#version 300 es
precision highp float;
precision highp int;
precision highp sampler2D;
in vec3 vertexPosition;
in vec2 vertexTexCoord;
out vec2 uv;
void main(){
    uv=vertexTexCoord;
    gl_Position=vec4(vertexPosition.xy,0.,1.);
}
