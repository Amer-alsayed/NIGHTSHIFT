#version 300 es
precision highp float;
precision highp int;
precision highp sampler2D;
in vec3 world,N,local;
in vec2 uv,shadowUV,normalUV;
in vec3 rest,restNormal;
in float openness;
in vec3 rimCoord;
flat in int onWheel;
uniform sampler2D grainMap,panel,leatherMap;
uniform vec4 screens[2];

// Blended projection in the original mesh frame stays attached to rotating
// rims and panels, even on meshes with no useful texture coordinates.
vec4 grain(vec3 p){
    vec3 w=restNormal*restNormal;
    w*=w;
    w/=max(.0001,w.x+w.y+w.z);
    return w.x*texture(grainMap,p.zy)+w.y*texture(grainMap,p.xz)
         + w.z*texture(grainMap,p.xy)-.5;
}
float ribs(float phase){
    return sin(phase)*(1.-smoothstep(1.,3.14,fwidth(phase)));
}
uniform sampler2D texture0,field,irradiance,shadowMap;
uniform vec4 colDiffuse;
// Imported cars store visibility per vertex, freeing this slot for
// tangent normal XY, perceptual roughness and metalness.
uniform sampler2D visibilityMap;
uniform vec4 sourcePBR;
uniform vec3 frontLamp,rearLamp;
uniform vec4 reverseLamp;
uniform vec3 eye,sun;
uniform vec4 storm;
uniform sampler2D boltMap;
uniform float forkLight;
uniform int sparkCount;
uniform int lampCount;
uniform vec4 lampPos[8];
uniform vec3 lampCol[8];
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

uniform int night,headlights;
uniform mat4 matModel;
uniform vec4 motion;
uniform vec3 paintColor,paintSettings; // sRGB, then reflection / matte / metallic
uniform float rainTime,faceScale;
uniform vec3 probeCenter;
uniform vec2 faceShift[6];
uniform float paintMotion;
uniform int part,tintOnly,cabin,carIndex,replaceWheel;
uniform float braking,engineRPM;

// Pixel coordinates in the imported 1024-square atlas, Y increasing up.
// Trace the twin gauge bands through the printed 0,2,4,6,8 tick positions.
vec3 cluster(vec2 p,vec3 original){
    vec2 pos=(p-vec2(376.,735.))/vec2(250.,150.);
    if(pos.x>0. && pos.x<1. && pos.y>0. && pos.y<1. && abs(p.y-811.)>5.)
        return textureLod(panel,vec2(.5*pos.x,.375+.625*pos.y),0.).rgb;
    float y=p.y;
    float curve=y<845.?209.-.00255*(845.-y)*(845.-y):
                         209.-.00375*(y-845.)*(y-845.);
    float band=abs(abs(p.x-496.)-curve);
    float width=max(1.,fwidth(y));
    float mask=(1.-smoothstep(10.,14.,band))*smoothstep(712.,720.,y)*(1.-smoothstep(956.,965.,y));
    // Suppress the baked idle marker before drawing the live sweep.
    if(y>726. && y<749. && band<15. && original.r>original.g*1.55)
        original=vec3(.10,.12,.15);
    float rev=clamp(engineRPM*.001,0.,8.);
    float tip=rev<2.?719.+29.*rev:rev<4.?777.+34.*(rev-2.):
              rev<6.?845.+31.5*(rev-4.):908.+27.*(rev-6.);
    float fill=1.-smoothstep(tip-width*.5,tip+width*.5,y);
    vec3 lit=mix(vec3(.18,.32,.53),vec3(.92,.04,.055),smoothstep(890.,922.,y));
    vec3 layer=mix(original,max(original,lit),.85*fill);
    float needle=1.-smoothstep(2.,3.+width*.55,abs(y-tip));
    return mix(original,mix(layer,vec3(1.,.045,.055),needle),mask);
}
out vec4 finalColor;

