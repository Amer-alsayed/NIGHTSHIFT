#version 300 es
precision highp float;
precision highp int;
precision highp sampler2D;
uniform sampler2D texture0;
flat in int kind;
in vec2 uv;
out vec4 finalColor;
void main(){
 if(kind==9)discard;
 float depth=1./gl_FragCoord.w;
 if(kind==25||kind==28){
   vec2 st=vec2(uv.x,(uv.y+float(kind==28))*.5);
   if(texture(texture0,st,-.45).a<mix(.41,.24,smoothstep(14.,85.,depth)))discard;
 }
 float scaled=depth*(255./192.);
 finalColor=vec4(floor(scaled)/255.,fract(scaled),0.,1.);
}
