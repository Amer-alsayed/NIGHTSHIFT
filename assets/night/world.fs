#version 300 es
precision highp float;
precision highp int;
precision highp sampler2D;
uniform vec3 frontLamp,rearLamp;
uniform int trafficCount;
uniform int lampCount;
uniform vec4 lampPos[8]; // xyz = world bulb pos, w = pool spread radius
uniform vec3 lampCol[8];
uniform int extremeGfx;
uniform float roadWetness;
uniform vec4 trafficPose[8];
uniform float trafficBrake[8];
uniform vec4 reverseLamp;
in vec3 pos;
flat in vec3 albedo;
in vec2 uv;
flat in int kind;
uniform sampler2D texture0,stone,bump,rough,mirrorMap,stormMap,soilMap,barkMap;
uniform vec4 storm;
uniform sampler2D boltMap;
uniform float forkLight;
uniform int sparkCount;
uniform vec4 sparkLights[3];
const vec3 sparkTint=vec3(1.,.285,.043);

// Same spherical projection for sky and material reflections. The high mip
// preserves the narrow branches on curved surfaces and in half-size mirrors.
float boltRadiance(vec3 ray,float blur){
    float scale=max(.5,abs(storm.w));
    if(storm.z<=.008 || ray.y<=0. || ray.y>=.44*scale)return 0.;
    float lateral=dot(ray.xz,vec2(-storm.y,storm.x));
    if(abs(lateral)>.45*scale || dot(ray.xz,storm.xy)<.54)return 0.;
    vec2 coord=vec2(.5+lateral*1.1/storm.w,1.-ray.y*2.27/scale);
    float lod=max(0.,blur+.22-log2(scale));
    vec2 core=textureLod(boltMap,coord,lod).rg;
    vec2 fringe=textureLod(boltMap,coord,lod+2.).rg;
    vec2 shape=core*(1.+.30*lod)+fringe*.59;
    float arc=max(shape.r,shape.g*forkLight);
    return arc*smoothstep(.015,.12,coord.y)*smoothstep(.002,.035,ray.y)*pow(storm.z,1.18);
}

uniform sampler2D canopyMap;
uniform vec4 strikeProjection;
float canopyLight(vec3 point){
    if(storm.z<=.012)return 1.;
    vec2 uv=.5+(point.xz-strikeProjection.xy-point.y*strikeProjection.zw)/96.;
    float fade=smoothstep(.39,.496,max(abs(uv.x-.5),abs(uv.y-.5)));
    if(fade>=1.)return 1.;
    vec2 texels=uv*vec2(textureSize(canopyMap,0))-.5;
    ivec2 base=ivec2(floor(texels));
    vec2 f=fract(texels);
    vec2 r00=texelFetch(canopyMap,base,0).rg;
    vec2 r10=texelFetch(canopyMap,base+ivec2(1,0),0).rg;
    vec2 r01=texelFetch(canopyMap,base+ivec2(0,1),0).rg;
    vec2 r11=texelFetch(canopyMap,base+ivec2(1,1),0).rg;
    float s00=smoothstep(-.12,.0,point.y-(.975-r00.x-r00.y/255.)*50.);
    float s10=smoothstep(-.12,.0,point.y-(.975-r10.x-r10.y/255.)*50.);
    float s01=smoothstep(-.12,.0,point.y-(.975-r01.x-r01.y/255.)*50.);
    float s11=smoothstep(-.12,.0,point.y-(.975-r11.x-r11.y/255.)*50.);
    float lit=mix(mix(s00,s10,f.x),mix(s01,s11,f.x),f.y);
    return mix(lit,1.,fade);
}

