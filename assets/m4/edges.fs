#version 300 es
precision highp float;
precision highp int;
precision highp sampler2D;
in vec2 fragTexCoord;
uniform sampler2D texture0,glowMap;
uniform int night;
uniform int camFilter;   // 0: CLEAN, 1: NIGHT CAM, 2: RAW CAM
uniform float camTime;
uniform vec4 rainParams; // x: time, y: speedNorm (0..1), z: intensity (0..1), w: stormFlash (0..1)
uniform vec4 rainMotion; // x: lateralPush (-1..1), y: aspect (w/h), z: hasGlow (0/1), w: density (0.35..2.0)
out vec4 finalColor;
float luma(vec3 c){return dot(c,vec3(.299,.587,.114));}
vec3 readPixel(vec2 uv){return textureLod(texture0,uv,0.).rgb;}
float ign(vec2 p){return fract(52.9829189*fract(dot(p,vec2(.06711056,.00583715))));}
float hash12(vec2 p){
    vec3 p3=fract(vec3(p.xyx)*vec3(.1031,.1030,.0973));
    p3+=dot(p3,p3.yzx+33.33);
    return fract((p3.x+p3.y)*p3.z);
}
vec3 hash32(vec2 p){
    vec3 p3=fract(vec3(p.xyx)*vec3(.1031,.1030,.0973));
    p3+=dot(p3,p3.yxz+33.33);
    return fract((p3.xxy+p3.yzz)*p3.zyx);
}

vec3 filterEdges(vec2 p){
    vec2 stepUV=1./vec2(textureSize(texture0,0));
    vec3 c=readPixel(p);
    float m=luma(c);
    float a=luma(readPixel(p-stepUV));
    float b=luma(readPixel(p+vec2(stepUV.x,-stepUV.y)));
    float d=luma(readPixel(p+vec2(-stepUV.x,stepUV.y)));
    float e=luma(readPixel(p+stepUV));
    float low=min(m,min(min(a,b),min(d,e))),high=max(m,max(max(a,b),max(d,e)));
    vec3 axial=(readPixel(p+vec2(stepUV.x,0.))+readPixel(p-vec2(stepUV.x,0.))+
                readPixel(p+vec2(0.,stepUV.y))+readPixel(p-vec2(0.,stepUV.y)))*.25;
    // Reuse the AA neighborhood for bounded luminance recovery. Exclude
    // black noise, isolated highlights and high-contrast silhouettes.
    float detail=m-luma(axial);
    float subpixel=smoothstep(.025,.23,abs(detail));
    float span=max(high-low,abs(detail)*2.);
    float recovery=.38*smoothstep(.025,.15,m)*(1.-smoothstep(.035,.15,span));
    float lift=clamp(detail,-.020,.020)*recovery;
    if(high-low<max(.023,high*.068))return mix(c,axial,.31*subpixel)+lift;
    vec2 dir=vec2(d+e-a-b,a+d-b-e);
    float scale=min(abs(dir.x),abs(dir.y))+max(.008,(a+b+d+e)*.03125);
    dir=clamp(dir/scale,-6.,6.)*stepUV;
    vec3 inner=.5*(readPixel(p-dir/6.)+readPixel(p+dir/6.));
    vec3 outer=.5*inner+.25*(readPixel(p-dir*.5)+readPixel(p+dir*.5));
    float y=luma(outer);
    // Preserve material grain on soft gradients, keep full AA on hard edges.
    float edgeWeight=mix(.46,.89,smoothstep(.023,.125,span));
    return mix(mix(c,(y<low||y>high)?inner:outer,edgeWeight),axial,.24*subpixel)+lift;
}

// Unity-slope nocturnal AgX curve: NEVER lifts dark night shadows while rolling bright HDR
// lights smoothly with vivid crimson reds, fiery oranges, and crisp electric blues.
vec3 agxNocturnal(vec3 v){
    const mat3 inset=mat3(
        0.84247906, 0.04232824, 0.04237565,
        0.07843360, 0.87846864, 0.07843360,
        0.07922375, 0.07916613, 0.87914297);
    const mat3 outset=mat3(
        1.19687900,-0.05289685,-0.05297163,
       -0.09802088, 1.15190313,-0.09804345,
       -0.09902975,-0.09896118, 1.15107368);
    vec3 x=max(inset*v,vec3(0.));
    vec3 y=(x*(1.+.34*x))/(1.+.72*x+.34*x*x);
    return clamp(outset*y,0.,1.);
}

