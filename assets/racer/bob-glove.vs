#version 300 es
precision highp float;
precision highp int;
precision highp sampler2D;
in vec3 vertexPosition, vertexNormal;
in vec2 vertexTexCoord, vertexTexCoord2;
in vec4 vertexTangent, vertexColor;

uniform mat4 mvp, matModel;

out vec3 vWorld;
out vec3 vNormal;
out vec3 vRest;
out vec4 vMeta;  // x: digitId (0..5), y: digitV, z: partId (0..7), w: bakedAO
out vec4 vState; // x: liveFlex, y: restNormZ, z: contactPressure, w: relaxedCrease

void main() {
    vWorld = (matModel * vec4(vertexPosition, 1.0)).xyz;
    vNormal = normalize(mat3(matModel) * vertexNormal);
    vRest = vec3(vertexTexCoord.x, vertexTexCoord.y, vertexTexCoord2.x);
    vMeta = vec4(vertexTangent.x, vertexTexCoord2.y, vertexTangent.y, vertexTangent.z);
    vState = vec4(vertexColor.r, vertexTangent.w, vertexColor.g, vertexColor.b);
    gl_Position = mvp * vec4(vertexPosition, 1.0);
}