vec2 latlong(vec3 d){
    // Align the captured sky's bright side with the directional light.
    return vec2(atan(d.z,d.x)*.15915494+.128,clamp(acos(clamp(d.y,-1.,1.))*.31830989,.016,.984));
}
vec3 probe(vec3 d,float lod){
    if(night==1){
        // Reproject nearby pavement from the shaded panel to the capture origin.
        float reach=min(27.,max(.08,world.y)/max(.001,-d.y));
        d=normalize(world-probeCenter+reach*d);
        // Sample from the actual capture origin. Fade the correction near
        // shared borders and overhead sky where a finite depth is misleading.
        vec3 a=abs(d);
        int index=a.x>=max(a.y,a.z)?(d.x>0.?0:1):a.z>=a.y?(d.z>0.?2:3):(d.y>0.?4:5);
        vec2 travel=faceShift[index];
        float major=max(a.x,max(a.y,a.z));
        float second=max(min(a.x,a.y),min(max(a.x,a.y),a.z));
        float correction=smoothstep(0.,.18,major-second)*(1.-smoothstep(.24,.85,d.y));
        d.xz+=travel*(correction/max(12.,reach));
        a=abs(d);
        vec2 face;vec2 coord;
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
        // The Browser atlas has half the linear resolution of Extreme.
        // Offset part of that mip difference, retaining filtering on clearcoat.
        float atlasWidth=float(textureSize(field,0).x);
        float level=clamp(lod*.72,.15,5.);
        if(atlasWidth==1152.)level-=min(.72,max(0.,level-.15)*.55);
        level+=.40*paintMotion*max(0.,1.-level*.25);
        float margin=exp2(ceil(level))*1.5/atlasWidth;
        vec2 st=(face+clamp(coord*(.5/faceScale)+.5,margin,1.-margin))/vec2(3,2);
        vec3 sampleColor=textureLod(field,st,level).rgb;
        vec3 lin=sampleColor*sampleColor*1.65;
        // Restore true HDR specular punch on bright lights (passing traffic beams/taillights,
        // wet road glints, sky breaks) without lifting dark night areas.
        float peak=max(sampleColor.r,max(sampleColor.g,sampleColor.b));
        float hdrBoost=1.+1.85*smoothstep(.50,.95,peak)*(1.-clamp(level*.18,0.,.75));
        return lin*hdrBoost;
    }
    vec3 s=textureLod(field,latlong(d),lod).rgb;
    vec3 hdr=6.*s*s;
    return hdr/(1.+hdr*.44);
}
float visibility(float nl){
    float lit=0.;
    float receiver=local.y+.016+.026*(1.-nl);
    for(int x=-1;x<=1;x++)
        for(int y=-1;y<=1;y++){
            float h=textureLod(shadowMap,shadowUV+vec2(x,y)/1024.,0.).r*2.;
            lit+=smoothstep(h-.01,h+.01,receiver);
        }
    return lit/9.;
}
float fifth(float a){return a*a*a*a*a;}
float ggx(float nh,float nv,float nl,float rough){
    float a=rough*rough, a2=a*a;
    float d=nh*nh*(a2-1.)+1.;
    float k=a*.5;
    float g=mix(nv,1.,k)*mix(nl,1.,k);
    return a2/max(4.*d*d*g,.000001);
}
vec3 display(vec3 c){
    // Soft highlight shoulder, followed by display encoding.
    c=max(c,vec3(0.));
    return pow(clamp(c*(2.51*c+.03)/(c*(2.43*c+.59)+.14),0.,1.),vec3(.45455));
}
uniform sampler2D throughGlass,waterHeight;
uniform vec4 wipe; // sweep phase, frequency, crosswind, road speed
uniform sampler2D waterLeft,waterRight,waterRear;
uniform sampler2D paintHeight;
// Blade, sprung lift arm, coupler and rubber lip in the same coordinates
// as the moving water boundary. Coverage and material highlight are separate.
vec2 wiperProfile(vec2 p){
    float theta=.105+1.41*(1.-cos(wipe.x*6.2831853));
    vec2 axis=vec2(cos(theta),sin(theta));
    vec2 v=p-vec2(-.043,-.032);
    float x=dot(v,axis),y=dot(v,vec2(-axis.y,axis.x));
    float aa=clamp(fwidth(y)*.67,.0006,.003);
    float curve=.004*sin(clamp((x-.155)/.545,0.,1.)*3.14159);
    float rubber=abs(y+curve)-.004;
    float spine=abs(y-.005+curve)-(.003+.003*(1.-smoothstep(.06,.27,abs(x-.425))));
    float tip=max(.155-x,x-.700);
    float edge=max(tip,min(rubber,spine));
    float offset=.023*sin(clamp(x/.426,0.,1.)*3.14159);
    float arm=max(max(-x,x-.43),abs(y-offset)-mix(.010,.004,smoothstep(.04,.38,x)));
    float joint=length(max(abs(vec2(x-.426,y-.006))-vec2(.025,.009),0.))-.004;
    float cover=1.-smoothstep(-aa,aa,min(edge,min(joint,arm)));
    float sheen=(1.-smoothstep(0.,.002+aa,abs(y-offset-.003)))*step(arm,.001);
    sheen+=.76*(1.-smoothstep(0.,aa+.001,abs(spine+.001)))*step(tip,0.);
    sheen+=step(joint,0.)*(.36+1.-smoothstep(.001,.004,length(vec2(x-.426,y-.006))));
    return vec2(cover,sheen);
}
vec4 readWater(sampler2D fieldMap,vec2 millimetres,vec2 paneMm){
    vec2 st=millimetres/paneMm;
    vec4 w=textureLod(fieldMap,st,0.);
    // Continuous RGBA16F liquid metaball field: R=density phi, GB=outward slope, A=wet sheen.
    // Screen-space AA on the metaball isosurface keeps every bead and rivulet razor-sharp!
    float fw=clamp(fwidth(w.r)*1.05,.022,.11);
    float cap=smoothstep(.34-fw,.34+fw,w.r);
    vec2 nxy=normalize(vec3(w.gb,.50+.30*cap)).xy;
    float film=clamp(w.a*.82+smoothstep(.10,.34,w.r)*(1.-cap)*.45,0.,1.);
    return vec4(nxy,cap,film);
}
vec4 glassWater(out vec2 blade,out float film){
    blade=vec2(0.);
    vec4 water;
    if(abs(restNormal.x)>.63){
        vec2 mm=vec2(rest.z-.435,rest.y-.94)*1000.+vec2(928,48);
        if(rest.x<0.)water=readWater(waterLeft,mm,vec2(1856.,480.));
        else water=readWater(waterRight,mm,vec2(1856.,480.));
    }else if(rest.z<0.){
        vec2 p=vec2(rest.x,dot(rest.yz-vec2(1.,-.80),vec2(.47,.883)));
        blade=wiperProfile(p);
        water=readWater(waterHeight,p*1000.+vec2(768,48),vec2(1536.,768.));
    }else{
        vec2 p=vec2(rest.x,dot(rest.yz-vec2(1.09,1.97),vec2(.30,-.954)));
        water=readWater(waterRear,p*1000.+vec2(640,48),vec2(1280.,896.));
    }
    film=water.w;
    return water;
}
// Unfold the body in car space so a bead can move across panel seams.
// The flanks fold outwards and the vertical bumpers extend beyond the deck.
vec2 paintCoord(vec3 p){
    float lateral=smoothstep(.61,.94,abs(p.x));
    float endFold=smoothstep(1.94,2.37,abs(p.z));
    float fall=max(0.,1.02-p.y);
    float u=p.x+sign(p.x)*lateral*fall*(1.-.74*endFold);
    float z=p.z+sign(p.z)*endFold*fall*.32;
    return vec2(1024.,1376.)+500.*vec2(u,z);
}
vec3 wetReflection(vec3 n,vec3 v,vec3 slope,vec3 axis,float footprint){
    vec3 t=normalize(axis-dot(n,axis)*n);
    vec3 b=normalize(cross(n,t));
    vec3 normal=normalize(n+.72*(slope.x*t+slope.y*b));
    vec3 ray=reflect(-v,normal);
    float f=.025+.975*fifth(1.-max(0.,dot(normal,v)));
    vec3 env=probe(ray,clamp(.35+footprint*.22,.35,2.5));
    float flash=pow(max(0.,dot(ray,normalize(vec3(storm.x,.64,storm.y)))),20.);
    return (env+vec3(.022,.036,.058)*max(0.,ray.y))*(.16+1.15*f)+storm.z*(.032+.48*flash)*vec3(.60,.78,1.);
}
vec3 mirrorSample(vec2 origin,vec2 p){
    return textureLod(panel,origin+clamp(p,.005,.995)*vec2(.25,.3125),0.).rgb*vec3(.8,.86,.9);
}
vec3 wingMirror(vec2 origin,vec2 p,vec3 n,vec3 v){
    if(night!=1)return mirrorSample(origin,p);
    // Sample active center of the side liquid metaball simulation; airflow sweeps outboard.
    float outward=-sign(rest.x);
    vec2 mm=vec2(940.,230.)+(p-.5)*vec2(outward*290.,190.);
    vec4 w;
    if(rest.x<0.)w=readWater(waterLeft,mm,vec2(1856.,480.));
    else w=readWater(waterRight,mm,vec2(1856.,480.));
    w.x*=outward;
    vec3 col=mirrorSample(origin,p);
    // Wet rivulet trails softly smear reflected headlights/streetlamps on the mirror.
    if(w.w>.012){
        vec2 tBend=w.xy*vec2(.012,.018)*w.w;
        vec2 sp=vec2(.006,.009);
        vec3 smear=(mirrorSample(origin,p+tBend+sp)+mirrorSample(origin,p+tBend-sp))*.5;
        col=mix(col,smear,clamp(.42*w.w,0.,.46));
    }
    // Clear liquid bead optics on mirror glass: full inverted lens + subtle dispersion.
    if(w.z>.005){
        vec2 invOff=-w.xy*vec2(.062,.088)*(.55+.45*w.z);
        vec3 refr;
        refr.r=mirrorSample(origin,p+invOff*1.06).r;
        refr.g=mirrorSample(origin,p+invOff).g;
        refr.b=mirrorSample(origin,p+invOff*.94).b;
        col=mix(col,refr,w.z);
        float rim=smoothstep(.46,.90,length(w.xy))*w.z;
        float caustic=smoothstep(.16,.78,-w.y)*w.z;
        vec3 axis=mat3(matModel)*vec3(-1.,0.,.344*outward);
        vec3 t=normalize(axis-dot(n,axis)*n);
        vec3 b=normalize(cross(n,t));
        float nz=sqrt(max(.06,1.-dot(w.xy,w.xy)));
        vec3 wn=normalize(n*nz+(w.x*t+w.y*b)*.85);
        float fresnel=.02+.98*fifth(1.-clamp(dot(wn,v),0.,1.));
        vec3 ray=reflect(-v,wn);
        float flash=pow(max(0.,dot(ray,normalize(vec3(storm.x,.64,storm.y)))),22.);
        vec3 envCol=probe(ray,.30)+storm.z*(.08+.85*flash)*vec3(.55,.75,1.);
        vec3 reflDisp=display(envCol*1.15);
        // Stronger double-pass meniscus shadow + colored caustic on mirror backing.
        col*=1.-.62*rim;
        col*=1.+.36*caustic;
        col=mix(col,reflDisp,clamp(fresnel*.82*w.z,0.,.68));
        float glint=pow(max(0.,1.-length(w.xy-vec2(.28,.46))*2.5),9.)*w.z;
        col+=(reflDisp*.55+vec3(.12,.16,.22))*glint*(.65+storm.z*1.7);
    }
    return col;
}
vec4 rainView(){
    vec2 blade;float film;
    vec4 water=glassWater(blade,film);
    vec2 size=vec2(textureSize(throughGlass,0));
    vec2 st=gl_FragCoord.xy/size;
    vec2 aspect=vec2(size.y/size.x,1.);
    vec3 col=textureLod(throughGlass,st,0.).rgb;
    // Wet rivulet trails softly smear bright streetlights without white haze.
    if(film>.012){
        vec2 trailBend=water.xy*aspect*(.0036*film);
        vec2 spread=vec2(1.0,1.25)/size;
        vec3 smear=(textureLod(throughGlass,st+trailBend+spread,0.).rgb
                   +textureLod(throughGlass,st+trailBend-spread,0.).rgb)*.5;
        col=mix(col,smear,clamp(.38*film,0.,.42));
    }
    // Clear transparent convex-lens refraction (IOR 1.333): inverted scene + subtle dispersion.
    if(water.z>.005){
        vec2 invOff=-water.xy*aspect*(.018+.016*water.z);
        vec3 refr;
        refr.r=textureLod(throughGlass,clamp(st+invOff*1.05,vec2(.002),vec2(.998)),0.).r;
        refr.g=textureLod(throughGlass,clamp(st+invOff,vec2(.002),vec2(.998)),0.).g;
        refr.b=textureLod(throughGlass,clamp(st+invOff*.95,vec2(.002),vec2(.998)),0.).b;
        col=mix(col,refr,water.z);
    }
    float nLen=length(water.xy);
    float rim=smoothstep(.50,.92,nLen)*water.z;
    float caustic=smoothstep(.20,.80,-water.y)*water.z;
    // Physical dark meniscus contact edge + colored internal caustic (zero white washout!).
    col*=1.-.58*rim;
    col*=1.+.30*caustic;
    if(water.z>.01){
        vec3 v=normalize(eye-world);
        vec3 n=normalize(N);
        if(dot(n,v)<0.)n=-n;
        vec3 axis=mat3(matModel)*(abs(restNormal.x)>.63?vec3(0,0,1):vec3(1,0,0));
        vec3 t=normalize(axis-dot(n,axis)*n);
        vec3 b=normalize(cross(n,t));
        float nz=sqrt(max(.06,1.-dot(water.xy,water.xy)));
        vec3 wn=normalize(n*nz+(water.x*t+water.y*b)*.85);
        float wnv=clamp(dot(wn,v),0.,1.);
        float fresnel=.02+.98*fifth(1.-wnv);
        vec3 ray=reflect(-v,wn);
        float flash=pow(max(0.,dot(ray,normalize(vec3(storm.x,.64,storm.y)))),22.);
        vec3 envCol=probe(ray,.30)+storm.z*(.08+.85*flash)*vec3(.55,.75,1.);
        vec3 reflDisp=display(envCol*1.15);
        // Energy-conserving Fresnel reflection: clear through center, reflective at grazing rim!
        col=mix(col,reflDisp,clamp(fresnel*.78*water.z,0.,.66));
        // Pinpoint specular sparkle tinted by actual environment lighting.
        float glint=pow(max(0.,1.-length(water.xy-vec2(.30,.48))*2.6),9.)*water.z;
        col+=(reflDisp*.55+vec3(.12,.16,.22))*glint*(.65+storm.z*1.7);
    }
    col=mix(col,vec3(.012,.018,.024)+vec3(.036+.11*storm.z)*blade.y,blade.x);
    return vec4(col,clamp(.008+water.z*1.25+film*.34+blade.x,0.,1.));
}