vec3 gradeNight(vec3 raw,vec2 uv,vec3 bloom,float dither){
    vec3 lin=pow(max(raw,vec3(0.)),vec3(2.2));
    float lum=dot(lin,vec3(.2126,.7152,.0722));
    if(camFilter==0){
        float darkToe=mix(.46,1.06,smoothstep(.018,.36,lum));
        vec3 hdr=lin*darkToe+bloom*.30;
        vec3 outCol=pow(agxNocturnal(hdr),vec3(.45455));
        float vig=1.-.18*dot(uv-.5,uv-.5);
        return clamp(outCol*vig+dither,0.,1.);
    }
    // Vibrant, dark, high-contrast cinema/bodycam night optics (Night Cam = 1, Raw Cam = 2):
    // 1. Keep pitch-dark forest & underbody shadows CRUSHED DARK while preserving distant red taillights
    //    (using red-aware luminance so distant subpixel taillights NEVER get crushed!) and preventing
    //    headlight-lit cars from blowing out to pure white!
    float rawMode=camFilter==2?1.:0.;
    float lampLum=max(lum,max(lin.r*.88,max(lin.g*.68,lin.b*.45)));
    float darkToe=mix(mix(.24,.19,rawMode),mix(1.30,1.38,rawMode),smoothstep(.016,.24,lampLum));

    // Pure-chroma emissive boost gated strictly to genuine emissive LEDs & signs
    // (painted red cars, guardrails, gantry steel & rain stay 100% realistic!).
    float redChroma=max(0.,lin.r-max(lin.g,lin.b)*1.55);
    float redPurity=redChroma/max(lin.r,1e-4);
    // Keep distant MSAA-thinned red taillights visible down to redChroma ~0.12 when red purity is very high (>0.78)!
    float distantRed=smoothstep(.10,.26,redChroma)*smoothstep(.76,.92,redPurity);
    float redLed=(smoothstep(.22,.50,redChroma)*smoothstep(.58,.86,redPurity)+distantRed*.55)*redChroma;
    float greenChroma=max(0.,lin.g-lin.r*1.28)*smoothstep(.14,.36,lin.g);
    float amberChroma=max(0.,min(lin.r,lin.g*1.65)-lin.b*2.2)*smoothstep(.28,.56,lin.r);

    vec3 emissiveBoost=vec3(redLed*mix(4.6,5.8,rawMode), redLed*mix(.26,.38,rawMode)+greenChroma*mix(.95,1.35,rawMode), redLed*mix(.34,.48,rawMode)+greenChroma*mix(.35,.55,rawMode))
                      +vec3(amberChroma*mix(1.30,1.75,rawMode), amberChroma*mix(.82,1.12,rawMode), amberChroma*.12);
    // Incandescent hot white-pink core burn strictly on bright crimson LED taillights!
    float redCore=smoothstep(.24,.56,redChroma)*smoothstep(.60,.86,redPurity);
    emissiveBoost+=vec3(1.65,.72,.78)*redCore*mix(1.75,2.35,rawMode);

    float bloomGain=mix(.54,.72,rawMode);
    vec3 hdr=lin*darkToe+emissiveBoost+bloom*bloomGain;

    // General CMOS highlight core clipping ONLY on ultra-bright emissives (never headlight-lit white cars!)
    float peak=max(hdr.r,max(hdr.g,hdr.b));
    float clipCore=smoothstep(1.25,2.45,peak);
    hdr+=vec3(clipCore*mix(.32,.52,rawMode)*peak);

    // Rich AgX filmic tone-map (preserves vibrant reds/golds/emeralds while rolling cores smoothly to white!)
    vec3 outCol=pow(agxNocturnal(hdr),vec3(.45455));

    // 2. Selective filmic vibrance: boost colorful lights & golden/crimson wet road reflections
    //    while keeping the white M4 paint clean, neutral pearl-white and dark shadows rich!
    float y=luma(outCol);
    float maxC=max(outCol.r,max(outCol.g,outCol.b));
    float minC=min(outCol.r,min(outCol.g,outCol.b));
    float satVal=(maxC-minC)/max(maxC,1e-4);
    float vibrance=mix(1.26,1.18,rawMode);
    // Protect neutral white car paint (low satVal) from tinting while boosting colored lights & warm/red wet puddles!
    float colorPop=mix(1.04,vibrance,smoothstep(.10,.45,satVal)*smoothstep(.04,.22,y));
    outCol=mix(vec3(y),outCol,colorPop);

    // Subtle rich contrast curve (deepens blacks slightly while keeping midtones & brights lively!)
    outCol=mix(outCol,outCol*outCol*(3.-2.*outCol),mix(.16,.22,rawMode));

    // 3. Natural dark lens vignette (subtle in Night Cam, stronger dashcam vignette in Raw Cam)
    float r2=dot(uv-.5,uv-.5);
    float vig=1.-mix(.28,.48,rawMode)*r2;
    outCol*=max(.30,vig);

    // 4. Fine, organic, dark (non-whitening!) 24fps high-ISO CMOS grain:
    //    Zero grain in pitch-black trees/sky, fine tactile grit across road & car midtones.
    float frameSeed=floor(camTime*24.);
    vec2 gCoord=floor(gl_FragCoord.xy*(rawMode>.5?.90:1.));
    vec2 seedOff=vec2(fract(frameSeed*.137)*313.7,fract(frameSeed*.291)*521.3);
    float nLuma=hash12(gCoord+seedOff)-.5;
    vec3 nChroma=hash32(gCoord+seedOff*1.73)-.5;
    float midDarkMask=smoothstep(.03,.16,y)*pow(clamp(1.-y*.95,0.,1.),1.25);
    float grainAmt=mix(.026,.048,rawMode)*midDarkMask;
    outCol+=vec3(nLuma)*grainAmt+nChroma*(grainAmt*.28);
    return clamp(outCol+dither,0.,1.);
}

