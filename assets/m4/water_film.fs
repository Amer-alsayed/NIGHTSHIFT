#version 300 es
precision highp float;
precision highp int;
precision highp sampler2D;
in vec2 uv;
uniform vec2 paneSize;
uniform vec4 wiperArc; // oldAngle, newAngle, active, fade
out vec4 finalColor;
void main(){
    float fade=wiperArc.w;
    if(wiperArc.z>.5){
        vec2 p=uv*paneSize-vec2(768.,48.);
        vec2 d=p-vec2(-43.,-32.);
        float r=length(d);
        float a=atan(d.y,d.x);
        float a0=min(wiperArc.x,wiperArc.y);
        float a1=max(wiperArc.x,wiperArc.y);
        if(r>152. && r<704. && a>=a0-.024 && a<=a1+.024){
            float edge=smoothstep(152.,164.,r)*(1.-smoothstep(692.,704.,r));
            fade=max(fade,.96*edge);
        }
    }
    // Used with (ZERO, ONE_MINUS_SRC_ALPHA): multiplies RGBA (phi, gradX, gradY, film) by (1 - fade).
    finalColor=vec4(0.,0.,0.,clamp(fade,0.,1.));
}
