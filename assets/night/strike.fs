#version 300 es
precision highp float;
precision highp int;
precision highp sampler2D;
uniform sampler2D texture0;
flat in int kind;
in vec2 uv;
out vec4 finalColor;
void main(){
    if(kind==27)discard;
    if(kind==25 || kind==28){
        vec2 st=vec2(uv.x,(uv.y+float(kind==28))*.5);
        if(texture(texture0,st,-.55).a<.36)discard;
    }
    float z=gl_FragCoord.z*255.;
    finalColor=vec4(floor(z)/255.,fract(z),0.,1.);
}
