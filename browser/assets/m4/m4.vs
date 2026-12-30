#version 300 es
precision highp float;
precision highp int;
precision highp sampler2D;
in vec3 vertexPosition,vertexNormal;
in vec2 vertexTexCoord;
in vec4 vertexTangent;
uniform mat4 mvp,matModel;
uniform vec4 motion,angles,heights,contactHeight;
uniform int part,shadowPass;
uniform vec4 projection;
uniform vec3 sun;
out vec2 shadowUV,normalUV;
out vec3 world,N;
out vec2 uv;
out vec3 local,rest,restNormal;
out float openness;
uniform int vertexStart,carIndex;
uniform vec3 columnHub;
uniform vec4 axles[2];
uniform float wheelTurn;
out vec3 rimCoord;
flat out int onWheel;
uniform sampler2D visibilityMap;
mat2 rot(float a){return mat2(cos(a),sin(a),-sin(a),cos(a));}
void main(){
    vec3 p=(vec3(-.673,0,-.226)-vertexPosition)*vec3(.244,-.244,.244);
    vec3 n=vertexNormal*vec3(-1,1,-1);
    rest=p;
    restNormal=n;
    int id=gl_VertexID+vertexStart;
    bool wrap=vertexStart==-1;
    vec4 baked=carIndex!=0?vec4(1.):wrap?vec4(.85,0.,0.,1.):(shadowPass==1?vec4(1.,0.,0.,0.):texelFetch(visibilityMap,ivec2(id%1024,id/1024),0));
    if(carIndex!=0)baked=vec4(vertexTangent.x,0.,0.,vertexStart==-3?1.:0.);
    openness=baked.r;
    onWheel=int(baked.a>.5);
    rimCoord=vec3(0.);
    if(onWheel==1){
        vec3 hub=columnHub;
        float tilt=asin(.38);
        if(wrap){
            p=vertexPosition;
            n=normalize(vertexNormal);
            rest=hub+p;
            restNormal=n;
        }else{
            p-=hub;
            p.yz=rot(tilt)*p.yz;
            n.yz=rot(tilt)*n.yz;
            if(part==5 && carIndex==0){
                float radius=length(p.xy);
                float inset=.34*smoothstep(.145,.165,radius);
                p.xy*=1.+inset*(.171/max(.001,radius)-1.);
                p.z=mix(p.z,.003,inset);
            }
        }
        rimCoord=p;
        p.xy=rot(wheelTurn)*p.xy;
        p.yz=rot(-tilt)*p.yz;
        p+=hub;
        n.xy=rot(wheelTurn)*n.xy;
        n.yz=rot(-tilt)*n.yz;
    }
    if(part>=25){
        // Actual imported centers measured from tire geometry, in metres.
        bool front=p.z<0.;
        vec3 hub=front?vec3(sign(p.x)*.7954,.38385,-1.44325)
                      :vec3(sign(p.x)*.82356,.37418,1.43449);
        vec4 axle=axles[front?0:1];
        if(carIndex!=0)hub=vec3(sign(p.x)*axle.x,axle.yz);
        int index=(front?0:2)+(p.x<0.?0:1);
        float spin=angles[index];
        float steer=atan(sin(motion.y),cos(motion.y)-hub.x/2.857*sin(motion.y));
        if(carIndex!=0)spin*=.36/axle.w;
        p-=hub;
        if(part!=25){p.yz=rot(-spin)*p.yz;n.yz=rot(-spin)*n.yz;}
        if(hub.z<0.0){p.xz=rot(steer)*p.xz;n.xz=rot(steer)*n.xz;}
        // Keep the rotating tread tangent to the road at every spin angle.
        hub.y=carIndex!=0?axle.w:(front?.36602:.37447);
        p+=hub;
        float flex=part==27?1.-smoothstep(.0,.10,p.y):0.;
        p.y+=mix(heights[index],contactHeight[index],flex);
    }else{
        p.y-=.45;
        p.xy=rot(motion.z)*p.xy;n.xy=rot(motion.z)*n.xy;
        p.yz=rot(motion.w)*p.yz;n.yz=rot(motion.w)*n.yz;
        p.y+=.45+motion.x;
    }
    local=p;uv=vertexTexCoord;
    normalUV=carIndex==2 ? vertexTangent.yz : uv;
    world=(matModel*vec4(p,1)).xyz;
    N=mat3(matModel)*n;
    vec2 projected=(world.xz-projection.xy-world.y*sun.xz)*projection.z;
    shadowUV=projected*.5+.5;
    gl_Position=shadowPass==1?vec4(projected,.8-world.y*.8,1.):mvp*vec4(p,1);
}