vec2 cameraWarpUV(vec2 uv){
    if(camFilter==0)return uv;
    vec2 centered=uv-.5;
    float r2=dot(centered,centered);
    float k=camFilter==2?.045:.012;
    float zoom=1./(1.+k*.52);
    return clamp(.5+centered*(1.+k*r2)*zoom,.001,.999);
}

vec3 cameraOptics(vec2 uv,vec3 edgeCol){
    if(camFilter==0)return edgeCol;
    vec2 px=1./vec2(textureSize(texture0,0));
    vec2 centered=uv-.5;
    float r2=dot(centered,centered);
    float rawMode=camFilter==2?1.:0.;
    // Micro-clarity on car/puddles in Night Cam (crisp tactile realism!),
    // with gentle vertical wet-asphalt reflection diffusion & authentic glass edge CA.
    float roadZone=smoothstep(.52,.82,uv.y);
    vec2 ox=vec2(px.x*mix(1.0,1.45,rawMode),0.);
    vec2 oy=vec2(0.,px.y*mix(1.15,1.65,rawMode)*(1.+.75*roadZone));
    vec3 localAvg=(edgeCol*2.
                  +readPixel(clamp(uv+ox,.001,.999))+readPixel(clamp(uv-ox,.001,.999))
                  +readPixel(clamp(uv+oy,.001,.999))+readPixel(clamp(uv-oy,.001,.999)))/6.;
    // Subtle radial glass chromatic aberration near frame edges (center stays razor-clean).
    vec2 ca=centered*(mix(.0016,.0034,rawMode)*r2*2.2);
    vec3 fringing=vec3(
        readPixel(clamp(uv+ca,.001,.999)).r,
        edgeCol.g,
        readPixel(clamp(uv-ca,.001,.999)).b);
    // Night Cam: crisp clarity in upper/car area, softly diffused wet reflections on road.
    // Raw Cam: slightly softer real-lens optical focus + stronger edge CA.
    vec3 crisp=clamp(fringing+(fringing-localAvg)*mix(.28,.08,rawMode),0.,1.);
    float softMix=mix(.14+.32*roadZone, .48+.24*roadZone, rawMode);
    return mix(crisp,localAvg,softMix);
}

vec3 sampleCamBloom(vec2 uv){
    vec3 b=texture(glowMap,uv).rgb;
    if(camFilter==0)return b;
    vec2 px=1./vec2(textureSize(glowMap,0));
    float rawMode=camFilter==2?1.:0.;
    // Crisp tight halation core + gentle horizontal/vertical night-lens glow halo.
    vec2 hOff=vec2(px.x*mix(2.6,4.6,rawMode),0.);
    vec2 vOff=vec2(0.,px.y*mix(2.2,3.8,rawMode));
    vec3 veil=(texture(glowMap,clamp(uv+hOff,.002,.998)).rgb
              +texture(glowMap,clamp(uv-hOff,.002,.998)).rgb)*.24
             +(texture(glowMap,clamp(uv+vOff,.002,.998)).rgb
              +texture(glowMap,clamp(uv-vOff,.002,.998)).rgb)*.18;
    return b*.82+veil;
}

