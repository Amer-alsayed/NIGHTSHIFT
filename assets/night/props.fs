#version 300 es
precision highp float;
precision highp int;
precision highp sampler2D;
in vec3 worldPos,worldN;
in vec2 uv;
flat in int partId;
uniform sampler2D texture0;
uniform vec3 eye,lampTint;
uniform vec4 car; // x, z, sinYaw, cosYaw
uniform float time,stormZ,phaseOffset,drawLimit;
uniform int pass,headlights;
out vec4 finalColor;

float sq(float x){return x*x;}

void main(){
    if(pass==1 && worldPos.y<0.)discard;
    vec3 V=normalize(eye-worldPos);
    vec3 N=normalize(worldN);
    if(dot(N,V)<0.)N=-N;
    float nv=clamp(dot(N,V),0.,1.);
    float fres=pow(1.-nv,4.);
    float dist=distance(eye,worldPos);
    if(drawLimit>1. && dist>drawLimit)discard;

    // Player headlight spill on steel towers, trusses & retroreflective signs.
    vec2 delta=worldPos.xz-car.xy;
    float z=dot(delta,vec2(car.z,-car.w))-2.;
    float x=dot(delta,car.wz);
    float beam=0.;
    if(headlights>0 && z>0. && z<150.){
        float h=worldPos.y-.7;
        beam=exp(-sq((abs(x)-.66)/(.55+.34*z))-sq((h+.02*z)/(.35+.085*z)))/(1.+sq(z/44.));
        if(headlights>1)beam+=exp(-sq(x/(.75+.20*z))-sq(h/(.45+.11*z)))/(1.+sq(z/88.));
    }
    vec3 toCar=normalize(vec3(-delta.x,.7-worldPos.y,-delta.y));
    float facing=max(0.,dot(N,toCar));
    vec3 skyAmb=vec3(.016,.024,.040)*(.55+.45*N.y)+vec3(.30,.44,.65)*stormZ*(.22+.55*max(0.,N.y));
    vec3 col=vec3(0.);
    bool isEmissive=false;

    if(partId==0){
        // Chamfered damp concrete crash pedestal.
        vec3 base=vec3(.13,.145,.165);
        col=base*(skyAmb+vec3(.82,.92,1.)*beam*(.25+.75*facing));
    }else if(partId==1){
        // Wet galvanized steel mast & Warren box truss catching storm sky, headlights & lamp glow.
        vec3 metal=vec3(.22,.25,.29);
        vec3 R=reflect(-V,N);
        float rim=pow(1.-nv,3.6)*(.25+.85*stormZ);
        float spec=pow(max(0.,dot(R,toCar)),42.);
        col=metal*(skyAmb*1.25+vec3(.82,.92,1.)*beam*(.22+.72*facing))+
            vec3(.55,.72,.92)*(.16*rim+beam*spec*.45)+lampTint*.09*(.35+.65*max(0.,-N.y));
    }else if(partId==2){
        // Dark matte anodized aluminum sign cabinet / finned cobra-head luminaire housing.
        vec3 metal=vec3(.05,.06,.075);
        col=metal*(skyAmb*1.1+vec3(.82,.92,1.)*beam*(.2+.5*facing))+vec3(.34,.48,.66)*fres*(.12+.38*stormZ);
    }else if(partId==3){
        // Blazing HDR LED luminaire optical lens & overhead gantry floodlight bars!
        isEmissive=true;
        float edge=smoothstep(0.,.14,uv.x)*(1.-smoothstep(.86,1.,uv.x))*smoothstep(0.,.14,uv.y)*(1.-smoothstep(.86,1.,uv.y));
        float hdr=pass==0?2.45:3.5;
        col=lampTint*hdr*(.55+.45*edge);
    }else if(partId==4){
        // Subtle glowing side accent strip along cobra-head housing flanks.
        isEmissive=true;
        col=lampTint*(pass==0?1.35:1.85);
    }else if(partId==5 || partId==6 || partId==7 || partId==8){
        // Crisp 2048x1024 hardware-mipmapped + 16x anisotropic expressway sign graphics!
        // Zero jagged aliasing at any distance; crystal-readable typography & graphics!
        isEmissive=true;
        vec3 signTex=texture(texture0,uv).rgb;
        vec3 signLin=pow(max(signTex,vec3(0.)),vec3(2.2));
        if(partId==5){
            // Emerald-green floodlit & retroreflective directional sign (SHIBUYA • WANGAN).
            float retro=1.+.85*beam*(.4+.6*facing);
            col=signLin*(pass==0?1.35:2.1)*retro;
        }else if(partId==6){
            // Glowing amber LED matrix advisory sign (WET ROAD / HIGH SPEED CURVE AHEAD).
            float pulse=.96+.04*sin(time*1.6+phaseOffset*6.28);
            col=signLin*(pass==0?3.25:3.8)*pulse;
        }else if(partId==7){
            // Glowing amber 100 EXPRESS LANE sign.
            col=vec3(1.,.30,.035)*max(signLin.b,signLin.r)*(pass==0?1.75:2.2);
        }else{
            // Sequential-pulsing glowing amber curve-warning chevron beacon!
            float wave=.65+.35*sin(time*2.7-phaseOffset*.85);
            col=signLin*(pass==0?2.1:3.0)*(.75+.45*wave)*(1.+.45*beam);
        }
    }else if(partId==9){
        // Twin pulsing amber warning strobe domes atop curve beacons!
        isEmissive=true;
        float pulse=pow(.5+.5*sin(time*2.7-phaseOffset*.85),2.2);
        col=vec3(1.,.27,.026)*(pass==0?(1.15+.85*pulse):(1.6+1.1*pulse));
    }

    // Unified deep midnight Beer-Lambert fog (emissive signs remain crisp & readable from afar!).
    float nearFade=smoothstep(18.,75.,dist);
    float density=(isEmissive?.0016:.0060)*mix(.10,1.,nearFade);
    float fogAmt=1.-exp(-density*dist);
    if(drawLimit>1.){
        float dis=smoothstep(drawLimit-55.,drawLimit-4.,dist);
        fogAmt=max(fogAmt,dis);
    }
    vec3 rayDir=(worldPos-eye)/max(dist,.001);
    float horizonGlow=exp(-abs(rayDir.y)*5.8);
    vec3 nightFog=mix(vec3(.010,.016,.028),vec3(.026,.039,.059),horizonGlow)+stormZ*vec3(.16,.22,.32);
    vec3 outCol=mix(col,nightFog,fogAmt);
    if(pass==0){
        if(isEmissive){
            // Filmic highlight compression on bright signs so letters stay razor-sharp without white washout!
            vec3 tone=outCol/(1.+outCol*.42);
            outCol=pow(clamp(tone,0.,1.),vec3(.45455));
        }else{
            outCol=pow(clamp(outCol*(2.51*outCol+.03)/(outCol*(2.43*outCol+.59)+.14),0.,1.),vec3(.45455));
        }
    }
    finalColor=vec4(outCol,1.);
}
