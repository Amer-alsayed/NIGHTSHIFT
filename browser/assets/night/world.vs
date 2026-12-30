#version 300 es
precision highp float;
precision highp int;
precision highp sampler2D;
uniform vec3 frontLamp;
in vec3 vertexPosition;
in vec4 vertexColor;
in vec2 vertexTexCoord;
uniform mat4 mvp,matModel;
uniform vec3 eye;
uniform float time,shadowSide;
uniform int shadowRigid;
uniform vec4 car, casterProjection;
uniform vec3 bodyPose;
out vec3 pos;
flat out vec3 albedo;
out vec2 uv;
flat out int kind;
void main(){
 pos=(matModel*vec4(vertexPosition,1.)).xyz;
 albedo=vertexColor.rgb;
 kind=shadowRigid!=0?0:int(vertexColor.a*255.+.5);
 uv=vertexTexCoord;
 if(shadowRigid==0 && (kind==25||kind==28||kind==26||kind>=29)){
   float tip=kind==25?1.-fract(uv.y*2.):(kind==28||kind>=29)?1.-uv.y:0.;
   float phase=time-.079*pos.x-.026*pos.z;
   float gust=10.6+6.6*sin(phase*.84)+4.1*sin(phase*1.91+.4)+1.6*sin(phase*3.25);
   float flex=kind>=29?0.:smoothstep(.4,16.,pos.y);
   float bend=flex*(.012*(gust-10.6)+.025*sin(phase*1.6+pos.z*.14));
   float flutter=sin(phase*4.6+pos.y*2.7)+.35*sin(phase*8.1+pos.x);
   float sway=tip*(kind>=29?.004:.005)*gust;
   pos.xz+=vec2(1.,.21)*bend+vec2(1.+.42*flutter,.36*flutter)*sway;
   pos.y+=sway*.32*flutter;
 }
 if(dot(casterProjection.zw,casterProjection.zw)>.1){
   vec2 plane=pos.xz-casterProjection.xy-pos.y*casterProjection.zw;
   gl_Position=vec4(plane/48.,.95-pos.y*.04,1.);
   return;
 }
 if(shadowSide!=0.){
   vec2 delta=pos.xz-car.xy;
   vec3 p=vec3(dot(delta,car.wz),pos.y-bodyPose.x-.45,-dot(delta,vec2(car.z,-car.w)));
   float a=-bodyPose.z,b=-bodyPose.y;
   p.yz=mat2(cos(a),sin(a),-sin(a),cos(a))*p.yz;
   p.xy=mat2(cos(b),sin(b),-sin(b),cos(b))*p.xy;
   vec3 q=vec3(p.x-shadowSide*frontLamp.x,p.y+.45-frontLamp.y,-p.z-frontLamp.z);
   const float nearZ=.08,farZ=192.;
   gl_Position=vec4(q.x/1.1,q.y/.39,((farZ+nearZ)*q.z-2.*farZ*nearZ)/(farZ-nearZ),q.z);
   if(kind==9)gl_Position=vec4(2.,2.,2.,1.);
   return;
 }
 if(kind==9)pos.xz+=eye.xz;
 gl_Position=mvp*vec4(kind==9?mix(eye,pos,.35):pos,1.);
 if(kind==9)gl_Position.z=gl_Position.w*.999999;
}
