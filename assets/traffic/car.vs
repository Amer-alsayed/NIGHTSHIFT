#version 300 es
precision highp float;
precision highp int;
precision highp sampler2D;
in vec3 vertexPosition,vertexNormal;
in vec4 vertexColor;
uniform mat4 mvp,matModel;
uniform vec4 state,hubs,pose,rotation;
out vec3 pos,n,base,local;
flat out int role;
mat2 rot(float a){return mat2(cos(a),sin(a),-sin(a),cos(a));}
void main(){
    role=int(vertexColor.a*255.+.5);
    local=vertexPosition;
    vec3 v=local;
    vec3 normal=vertexNormal;
    if(role>=25){
        bool front=v.z<0.;
        vec3 hub=vec3(sign(v.x)*rotation.z, front?hubs.xy:hubs.zw);
        v-=hub;
        if(role==26||role==27){
            float t=front?rotation.x:rotation.y;
            mat2 spin=rot(t);
            v.yz=spin*v.yz;
            normal.yz=spin*normal.yz;
        }
        if(front){
            float s=pose.w;
            float ack=atan(sin(s), cos(s)-hub.x/2.75*sin(s));
            mat2 st=rot(ack);
            v.xz=st*v.xz;
            normal.xz=st*normal.xz;
        }
        v+=hub;
    }else{
        float rc=rotation.w;
        v.y-=rc;
        mat2 rRoll=rot(pose.y);
        v.xy=rRoll*v.xy;
        normal.xy=rRoll*normal.xy;
        mat2 rPitch=rot(pose.z);
        v.yz=rPitch*v.yz;
        normal.yz=rPitch*normal.yz;
        v.y+=rc+pose.x;
    }
    pos=(matModel*vec4(v,1.)).xyz;
    n=mat3(matModel)*normal;
    base=vertexColor.rgb;
    vec4 clipPos=mvp*vec4(v,1.);
    // Keep distant traffic taillights/headlights crisp and readable instead of vanishing subpixel on LOD1.
    if(role==11||role==21){
        float d=max(0.,clipPos.w-22.);
        float push=.005+.00065*min(d,230.);
        v+=normalize(normal)*push;
        // Slight vertical prominence at long distance so twin red LEDs stay clearly visible at 100-280m.
        if(role==11 && d>8.){
            float grow=.00055*min(d,210.);
            v.y+=sign(normal.y+local.y-.72)*grow;
        }
        pos=(matModel*vec4(v,1.)).xyz;
        clipPos=mvp*vec4(v,1.);
        clipPos.z-=min(.0015,d*.000008)*clipPos.w;
    }
    gl_Position=clipPos;
}
