#version 300 es
precision highp float;
precision highp int;
precision highp sampler2D;
in vec3 normal,world,rest;
in vec2 uv;
in vec2 sleeve;
uniform int piece,insideView;
uniform vec3 eye;
uniform float flash,daylight;
uniform vec4 screens[2];
uniform sampler2D texture0,cloth,equipment,weave,sceneMap;
vec3 reflectedSky(vec3 d){
    if(daylight>.5)
        return textureLod(sceneMap,vec2(atan(d.z,d.x)*.159155+.128,acos(clamp(d.y,-1.,1.))*.31831),2.).rgb;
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
    return textureLod(sceneMap,(face+.5+coord*.47)/vec2(3.,2.),1.4).rgb;
}
out vec4 finalColor;
float seam(float x,float w){
    return 1.-smoothstep(w,w+max(.00015,fwidth(x)),abs(x));
}
void main(){
    bool glove=piece==1;
    vec3 v=normalize(eye-world);
    vec3 n=normalize(normal);
    if(dot(n,v)<0.)n=-n;
    bool cuff=piece==2;
    bool helmet=piece==0 && uv.x>.5 && uv.y<.5;
    float fabric=cuff?1.:(piece==0?smoothstep(.04,.82,sleeve.y):0.);
    // Keep the weave in garment UV space as the forearm twists.
    vec2 tile=cuff?uv*vec2(1.,2.5):uv*(glove?4.:8.);
    vec2 materialUV=glove?uv*1.35:uv;
    vec3 knit=texture(weave,tile).rgb*2.-1.;
    vec3 detail=cuff?knit:texture(cloth,materialUV).rgb*2.-1.;
    if(glove)detail.xy=(detail.xy+vec2(.12,.11))*1.45;
    if(!helmet && !cuff)detail.xy+=knit.xy*(glove?.48:.56+.76*fabric);
    if(cuff)detail.xy*=1.35;
    float yarn=clamp(1.+.48*knit.x-.32*knit.y,.68,1.32);
    vec3 map=glove?texture(equipment,materialUV).rgb:vec3(.96,.72,0.);
    vec3 dx=dFdx(world),dy=dFdy(world);
    vec2 s=dFdx(uv),t=dFdy(uv);
    vec3 b=cross(dy,n),c=cross(n,dx);
    vec3 U=b*s.x+c*t.x,V=b*s.y+c*t.y;
    float inv=inversesqrt(max(1e-16,max(dot(U,U),dot(V,V))));
    n=normalize(n+.73*inv*(U*detail.x+V*detail.y));
    vec3 dye=texture(texture0,materialUV).rgb;
    float value=dot(dye,vec3(.29,.59,.12));
    vec3 base=vec3(.062+.29*value);
    float rough=clamp(map.g,.23,.92);
    float ao=.34+.66*map.r;
    if(glove){
        float back=smoothstep(.007,.031,rest.x);
        float trim=rest.z-.059+.22*rest.y;
        // Pigmented suede on the palm, woven panels across the knuckles.
        float grain=clamp(1.+2.9*(value-.36)+.26*knit.y,.54,1.46);
        base=vec3(mix(.083,.105,back)*grain);
        ao=clamp(.66+.58*map.r,.68,1.);
        float thread=.67+.33*cos(rest.y*1420.);
        float panel=seam(trim,.00072)+seam(trim-.004,.00065);
        base=mix(base,vec3(.138),thread*panel*back);
        base=mix(base,vec3(.052),back*seam(trim+.003,.0014));
        rough=clamp(.74+.21*map.g+.04*(1.-back),.80,.98);
    }else if(cuff){
        float t=uv.y;
        float strap=smoothstep(.884,.892,t)*(1.-smoothstep(.927,.934,t));
        base=vec3((.098-.031*strap)*yarn);
        float stitch=seam(t-.815,.0013)+seam(t-.875,.0012)+seam(t-.94,.001);
        base+=vec3(.047)*stitch*(.68+.32*cos(uv.x*510.));
        base=mix(base,vec3(.061),seam(t-.826,.0027));
        rough=.97-.035*strap;
    }else{
        if(insideView==1 && (helmet || (rest.y>1.063 && sleeve.y<.15)))discard;
        // Trim legacy forearm below elbow so Bob solid-collision racing gloves & sleeves join seamlessly!
        if(sleeve.y>.5 && sleeve.x>.59)discard;
        base*=.96+.10*knit.x;
        float piping=seam(sleeve.x-.74,.003)*sleeve.y;
        base=mix(base,vec3((.077+.043*value)*yarn),fabric);
        base=mix(base,vec3(.128),piping);
        rough=mix(rough,.97,fabric);
        if(!helmet){
            // Charcoal woven panels and a narrow contrasting trouser seam.
            float side=abs(rest.x+.378);
            float piping=seam(side-.197,.0016)*smoothstep(.50,.54,rest.y)*(1.-smoothstep(.62,.70,rest.y));
            base=mix(vec3(.052,.059,.07)*yarn,base*vec3(.81,.88,1.),.59);
            base+=piping*vec3(.02,.09,.105);
        }
        if(helmet){
            rough=.18+.25*rough;
            base=vec3(.047+.20*value);
        }
    }
    // Fine diagonal twill follows the suit through elbow flexion.
    vec2 yarnUV=vec2(rest.x+rest.z*.68,rest.y)*1450.;
    float diagonal=yarnUV.x+yarnUV.y*.72;
    float yarnAA=1.-smoothstep(1.2,3.1,fwidth(diagonal));
    base*=1.+fabric*yarnAA*.18*sin(diagonal+.45*sin(yarnUV.y));
    vec3 key=normalize(vec3(-.44,.82,-.41));
    float sky=.5+.5*n.y;
    float diffuse=max(0.,dot(n,key));
    float nv=clamp(dot(n,v),0.,1.);
    float edge=pow(1.-nv,4.);
    vec3 h=normalize(key+v);
    float lobe=pow(max(0.,dot(n,h)),mix(140.,9.,rough));
    vec3 sheen=vec3(.94,.94,.96)*(lobe*(1.-rough)*.24+edge*.093);
    if(!helmet)sheen*=glove?.035:mix(.16,.025,fabric);
    vec3 light=vec3(.26,.255,.25)+sky*vec3(.27,.27,.28)+diffuse*vec3(.36,.35,.34);
    float exposure=mix(glove?.57:.39,1.,daylight);
    light=light*exposure+daylight*vec3(.51,.47,.42)+flash*vec3(.27,.38,.52);
    vec3 color=(base*light+sheen*(.72*exposure+flash))*ao;
    if(insideView==1 && daylight<.5 && (glove || fabric>.01)){
        // Broad, diffuse spill. Let the leather grain break up the light.
        vec3 spill=vec3(0.);
        for(int i=0;i<2;++i){
            vec3 ray=screens[i].xyz-world;
            float d2=dot(ray,ray);
            float facing=max(0.,(dot(n,ray)*inversesqrt(.0001+d2)+.52)/1.52);
            vec3 tint=i==0?vec3(.68,.83,1.)+screens[0].w*vec3(.34,-.08,-.10)
                          :vec3(.84,.88,.92);
            spill+=tint*(.075+.925*facing)*(.049/(.042+d2));
        }
        color+=base*ao*spill*(glove?.87:.38*fabric);
    }
    if(helmet){
        float visor=1.-smoothstep(.11,.37,value);
        color+=reflectedSky(reflect(-v,n))*(.12+.40*visor+.33*edge);
    }
    if(insideView==2){
        vec3 key=normalize(vec3(.55,.70,-.54));
        vec3 edgeLight=normalize(vec3(-.58,.45,.72));
        color=base*(vec3(.56,.64,.75)+1.06*max(0.,dot(n,key))+.74*max(0.,dot(n,edgeLight)))*ao;
        color+=vec3(.10,.15,.20)*edge*(helmet?1.:.30);
        if(helmet)color+=reflectedSky(reflect(-v,n))*(.24+.36*edge);
    }
    color*=mix(1.,.66,fabric);
    finalColor=vec4(color*(insideView>0?1.:.72),1.);
}
