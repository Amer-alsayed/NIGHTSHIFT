#version 300 es
precision highp float;
precision highp int;
precision highp sampler2D;
in vec3 pos,n,base,local;
flat in int role;
uniform vec3 eye,paint;
uniform vec4 settings,player,state;
uniform float drawLimit;
uniform int lampCount;
uniform vec4 lampPos[8];
uniform vec3 lampCol[8];
uniform sampler2D texture0;
out vec4 finalColor;
float sq(float x){return x*x;}
vec3 sky(vec3 d,float lod){
    if(settings.w<.5)return mix(vec3(.04,.055,.08),vec3(.30,.38,.52),smoothstep(-.12,.54,d.y));
    vec3 a=abs(d);vec2 f,c;
    if(a.x>=max(a.y,a.z)){f=d.x>0.?vec2(0):vec2(1,0);c=vec2(sign(d.x)*d.z,d.y)/a.x;}
    else if(a.z>=a.y){f=d.z>0.?vec2(2,0):vec2(0,1);c=vec2(-sign(d.z)*d.x,d.y)/a.z;}
    else{f=d.y>0.?vec2(1):vec2(2,1);c=vec2(sign(d.y)*d.x,d.z)/a.y;}
    float level=clamp(lod*.75,.15,4.8);
    float margin=exp2(ceil(level))*1.5/float(textureSize(texture0,0).x);
    vec2 st=(f+clamp(c*.4706+.5,margin,1.-margin))/vec2(3,2);
    vec3 s=textureLod(texture0,st,level).rgb;
    // Deep contrasty automotive reflection curve with HDR punch on bright headlights/taillights/sky.
    vec3 rich=s*s*1.55;
    float peak=max(s.r,max(s.g,s.b));
    float hdr=1.+1.65*smoothstep(.48,.94,peak)*(1.-clamp(level*.20,0.,.75));
    return sqrt(max(vec3(0.),rich*hdr/(1.+rich*hdr*.38)));
}
void main(){
    vec3 V=normalize(eye-pos),N=normalize(n);
    if(dot(V,N)<0.)N=-N;
    vec3 R=reflect(-V,N);
    float nv=clamp(dot(V,N),0.,1.);
    float fres5=pow(1.-nv,5.);
    float fresWet=mix(fres5,pow(1.-nv,3.2),.40);
    bool body=role==2,glass=role==19;
    vec3 pigment=body?paint:glass?vec3(.032,.044,.055):role==27?vec3(.065):role==26?.14+.34*base:.03+.62*base;
    vec2 delta=pos.xz-player.xy;
    float z=dot(delta,vec2(player.z,-player.w))-2.,x=dot(delta,player.wz);
    float h=pos.y-.65;
    float beam=0.;
    if(settings.y>.5 && z>0.){
        beam=exp(-sq((abs(x)-.66)/(.4+.31*z))-sq((h+.025*z)/(.24+.052*z)))/(1.+sq(z/32.));
        if(settings.y>1.5)beam+=exp(-sq(x/(.6+.17*z))-sq(h/(.28+.07*z)))/(1.+sq(z/72.));
    }
    vec3 toPlayer=normalize(vec3(-delta.x,-h,-delta.y));
    float facing=max(0.,dot(N,toPlayer));
    float night=settings.x;
    float hemi=smoothstep(-.25,1.,N.y);
    // Crisp storm-sky ambient bounce so cars at mid/far distance keep readable form & color instead of turning pitch black.
    float light=mix(.65+.32*max(0.,N.y),.28+.28*hemi+settings.z*.65+beam*(.34+.60*facing),night);
    vec3 c=pigment*light;
    if(body){
        // Dual-layer wet automotive clearcoat matching the player BMW M4's sharp wet gloss.
        float footprint=length(fwidth(R))*115.;
        float lod=clamp(max(.45,log2(1.+footprint)*1.05),.45,4.6);
        float coat=.09+.76*fresWet;
        vec3 sharpRefl=sky(R,lod);
        vec3 sheenRefl=sky(R,clamp(lod+2.2,2.4,4.8));
        // Subtle undercoat depth + crisp clearcoat top layer without washing out saturated paint.
        c=c*(1.-coat*.52)+pigment*sheenRefl*(.16+.18*fresWet)+sharpRefl*(coat*1.18);
        // Wet-film storm-sky silhouette rim across roofs, pillars & fenders for crisp readability in fog.
        c+=vec3(.16,.23,.34)*fresWet*smoothstep(-.15,.82,N.y)*night;
        float spec=pow(max(0.,dot(R,toPlayer)),72.);
        float broad=pow(max(0.,dot(R,toPlayer)),14.);
        c+=vec3(.82,.92,1.)*beam*(.04+.18*fresWet+.58*spec+.12*broad);
    }else if(glass||role==17||role==10||role==26){
        float footprint=length(fwidth(R))*135.;
        float lod=clamp(max(glass?.48:1.1,log2(1.+footprint)*1.10),.48,4.6);
        vec3 refl=sky(R,lod);
        float strength=glass?(.18+.78*fresWet):role==26?(.20+.56*fresWet):(.16+.54*fresWet);
        c=c*(1.-strength*.52)+refl*strength;
        if(glass)c+=vec3(.12,.18,.27)*fresWet*max(0.,R.y)*night;
        float spec=pow(max(0.,dot(R,toPlayer)),glass?96.:36.);
        c+=vec3(.78,.90,1.)*beam*(.025+.12*fresWet+(glass?.48:.22)*spec);
    }else{
        c+=vec3(.71,.85,1.)*beam*(.025+.10*fres5);
    }
    // Local amber spill and a moving highlight on wet paint and glazing.
    if(night>.5){
        for(int i=0;i<lampCount;++i){
            vec3 deltaL=lampPos[i].xyz-pos;
            float r2=dot(deltaL.xz,deltaL.xz)/sq(lampPos[i].w);
            if(r2>4. || deltaL.y<=0.)continue;
            vec3 L=normalize(deltaL);
            float pool=exp(-1.32*r2)*smoothstep(.04,.7,L.y);
            float facingL=max(0.,dot(N,L));
            float shine=pow(max(0.,dot(R,L)),glass?70.:32.);
            c+=lampCol[i]*pool*(pigment*(.08+.42*facingL)+shine*(glass?.46:body?.24:.06));
        }
    }
    // Photorealistic always-on automotive LED taillights & reflectors (pure 3D lens optics, zero painted halo blobs).
    float dist=distance(eye,pos);
    bool rearRefl=(role==23 && local.z>1.0);
    bool isLamp=(role==11||role==21||rearRefl);
    float ledDir=.72+.58*pow(nv,1.8);
    float hotCore=pow(nv,3.0);
    if(role==11){
        vec3 runTail=vec3(1.48,.032,.009)*ledDir+vec3(.30,.052,.010)*hotCore;
        vec3 dayTail=vec3(.92,.034,.010)*ledDir;
        c=mix(dayTail,runTail,night)+vec3(1.38,.14,.024)*state.x*(.75+.45*nv);
    }
    if(role==21)c=mix(vec3(1.02,1.10,1.22),vec3(1.48,1.60,1.88)*(.82+.32*nv),night)*(1.+.35*state.w);
    if(rearRefl)c=mix(vec3(.55,.02,.006),vec3(.92,.022,.007)*ledDir,night)+vec3(.75,.075,.014)*state.x;
    bool amber=(state.y*local.x>.48)||(state.z>.5 && abs(local.x)>.48);
    if((role==11||role==21)&&amber)c=vec3(1.65,.68,.048)*(.85+.30*nv);
    float nearFade=smoothstep(18.,72.,dist);
    // Deep nocturnal Beer-Lambert atmospheric attenuation matching world.fs (zero milky white washout).
    float density=mix(.002,isLamp?.0026:.0066,night)*mix(.10,1.,nearFade);
    float fogAmt=1.-exp(-density*dist);
    // Smoothly dissolve traffic vehicles into the horizon mist over the final 65m so cars NEVER pop in.
    float lim=drawLimit>1.?drawLimit:350.;
    float horizonDissolve=smoothstep(lim-65.,lim-4.,dist);
    fogAmt=max(fogAmt,horizonDissolve);
    if(horizonDissolve>.60){
        float dither=fract(52.9829189*fract(dot(gl_FragCoord.xy,vec2(.06711056,.00583715))));
        if(dither<smoothstep(.60,1.,horizonDissolve))discard;
    }
    vec3 rayDir=(pos-eye)/max(dist,.001);
    float horizonGlow=exp(-abs(rayDir.y)*5.8);
    vec3 nightFog=mix(vec3(.018,.028,.046),vec3(.044,.064,.094),horizonGlow)+settings.z*vec3(.18,.24,.34);
    // Subtle headlight volumetric air in-scattering in front of traffic vehicles.
    if(night>.5 && settings.y>.5){
        float aheadAlign=pow(max(0.,dot(rayDir.xz,vec2(player.z,-player.w))),settings.y>1.5?5.:3.4);
        nightFog+=vec3(.81,.92,1.)*aheadAlign*exp(-sq((rayDir.y+.02)*6.2))*(settings.y>1.5?.024:.013);
    }
    vec3 fog=mix(vec3(.68,.8,.9),nightFog,night);
    // Subtle volumetric headlight mist veil sitting between camera and vehicle.
    vec3 veil=vec3(.81,.92,1.)*beam*(.012+.018*fogAmt)*night;
    finalColor=vec4(mix(c,fog,fogAmt)+veil,1.);
}