float noise2(vec2 p){
    vec2 i=floor(p),f=fract(p);
    f=f*f*(3.-2.*f);
    return mix(mix(hash12(i),hash12(i+vec2(1,0)),f.x),
               mix(hash12(i+vec2(0,1)),hash12(i+1.),f.x),f.y);
}
vec4 fineRunner(vec2 uv,float t,vec2 grid,float seedOff,float speedNorm,float lateral){
    vec2 p=uv;
    p.x+=p.y*lateral*.22;
    float drift=t*(.18+.38*speedNorm);
    vec2 st=p*grid;
    vec2 colId=floor(st);
    float colR=hash12(vec2(colId.x,seedOff));
    st.y+=drift*(.65+.60*colR)+colR*23.1;
    vec2 cell=floor(st);
    vec2 gv=fract(st)-.5;
    vec3 rnd=hash32(cell+vec2(seedOff*5.7,seedOff*11.3));
    if(rnd.z<.54)return vec4(0.);
    float life=fract(t*(.18+.16*rnd.x+.14*speedNorm)+rnd.y);
    float vol=smoothstep(0.,.10,life)*(1.-smoothstep(.55,1.,life));
    if(vol<=.01)return vec4(0.);
    float stepPhase=life*6.2831+rnd.y*6.2831;
    float slideY=.32-life*.66-.035*sin(stepPhase*2.);
    float meander=clamp((rnd.x-.5)*.54+.06*sin(st.y*2.8+rnd.y*6.28),-.36,.36);
    vec2 d=gv-vec2(meander,slideY);
    vec2 dIso=d*vec2(grid.y/grid.x,1.);
    float r=(.020+.015*rnd.y)*(.55+.45*vol);
    float taper=1.+clamp(dIso.y*1.9,-.22,.85);
    vec2 tear=vec2(dIso.x*taper,dIso.y*.78);
    float dist=length(tear);
    float head=smoothstep(r,r*.60,dist)*vol;
    vec2 nHead=(dist<r)?(tear/max(r,1e-4))*head:vec2(0.);
    float behind=smoothstep(.0,.04,d.y)*smoothstep(.38,.03,d.y);
    float pinchIdx=floor(gv.y*16.+rnd.x*7.);
    float pinchRnd=hash12(cell+vec2(pinchIdx,seedOff));
    vec2 subD=vec2(dIso.x+(pinchRnd-.5)*.009,(fract(gv.y*16.+rnd.x*7.)-.5)*.065);
    float rSub=(.005+.006*pinchRnd)*(1.-clamp(d.y*2.4,0.,1.));
    float distSub=length(subD);
    float sub=smoothstep(rSub,rSub*.55,distSub)*behind*step(.34,pinchRnd)*vol;
    vec2 nSub=(distSub<rSub)?(subD/max(rSub,1e-4))*sub:vec2(0.);
    float film=smoothstep(.007,.001,abs(dIso.x))*behind*.24*vol;
    return vec4(nHead+nSub*.75,clamp(max(head,sub),0.,1.),clamp(film+sub*.2,0.,1.));
}
vec3 fineBeads(vec2 uv,float t,float scale,float seedOff,float speedNorm){
    vec2 st=uv*scale;
    vec2 id=floor(st);
    vec2 gv=fract(st)-.5;
    vec3 rnd=hash32(id+vec2(seedOff*17.1,seedOff*9.3));
    if(rnd.z<.52)return vec3(0.);
    float life=fract(t*(.22+.26*rnd.x+.20*speedNorm)+rnd.y);
    float env=smoothstep(0.,.06,life)*(1.-smoothstep(.52,1.,life));
    if(env<=.01)return vec3(0.);
    vec2 center=(rnd.xy-.5)*.68;
    center.y-=life*.04;
    vec2 d=gv-center;
    vec2 sag=vec2(d.x*(1.+clamp(d.y*.9,-.1,.3)),d.y*.92);
    float r=(.020+.028*rnd.z*rnd.z)*(.65+.35*env);
    float dist=length(sag);
    if(dist>=r)return vec3(0.);
    float mask=smoothstep(r,r*.58,dist)*env;
    return vec3((sag/max(r,1e-4))*mask,mask);
}

