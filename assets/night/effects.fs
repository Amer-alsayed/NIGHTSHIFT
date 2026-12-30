#version 300 es
precision highp float;
precision highp int;
precision highp sampler2D;
in vec3 point;
in vec2 uv;
in vec3 info;
flat in int kind;
uniform sampler2D texture0,rainSky;
uniform float lightning;
uniform vec3 eye,bodyPose;
uniform vec4 car,state,reverseLamp;
uniform vec3 rearLamp,flashOutlet;
uniform float seconds;
out vec4 finalColor;
float sq(float x){return x*x;}
float noise(vec2 x){return texture(texture0,(x+.5)/256.).r;}
float hgPhase(float cosT,float g){float g2=g*g;return (1.-g2)/(12.56637*pow(max(.06,1.+g2-2.*g*cosT),1.5));}
vec3 irradiance(vec2 p){
    vec3 viewDir=normalize(point-eye);
    vec3 carFwd=vec3(car.z,0.,-car.w);
    float fwdScatter=.65+2.6*hgPhase(dot(viewDir,-carFwd),.58);
    float rearScatter=.70+2.4*hgPhase(dot(viewDir,carFwd),.55);
    float front=min(1.,state.y)*smoothstep(2.,4.,p.y)*exp(-sq(p.x/(.94+.19*max(0.,p.y)))-sq((point.y-.48)*1.65)-sq(p.y*.04));
    if(state.y>1.5)front+=smoothstep(2.,6.,p.y)*exp(-sq(p.x/(.55+.135*max(p.y,0.)))-sq((point.y-.7)/(.22+.06*max(p.y,0.)))-sq(p.y*.019));
    float back=max(0.,-p.y+rearLamp.z);
    float rear=smoothstep(.03,.45,back)*exp(-sq((abs(p.x)-rearLamp.x)/(.16+.38*back))-sq(back*.34)-sq((point.y-rearLamp.y+.14*back)/(.32+.39*back)));
    return vec3(.14,.18,.24)+vec3(.74,.88,1.)*front*3.1*fwdScatter+
        vec3(1.,.022,.005)*rear*(min(1.,state.y)*.62+state.z*2.25)*rearScatter+
        vec3(.82,.92,1.)*rear*reverseLamp.w*1.3+
        vec3(1.,.40,.12)*state.w*exp(-sq((p.x-flashOutlet.x)*2.5)-sq(p.y-flashOutlet.z+.27)-sq((point.y-flashOutlet.y)*1.8))*2.3*rearScatter;
}
// The same six-face environment atlas used by the paint and glass.
vec3 reflectedRain(vec3 d){
    vec3 a=abs(d);
    vec2 face,coord;
    if(a.x>=max(a.y,a.z)){
        face=d.x>0.?vec2(0,0):vec2(1,0);
        coord=vec2(sign(d.x)*d.z,d.y)/a.x;
    }else if(a.z>=a.y){
        face=d.z>0.?vec2(2,0):vec2(0,1);
        coord=vec2(-sign(d.z)*d.x,d.y)/a.z;
    }else{
        face=d.y>0.?vec2(1,1):vec2(2,1);
        coord=vec2(sign(d.y)*d.x,d.z)/a.y;
    }
    return textureLod(rainSky,(face+.5+coord*.470588)/vec2(3.,2.),1.6).rgb;
}
void main(){
    float phase=info.x,t=info.y,alpha=info.z;
    vec2 q=uv*2.-1.;
    vec2 d=point.xz-car.xy;
    vec2 p=vec2(dot(d,car.wz),dot(d,vec2(car.z,-car.w)));
    // Reject exterior particles inside the cabin, including individual
    // fragments of large spray billboards crossing the sloping glass.
    if(state.x>.5 && kind!=1 && abs(p.x)<1.15 && abs(p.y+.56)<1.72){
        vec3 local=vec3(p.x,point.y-bodyPose.x-.45,-p.y);
        float a=-bodyPose.z,b=-bodyPose.y;
        local.yz=mat2(cos(a),sin(a),-sin(a),cos(a))*local.yz;
        local.xy=mat2(cos(b),sin(b),-sin(b),cos(b))*local.xy;
        float h=local.y+.45;
        float roof=clamp((h-.96)/.43,0.,1.);
        if(h>.10 && h<1.47 && abs(local.x)<1.01-.30*roof &&
           local.z>-.92+.55*roof && local.z<2.08-.66*roof)discard;
    }
    float dist=length(eye-point);
    if(kind==1){
        float m=abs(q.x);
        float aa=max(.01,fwidth(q.x));
        float ribs=abs(fract(uv.x*5.+.02*sin(uv.y*18.))-.5);
        float tread=mix(.49,1.,smoothstep(.032,.083+aa,ribs));
        float tear=noise(uv*vec2(28.,4.));
        float edge=1.-smoothstep(.77+.14*tear,1.+aa,m);
        float grain=.53+.44*noise(uv*vec2(106.,19.))+.23*tear;
        finalColor=vec4(.013,.016,.021,alpha*edge*grain*tread*.93*(1.-smoothstep(35.,67.,dist)));
        return;
    }
    if(kind==4){
        float x=uv.y;
        float tendril=noise(vec2(x*9.+seconds*110.,phase*83.+uv.x*2.));
        float flame=exp(-sq((q.x+.37*(tendril-.5)*x)/(.69-.48*x)))*(1.-smoothstep(.11,.62+.36*tendril,x));
        flame*=smoothstep(0.,.17,x);
        vec3 c=mix(vec3(.32,.58,1.),vec3(1.,.34,.04),smoothstep(.05,.38,x))*1.35;
        finalColor=vec4(c+vec3(1.,.88,.68)*flame*1.35,flame*alpha);
        return;
    }
    float radius=dot(q,q);
    if(radius>=1.) discard;
    if(kind==7||kind==8){
        vec3 v=normalize(eye-point);
        vec3 axis=normalize(cross(abs(v.y)>.98?vec3(1,0,0):vec3(0,1,0),v));
        vec3 n=normalize(axis*q.x+cross(v,axis)*q.y+v*sqrt(max(0.,1.-radius)));
        vec3 ray=reflect(-v,n);
        vec3 sky=reflectedRain(ray);
        float sheen=pow(max(0.,ray.y),4.);
        float edge=smoothstep(.15,.91,radius);
        vec3 c=sky*(1.24+edge*.93)+vec3(.42,.61,.85)*(.27+.59*sheen);
        c+=vec3(.71,.84,1.)*lightning*(.62+.67*sheen);
        c+=irradiance(p)*.34;
        if(kind==7){
            float ring=length(q)+.07*sin(atan(q.y,q.x)*7.+phase*35.);
            float crest=exp(-sq((ring-.72)*7.8))*(.58+.42*cos(phase*19.+q.x*17.));
            alpha*=crest+.24*exp(-radius*6.);
        }else{
            alpha*=(1.-smoothstep(.41,1.,radius))*(.54+.46*sheen);
        }
        finalColor=vec4(c,alpha);
        return;
    }
    if(kind==6){finalColor=vec4(.75,.88,1.,exp(-radius*2.6)*alpha);return;}
    if(kind==5){finalColor=vec4(1.,.64,.28,exp(-radius*3.8)*alpha*.88);return;}
    vec3 lit=state.x>.5?irradiance(p):vec3(.76,.77,.78);
    if(kind==14 || kind==15){
        // Heavy dark charcoal crash smoke / radiator soot with optional brief fiery impact under-glow!
        float angle=phase*6.28+t*(phase-.5)*1.6;
        vec2 st=mat2(cos(angle),sin(angle),-sin(angle),cos(angle))*q+phase*137.;
        float billow=.52*noise(st*2.8+t*.8)+.30*noise(st*6.5-t*1.2)+.18*noise(st*14.+t*1.8);
        float density=smoothstep(.15,.82,billow)*pow(max(0.,1.-radius),1.45)*smoothstep(.0,.08,point.y);
        vec3 soot=mix(vec3(.028,.032,.040),lit*.34+.04,billow*0.65);
        if(kind==15){
            float flashGlow=exp(-t*8.5)*pow(max(0.,1.-radius),1.8);
            soot+=vec3(1.45,.42,.06)*flashGlow*(.65+.55*billow);
        }
        finalColor=vec4(soot,1.-exp(-alpha*density*1.25));
        return;
    }
    if(kind>=9){
        vec3 scatter=min(vec3(1.85),lit+lightning*vec3(.72,.86,1.));
        if(kind==13){
            vec2 st=q*2.4+vec2(phase*83.,phase*59.-t*1.9);
            float vapor=.68*noise(st)+.32*noise(st*2.7+t);
            float density=smoothstep(.12,.82,vapor)*(1.-smoothstep(.02,.98,radius));
            vec3 glow=vec3(.85,.31,.055)*exp(-9.*t);
            finalColor=vec4(scatter*1.35+vec3(.17,.18,.19)+glow,
                            alpha*density*smoothstep(.0,.035,point.y));
        }else if(kind==12){
            vec3 glint=vec3(.95,.42,.12)*exp(-6.*t);
            finalColor=vec4(scatter*1.65+glint,alpha*exp(-radius*2.6));
        }else if(kind==10){
            float density=noise(point.xz*12.+phase*91.+point.y*7.);
            finalColor=vec4(scatter,alpha*(.18+.82*density)*exp(-radius*3.6));
        }else if(kind==11){
            float crest=.32+.5*t+.14*sin(q.x*17.+phase*41.);
            float crown=exp(-sq((abs(q.x)-crest)*5.))*exp(-sq(q.y*1.7));
            finalColor=vec4(scatter*1.18,alpha*(crown+.28*exp(-radius*5.)));
        }else{
            finalColor=vec4(scatter*1.29,alpha*exp(-radius*2.9));
        }
        return;
    }
    if(kind==3){
        finalColor=vec4(lit,alpha*exp(-radius*6.)*.72);
        return;
    }
    float angle=phase*6.28+t*(phase-.5)*1.75;
    vec2 st=mat2(cos(angle),sin(angle),-sin(angle),cos(angle))*q+phase*151.;
    st+=.18*(texture(texture0,(st*3.+t)/256.).gb-.5);
    float cloud=.51*noise(st*3.+t)+.27*noise(st*7.-t)+.14*noise(st*16.+2.*t)+.08*noise(st*37.);
    float density=smoothstep(.16,.84,cloud)*pow(max(0.,1.-radius),1.65);
    density*=smoothstep(.01,.09,point.y);
    float a=1.-exp(-alpha*density*(state.x>.5?.82:.98));
    finalColor=vec4(lit*(.80+.44*cloud),a);
}
