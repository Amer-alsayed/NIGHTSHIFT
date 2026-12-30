#version 300 es
precision highp float;
precision highp int;
precision highp sampler2D;
in vec3 vertexPosition,vertexNormal;
in vec2 vertexTexCoord;
in vec4 vertexTangent;
uniform mat4 mvp,matModel;
out vec3 worldPos,worldN;
out vec2 uv;
flat out int partId;
void main(){
    vec3 p=vertexPosition;
    int id=int(vertexTangent.x+.5);
    // Stretch the curved support only. Keep the optical head at its original width.
    if(id<=4 && p.y>8.8 && abs(p.z)<.4 && p.x>0. && p.x<5.4)
        p.x+=2.4*smoothstep(.18,3.85,p.x);
    if(id>=5 && id<=7) p.z=2.04;
    vec4 wp=matModel*vec4(p,1.);
    worldPos=wp.xyz;
    worldN=normalize(mat3(matModel)*vertexNormal);
    uv=vertexTexCoord;
    partId=int(vertexTangent.x+.5);
    gl_Position=mvp*vec4(p,1.);
}