uniform sampler2D beamDepth,skyLayers;
uniform vec3 eye;
uniform vec4 car;
uniform float roadMotion;
uniform vec2 resolution,fadeLimits;
uniform vec3 flashOutlet;
uniform float time,brake,pop,windTravel;
uniform int pass,headlights;
uniform vec3 bodyPose; // suspension heave, roll, pitch
out vec4 finalColor;
float hash(vec2 p){
 vec3 h=fract(p.xyx*vec3(.1031,.103,.0973));h+=dot(h,h.yzx+33.33);
 return fract((h.x+h.y)*h.z);
}
float sq(float x){return x*x;}
const vec3 haze=vec3(.049,.069,.092);
// Interleaved gradient noise for banding-free volumetric fog ray-marching & soft PCF dithering.
float ign(vec2 p){return fract(52.9829189*fract(dot(p,vec2(.06711056,.00583715))));}
// Calibrated Narkowicz ACES Filmic tone mapping matching m4.fs for unified theatrical contrast.
vec3 aces(vec3 c){
 c=max(c,vec3(0.))*.72;
 return pow(clamp(c*(2.51*c+.03)/(c*(2.43*c+.59)+.14),0.,1.),vec3(.45455));
}
// Henyey-Greenstein atmospheric phase function for realistic volumetric forward scattering.
float hgPhase(float cosTheta,float g){
 float g2=g*g;
 return (1.-g2)/(12.56637*pow(max(.05,1.+g2-2.*g*cosTheta),1.5));
}
float noise2(vec2 p){
 vec2 i=floor(p),f=fract(p);
 f=f*f*(3.-2.*f);
 return mix(mix(hash(i),hash(i+vec2(1,0)),f.x),
            mix(hash(i+vec2(0,1)),hash(i+1.),f.x),f.y);
}
// 2-octave rotated procedural FBM noise for organic fog wisps & micro-asphalt variation.
float fbm2(vec2 p){
 float a=noise2(p);
 p=mat2(.8,-.6,.6,.8)*p*2.07+vec2(13.7,7.3);
 return a*.68+noise2(p)*.32;
}
// GGX reflection with Smith masking. Inputs and light accumulation are linear.
float specular(vec3 n,vec3 v,vec3 l,float roughness,float f0){
 vec3 h=normalize(l+v);
 float nh=max(0.,dot(n,h)),nl=max(0.,dot(n,l)),nv=max(.015,dot(n,v));
 float a2=sq(sq(roughness));
 float d=a2/(3.14159*sq(nh*nh*(a2-1.)+1.));
 float vis=.5/max(.001,nl*sqrt(nv*nv*(1.-a2)+a2)+nv*sqrt(nl*nl*(1.-a2)+a2));
 float f=f0+(1.-f0)*pow(1.-clamp(dot(v,h),0.,1.),5.);
 return d*vis*f*nl;
}
// Transform a receiver to body coordinates. Both projectors share the lens
// height and cutoff but have independent footprints and physical origins.
vec3 bodySpace(vec2 rel,float height){
 vec3 p=vec3(rel.x,height-bodyPose.x-.45,-rel.y);
 float a=-bodyPose.z,b=-bodyPose.y;
 p.yz=mat2(cos(a),sin(a),-sin(a),cos(a))*p.yz;
 p.xy=mat2(cos(b),sin(b),-sin(b),cos(b))*p.xy;
 return vec3(p.x,p.y+.45,-p.z);
}
vec3 receiver(vec2 rel){return bodySpace(rel,pos.y);}
const vec3 whiteLED=vec3(.81,.92,1.);
const vec3 redLED=vec3(1.,.026,.008);
float reach(){return headlights==2?168.:99.;}
// Match the two projector frusta in world.vs. Compare before filtering to
// keep a thin object from leaking light into a distant receiver.
float readBlockerDepth(ivec2 texel){
 vec2 rg=texelFetch(beamDepth,texel,0).rg;
 return dot(rg,vec2(192.,192./255.));
}
float compareBeam(ivec2 texel,float z){
 float blocker=readBlockerDepth(texel);
 float bias=.015+.0022*z;
 return smoothstep(-bias,bias,blocker-z+1.55*bias);
}
float visibilityAt(vec3 q,float side,bool soft){
 if(q.z<=.08)return 1.;
 vec2 ndc=q.xy/(vec2(1.1,.39)*q.z);
 float border=max(abs(ndc.x),abs(ndc.y));
 if(border>=1.)return 0.;
 vec2 size=vec2(textureSize(beamDepth,0))*vec2(.5,1.);
 vec2 f=clamp((ndc*.5+.5)*size-.5,vec2(0.),size-1.001);
 if(side>0.)f.x+=size.x;
 if(!soft)return compareBeam(ivec2(f+.5),q.z);
 // PCSS-style blocker-distance soft penumbra: razor-crisp right behind tires/bumpers/posts,
 // physically feathering wider as the shadow stretches further behind the car!
 float ang=ign(gl_FragCoord.xy)*6.283185;
 ivec2 mn=ivec2(side>0.?size.x:0.,0.),mx=ivec2(side>0.?size.x*2.-1.:size.x-1.,size.y-1.);
 float avgBlocker=0.,blockCount=0.;
 float cDepth=readBlockerDepth(clamp(ivec2(f+.5),mn,mx));
 if(cDepth<q.z-.02){avgBlocker+=cDepth;blockCount+=1.;}
 for(int b=0;b<4;b++){
   float bt=ang+float(b)*1.5707963+.35;
   ivec2 tc=clamp(ivec2(f+.5+vec2(cos(bt),sin(bt))*2.2),mn,mx);
   float bd=readBlockerDepth(tc);
   if(bd<q.z-.06){avgBlocker+=bd;blockCount+=1.;}
 }
 float edgeFade=1.-smoothstep(.89,1.,border);
 // Fast open-light early-out: skips all 8 Poisson PCF taps on ~85-90% of unoccluded road/tree pixels!
 if(blockCount<.5)return edgeFade;
 float blockerDist=avgBlocker/blockCount;
 float gap=max(0.,q.z-blockerDist);
 // Realistic projector aperture penumbra grows smoothly with blocker-to-receiver distance.
 float penumbra=clamp(.75+gap/(blockerDist*.38+2.5)*3.4,.75,4.2);
 float pcf=0.;
 for(int k=0;k<8;k++){
   float r=sqrt((float(k)+.5)/8.)*penumbra;
   float theta=ang+float(k)*2.3999632;
   vec2 off=vec2(cos(theta),sin(theta))*r;
   pcf+=compareBeam(clamp(ivec2(f+.5+off),mn,mx),q.z);
 }
 return (pcf/8.)*edgeFade;
}
vec3 beamAt(vec3 p,float side,out vec3 toLight){
 vec3 q=p-frontLamp*vec3(side,1.,1.);
 toLight=normalize(vec3(-q.x*car.w-q.z*car.z,-q.y,-q.x*car.z+q.z*car.w));
 float z=max(.01,q.z),h=q.x/(.45+z),v=q.y/(.3+z);
 float d2=dot(q,q);
 // Dipped main lobe, shoulder fill and weak spill above the cutoff.
 float cut=1.-smoothstep(-.014,.003,v);
 float focus=exp(-sq((h-side*.032)/.20)-sq((v+.026)/.068));
 float wide=exp(-sq((h-side*.095)/.54)-sq((v+.083)/.19));
 float power=(8.4*focus+3.6*wide)*cut/(1.+d2/1180.);
 power+=.62*exp(-sq(h/.49)-sq(v/.14))/(1.+d2/640.);
 if(headlights==2){
   float spot=exp(-sq((h-side*.015)/.123)-sq(v/.049));
   float skirt=exp(-sq(h/.32)-sq(v/.105));
   power+=(14.*spot+3.4*skirt)*smoothstep(4.,32.,z)/(1.+d2/3800.);
 }
 if(power>.001 && q.z>0. && z<reach())power*=visibilityAt(q,side,pass==0);
 return whiteLED*power*smoothstep(.04,1.15,q.z)*(1.-smoothstep(reach()*.74,reach(),z));
}
float rearPower(vec3 q){
 float z=-q.z;
 float back=max(0.,z);
 float spread=exp(-sq(q.x/(.15+back*.39))-sq((q.y+.14*back)/(.31+back*.37)));
 return ((headlights>0?.36:0.)+4.7*brake)*smoothstep(.04,.54,z)*spread/(dot(q,q)+.56);
}
float backupPower(vec3 p){
 if(reverseLamp.w<.5)return 0.;
 vec3 q=vec3(abs(p.x),p.yz)-reverseLamp.xyz;
 float z=max(0.,-q.z);
 float cone=exp(-sq(q.x/(.19+.48*z))-sq((q.y+.23*z)/(.23+.26*z)));
 return 3.6*smoothstep(.02,.5,z)*cone/(.85+.21*z*z);
}
vec3 rearSpill(vec3 p){
 return whiteLED*backupPower(p)+redLED*(rearPower(p-rearLamp*vec3(-1.,1.,1.))+rearPower(p-rearLamp));
}
// Integer hashing matches RoadWater.h, including negative world coordinates.
uint roadKey(ivec2 cell,uint salt){
 uint h=uint(cell.x)*0x9e3779b9u ^ uint(cell.y)*0x85ebca6bu ^ salt;
 h^=h>>16; h*=0x7feb352du; h^=h>>15; h*=0x846ca68bu;
 return h^(h>>16);
}
float roadSample(ivec2 cell){return float(roadKey(cell,0u)&65535u)/65535.;}
float basinNoise(vec2 p){
 ivec2 i=ivec2(floor(p));
 vec2 f=smoothstep(vec2(0.),vec2(1.),fract(p));
 return mix(mix(roadSample(i),roadSample(i+ivec2(1,0)),f.x),
            mix(roadSample(i+ivec2(0,1)),roadSample(i+ivec2(1,1)),f.x),f.y);
}
vec2 ripple(vec2 p,float footprint){
 vec2 grid=p*2.5;
 ivec2 cell=ivec2(floor(grid));
 float phase=time*1.65+float(roadKey(cell,0u)&65535u)/65536.;
 uint bits=roadKey(cell,uint(floor(phase))*0x27d4eb2du);
 vec2 center=.26+.48*vec2(float(bits&255u),float((bits>>8)&255u))/255.;
 vec2 delta=(fract(grid)-center)*.4;
 float r=length(delta);
 float t=fract(phase);
 float front=.096*sqrt(t);
 float band=.006+min(.012,.35*footprint);
 float crest=(r-front)/band;
 float wave=crest*exp(-crest*crest)+.43*(crest+2.4)*exp(-sq(crest+2.4));
 float fade=(1.-smoothstep(.006,.046,footprint))*(1.-smoothstep(.077,.103,r));
 return delta/max(.001,r)*wave*fade*smoothstep(0.,.04,t)*(1.-t);
}
vec3 asphalt(float dist,vec2 rel){
 float x=uv.x,z=uv.y;
 float ax=abs(x),aa=clamp(fwidth(x),.01,.38);
 float stripe=min(abs(ax-14.),max(min(abs(ax-2.8),abs(ax-8.4)),abs(mod(z,12.)-6.)-3.));
 float mark=1.-smoothstep(.082-aa,.091+aa,stripe);
 if(pass==2){
   vec3 fill=vec3(.095,.13,.19);
   float grain=texture(stone,pos.xz/3.).r;
   return (.071+.21*grain+.097*fill)*(1.-.4*smoothstep(14.,15.4,ax))+mark*.33;
 }
 vec2 st=pos.xz/3.;
 // Vary aggregate and crack orientation between neighboring paving sections.
 vec2 second=mat2(.74,-.67,.67,.74)*st*1.16;
 float blend=smoothstep(.29,.69,noise2(pos.xz*.32));

 float mipBias=extremeGfx!=0?-.50:-.35;
 vec3 grain=mix(texture(stone,st,mipBias),texture(stone,second,mipBias),blend).rgb;
 float micro=mix(texture(rough,st,mipBias+.1),texture(rough,second,mipBias+.1),blend).r;
 // High-frequency crushed-stone micro-aggregate & tar cracks only evaluated within 48m visible range!
 float fineFade=1.-smoothstep(10.,48.,dist);
 float fineGrit=.5;
 vec2 fineSlope=vec2(0.);
 float tarCrack=0.;
 if(fineFade>.005){
   vec2 fineUV=st*3.85;
   fineGrit=texture(stone,fineUV,mipBias-.15).r;
   fineSlope=texture(bump,fineUV,mipBias-.05).xy*2.-1.;
   float crackWave=fbm2(pos.xz*vec2(.38,.14)+vec2(3.1,7.4));
   tarCrack=smoothstep(.026,.004,abs(crackWave-.50))*smoothstep(.25,.75,noise2(pos.xz*.09))*fineFade;
 }
 float basin=basinNoise(pos.xz*vec2(.84,.34))+.36*basinNoise(pos.xz*vec2(2.7,1.2))+.18*basinNoise(pos.xz*6.);
 float tire=exp(-sq((abs(mod(x+2.8,5.6)-2.8)-.86)*3.1));
 float wetCtrl=clamp(roadWetness,0.,2.);
 float wetExtra=max(0.,wetCtrl-1.);
 float rawWater=smoothstep(.55,.96,basin+.78*(.77-micro)-.16*tire+.14*smoothstep(13.,15.,ax));
 float water=wetCtrl<=1.?rawWater*wetCtrl:clamp(mix(rawWater,1.,wetExtra*.9),0.,1.);
 vec2 slope=mix(texture(bump,st,mipBias+.05).xy*2.-1.,mat2(.74,.67,-.67,.74)*(texture(bump,second,mipBias+.05).xy*2.-1.),blend);
 if(fineFade>.005)slope=mix(slope,slope*.55+fineSlope*.72,.68*fineFade);
 float footprint=length(fwidth(pos.xz));
 vec2 wave=vec2(0.);
 if(water>.01 && dist<36.)wave=ripple(pos.xz,footprint)*water*(1.+.35*wetExtra);
 float roughScale=(.52-.48*water)*(1.-.55*wetExtra)*(1.-.65*tarCrack);
 vec3 n=normalize(vec3(slope.x*roughScale+.34*wave.x,1.,-slope.y*roughScale+.34*wave.y));
 vec3 v=normalize(eye-pos);
 float nv=clamp(dot(n,v),0.,1.);
 // Tire-polished tracks and tar sealant seams are glossier than raw stone aggregate.
 float dryRough=clamp(micro-.10-.14*tire-.28*tarCrack,.22,.82);
 float gloss=mix(dryRough,mix(.17,.048,wetExtra),water);
 float paint=mark*smoothstep(.16,.35,grain.r+micro*.06);
 // Rich dark wet charcoal bitumen (no washed-out bright gray blotches) + crisp mineral aggregate grit!
 vec3 asphaltTex=pow(grain,vec3(2.35))*(.62+.58*fineGrit)*(.84+.24*noise2(uv*.16));
 asphaltTex=mix(asphaltTex,asphaltTex*.28,tarCrack);
 vec3 base=mix(asphaltTex*.24,vec3(.68,.71,.66),paint);
 base*=(1.-.52*water)*(1.-.22*tire);
 float joint=abs(mod(z+3.,52.)-26.);
 base*=.26+.74*smoothstep(.02,.08+min(.15,fwidth(z)),joint);
 vec3 light=vec3(.011,.016,.027),spec=vec3(0.);
 vec3 localPoint=receiver(rel);
 // Crisp crushed-quartz mineral micro-sparkle inside headlight cones (subtle tactile stone detail!).
 float mineralSpark=pow(clamp(fineGrit,0.,1.),6.)*(1.-water*.85)*fineFade;
 for(int j=-1;j<=1;j+=2){
   // Outside the projector range the beam fade is exactly zero.
   float lampZ=localPoint.z-frontLamp.z;
   if(headlights>0 && rel.y>frontLamp.z && lampZ>.04 && lampZ<reach()){
     vec3 L;
     vec3 beam=beamAt(localPoint,float(j),L);
     light+=beam*(.30+1.10*max(0.,dot(n,L)));
     float sp=specular(n,v,L,max(.22,gloss),.032);
     float gritGlint=mineralSpark>0.?mineralSpark*specular(normalize(n+vec3(fineSlope.x,0.,-fineSlope.y)*.55),v,L,.16,.04)*1.35:0.;
     spec+=beam*(min(.52,sp)+min(.35,gritGlint));
   }
   vec3 offset=localPoint-rearLamp*vec3(float(j),1.,1.);
   
   // Behind the rear light plane only. Skip the zero-power GGX lobe.
   if(offset.z>=-.04 || (headlights==0 && brake==0.))continue;
   float red=rearPower(offset);
   light+=redLED*red;
   vec3 rearDir=normalize(vec3(-offset.x*car.w-offset.z*car.z,-offset.y,-offset.x*car.z+offset.z*car.w));
   spec+=vec3(1.,.009,.001)*red*min(.38,specular(n,v,rearDir,max(.34,gloss),.04));
 }
 if(reverseLamp.w>.5){
   vec3 q=localPoint-vec3(sign(localPoint.x)*reverseLamp.x,reverseLamp.yz);
   vec3 L=normalize(vec3(-q.x*car.w-q.z*car.z,-q.y,-q.x*car.z+q.z*car.w));
   light+=whiteLED*backupPower(localPoint)*(.32+max(0.,dot(n,L)));
   spec+=whiteLED*backupPower(localPoint)*min(.38,specular(n,v,L,max(.34,gloss),.04));
 }
 // Overhead Bob highway cobra-head streetlights & glowing expressway gantry pools on dark wet asphalt!
 for(int i=0;i<lampCount;i++){
   vec3 dL=lampPos[i].xyz-pos;
   float r2=dot(dL.xz,dL.xz);
   float spread=max(4.,lampPos[i].w);
   if(r2>spread*spread*9.)continue;
   float d=sqrt(r2+dL.y*dL.y);
   vec3 L=dL/max(.1,d);
   float cone=exp(-r2/(spread*spread*1.15))*smoothstep(.15,.75,L.y);
   float nl=max(0.,dot(n,L));
   // Warm/cool/emerald downward road pool + crisp GGX wet-asphalt reflection streak toward camera!
   light+=lampCol[i]*cone*(.42+1.25*nl);
   float sp=specular(n,v,L,max(.12,gloss*.85),.045);
   spec+=lampCol[i]*cone*min(1.4,sp*(1.2+2.4*water));
 }
 // Fine mineral scatter remains visible between the water patches.
 if(storm.z>0.){
    float direct=canopyLight(pos);
    vec3 flash=storm.z*vec3(1.15,1.4,1.95);
    light+=flash*(.16+.92*direct);
    vec3 source=normalize(vec3(storm.x,.64,storm.y));
    spec+=flash*direct*water*min(.36,specular(n,v,source,max(.24,gloss),.028));
 }
 vec3 c=light*base*(1./3.14159)+spec;
 c+=float(headlights>0)*paint*min(light.b,.99)*vec3(.16,.19,.23)*exp(-sq(rel.x/6.)-sq((rel.y-16.)/22.))*smoothstep(1.,6.,rel.y);

 vec3 sparkBounce=vec3(0.);
 if(sparkCount>0 && pass==0){
   vec3 reflected=reflect(-v,n);
   for(int i=0;i<sparkCount;i++){
     vec3 d=sparkLights[i].xyz-pos;
     float d2=dot(d,d);
     if(d2>16.)continue;
     vec3 l=d*inversesqrt(max(.0001,d2));
     float attenuation=sparkLights[i].w*(1.-smoothstep(3.,16.,d2))/(.24+d2);
     float sheen=pow(max(0.,dot(reflected,l)),mix(12.,86.,water));
     sparkBounce+=sparkTint*attenuation*(.085*max(0.,dot(n,l))+
                 water*water*sheen*(.36+1.5*pow(1.-nv,4.)));
   }
 }
 if(pass==0 && water>.01){
   vec2 screen=gl_FragCoord.xy/resolution;
   screen.y=1.-screen.y;
   // Keep the reflected image coherent on pooled water. Preserve the
   // moving raindrop waves separately from the stone underneath.
   float stoneWarp=extremeGfx<0?1.-.32*water*water*fineFade:1.;
   screen+=slope*vec2(.015,.036)*min(1.,15./dist)*stoneWarp;
   screen+=vec2(dot(wave,car.wz),dot(wave,vec2(car.z,-car.w)))*vec2(.034,.061);
   // Tighten bilinear reconstruction only on nearby smooth water.
   // The correction vanishes at texel centers and cell boundaries.
   if(extremeGfx<0){
     vec2 dims=vec2(textureSize(mirrorMap,0));
     vec2 phase=fract(screen*dims-.5);
     float polish=(1.-smoothstep(.09,.34,gloss))*fineFade;
     screen+=(phase*(1.-phase)*(2.*phase-1.))*(.45*polish)/dims;
   }
   vec3 refl=vec3(0.);
   float channel=0.;
   // Sharp mirror reflections on standing puddles; multi-tap vertical blur for satin wet asphalt.
   int halfTaps=extremeGfx>0?3:2;
   float tapStep=(extremeGfx!=0?.0024:.0032)*gloss;
   // Spread the existing wet-surface taps along the reflected optical flow.
   // Near pavement moves fastest. Leave the distant horizon and markings sharp.
   vec2 streak=(screen-.5)*vec2(1.,1.55)*roadMotion*
               smoothstep(.025,.43,abs(screen.y-.5))*.0022;
   // Browser merges the two outer Extreme taps on each side at their
   // weighted centroid, retaining the seven-tap filter's total energy.
   float wSum=0.;
   for(int i=-halfTaps;i<=halfTaps;i++){
     float fi=float(i);
     float wt=float(halfTaps+1-abs(i));
     if(extremeGfx<0){
       wt=i==0?4.:3.;
       if(abs(i)==2)fi*=7./6.;
     }
     vec2 sampleUV=clamp(screen+fi*(vec2(0.,tapStep)+streak),vec2(.001),vec2(.999));
     vec4 reflectionTap=textureLod(mirrorMap,sampleUV,0.);
     vec3 tap=min(max(reflectionTap.rgb,vec3(0.)),vec3(3.4));
     channel+=(1.-reflectionTap.a)*wt;
     refl+=tap*tap*wt;
     wSum+=wt;
   }
   channel/=wSum;
   refl/=wSum;
   float f0=mix(.040,.24,wetExtra);
   float fPow=mix(4.3,2.6,wetExtra);
   float fresnel=f0+(1.-f0)*pow(1.-nv,fPow);
   float reflStrength=mix(extremeGfx!=0?.91:.85,.96,wetExtra);
   c=mix(c,refl,water*fresnel*reflStrength);
   if(storm.z>.008)c+=vec3(.49,.79,1.26)*channel*water*water*(.40+1.75*fresnel);
   c+=abs(wave.x+wave.y)*(.006+.036*min(light,vec3(3.5)));
 }
 if(pop>0.)c+=vec3(1.,.31,.055)*pop*.72*exp(-sq((rel.x-flashOutlet.x)*2.8)-sq((rel.y-flashOutlet.z+.32)*2.2));
 // Dual-lobe ground contact Ambient Occlusion: tight deep underbody shadow + soft ambient penumbra.
 float shadow=length(max(abs(rel)-vec2(.74,2.05),0.));
 float tightAO=mix(.06,1.,smoothstep(0.,.52,shadow));
 float wideAO=mix(.48,1.,smoothstep(.12,1.65,shadow));
 float curbAO=1.-.82*smoothstep(13.8,15.3,ax);
 c*=tightAO*wideAO*curbAO;
 // Diffuse road pools and dual-lobe contact AO under traffic vehicles.
 for(int i=0;i<trafficCount;i++){
   vec4 t=trafficPose[i];
   vec2 q=pos.xz-t.xy;
   if(dot(q,q)>1024.)continue;
   float side=abs(dot(q,t.wz)),ahead=dot(q,vec2(t.z,-t.w));
   float contact=length(max(vec2(side,abs(ahead))-vec2(.81,1.96),vec2(0.)));
   c*=(.14+.86*smoothstep(.01,.55,contact))*(.68+.32*smoothstep(.15,1.25,contact));
   float f=ahead-2.,b=-ahead-2.;
   if(f>0.){
     float spread=exp(-sq((side-.65)/(.62+.21*f)));
     vec3 lampDir=normalize(vec3(t.x-pos.x,.72,t.y-pos.z));
     float wetStreak=water*specular(n,v,lampDir,max(.16,gloss*.75),.045);
     c+=vec3(.78,.90,1.)*(base*spread*smoothstep(0.,2.8,f)*.88+vec3(1.)*min(.65,wetStreak*1.8)*spread)/(1.+sq(f/10.))*(1.-smoothstep(24.,36.,f));
   }
   if(b>0. && b<18.){
     float glow=exp(-sq((side-.66)/(.26+.28*b))-.38*b);
     vec3 tailDir=normalize(vec3(t.x-pos.x,.82,t.y-pos.z));
     float wetStreak=water*specular(n,v,tailDir,max(.18,gloss*.80),.045);
     // Vivid crimson wet-tarmac puddle reflection & stretched GGX streak behind traffic taillights!
     c+=vec3(1.,.018,.003)*(glow*(.065+.165*trafficBrake[i])+min(.75,wetStreak*1.9)*exp(-sq((side-.66)/(.55+.20*b))-.22*b)*(.18+.52*trafficBrake[i]))*smoothstep(0.,.50,b);
   }
 }
 c+=sparkBounce*smoothstep(.0,.42,shadow);
 return aces(c);
}
// Volumetric light shafts & haze integration in body space (bounded early-out for 60+ FPS).
// Combines shadowed headlight god rays, rear OLED/exhaust mist, and O(1) analytical traffic light halos.
vec3 scatter(vec3 ray,float dist){
 if(pass!=0)return vec3(0.);
 vec2 delta=eye.xz-car.xy;
 vec2 forward=vec2(car.z,-car.w);
 vec2 origin=vec2(dot(delta,car.wz),dot(delta,forward));
 vec3 o=bodySpace(origin,eye.y);
 vec3 d=bodySpace(origin+vec2(dot(ray.xz,car.wz),dot(ray.xz,forward)),eye.y+ray.y)-o;
 float dz=abs(d.z)<.0001?.0001:d.z;
 vec3 mist=vec3(0.);

 // 1. Dynamic shadowed headlight light shafts (high-beam & low-beam volumetric god rays).
 if(headlights>0){
   float maxReach=headlights==2?96.:60.;
   vec2 ends=(vec2(frontLamp.z,maxReach)-o.z)/dz;
   float a=max(0.,min(ends.x,ends.y)),b=min(dist,max(ends.x,ends.y));
   // Fast bounding early-out: skip rays that pass far above/beside the beam volume (saves ~65% pixels!).
   if(b>a+.2){
     float tMid=mix(a,b,.45);
     vec3 qMid=o+d*tMid;
     float zMid=max(0.,qMid.z-frontLamp.z);
     float maxHalfW=4.0+zMid*(headlights==2?.65:.75);
     float maxHalfH=2.8+zMid*(headlights==2?.38:.30);
     if(abs(qMid.x)<maxHalfW && abs(qMid.y-frontLamp.y)<maxHalfH){
       float sum=0.;
       int steps=extremeGfx>0?12:(extremeGfx<0?6:8);
       float jitter=ign(gl_FragCoord.xy)-.5;
       // Smooth wind-drifting volumetric mist banks modulated along the shadowed beam.
       vec2 driftUV=vec2(windTravel*.48,time*.28);
       for(int i=0;i<steps;i++){
         float u=clamp((float(i)+.5+jitter)/float(steps),.02,.98);
         float t=mix(a,b,u*u);
         vec3 q=o+d*t;
         float z=q.z-frontLamp.z;
         float x=abs(q.x)-frontLamp.x;
         // Soft wide haze skirt + crisp twin projector light shafts.
         float low=exp(-sq(x/(.29+.26*z))-sq((q.y-frontLamp.y+.028*z)/(.14+.052*z)));
         low*=1.-smoothstep(.02,.25+.013*z,q.y-frontLamp.y);
         float high=headlights==2?exp(-sq(x/(.18+.125*z))-sq((q.y-frontLamp.y)/(.115+.052*z)))*1.32:0.;
         float lit=low+high;
         if(lit>.002){
            float side=q.x<0.?-1.:1.;
            // Samples beamDepth including traffic cars, trees & guardrails: carves real 3D shadow tunnels!
            lit*=visibilityAt(q-frontLamp*vec3(side,1.,1.),side,false);
            // Low-lying creeping road mist banks + height-stratified wet air density.
            float hDens=.72+.92*exp(-max(0.,q.y)*.62);
            sum+=u*lit*hDens*smoothstep(0.,1.1,z)*exp(-.014*t)/(1.+.0013*z*z);
         }
       }
       if(sum>.001){
         sum*=6./float(steps);
         vec3 sPos1=eye+ray*mix(a,b,.24);
         vec3 sPos2=eye+ray*mix(a,b,.58);
         float wisps=mix(fbm2((sPos1.xz-driftUV)*.22+sPos1.y*.50),
                         fbm2((sPos2.xz-driftUV*1.15)*.16+sPos2.y*.38),.48);
         // Crisp forward-scattered shafts breaking cleanly around shadowed traffic & treeline.
         float cosT=clamp(dot(ray,vec3(car.z,0.,-car.w)),-1.,1.);
         float phase=.62+1.45*hgPhase(cosT,.70)+.36*hgPhase(-cosT,.45);
         float strength=(headlights==2?.0018:.00115)+.0024*wisps*wisps;
         mist+=whiteLED*min(.23,sum*(b-a)*strength*phase);
       }
     }
   }
 }

 // 2. Player rear OLED taillight & exhaust backfire volumetric haze.
 if(headlights>0 || brake>.01 || reverseLamp.w>.5 || pop>.02){
   vec2 ends=(vec2(rearLamp.z,-14.)-o.z)/dz;
   float a=max(0.,min(ends.x,ends.y)),b=min(dist,max(ends.x,ends.y));
   if(b>a+.05){
     vec3 qMid=o+d*mix(a,b,.5);
     if(abs(qMid.x)<3.8 && qMid.y>-0.6 && qMid.y<3.0){
       float j=ign(gl_FragCoord.xy+17.3)-.5;
       for(int i=0;i<4;i++){
         float u=clamp((float(i)+.5+j)*.25,.02,.98);
         vec3 q=o+d*mix(a,b,u);
         float z=-q.z+rearLamp.z;
         float glow=exp(-sq((abs(q.x)-rearLamp.x)/(.15+.34*z))-sq((q.y-rearLamp.y)/(.13+.28*z))-.32*z);
         mist+=whiteLED*backupPower(q)*.0032*(b-a);
         mist+=redLED*glow*((headlights>0?.0062:0.)+.022*brake)*(b-a);
       }
       if(pop>.02){
         vec3 plume=flashOutlet-vec3(0.,0.,.12);
         float tPop=clamp(dot(plume-o,d)/max(dot(d,d),.0001),a,b);
         vec3 qp=o+d*tPop;
         float pDist2=dot(qp-plume,qp-plume);
         mist+=vec3(1.,.34,.06)*pop*.28*exp(-pDist2*1.3);
       }
     }
   }
 }

 // 3. Fast O(1) analytical volumetric headlight & always-on taillight haze for nearby traffic cars.
 if(trafficCount>0 && dist>3.){
   vec3 beforeTraffic=mist;
   int maxT=min(trafficCount,8);
   for(int i=0;i<maxT;i++){
     vec4 tc=trafficPose[i];
     vec3 carFwd=vec3(tc.z,0.,-tc.w);
     vec3 hCenter=vec3(tc.x,0.72,tc.y)+carFwd*4.2;
     vec3 toH=hCenter-eye;
     float tH=dot(toH,ray);
     if(tH>0. && tH<dist+5.){
       float tHc=min(tH,dist);
       vec3 closestH=eye+ray*tHc-hCenter;
       float dH2=dot(closestH,closestH);
       if(dH2<56.){
         vec3 carRight=vec3(tc.w,0.,tc.z);
         float along=dot(closestH,carFwd);
         float across=dot(closestH,carRight);
         float cone=exp(-sq(across/2.3)-sq(closestH.y/1.25)-sq(along/5.2));
         float atten=exp(-tHc*.012)/(1.+.0012*tHc*tHc);
         float fwdBias=.55+1.05*pow(max(0.,dot(-ray,carFwd)),2.6);
         mist+=vec3(.80,.92,1.)*cone*atten*fwdBias*.072;
       }
     }
     vec3 rCenter=vec3(tc.x,0.82,tc.y)-carFwd*2.4;
     vec3 toR=rCenter-eye;
     float tR=dot(toR,ray);
     if(tR>0. && tR<dist+4.){
       float tRc=min(tR,dist);
       vec3 closestR=eye+ray*tRc-rCenter;
       float dR2=dot(closestR,closestR);
       if(dR2<20.){
         float halo=exp(-dR2*.30)*exp(-tRc*.012)/(1.+.0014*tRc*tRc);
         float backBias=.65+.95*pow(max(0.,dot(ray,carFwd)),2.0);
         mist+=vec3(1.,.022,.005)*halo*backBias*(.028+.082*trafficBrake[i]);
       }
     }
   }
   mist=mix(beforeTraffic,mist,smoothstep(3.,6.,dist));
 }

 // Lamp illumination is applied to surfaces and rain, never to the camera ray.
 return mist;
}
vec3 flashMist(vec3 ray,float distanceToSurface){
 if(storm.z<=.008 || pass==2)return vec3(0.);
 float forward=max(0.,dot(ray.xz,storm.xy));
 float halo=pow(forward,8.)*exp(-sq((ray.y-.16)*2.6));
 // Crepuscular volumetric light shafts fanning through storm clouds & treeline during lightning.
 float az=atan(ray.x,-ray.z);
 float shaftPat=.55+.45*sin(az*19.+storm.w*4.1)*cos(az*11.-ray.y*5.5);
 float shafts=pow(forward,4.5)*exp(-sq((ray.y-.18)*2.2))*shaftPat;
 vec2 at=eye.xz+ray.xz*min(42.,distanceToSurface*.48);
 float vapor=fbm2(at*.058-vec2(windTravel*.026,time*.014));
 float distFade=smoothstep(4.,45.,distanceToSurface);
 return vec3(.58,.76,1.)*storm.z*(.18+.48*halo+.36*shafts*distFade)*(.70+.55*vapor);
}
vec3 atmosphere(vec3 color,vec3 ray,float distanceToSurface){
 float h=max(0.,eye.y);
 float dh=max(0.,pos.y)-h;
 // Deep nocturnal height-stratified atmospheric depth: crystal-clear near rain air,
 // rich moody indigo-slate mist on the distant horizon with ZERO milky white haze.
 float slope=dh*.052;
 float path=exp(-.052*h)*(abs(slope)<.005?1.:(1.-exp(-slope))/slope);
 float nearFade=smoothstep(18.,72.,distanceToSurface);
 float depth=distanceToSurface*(.0026+path*.0048)*mix(.08,1.,nearFade);
 float mistNoise=.5;
 float groundBank=0.;
 if(pass==0){
     if(nearFade>.01){
         vec2 sampleAt=eye.xz+ray.xz*min(64.,distanceToSurface*.48);
         mistNoise=fbm2(sampleAt*.024+vec2(windTravel*.022,time*.010));
         depth+=nearFade*path*min(135.,distanceToSurface)*.0022*mistNoise;
     }
     if(pos.y<10. && distanceToSurface>12.){
         float lowLayer=exp(-max(0.,pos.y)*.48)*smoothstep(12.,58.,distanceToSurface);
         groundBank=lowLayer*smoothstep(.34,.82,fbm2(pos.xz*.030-vec2(windTravel*.034,time*.014)));
         depth+=groundBank*.22;
     }
 }
 float transmission=exp(-depth);
 // Deep midnight-indigo horizon with subtle creeping ground-mist depth (no bright gray washout).
 float horizonGlow=exp(-abs(ray.y)*5.8);
 vec3 base=mix(vec3(.010,.016,.028),vec3(.026,.039,.059),horizonGlow);
 base+=vec3(.010,.016,.026)*groundBank*(.55+.45*mistNoise);
 base+=vec3(.004,.003,.0015)*smoothstep(.1,.93,-ray.x);
 if(headlights>0 && pass==0){
     float aheadAlign=pow(max(0.,dot(ray.xz,vec2(car.z,-car.w))),headlights==2?5.5:3.8);
     float lowBand=exp(-sq((ray.y+.02)*6.8));
     base+=whiteLED*aheadAlign*lowBand*(headlights==2?.016:.009)*(.75+.50*mistNoise);
 }
 base+=flashMist(ray,distanceToSurface);
 vec3 result=mix(base,color,transmission);
 result+=scatter(ray,distanceToSurface);
 return result;
}
void main(){
 vec3 view=pos-eye;
 float dist=length(view);
 vec3 dir=view/dist;
 if(kind==9){
 // In the inverted planar road reflection pass, negative dir.y is below the road horizon and never sampled.
 if(pass==1 && dir.y<-.04)discard;
 // Volumetric dynamic multi-altitude storm sky: fast low rain-scud + towering sculpted thunderheads
 // + high moonlit cirrus + real occluded lunar disc & distant cloud-to-cloud sheet lightning!
 float az=atan(dir.x,-dir.z)*.15915494+.5;
 float altitude=asin(clamp(dir.y,0.,1.))*.63661977;
 float u=az+.267+windTravel*.00038;
 float v=.804*(1.-pow(max(0.,dir.y),.79));
 float heavy=textureLod(stormMap,vec2(u,max(.002,v)),pass==2?1.5:0.).r;
 float high=textureLod(skyLayers,vec2(az+.42+windTravel*.00016,.80*(1.-altitude)+.002),.35).g;
 // Curved perspective cloud shell so massive thunderheads loom overhead and foreshorten naturally.
 vec2 drift=vec2(windTravel*.00072,time*.00078);
 vec2 fastDrift=vec2(windTravel*.00155,time*.00120);
 vec2 boil=vec2(time*.00135,-time*.00105);
 vec2 origin=eye.xz*.00028-drift;
 float domeY=max(.10,dir.y+.11+.06*(1.-max(0.,dir.y)));
 vec2 path=dir.xz/domeY;
 float scud=textureLod(stormMap,vec2(az-.18+windTravel*.00095,.13+.81*v),1.).r;
 // Moon peeking through high storm breaks: casts crisp silver-lining rims on cloud canyons!
 vec3 moonDir=normalize(vec3(-.38,.56,-.73));
 float cosMoon=clamp(dot(dir,moonDir),-1.,1.);
 float hgFwd=hgPhase(cosMoon,.68);
 float hgBack=hgPhase(cosMoon,-.24);
 float phase=mix(hgBack,hgFwd,.74);
 vec2 moonStep=moonDir.xz/max(.32,moonDir.y)*.12;
 // Lightning channel positions + subtle living distant sheet-lightning deep inside thunderheads.
 vec2 core=origin+storm.xy*.99;
 vec2 branch=core+vec2(-storm.y,storm.x)*sign(storm.w)*.26;
 float discharge=storm.z*storm.z;
 float sheetPulse=pow(max(0.,sin(time*.73)*sin(time*2.31+1.4)*sin(time*5.17)),6.)*.42;
 vec2 sheetCell=origin+vec2(.85*sin(floor(time*.35)*3.7),.85*cos(floor(time*.35)*2.9));

 float optical=0.,directScatter=0.,ambientScatter=0.,internalFlash=0.,sheetGlow=0.;
 // IGN-dithered multi-altitude volumetric march (full 10-layer detail in main pass, 2-layer in reflections).
 int layers=pass==0?(extremeGfx<0?7:10):2;
 float jitter=pass==0?(ign(gl_FragCoord.xy)-.5):0.;
 for(int i=0;i<layers;i++){
    float h=clamp((float(i)+.5+jitter*.65)/float(layers),.03,.97);
    vec2 p=origin+path*(.30+.78*h);
    vec2 pw=p;
    if(pass==0){
       vec2 warp=vec2(noise2(p*2.3+boil),noise2(p*2.3-boil*1.1+vec2(5.2,1.3)))-.5;
       pw+=warp*(.24+.08*h);
    }
    // Lower layers carry fast-moving dark rain scud (skip fbm2 completely on upper layers h >= 0.38!).
    float lowScud=(pass==0 && h<.38)?(1.-smoothstep(.08,.38,h))*smoothstep(.50,.92,fbm2(p*2.6-fastDrift*1.4)):0.;
    float macro=noise2(pw*1.28+drift*.55);
    float detail=pass==0?(fbm2(pw*3.5+boil*.48)+.36*noise2(pw*9.8+drift*3.1+h*2.1)):noise2(pw*3.5+boil*.48);
    float vertProfile=smoothstep(.0,.20,h)*smoothstep(1.,.22,h);
    float billow=macro*.74+detail*.48+.24*scud*(1.-h)+.22*heavy*h;
    float density=smoothstep(.56,1.14,billow*vertProfile+.15*vertProfile)+lowScud*.42;
    if(density>.002){
       float seg=density*(3.8/float(layers));
       // 2-step directional self-shadow toward the moon (near edge + deep storm core) for dramatic 3D relief!
       vec2 ps1=pw+moonStep*(.55+.55*(1.-h));
       float s1=smoothstep(.50,1.10,(noise2(ps1*1.28+drift*.55)*.74+noise2(ps1*3.5+boil*.48)*.48)*smoothstep(.0,.18,h+.16)+.14);
       float s2=s1;
       if(pass==0){
          vec2 ps2=pw+moonStep*(1.35+.85*(1.-h));
          s2=smoothstep(.48,1.08,(noise2(ps2*1.28+drift*.55)*.74+noise2(ps2*3.5+boil*.48)*.48)*smoothstep(.0,.20,h+.22)+.12);
       }
       float shadowDens=s1*.62+s2*.38;
       float beer=exp(-shadowDens*3.4*(1.22-.85*h));
       float powder=1.-exp(-seg*3.6);
       float multiScatter=max(beer,exp(-shadowDens*.55)*.24)*(.28+.72*powder);
       float stepTrans=exp(-optical);
       float absorb=1.-exp(-seg);
       directScatter+=stepTrans*absorb*multiScatter*(.28+1.35*h)*(1.-.55*lowScud);
       // Dark ink-blue storm underbellies transitioning to moonlit upper cloud ridges.
       ambientScatter+=stepTrans*absorb*(.04+.96*pow(h,1.35))*(1.-.72*shadowDens)*(1.-.45*lowScud);
       if(sheetPulse>.01 && pass==0){
          float sd2=dot(p-sheetCell,p-sheetCell);
          sheetGlow+=stepTrans*absorb*sheetPulse/(1.+sd2*14.)*(.4+.6*powder);
       }
       if(storm.z>0. && pass!=2){
          vec3 d=vec3(p-core,(h-.42)*.45);
          vec3 b=vec3(p-branch,(h-.67)*.53);
          float radius2=dot(d,d);
          float energy=(.62+.74*discharge)/(1.+radius2*22.)+.62/(1.+dot(b,b)*36.);
          float blocker=noise2(mix(p,core,.45)*3.2)+.32*scud;
          float attenuation=exp(-sqrt(radius2)*blocker*2.8);
          internalFlash+=stepTrans*absorb*energy*attenuation*(.62+.62*powder);
       }
       optical+=seg;
       if(optical>5.5)break;
    }
 }
 float trans=exp(-optical);
 float upper=smoothstep(.12,.64,.56*heavy+.54*high);
 float coverage=1.-trans*(1.-upper);
 float cloud=clamp(.48*heavy+.30*high+.22*scud,0.,1.);
 // Deep midnight zenith + real occluded moon disc & ice-crystal atmospheric corona peeking through breaks!
 vec3 zenithSky=mix(vec3(.012,.020,.040),vec3(.036,.056,.092)+vec3(.16,.23,.34)*cloud*cloud,upper);
 float moonDisc=smoothstep(.9993,.99985,cosMoon);
 float moonHalo=pow(max(0.,cosMoon),22.)*.42+pow(max(0.,cosMoon),5.5)*.14;
 zenithSky+=vec3(.78,.88,1.)*(moonDisc*2.4+moonHalo*(1.-.35*upper));
 // High-contrast sculpted 3D storm clouds: brooding dark bases + crisp silver-blue moonlit edges!
 vec3 darkBase=vec3(.006,.010,.019);
 vec3 cloudAmbient=vec3(.085,.130,.205)*ambientScatter;
 vec3 cloudSilver=vec3(.56,.74,1.02)*directScatter*(.42+1.35*phase);
 vec3 cloudSheet=vec3(.34,.56,.92)*sheetGlow*1.65;
 vec3 sky=zenithSky*trans+darkBase*(1.-trans)+cloudAmbient+cloudSilver+cloudSheet;
 vec2 stars=textureLod(skyLayers,vec2(az,clamp(1.-altitude,.002,.998)),pass==2?1.3:.15).rb;
 float clearAir=(1.-smoothstep(.06,.62,coverage))*smoothstep(.05,.30,dir.y);
 sky+=(stars.r*vec3(.82,.90,1.)+stars.g*vec3(.26,.025,-.24))*clearAir*(1.-storm.z);
 float reflectedArc=0.;
 // Seamless deep-midnight horizon blend matching atmosphere() and car.fs.
 float horizonSky=exp(-abs(dir.y)*5.8);
 vec3 horizonHaze=mix(vec3(.010,.016,.028),vec3(.026,.039,.059),horizonSky);
 sky=mix(horizonHaze+flashMist(dir,120.),sky,smoothstep(.0,.072,dir.y));
 if(storm.z>0. && pass!=2){
   float across=dot(dir.xz,vec2(-storm.y,storm.x));
   float front=smoothstep(.62,.95,dot(dir.xz,storm.xy));
   float arc=boltRadiance(dir,pass==1?1.55:.68);
   reflectedArc=clamp(arc*1.6,0.,1.);
   float glow=exp(-sq(across*3.1)-sq((dir.y-.31)*3.6))*front;
   vec3 cloudLight=vec3(.39,.64,1.)*(internalFlash*2.95+.32*glow*upper*trans);
   // Wider blue corona follows the actual forks, even on return strokes.
   float halo=boltRadiance(dir,3.8);
   vec3 boltLight=(vec3(.68,.89,1.)*arc*4.9+vec3(.076,.32,1.)*halo*2.65)*(.85+.15*trans);
   sky+=storm.z*(cloudLight*.84+vec3(.05,.07,.12)*coverage)+boltLight;
 }
 vec3 skyOut=sky+scatter(dir,dist);
 finalColor=vec4(skyOut,pass==1?1.-reflectedArc:1.);return;
 }
 if(pass==1&&pos.y<0.)discard;
 vec2 delta=pos.xz-car.xy;
 vec2 rel=vec2(dot(delta,car.wz),dot(delta,vec2(car.z,-car.w)));
 vec3 c=albedo;
 if(kind>=25){
   // Compute derivatives before foliage discard and divergent light branches.
   vec3 plane=cross(dFdx(pos),dFdy(pos));
   vec3 faceN=plane*inversesqrt(max(dot(plane,plane),1e-20));
   // Seamless pop-free blue-noise distance dissolve for fine grass/ferns and far horizon forest edge.
   if(pass==0){
     if(kind==28||kind>=29){
       float dMax=max(45.,fadeLimits.y);
       if(dist>dMax)discard;
       float fadeOut=smoothstep(dMax*.62,dMax,dist);
       if(fadeOut>0. && ign(gl_FragCoord.xy)<fadeOut)discard;
     }else if(kind!=27){
       float tMax=max(120.,fadeLimits.x);
       float edgeFade=smoothstep(tMax-min(140.,tMax*.30),tMax-8.,dist);
       if(edgeFade>.99 || (edgeFade>0. && ign(gl_FragCoord.xy)<edgeFade))discard;
     }
   }
   vec3 surface;
   float wetGlint=0.;
   if(kind==25||kind==28){
     vec4 branch=texture(texture0,vec2(uv.x,(uv.y+float(kind==28))*.5),mix(-.93,-.24,smoothstep(48.,155.,dist)));
     if(branch.a<mix(.565,.29,smoothstep(14.,85.,dist)))discard;
     // Fine wet-needle color micro-variation and raindrop specular glint.
     float microVar=pass==0?(.90+.20*noise2(pos.xz*2.3+pos.y*1.7)):1.;
     surface=branch.rgb*albedo*vec3(.96,1.02,1.05)*microVar;
     if(kind==25){
       float end=1.-fract(uv.y*2.);
       surface*=.50+end*.98;
     }
     wetGlint=pow(1.-abs(dot(faceN,dir)),2.6)*.22;
   }else if(kind==30){
     float tip=1.-uv.y;
     surface=albedo*mix(vec3(.12,.17,.09),vec3(.91,.89,.62),tip);
   }else if(kind==29){
     // O(1) 3-neighbor analytical 10-blade wild roadside turf grass (3.5x faster than 10-loop, identical fine blades).
     float hFromRoot=clamp(1.-uv.y,0.,1.);
     float bladeAlpha=0.;
     float bladeShade=1.;
     int baseCell=int(floor(uv.x*10.));
     float edgeAA=clamp(fwidth(uv.x)*.47,.003,.034);
     for(int o=-1;o<=1;o++){
       int ci=baseCell+o;
       if(ci<0||ci>9)continue;
       float fi=float(ci);
       float r1=hash(vec2(fi+1.3,albedo.r*37.1));
       float r2=hash(vec2(fi+7.1,albedo.g*53.7));
       float r3=hash(vec2(fi+3.7,albedo.b*29.3));
       float cx=(fi+.5)*.1+(r1-.5)*.064;
       float maxH=.34+.64*r2;
       float lean=(r3-.5)*.38;
       float xAt=cx+lean*hFromRoot*hFromRoot;
       float tH=clamp(hFromRoot/maxH,0.,1.);
       float halfW=mix(.016,.001,tH*sqrt(max(.001,tH)));
       float inside=(1.-smoothstep(halfW*.45,halfW+edgeAA,abs(uv.x-xAt)))*step(hFromRoot,maxH);
       if(inside>bladeAlpha){
         bladeAlpha=inside;
         bladeShade=.68+.40*r1;
       }
     }
     if(bladeAlpha<.46)discard;
     float rootAO=mix(.22,1.02,hFromRoot);
     vec3 tipTint=mix(vec3(.52,.62,.42),vec3(.88,.96,.68),hFromRoot);
     surface=albedo*tipTint*rootAO*bladeShade;
     wetGlint=hFromRoot*hFromRoot*.24;
   }else if(kind==26){
     vec3 barkTex=texture(barkMap,uv).rgb;
     float furrow=.54+1.27*smoothstep(.22,.57,barkTex.r);
     furrow*=.71+.58*fbm2(uv*vec2(53.,4.));
     surface=barkTex*albedo*furrow;
   }else{
     // Rich dark damp forest floor blending mossy grass turf into pine-needle soil.
     vec3 soilTex=texture(soilMap,pos.xz*.34).rgb;
     if(pass==0){
       float mossMask=smoothstep(.30,.72,fbm2(pos.xz*.24)+.24*noise2(pos.xz*1.6));
       float fineBlade=.75+.40*noise2(pos.xz*6.8);
       vec3 mossCol=vec3(.16,.24,.12)*fineBlade;
       surface=mix(soilTex*vec3(.62,.70,.58),mossCol,mossMask*.74);
     }else{
       surface=soilTex*vec3(.42,.52,.36);
     }
   }
   vec2 radial=vec2(235.,clamp(pos.z,-1650.,150.))-pos.xz;
   float offset=235.-length(radial);
   float canopy=smoothstep(.1,22.,pos.y);
   // Realistic deep nocturnal forest ambient lighting (no washed-out bright daytime-like trees).
   vec3 skyLight=vec3(.028,.044,.068)*(.48+.72*canopy);
   float shade=.46+.54*smoothstep(.2,4.5,pos.y);
   float fringe=exp(-max(0.,abs(offset)-12.)*.26);
   vec3 light=skyLight*shade+vec3(.032,.050,.076)*wetGlint;
   // Recess the soil behind the beam rail and darken the contact area.
   if(kind==27)light*=.40+.46*noise2(pos.xz*.81);
   bool isFoliage=(kind==25||kind==28||kind>=29);
   if(pass!=2 && headlights>0 && rel.y>frontLamp.z && rel.y<reach() && pos.y<(headlights==2?13.:4.5)){
      vec3 axis;
      vec3 spill=beamAt(receiver(rel),-1.,axis);
      spill+=beamAt(receiver(rel),1.,axis);
      float incidence=.46+.54*abs(dot(faceN,axis));
      // Translucent subsurface scattering through wet fir needles, ferns & fine roadside grass blades.
      float sss=isFoliage?pow(max(0.,dot(dir,-axis)),2.4)*(kind>=29?.55:.46):0.;
      float wetSpec=isFoliage?pow(max(0.,dot(reflect(dir,faceN),axis)),16.)*wetGlint*1.1:0.;
      light+=spill*fringe*(incidence*(kind==27?.065:(kind>=29?.48:.40))+sss*vec3(.48,.78,.36)+wetSpec);
   }
   if(pass!=2 && rel.y< -2. && rel.y> -20.){
      vec3 rSpill=rearSpill(receiver(rel))*fringe;
      float rSss=isFoliage?.32:0.;
      light+=rSpill*(1.3+rSss);
   }
   // Overhead Bob streetlights & glowing gantries illuminate wet roadside foliage & tree silhouettes!
   if(pass!=2 && lampCount>0){
     for(int i=0;i<lampCount;i++){
       vec3 dL=lampPos[i].xyz-pos;
       float spread=max(4.,lampPos[i].w);
       float d2=dot(dL,dL);
       if(d2>spread*spread*5.5)continue;
       float atten=exp(-dot(dL.xz,dL.xz)/(spread*spread*1.4))/(1.+d2*.008);
       vec3 L=dL*inversesqrt(max(.01,d2));
       light+=lampCol[i]*atten*(.28+.48*abs(dot(faceN,L)))*(kind==27?.18:.55);
     }
   }
   // Storm lightning illuminates the wet conifer canopy with crisp natural contrast (not overblown mint).
   float stormSss=storm.z>0. && isFoliage?pow(max(0.,dot(dir,normalize(vec3(storm.x,.42,storm.y)))),3.)*.36:0.;
   light+=vec3(.56,.74,.98)*storm.z*(.36+.78*canopy+stormSss);
   c=aces(surface*light*1.12);
   // Unified smooth height-stratified atmosphere & volumetric shafts so treeline merges seamlessly into road mist.
   finalColor=vec4(atmosphere(c,dir,dist),1.);return;
 }
 if(kind==7){
   vec4 steel=texture(texture0,uv*vec2(.83,1.32));
   vec3 n=normalize(cross(dFdx(pos),dFdy(pos)));
   vec3 tangent=normalize(vec3(n.z,0.,-n.x)+vec3(.0001,0.,0.));
   n=normalize(n+.46*((steel.b-.5)*tangent+(steel.a-.5)*cross(n,tangent)));
   float roughness=clamp(.13+.67*steel.g,.24,.72);
   vec3 metal=vec3(.79,.86,.94)*(.17+.72*steel.r);
   vec3 lit=metal*vec3(.022,.034,.052)*(.66+.34*n.y);
   if(headlights>0&&rel.y>frontLamp.z){
     for(int j=-1;j<=1;j+=2){
       vec3 l;
       vec3 power=beamAt(receiver(rel),float(j),l);
       lit+=power*(metal*.24*max(.02,dot(n,l))+min(.33,specular(n,-dir,l,roughness,.32)));
     }
   }
   if(rel.y< -2.)lit+=metal*rearSpill(receiver(rel))*.74;
   // Overhead Bob streetlights & gantries gleam across wet galvanized steel guardrails!
   if(lampCount>0){
     for(int i=0;i<lampCount;i++){
       vec3 dL=lampPos[i].xyz-pos;
       float spread=max(4.,lampPos[i].w);
       float r2=dot(dL.xz,dL.xz);
       if(r2>spread*spread*4.5)continue;
       vec3 L=normalize(dL);
       float atten=exp(-r2/(spread*spread*1.2))*smoothstep(.1,.7,L.y);
       lit+=lampCol[i]*atten*(metal*.32*max(.08,dot(n,L))+min(.42,specular(n,-dir,L,roughness,.35)));
     }
   }
   if(sparkCount>0 && pass!=2){
     for(int i=0;i<sparkCount;i++){
       vec3 d=sparkLights[i].xyz-pos;
       float d2=dot(d,d);
       if(d2>9.)continue;
       vec3 l=d*inversesqrt(max(.0001,d2));
       float energy=sparkLights[i].w*(1.-smoothstep(1.,9.,d2))/(.17+d2);
       float glint=pow(max(0.,dot(reflect(dir,n),l)),mix(90.,9.,roughness));
       lit+=sparkTint*energy*(metal*(.065+.24*max(0.,dot(n,l)))+.66*glint);
     }
   }
   float joint=abs(mod(uv.x+2.487,4.974)-2.487);
   float aa=clamp(fwidth(uv.x),.001,.06);
   float stud=length(vec2(joint-.058,abs(uv.y-.547)-.117));
   lit*=.52+.48*smoothstep(.002,.009+aa,joint);
   lit+=lit*.63*(1.-smoothstep(.012,.017+aa,stud))*(1.-smoothstep(10.,26.,dist));
   // Wet galvanized steel Fresnel rim catching storm skylight along rail crests.
   float railRim=pow(1.-clamp(dot(n,-dir),0.,1.),4.2)*smoothstep(-.1,.8,n.y);
   lit+=vec3(.12,.18,.28)*railRim*(.32+.95*storm.z);
   c=aces(lit*1.18);
 }
 if(kind==21){
   vec2 edge=abs(uv-.5);
   float rim=length(max(edge-vec2(.29,.26),0.));
   if(rim>.224)discard;
   float lens=1.-smoothstep(.13,.17,rim);
   float prism=.9+.1*cos(uv.x*71.)*cos(uv.y*54.)*(1.-smoothstep(2.,10.,dist));
   vec3 l;
   float retro=headlights>0?1.-exp(-beamAt(receiver(rel),rel.x<0.?-1.:1.,l).b*1.6):0.;
   c=mix(vec3(.064,.071,.078),albedo*prism*(.14+1.05*retro),lens);
 }
 if(kind==5){
   vec3 l;
   float returnBeam=headlights>0?1.-exp(-beamAt(receiver(rel),rel.x<0.?-1.:1.,l).b*2.):0.;
   if(kind==5)c=abs(uv.x-.64+.76*abs(uv.y-.5))<.17?vec3(.96,.22,.04):vec3(.73,.76,.7);
   c*=.19+.89*returnBeam;
 }
 if(kind==6)c=asphalt(dist,rel);
 if(kind==1){
 float noise=hash(floor(pos.xz*41.)+floor(pos.y*65.));
 vec3 wallN=normalize(cross(dFdx(pos),dFdy(pos)));
 c*=vec3(.118,.163,.232)*(.72+.28*wallN.y)+.009*noise;
 if(headlights>0&&rel.y>frontLamp.z&&rel.y<reach()){
   vec3 q=receiver(rel);
   vec3 L;
   for(int j=-1;j<=1;j+=2){
      vec3 beam=beamAt(q,float(j),L);
      c+=albedo*(1.-exp(-beam*(.13+.37*max(0.,dot(wallN,L)))));
   }
 }
 if(rel.y< -2.1){
   c+=rearSpill(receiver(rel))*.36;
 }
 }
 if(storm.z>0. && pass!=2 && kind!=6 && kind!=3){
    vec3 n=normalize(cross(dFdx(pos),dFdy(pos)));
    float nl=max(0.,dot(n,normalize(vec3(storm.x,.64,storm.y))));
    c+=vec3(.218,.27,.38)*storm.z*(.14+nl*canopyLight(pos));
 }
 finalColor=vec4(atmosphere(c,dir,dist),1.);
}