void main(){
    if(replaceWheel==1 && onWheel==1) discard;
    if(cabin==1 && part==19){
        if(night==1)finalColor=rainView();
        else finalColor=vec4(.45,.58,.68,.035);
        return;
    }
    if(tintOnly==1){
        if(rest.z<0.)discard;
        finalColor=vec4(.99,.33,.23,1.);
        return;
    }
    vec4 tex=texture(texture0,uv,part==27?-.45:0.)*colDiffuse;
    if(tex.a<.04) discard;
    if(tintOnly==2){finalColor=vec4(0.);return;}
    vec3 v=normalize(eye-world),n=normalize(N),l=normalize(sun);
    n=dot(n,v)<0.?-n:n;
    // Early-return dedicated cockpit screens & mirrors BEFORE triplanar grain/probe/PBR (bit-identical, huge cockpit speedup!).
    if(cabin==1){
        if(part==9 && uv.y>.62){
            finalColor=vec4(cluster(uv*1024.,tex.rgb),1.);
            return;
        }
        if(part==18 && abs(rest.x)<.125 && rest.y>1.196 && rest.y<1.259 && abs(rest.z+.255)<.002){
            vec2 mirror=vec2(.5-rest.x/.25,.5+(rest.y-1.228)/.064);
            finalColor=vec4(texture(panel,vec2(.25,0.)+clamp(mirror,.005,.995)*vec2(.5,.3125)).rgb*vec3(.72,.77,.81),1.);
            return;
        }
        float plane=rest.z+.375-.344*(abs(rest.x)-.951)+.039*(rest.y-1.024);
        if(part==6 && abs(plane)<.002 && abs(abs(rest.x)-.951)<.09 && abs(rest.y-1.037)<.068){
            vec2 mirror=vec2(.5-(rest.x-sign(rest.x)*.951)/.164,.5+(rest.y-1.04)/.115);
            vec2 origin=vec2(rest.x<0.?0.:.75,0.);
            finalColor=vec4(wingMirror(origin,mirror,n,v),1.);
            return;
        }
    }
    bool imported=carIndex!=0;
    int materialId=int(mod(sourcePBR.w,1000.));
    vec4 detail=vec4(.5,.5,1.,1.);
    if(imported && sourcePBR.w>=1000.){
        detail=texture(visibilityMap,uv);
        if(carIndex==2 && sourcePBR.x>0.)detail.rg=texture(visibilityMap,normalUV).rg;
        if(sourcePBR.x>0. && part!=7 && part!=19){
            // Cotangent frame includes UV handedness at mirrored seams.
            vec3 a=cross(dFdy(world),n),b=cross(n,dFdx(world));
            vec2 du=dFdx(normalUV),dv=dFdy(normalUV);
            vec3 T=a*du.x+b*dv.x,B=a*du.y+b*dv.y;
            float scale=inversesqrt(max(1e-20,max(dot(T,T),dot(B,B))));
            vec2 xy=detail.rg*2.-1.;
            float z=sqrt(max(.025,1.-dot(xy,xy)));
            n=normalize(n*z+(T*xy.x+B*xy.y)*scale*sourcePBR.x);
        }
    }
    vec3 r=reflect(-v,n),h=normalize(v+l);
    float nv=clamp(dot(n,v),.001,1.),nl=max(dot(n,l),0.);
    float nh=max(dot(n,h),0.);
    // Specular AA: widen the highlight and reflection filter where a
    // pixel spans multiple normal directions, including thin chrome edges.
    vec3 dx=dFdx(n),dy=dFdy(n);
    float variance=min(.095,.32*(dot(dx,dx)+dot(dy,dy)));
    bool paint=part==22||part==2;
    bool window=part==19,lens=part==7;
    bool roof=part==17&&rest.y>1.31&&abs(rest.x)<.59&&rest.z>-.22&&rest.z<1.32;
    bool trim=part==0||part==6||part==17||part==18;
    bool metal=part==10||part==26||part==25;
    bool needFinish=paint||trim||(cabin==1&&part==13)||(imported&&!window&&!lens&&part==10);
    // Only evaluate triplanar grain (3 texture fetches each) on materials that actually use them!
    vec4 flakes=paint?grain(rest*7.5):vec4(0.);
    vec4 finish=needFinish?grain(rest*.54):vec4(0.);
    vec3 pigment=paint?grain(rest*1.35).rgb:vec3(0.);
    float prism=(lens||part==11||part==14||part==16||part==21||part==23)?ribs(rest.x*1020.+rest.y*92.):0.;
    float segments=(part==11||part==23)?ribs(rest.x*380.+rest.y*80.):0.;
    float grooves=metal?grain(rest*vec3(.19,1.35,.12)).w:0.;
    vec3 base=pow(tex.rgb,vec3(2.2));
    float rough=.52,metallic=0.,coat=0.;
    // Metallic base pigment sits beneath a separate smooth clearcoat.
    if(paint){
        vec3 dye=pow(paintColor,vec3(2.2));
        base=(.002+.83*dye)*mix(.53,1.,nv);
        base*=1.+paintSettings.z*(.12*flakes.b+.18*pigment.g+.07*finish.r);
        metallic=.82*paintSettings.z;
        rough=mix(.28,.72,paintSettings.y)+.012*flakes.r;
        coat=paintSettings.x*(1.-.83*paintSettings.y);
        // Photorealistic razor-sharp hairline scratches, primer edge, paint transfer & brushed steel!
    }
    if(trim){
        base=vec3(.009,.011,.014)*(.64+tex.r)*(1.+.28*finish.r);
        rough=part==17?.34+.09*finish.g:.26;
        coat=part==17?.21:.46;
    }
    if(metal){
        metallic=part==25?.46:.96;
        rough=(part==10?.17:part==25?.48:.32)+.13*grooves;
        base=(part==10?vec3(.68,.71,.75):part==25?base*2.:.13+.73*base)*(1.+.42*grooves);
    }
    if(part==1||part==4||part==15){base*=.033;metallic=.55;rough=.44;}
    // Preserve the dark original sidewall lettering and tread. The atlas
    // midtone is around 0.11 in sRGB. A large uniform floor hides the embossing.
    float rubber=clamp(dot(tex.rgb,vec3(.299,.587,.114))/.112,0.,2.4);
    if(carIndex!=0)rubber=clamp(.43+.82*tex.r,.43,1.18);
    if(part==27){
        base=vec3(.034,.036,.039)*(.06+rubber*rubber);
        rough=.91-.08*rubber;
    }
    if(part==11||part==23){base=vec3(.19,.001,.002);rough=.205+.045*segments;coat=.58;}
    if(part==14||part==16||part==21){metallic=.81;rough=.17+.04*prism;coat=.16;}
    if(window||lens){rough=lens?.065:.124;base=vec3(.002,.005,.008);}
    if(imported && !window && !lens){
        float micro=clamp(sourcePBR.y*detail.b,.085,.98);
        float conductor=clamp(sourcePBR.z*detail.a,0.,1.);
        if(paint){

            rough=clamp(rough+.11*(micro-.26),.19,.86);
            metallic=mix(metallic,conductor*paintSettings.z,.24);
        }else if(part!=11 && part!=21 && part!=23){
            if(trim || part==10)base=pow(tex.rgb,vec3(2.2))*(1.+.14*finish.r);
            rough=mix(rough,micro,part==27?.24:.82);
            metallic=part==27?0.:conductor;
        }
    }
    rough=sqrt(rough*rough+variance);
    float clearR=sqrt((paint?.016:.014)+variance);
    // The undercoat scatters light over a wider range than the outer film.
    vec3 under=r;
    if(paint){
        under=normalize(r+.013*flakes.rgb);
        r=normalize(r+.0025*finish.rgb+.0015*pigment);
        float width=mix(.145,.61,paintSettings.y);
        clearR=sqrt(width*width+variance)+.009*finish.g;
    }
    if(metal){
        vec3 tangent=normalize(cross(n,abs(n.y)<.95?vec3(0,1,0):vec3(1,0,0)));
        under=normalize(r+.086*grooves*tangent);
    }
    float edge=fifth(1.-nv);
    vec3 f0=mix(vec3(.04),base,metallic);
    vec3 F=mix(f0,vec3(coat>.0?.17:1.),edge);
    float clearF=coat*(.038+.49*edge);
    float ao=.32+.68*smoothstep(-.04,.46,local.y);
    float access=smoothstep(.025,.98,openness);
    vec3 reflection=vec3(0.);
    vec3 sunlight=vec3(0.);
    vec3 color=vec3(0.);
    if(night==0){
        vec3 ambient=texture(irradiance,latlong(n)).rgb;
        ambient=6.*ambient*ambient;
        reflection=probe(under,clamp((paint?14.:9.5)*rough-1.,0.,9.));
        if(metal){
            vec3 axis=abs(n.y)<.95?vec3(0,1,0):vec3(1,0,0);
            vec3 brush=normalize(cross(n,axis))*rough*.33;
            reflection=.5*reflection+.25*(probe(normalize(under+brush),3.)+probe(normalize(under-brush),3.));
        }
        vec3 clear=probe(r,clamp(10.*clearR-1.,0.,8.));
        // Project low reflections onto the capsule-shaped loop. This picks up
        // the moving lane stripes and the asphalt-to-sand change without a scene pass.
        vec2 hit=world.xz+r.xz*max(world.y,0.)/max(.035,-r.y);
        vec2 center=vec2(235.,clamp(hit.y,-1650.,150.));
        float road=abs(length(hit-center)-235.);
        float stripe=1.-smoothstep(.03,.17,abs(road-11.));
        vec3 ground=mix(vec3(.084,.092,.12)+stripe*.58,vec3(.48,.35,.22),smoothstep(12.2,12.6,road));
        float contact=smoothstep(.045,.24,-r.y);
        reflection=mix(reflection,ground,(paint?.36:metal?.42:.8)*contact);
        clear=mix(clear,ground,.87*contact);
        sunlight=vec3(1.32,1.18,1.)*nl*visibility(nl);
        vec3 diffuse=base*(1.-metallic)*(.58*ambient+sunlight);
        vec3 spec=F*(reflection*(1.-.85*rough)+sunlight*.145*ggx(nh,nv,nl,rough));
        if(paint)spec*=paintSettings.x;
        color=(diffuse+spec)*(1.-clearF)+clearF*(clear+sunlight*.145*ggx(nh,nv,nl,clearR));
        if(paint){
            float sparkle=max(0.,dot(flakes.rgb,vec3(nh,nv,nl))+.045);
            vec3 sparkleTint=mix(vec3(.37),paintColor,.56);
            color+=sparkleTint*(sparkle*sunlight*.075)*paintSettings.z;
        }
        // Indirect light is occluded inside panel seams and recessed housings.
        color*=mix(metal?.46:.24,1.,access);
        if(part==1||part==4||part==15)color*=.19;
        if(part==26) color+=base*(.06+.14*access);
        if(part==27){
            // Soft wrap light on the sidewall keeps molded marks visible in shade.
            color+=base*(.29+.25*access);
            color*=.38+.62*smoothstep(.04,.95,rubber);
        }
    }else if(window||lens||(imported&&(part==11||part==16))){
        reflection=probe(under,clamp((paint?14.:9.5)*rough-1.,0.,9.));
    }
    vec3 neon=vec3(0.);
    if(night==1){
        vec3 wash=vec3(.072,.118,.21)*(.68+.32*n.y);
        bool isSteeringRim=(onWheel==1 && part==5 && length(rimCoord.xy)>.147);
        vec3 env=vec3(0.);
        if(!paint && !isSteeringRim){
            float fresnel=.045+.955*pow(1.-nv,5.);
            env=probe(r,window?.65:metal?rough*5.2:rough*8.);
            neon=env;
            vec3 body=base*wash*.39;
            body+=base*vec3(.025,.035,.045)*max(0.,-n.y);
            vec3 bounce=env*(metal?(.28+.70*fresnel):(.025+.15*fresnel));
            color=(body+bounce+neon*(metal?.115:.012))*(.24+.76*access);
        }
        if(paint){
            // Dual-layer wet automotive clearcoat over pearlescent pigment base:
            // stays pure crisp gloss paint face-on, reveals sharp liquid reflections across
            // mid-angle shoulders/trunk/hood and sweeps into mirror sheen at grazing fenders.
            float fres5=fifth(1.-nv);
            float fresWet=mix(fres5,pow(1.-nv,3.2),.38);
            float glossAmt=paintSettings.x*(1.-.82*paintSettings.y);
            float f=(.068+.72*fresWet)*glossAmt;
            // Curvature-aware anti-aliased mip filter unlocks full cubemap clarity without shimmer.
            float footprint=length(fwidth(r))*125.;
            float coatFloor=.48+paintSettings.y*5.4;
            float filterWidth=clamp(max(coatFloor,log2(1.+footprint)*1.08),.48,6.9);
            if(imported){
                float coatWidth=.48+paintSettings.y*5.3+.30*rough;
                filterWidth=clamp(max(coatWidth,log2(1.+footprint)*1.08),.48,6.9);
                f=min(.92,f*1.12);
            }
            vec3 soft=probe(under,5.6);
            vec3 sheen=probe(under,clamp(filterWidth+2.0,2.4,5.8));
            vec3 top=probe(r,filterWidth);
            vec3 sky=vec3(.16,.22,.31)*(.52+.48*n.y);
            vec3 groundBounce=vec3(.041,.052,.065)*(.6-.38*n.y);
            vec3 fill=sky+groundBounce+wash*.87+soft*.52;
            vec3 pigmentLight=base*fill*mix(1.05,.62,smoothstep(.05,.54,length(base)));
            vec3 flakeTint=mix(vec3(.95,.98,1.),paintColor,.35);
            // Undercoat satin sheen gives deep multi-layer wet paint richness on curved panels.
            vec3 lower=pigmentLight+flakeTint*(paintSettings.z*soft*.12+sheen*(.05+.11*fresWet)*glossAmt);
            if(imported){
                float fleck=max(0.,flakes.b+.48*flakes.r);
                lower+=flakeTint*paintSettings.z*(.034*fleck+.07*soft)*(.38+.62*nv);
            }
            // Wet-film grazing sky contour + crisp Fresnel silhouette rim along curved fenders,
            // trunk spoiler lip, and hood shoulders for unmistakable 3D separation at night.
            vec3 wetRim=vec3(.14,.21,.31)*fresWet*smoothstep(-.08,.75,n.y)*glossAmt;
            float silRim=pow(1.-nv,4.2)*smoothstep(-.15,.65,n.y)*(.42+.85*storm.z);
            vec3 rimLight=vec3(.22,.32,.48)*silRim*(.16+.34*glossAmt);
            // Preserve bright white pigment luminance while layering crisp specular clearcoat on top.
            color=((1.-f*.70)*lower+(top*1.22+wetRim)*f+rimLight)*(.14+.86*access);
        }
        if(imported && !paint && !lens && !window && part!=11 && part!=21){
            vec3 tint=mix(vec3(.046),base,metallic);
            vec3 surfaceF=mix(tint,vec3(.82),fifth(1.-nv));
            vec3 indirect=base*(wash*.63+vec3(.018,.023,.032))*(1.-.68*metallic);
            color=(indirect+env*surfaceF*(1.-.78*rough))*(.24+.76*access);
            color+=base*(.012+.039*access);
        }
        if(part==1||part==4||part==15)color*=.2;
        if(part==27){
            // Subtle wet-rubber Fresnel sheen on tire sidewalls catching ambient storm skylight.
            color+=base*.065+vec3(.04,.055,.075)*pow(1.-nv,3.6)*smoothstep(-.2,.7,n.y)*(.35+.65*access);
        }
    }
    // Leave headroom under the filmic shoulder for the brake circuit.
    float stopPower=smoothstep(.012,.22,braking);
    if(!imported && part==11){
        vec3 running=night==1?vec3(.52,.0055,.0035):vec3(.24,.001,.001);
        vec3 stop=vec3(2.55,.048,.010)*stopPower;
        color+=((headlights>0?running:vec3(0.))+stop)*(.74+.26*segments);
    }
    if(!imported && night==1 && rest.z>1.84 && !lens && part!=11){
        float x=abs(rest.x);
        float lip=.904-.24*max(0.,x-.585);
        float spill=exp(-pow(abs(rest.y-lip)*6.4,2.)-pow(max(0.,.51-x)*7.2,2.));
        // Rich wet-paint crimson bounce + subtle Fresnel reflection beneath the OLED taillights.
        color+=vec3(1.,.014,.003)*spill*((headlights>0?.010:0.)+.058*stopPower)*
               (1.+.55*fifth(1.-nv))*smoothstep(1.82,2.14,rest.z);
    }
    if(!imported && part==21){
        if(headlights>0)color+=vec3(.68,.89,1.25)*(night==1?(headlights==2?12.:7.):1.3);
        else color=base*.025+neon*.035;
    }
    float alpha=imported && !window && !lens ? 1. : tex.a;
    float runningPower=headlights>0?.19:0.;
    vec2 lampXY=vec2(abs(rest.x),rest.y);
    vec2 frontOffset=lampXY-frontLamp.xy;
    vec2 rearOffset=lampXY-rearLamp.xy;
    float projector=exp(-dot(frontOffset,frontOffset)*850.);
    if(imported && part==21){
        float core=projector;
        float led=0.;
        if(carIndex==1){
            // Weissach projector, four-point running lights and high-beam insert.
            led=materialId==17?1.:materialId==8?.63:.0;
            if(materialId==13 || materialId==11)core=headlights==2?.78:0.;
        }else if(carIndex==2){
            // SP3 split headlight inserts and slim running lights.
            led=.69+.23*prism;
            if(lampXY.x<.77)core=max(core,.69);
        }else if(carIndex==3){
            led=.65+.35*max(tex.g,tex.b);
        }else if(carIndex==4){
            led=materialId==14?.95:.29;
            if(materialId==9)core=headlights==2?1.:.23;
        }else led=.54;
        color=base*.014+reflection*.064;
        if(headlights>0)color+=vec3(.68,.87,1.)*(led*1.75+core*(headlights==2?11.:5.));
    }
    if(imported && part==11){
        float led=1.;
        float tail=runningPower,stop=stopPower;
        if(carIndex==1){
            if(materialId==2){led=.76;stop*=.16;}
            else tail=0.; // separate brake bars and center stop lamp
        }
        if(carIndex==3 && materialId==54)stop*=.24;
        if(carIndex==2){
            // The continuous rear strip has brighter outboard stop sections.
            stop*=mix(.15,1.,smoothstep(.43,.57,lampXY.x));
            led=.76+.12*segments;
        }
        color=vec3(.003,.00012,.00008)+reflection*vec3(.11,.014,.008);
        color+=led*(.87+.13*segments)*(vec3(1.,.006,.002)*tail+
               vec3(2.65,.044,.008)*stop);
    }
    if(imported && part==16){
        color=vec3(.005)+reflection*.078+reverseLamp.w*vec3(1.55,1.74,1.95)*(.93+.07*prism);
    }
    if(imported && night==1 && !lens && part!=11 && rest.z>1.54){
        vec3 delta=vec3(rearOffset,rest.z+rearLamp.z)*vec3(4.,9.,5.);
        color+=vec3(1.,.012,.002)*exp(-dot(delta,delta))*(.033*runningPower+.044*stopPower);
    }
    if(window||lens){
        // Thin tinted glazing over the actual cabin and lamp assemblies.
        // A secondary interface gives the curved lens a displaced inner glint.
        vec3 through=refract(-v,n,1./1.52);
        vec3 internal=probe(normalize(mix(r,reflect(through,n),.32)),2.2);
        bool tail=lens&&rest.z>0.;
        alpha=mix(window?.79:tail?.17:.19,.99,edge);
        if(lens){
            // Fine flutes refract the inner reflector. Keep the outer cover smooth.
            internal=probe(normalize(reflect(through,n)+vec3(prism*.052,0.,0.)),1.5);
            internal*=rest.z>0.?vec3(1.,.17,.08):vec3(.74,.95,1.24);
            internal*=1.+.36*prism;
        }
        color=(window?vec3(.004,.011,.017):vec3(.001))+
              (reflection+sunlight*.145*ggx(nh,nv,nl,rough)+internal*(lens?.68:.09))*
              (lens?.018+.34*edge:.026+.47*edge)/alpha;
        if(lens){
            // Smoked red tail housing with translucent subsurface scatter + cool clear headlamp optics.
            vec3 tint=tail?vec3(.037,.001,.001):vec3(.003,.009,.017);
            color+=tint*(.8+.2*prism);
            if(tail && night==1){
                float sssGlow=((headlights>0?.14:0.)+.68*stopPower)*(1.-.45*edge);
                color+=vec3(.65,.012,.004)*sssGlow*(.75+.25*prism);
            }
        }
    }
    if(night==1&&(window||lens)) color=color*.092+neon*(.08+.37*edge);
    // The emitting cores sit behind the outer polycarbonate, which scatters
    // a small fraction into the housing. Restrict this to the actual lens mesh.
    if(imported && lens && night==1){
        if(rest.z < -1.42 && headlights>0){
            float halo=exp(-dot(frontOffset,frontOffset)*120.);
            color+=vec3(.61,.82,1.)*(.12*halo+projector*(headlights==2?3.4:1.85));
            alpha=max(alpha,.2+.52*projector);
        }else if(rest.z>1.59){
            float band=exp(-rearOffset.y*rearOffset.y*940.)*
                       (1.-smoothstep(.16,.32,abs(rearOffset.x)));
            if(carIndex==2)band=exp(-pow(abs(rest.y-.815)*54.,2.));
            color+=vec3(1.,.009,.002)*band*(runningPower*.41+stopPower*.67);
        }
    }
    if(lens && night==1 && carIndex==0){
        vec2 p=vec2(abs(rest.x),rest.y);
        if(rest.z < -1.76 && headlights>0){
            // Follow the sightline through the cover to the actual twin LED
            // inserts, including pitch, roll and the mirrored left assembly.
            vec3 ray=transpose(mat3(matModel))*v;
            vec2 turn=vec2(-motion.w,-motion.z);
            ray.yz=mat2(cos(turn.x),sin(turn.x),-sin(turn.x),cos(turn.x))*ray.yz;
            ray.xy=mat2(cos(turn.y),sin(turn.y),-sin(turn.y),cos(turn.y))*ray.xy;
            ray.x*=sign(rest.x);
            vec3 q=vec3(p,rest.z);
            float d=min(length(cross(ray,q-vec3(.576,.686,-2.05))),
                        length(cross(ray,q-vec3(.738,.701,-1.944))));
            float source=exp(-d*d*1250.);
            float veil=exp(-d*d*162.);
            float facing=smoothstep(.03,.84,-ray.z);
            color+=vec3(.57,.79,1.)*(.13*veil+2.7*source)*(headlights==2?1.65:1.)*facing;
            alpha=max(alpha,.19+facing*(.24*veil+.56*source));
        }else if(rest.z>1.95){
            float led=.904-.24*max(0.,p.x-.585);
            float strip=exp(-pow(abs(p.y-led)*34.,2.));
            float diffuser=exp(-pow(abs(p.y-led+.032)*17.,2.))*smoothstep(.39,.54,p.x);
            color+=vec3(1.,.009,.002)*((headlights>0?.065:0.)*strip+stopPower*(.66*strip+.26*diffuser));
            alpha=max(alpha,.17+.26*stopPower*diffuser);
        }
    }
    // Clear inserts inside the tail assembly light independently of red LEDs.
    if((lens || part==11 || part==23) && rest.z>1.59 && reverseLamp.w>.5){
        vec2 delta=lampXY-reverseLamp.xy;
        vec2 size=carIndex==2 ? vec2(.046,.012) : vec2(.052,.014);
        float radius=length(delta/size);
        float core=1.-smoothstep(.76,1.14,radius);
        float scatter=exp(-radius*radius*.26);
        if(carIndex==1 || carIndex==3)core=0.; // these have actual reverse emitters
        color=mix(color,vec3(1.45,1.64,1.83)*(.93+.07*prism),core);
        color+=vec3(.09,.11,.13)*scatter;
        alpha=max(alpha,core);
    }
    if((roof||window)&&cabin==0){
        // Dielectric interface with absorption through smoked glass. The roof
        // has a dark backing. The sides transmit more cabin detail.
        float grazing=fifth(1.-nv);
        float fresnel=.043+.957*grazing;
        float footprint=length(fwidth(r))*165.;
        float lod=clamp(max(roof?.52:.68,log2(1.+footprint)*1.15),.52,5.7);
        vec2 blade=vec2(0.);float film=0.;
        vec4 water=vec4(0.);
        if(window && night==1)water=glassWater(blade,film);
        vec3 reflected=probe(r,lod);
        float side=smoothstep(.58,.86,abs(restNormal.x));
        float transmission=roof?0.:exp(-mix(.77,.47,side)/max(.34,nv))*(1.-fresnel);
        alpha=1.-transmission;
        vec3 tint=vec3(.002,.004,.006)*(.43+.57*nv);
        // Ceramic edge band and the fine heating traces on the rear screen.
        if(window && rest.z>1.18 && abs(rest.x)<.57){
            float trace=pow(.5+.5*ribs(251.*rest.y),12.);
            tint+=vec3(.003,.0018,.0007)*trace;
        }
        vec3 lamp=night==1?max(vec3(0.),neon-probe(r,.65)):sunlight*.135*ggx(nh,nv,nl,max(.095,clearR));
        vec3 sky=night==1?vec3(.022,.034,.052)*max(0.,r.y):vec3(0.);
        float strength=night==1?(.16+.76*fresnel):(.049+.64*fresnel);
        color=tint+(reflected+sky)*strength+lamp*(.084+.28*fresnel);
        if(window && night==1){
            vec3 axis=mat3(matModel)*(abs(restNormal.x)>.63?vec3(0,0,1):vec3(1,0,0));
            float blur=length(fwidth(rest))*1000.;
            float amount=(water.z+.24*film)*(1.-smoothstep(3.,10.,blur));
            if(amount>.003){
                vec3 drop=wetReflection(n,v,water.xyz,axis,blur);
                color=mix(color,color*.65+drop,amount);
                alpha=mix(alpha,.96,amount*.66);
            }
            color=mix(color,vec3(.0012+.004*blade.y+.032*storm.z*blade.y),blade.x);
            alpha=max(alpha,blade.x);
        }
    }
    if(carIndex==4 && window){
        // The Urus exterior model has factory-dark solid glass and no cabin.
        alpha=1.;
        color=vec3(.001,.002,.003)+color*.76;
    }
    if(night==1 && cabin==0 && (paint||roof)){
        float blur=length(fwidth(rest))*1000.;
        if(blur<10.){
            vec3 an=abs(restNormal);
            bool horizontal=an.y>max(an.x,an.z);
            bool lateral=an.x>an.z;
            vec4 bead=readWater(paintHeight,paintCoord(rest),vec2(2048.,2752.));
            float amount=(bead.z+.21*bead.w)*mix(.34,1.,smoothstep(.0,.7,n.y))
                         *(1.-smoothstep(3.4,10.,blur));
            if(amount>.002){
                vec3 axis=mat3(matModel)*((!horizontal&&lateral)?vec3(0,0,1):vec3(1,0,0));
                vec3 cap=vec3(bead.x,-bead.y,bead.z);
                if(!horizontal && lateral)cap.xy=vec2(bead.y,bead.x);
                color=mix(color,color*.72+wetReflection(n,v,cap,axis,blur),amount);
            }
        }
    }
    if(cabin==1){
        if(part==9)color=base*1.25;
        // Body and dash overlap under the windscreen on the imported M4.
        if(paint && abs(rest.x)<.62 && rest.z>-.81 && rest.z<-.48 && rest.y<1.04)
            color=vec3(.025,.030,.038);
        if(carIndex==0 && part==5 && rest.y>.94 && rest.z<-.42)
            color=vec3(.026,.032,.04)*(.7+.3*n.y);

        if(part==5||part==6||part==13||part==18){
            color*=.58;
            if(night==0)color+=(.008+.046*tex.rgb*tex.rgb)*(.75+.25*n.y);
        }
    }
    if(night==1 && storm.z>0.){
        vec3 flashDir=normalize(vec3(storm.x,.64,storm.y));
        float cloud=pow(max(0.,dot(r,flashDir)),12.);
        float direct=canopyLight(world);
        float facing=max(0.,dot(n,flashDir));
        float diffuseSky=.012+.011*max(0.,n.y);
        float incident=.39*cloud+(.082+.14*base.r)*facing;
        color+=storm.z*vec3(.66,.78,1.)*(diffuseSky+direct*incident);
        if(cabin==0 && (paint||roof||window)){
            float matte=paint?paintSettings.y:0.;
            float blur=clamp(.85+log2(1.+length(fwidth(r))*165.)+2.6*matte,.85,4.8);
            float arc=boltRadiance(r,blur);
            float coatResponse=paint?paintSettings.x*(1.-.92*matte):1.;
            float shine=(.23+.77*fifth(1.-nv))*coatResponse;
            color+=vec3(.54,.79,1.24)*arc*shine*(.14+.86*direct)*4.6;
        }
    }
    if(night==1 && cabin==0 && lampCount>0){
        // Real moving overhead Bob streetlight & glowing gantry sweeps across the M4's wet clearcoat & roof!
        float matte=paint?paintSettings.y:0.;
        float gloss=paint?paintSettings.x*(1.-.85*matte):((window||roof)?1.:.30);
        for(int i=0;i<lampCount;i++){
            vec3 dL=lampPos[i].xyz-world;
            float spread=max(8.,lampPos[i].w);
            float r2=dot(dL.xz,dL.xz);
            if(r2>spread*spread*3.6)continue;
            vec3 L=normalize(dL);
            float cone=exp(-r2/(spread*spread*1.1))*smoothstep(.15,.78,L.y);
            float nl=max(0.,dot(n,L));
            float sp=pow(max(0.,dot(r,L)),mix(96.,14.,matte));
            vec3 diff=(window?vec3(.01):(.06+.36*base))*nl;
            color+=lampCol[i]*cone*(diff*.55+gloss*(.05+.95*sp)*(.35+.65*fifth(1.-nv)));
        }
    }
    if(night==1 && cabin==0 && sparkCount>0){
        float matte=paint?paintSettings.y:0.;
        float gloss=paint?paintSettings.x*(1.-.86*matte):((window||roof)?1.:.27);
        for(int i=0;i<sparkCount;i++){
            vec3 d=sparkLights[i].xyz-world;
            float d2=dot(d,d);
            if(d2>8.)continue;
            vec3 l=d*inversesqrt(max(.0001,d2));
            // A finite source wraps around the contacting panel, fading on its back face.
            float incidence=dot(n,d);
            float wrap=smoothstep(-.27,.14,incidence);
            float energy=sparkLights[i].w*wrap*(1.-smoothstep(1.,8.,d2))/(.21+d2);
            float spec=pow(max(0.,dot(r,l)),mix(72.,8.,matte));
            vec3 diffuse=(window?vec3(.008):(.042+.31*base))*(.34+.66*max(0.,dot(n,l)));
            color+=sparkTint*energy*(diffuse+gloss*(.045+.82*spec)*(.42+.58*fifth(1.-nv)));
        }
    }
    // Preserve the original controls, cluster, badges and mirror inserts.
    bool rim=onWheel==1 && part==5 && length(rimCoord.xy)>.147;
    vec3 wheelNormal=n;
    float wheelGrain=1.;
    bool dash=carIndex==0 && cabin==1 && part==5 && rest.y>.94 && rest.z<-.42;
    bool door=carIndex==0 && cabin==1 && part==5 && abs(rest.x)>.61 && rest.y>.64 && rest.y<1.03;
    bool wheelHide=onWheel==1 && part==5;
    if(wheelHide || dash || door){
        float radial=length(rimCoord.xy);
        vec2 fabricUV=door?rest.zy:(abs(restNormal.y)>.6?rest.xz:rest.xy);
        float theta=atan(rimCoord.y,rimCoord.x+.000001);
        float section=atan(rimCoord.z-.003,radial-.171);
        // Tile exactly around both axes of the rim, without a mip seam.
        if(rim)fabricUV=vec2(theta*8.,section)/6.2831853;
        else if(wheelHide)fabricUV=rimCoord.xy*7.5;
        else fabricUV*=4.7;
        vec2 sx=dFdx(fabricUV),sy=dFdy(fabricUV);
        sx-=round(sx);
        sy-=round(sy);
        vec4 leather=textureGrad(leatherMap,fabricUV,sx,sy);
        vec3 u=cross(dFdy(world),n),w=cross(n,dFdx(world));
        vec3 tangent=u*sx.x+w*sy.x,bitangent=u*sx.y+w*sy.y;
        float scale=inversesqrt(max(1e-18,max(dot(tangent,tangent),dot(bitangent,bitangent))));
        vec2 relief=leather.xy*2.-1.;
        vec3 bumpN=normalize(n+scale*(wheelHide?.52:.55)*(tangent*relief.x+bitangent*relief.y));
        wheelNormal=bumpN;
        wheelGrain=clamp(.47+1.35*leather.a+.22*relief.x,.55,1.25);
        vec3 key=normalize(vec3(-.44,.86,-.32));
        float diffuse=max(0.,dot(bumpN,key));
        float shine=pow(max(0.,dot(bumpN,normalize(key+v))),mix(86.,12.,leather.b));
        float edge=fifth(1.-clamp(dot(bumpN,v),0.,1.));
        float occlusion=.38+.62*leather.a;
        vec3 hide=vec3(.014,.016,.021)*(.59+.70*diffuse+.23*bumpN.y);
        hide+=vec3(.66,.79,1.)*(rim?.008*shine*(1.-edge):.024*edge+.034*shine*(1.16-leather.b));
        if(wheelHide){
            // Same graphite leather and broad satin response on hub, spokes and grip.
            float grainContrast=clamp(1.+.19*relief.x+.13*relief.y+.32*(leather.a-.55),.84,1.16);
            hide=vec3(.016,.017,.019)*(.68+.55*diffuse+.12*bumpN.y)*grainContrast;
            hide+=vec3(.004,.0044,.005)*shine*(1.-edge);
        }
        if(rim){
            // A recessed join and short tonal stitches on the inside face.
            float seam=radial-.154;
            float width=max(.00022,fwidth(seam));
            float groove=1.-smoothstep(.0015,.0024+width,abs(seam));
            float thread=1.-smoothstep(.00038,.00063+width,abs(abs(seam)-.00125));
            float stitch=.5+.5*ribs(theta*156.);
            hide*=1.-.28*groove;
            hide+=vec3(.018,.019,.020)*thread*stitch*(1.-smoothstep(.001,.003,width));
            float band=(1.-smoothstep(.005,.006+width,abs(rimCoord.x)))*step(.14,rimCoord.y);
            hide=mix(hide,vec3(.125,.019,.012)*(.55+.55*diffuse),band);
        }
        hide*=occlusion*(night==1?1.+.82*storm.z:1.85);
        color=wheelHide?hide:mix(color,hide,dash?.75:.32);
    }
    if(cabin==1 && part==13){
        float brush=ribs(rest.y*4800.+finish.r*3.);
        color*=1.+.085*brush;
        color+=vec3(.013,.016,.022)*pow(1.-nv,2.);
    }
    // The cluster and mirrors have dedicated paths above. Keep the centre
    // display lit while attenuating reflected light inside the cabin.
    bool interior=onWheel==1 || dash || door ||
        (abs(rest.x)<.89 && rest.z>-.82 && rest.z<1.43 && rest.y<1.37 &&
         (!paint || (rest.z<-.48 && rest.y<1.04 && abs(rest.x)<.62)));
    if(cabin==1 && night==1 && interior && part!=9 && !window && !lens && !roof){
        float ambient=onWheel==1?.42:.28;
        color*=mix(ambient,.78,clamp(storm.z,0.,1.));
        if(onWheel==1){
            for(int i=0;i<2;++i){
                vec3 ray=screens[i].xyz-world;
                float d2=dot(ray,ray);
                float facing=max(0.,(dot(wheelNormal,ray)*inversesqrt(.0001+d2)+.52)/1.52);
                vec3 tint=i==0?vec3(.68,.83,1.)+screens[0].w*vec3(.34,-.08,-.10)
                              :vec3(.84,.88,.92);
                // Keep soft spill on the leather without a bright silhouette.
                float visibility=smoothstep(.02,.52,nv);
                color+=tint*wheelGrain*(.075+.925*facing)*visibility*.00145/(.042+d2);
            }
        }
        // Real physically-timed overhead streetlight & gantry light sweeps gliding across dash & wheel rim!
        float roadBounce=float(headlights>0)*(headlights==2?.0085:.0050);
        float fwdFace=max(0.,dot(wheelNormal,normalize(mat3(matModel)*vec3(0.,.25,-1.))));
        vec3 extBounce=vec3(.68,.82,1.)*roadBounce*(.35+.65*fwdFace);
        for(int i=0;i<lampCount;i++){
            vec3 dL=lampPos[i].xyz-world;
            float spread=max(8.,lampPos[i].w);
            float r2=dot(dL.xz,dL.xz);
            if(r2>spread*spread*2.6)continue;
            vec3 L=normalize(dL);
            float cone=exp(-r2/(spread*spread*.95))*smoothstep(.20,.82,L.y);
            float hit=max(0.,dot(wheelNormal,L))*.85+.15;
            extBounce+=lampCol[i]*cone*hit*.026;
        }
        color+=extBounce*wheelGrain*(onWheel==1?.9:.75);
    }
    // Illuminate the supplied gauge artwork without overlaying the M4 atlas.
    if(cabin==1 && night==1 && part==8){
        bool weissach=carIndex==1 && (materialId==28 || (materialId>=35 && materialId<=39) || materialId==46);
        bool aventador=carIndex==3 && materialId>=3 && materialId<=8;
        bool daytona=carIndex==2 && (materialId==25 || (materialId>=47 && materialId<=49));
        if(weissach || aventador || daytona)color+=base*.48;
    }
    if(onWheel==1) color*=.72;
    finalColor=vec4(display(color*ao*.88),alpha);
}


