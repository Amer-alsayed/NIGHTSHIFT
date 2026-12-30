#version 300 es
precision highp float;
precision highp int;
precision highp sampler2D;
in vec3 vertexPosition, vertexNormal;
in vec4 vertexTangent;

uniform mat4 mvp, matModel;

out vec3 vLocal;
out vec3 vWorld;
out vec3 vNormal;
flat out int vPart;

void main() {
    vLocal = vertexPosition;
    vWorld = (matModel * vec4(vertexPosition, 1.0)).xyz;
    vNormal = normalize(mat3(matModel) * vertexNormal);
    vPart = int(vertexTangent.x + 0.5);
    gl_Position = mvp * vec4(vertexPosition, 1.0);
}