void main(){
    vec2 uv=cameraWarpUV(fragTexCoord);
    vec3 edgeCol=cameraOptics(uv,filterEdges(uv));
    if(night==0){finalColor=vec4(edgeCol,1.);return;}
    vec3 bloom=sampleCamBloom(uv);
    float dither=(ign(gl_FragCoord.xy)-.5)/255.;
    vec3 baseCol=gradeNight(edgeCol,uv,bloom,dither);

    // Fused un-centered organic camera lens rain (eliminates 1 full-screen 4x MSAA resolve + pass!).
    float intensity=rainParams.z;
    if(intensity<=.003){finalColor=vec4(baseCol,1.);return;}
    float t=rainParams.x;
    float speedNorm=rainParams.y;
    float stormFlash=rainParams.w;
    float lateral=rainMotion.x;
    float aspect=rainMotion.y;
    float density=clamp(rainMotion.w,.35,2.0);

    vec2 p=(uv-.5)*vec2(aspect,1.);
    vec2 driftCenter=vec2(lateral*.28+sin(t*.42)*.08,-.06+.06*cos(t*.31));
    vec2 rel=p-driftCenter;
    float organicWave=noise2(p*1.65+vec2(t*.18,-t*.12))*.36;
    float sideBias=smoothstep(.18,.95,abs(rel.x)*.78+max(0.,rel.y)*.42+organicWave);
    float sparseCenter=.16*smoothstep(.52,.85,noise2(p*3.1+vec2(-t*.15,t*.22)));
    float sprayMask=clamp(max(sideBias*.85,sparseCenter),0.,1.);
    if(sprayMask<=.008){finalColor=vec4(baseCol,1.);return;}

    vec2 windP=p+vec2(-lateral*.09*speedNorm,speedNorm*.045*p.y);
    vec4 runA=fineRunner(windP,t,vec2(12.5,6.4),1.3,speedNorm,lateral);
    vec4 runB=fineRunner(windP+vec2(.43,.27),t*1.15+5.1,vec2(17.5,9.0),6.2,speedNorm,lateral);
    vec3 beadA=fineBeads(windP,t,15.5,3.4,speedNorm);
    vec3 beadB=fineBeads(p+vec2(.29,.51),t*1.25+11.2,25.0,12.8,speedNorm);

    float densScale=smoothstep(.20,1.0,density);
    float mRun=max(runA.z,runB.z*densScale);
    float mBead=max(beadA.z,beadB.z*densScale*.85);
    float dropMask=clamp(max(mRun,mBead)*sprayMask,0.,1.);
    float trailMask=clamp((runA.w+runB.w*densScale*.7)*sprayMask,0.,1.);
    if(max(dropMask,trailMask)*intensity<=.003){finalColor=vec4(baseCol,1.);return;}

    vec2 Nxy=runA.xy*step(.01,runA.z)
            +runB.xy*(step(.01,runB.z)*densScale*.85)
            +beadA.xy*step(.01,beadA.z)
            +beadB.xy*(step(.01,beadB.z)*densScale*.75);
    float nLen2=dot(Nxy,Nxy);
    if(nLen2>.94)Nxy*=inversesqrt(nLen2/.94);
    float Nz=sqrt(max(.06,1.-dot(Nxy,Nxy)));
    vec3 N=vec3(Nxy,Nz);

    vec2 pxAspect=vec2(1./aspect,1.);
    vec2 refrOff=-N.xy*pxAspect*(.018*intensity);
    vec2 uvG=clamp(uv+refrOff,.002,.998);
    vec3 refrRaw;
    refrRaw.r=textureLod(texture0,clamp(uv+refrOff*.95,.002,.998),0.).r;
    refrRaw.g=textureLod(texture0,uvG,0.).g;
    refrRaw.b=textureLod(texture0,clamp(uv+refrOff*1.05,.002,.998),0.).b;
    vec3 lensGlow=textureLod(glowMap,uvG,0.).rgb;
    vec3 refrCol=gradeNight(refrRaw,uvG,lensGlow,dither);

    vec3 outCol=mix(baseCol,mix(baseCol,refrCol,.32),trailMask*intensity);
    outCol=mix(outCol,refrCol,clamp(dropMask*intensity*.76,0.,1.));
    finalColor=vec4(outCol,1.);
}
