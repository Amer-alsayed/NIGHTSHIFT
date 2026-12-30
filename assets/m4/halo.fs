#version 300 es
precision highp float;
precision highp int;
precision highp sampler2D;
in vec2 fragTexCoord;
uniform sampler2D texture0;
uniform int stage;
uniform float radius;
uniform int camFilter;
out vec4 finalColor;

float luma(vec3 c){return dot(c,vec3(.2126,.7152,.0722));}
float karisWeight(vec3 c){return 1./(1.+luma(c));}

vec3 prefilterColor(vec3 srgb){
    // Decode display RGB to linear light so only genuine emissive lights bloom in the dark.
    vec3 c=pow(max(srgb,vec3(0.)),vec3(2.2));
    float lum=luma(c);
    float peak=max(c.r,max(c.g,c.b));
    if(camFilter==0){
        float redEnergy=max(0.,c.r-max(c.g,c.b)*.48);
        float metric=max(lum,max(peak*.82,redEnergy*1.08));
        float threshold=.72,knee=.18;
        float soft=clamp(metric-threshold+knee,0.,2.*knee);
        soft=soft*soft/(4.*knee+1e-5);
        float contrib=max(soft,metric-threshold)/max(metric,1e-4);
        float punch=1.+1.55*smoothstep(.82,.995,peak);
        return c*contrib*punch;
    }
    // Chroma-selective emissive extraction for Night Cam (1) and Raw Cam (2):
    // Catches crimson taillights, amber signs/puddles, emerald gantry signs & bright white headlights
    // WITHOUT blooming white car paint, rain streaks, or dark forest shadows!
    float rawMode=camFilter==2?1.:0.;
    float minC=min(c.r,min(c.g,c.b));
    // Pure crimson LED extraction: ignores dark red car paint, guardrails, gantry steel & rain streaks,
    // while catching genuine M4/traffic taillights, brake lights & bright red wet specular streaks!
    float redChroma=max(0.,c.r-max(c.g,c.b)*1.55);
    float redPurity=redChroma/max(c.r,1e-4);
    float redMask=smoothstep(.24,.52,redChroma)*smoothstep(.58,.86,redPurity);

    float greenChroma=max(0.,c.g-c.r*1.28)*smoothstep(.14,.36,c.g);
    float amberChroma=max(0.,min(c.r,c.g*1.65)-c.b*2.2)*smoothstep(.28,.56,c.r);
    // Keep whiteHot high so headlight-lit white cars NEVER bloom into white blobs—only real headlights/arrows/lightning!
    float whiteHot=smoothstep(.76,.96,minC)*peak;

    float redGlow=redMask*mix(2.9,3.7,rawMode);
    float greenGlow=smoothstep(.20,.58,greenChroma)*mix(.88,1.22,rawMode);
    float amberGlow=smoothstep(.24,.60,amberChroma)*mix(.92,1.28,rawMode);
    float whiteGlow=whiteHot*mix(1.40,1.85,rawMode);

    vec3 outGlow=vec3(0.);
    // Pure vivid ruby-crimson halation (slightly more B than G prevents muddy orange shift!)
    outGlow+=vec3(c.r*1.55,c.r*.09,c.r*.15)*redGlow;
    // Crisp emerald gantry glow
    outGlow+=vec3(c.r*.30,c.g*1.12,c.b*.92)*greenGlow;
    // Warm golden-amber sign & puddle glow
    outGlow+=vec3(c.r*1.18,c.g*.88,c.b*.18)*amberGlow;
    // Pure white headlight / arrow / lightning bloom
    outGlow+=c*whiteGlow;
    float specContrib=smoothstep(.78,.98,peak)*mix(.45,.72,rawMode);
    outGlow+=c*specContrib;
    return outGlow;
}

void main(){
    vec2 uv=fragTexCoord;
    vec2 px=1./vec2(textureSize(texture0,0));
    if(stage==0){
        vec3 c0=prefilterColor(textureLod(texture0,uv,0.).rgb);
        vec3 c1=prefilterColor(textureLod(texture0,uv+vec2(-px.x,-px.y),0.).rgb);
        vec3 c2=prefilterColor(textureLod(texture0,uv+vec2( px.x,-px.y),0.).rgb);
        vec3 c3=prefilterColor(textureLod(texture0,uv+vec2(-px.x, px.y),0.).rgb);
        vec3 c4=prefilterColor(textureLod(texture0,uv+vec2( px.x, px.y),0.).rgb);
        float w0=karisWeight(c0)*2.,w1=karisWeight(c1),w2=karisWeight(c2),w3=karisWeight(c3),w4=karisWeight(c4);
        vec3 outCol=(c0*w0+c1*w1+c2*w2+c3*w3+c4*w4)/max(1e-4,w0+w1+w2+w3+w4);
        finalColor=vec4(outCol,1.);
        return;
    }
    if(stage==1){
        // 13-tap Jimenez progressive downsample.
        vec3 a=textureLod(texture0,uv+px*vec2(-2., 2.),0.).rgb;
        vec3 b=textureLod(texture0,uv+px*vec2( 0., 2.),0.).rgb;
        vec3 c=textureLod(texture0,uv+px*vec2( 2., 2.),0.).rgb;
        vec3 d=textureLod(texture0,uv+px*vec2(-2., 0.),0.).rgb;
        vec3 e=textureLod(texture0,uv,0.).rgb;
        vec3 f=textureLod(texture0,uv+px*vec2( 2., 0.),0.).rgb;
        vec3 g=textureLod(texture0,uv+px*vec2(-2.,-2.),0.).rgb;
        vec3 h=textureLod(texture0,uv+px*vec2( 0.,-2.),0.).rgb;
        vec3 i=textureLod(texture0,uv+px*vec2( 2.,-2.),0.).rgb;
        vec3 j=textureLod(texture0,uv+px*vec2(-1., 1.),0.).rgb;
        vec3 k=textureLod(texture0,uv+px*vec2( 1., 1.),0.).rgb;
        vec3 l=textureLod(texture0,uv+px*vec2(-1.,-1.),0.).rgb;
        vec3 m=textureLod(texture0,uv+px*vec2( 1.,-1.),0.).rgb;
        vec3 sum=e*.125+(a+c+g+i)*.03125+(b+d+f+h)*.0625+(j+k+l+m)*.125;
        finalColor=vec4(max(sum,vec3(0.)),1.);
        return;
    }
    // stage == 2: 9-tap tent upsample; Night/Raw Cam widens optical halation for real night-lens glow.
    vec2 d=px*vec2(radius*(camFilter==2?1.42:(camFilter==1?1.28:1.16)),
                   radius*(camFilter==2?1.24:(camFilter==1?1.08:.96)));
    vec3 sum=textureLod(texture0,uv,0.).rgb*4.;
    sum+=(textureLod(texture0,uv+vec2(-d.x,0.),0.).rgb+textureLod(texture0,uv+vec2(d.x,0.),0.).rgb)*2.;
    sum+=(textureLod(texture0,uv+vec2(0.,-d.y),0.).rgb+textureLod(texture0,uv+vec2(0.,d.y),0.).rgb)*2.;
    sum+=textureLod(texture0,uv+vec2(-d.x,-d.y),0.).rgb+textureLod(texture0,uv+vec2( d.x,-d.y),0.).rgb
        +textureLod(texture0,uv+vec2(-d.x, d.y),0.).rgb+textureLod(texture0,uv+vec2( d.x, d.y),0.).rgb;
    float carry=camFilter==2?.76:(camFilter==1?.70:.62);
    finalColor=vec4(sum*(carry/16.),1.);
}
