#version 300 es
precision highp float;
precision highp int;
precision highp sampler2D;
in vec2 fragTexCoord;
uniform sampler2D texture0,sceneDepth;
uniform int movingWorld;
uniform vec3 velocity; // camera right, up, forward, metres per second
uniform vec4 projectionInfo; // half extents at unit depth, camera height, shutter time
uniform vec3 vertical; // world up expressed in camera coordinates
out vec4 finalColor;

// Interleaved gradient noise eliminates discrete stepping/ghosting on long high-speed streaks.
float ign(vec2 p){return fract(52.9829189*fract(dot(p,vec2(.06711056,.00583715))));}

void main(){
    vec2 uv=fragTexCoord;
    gl_FragDepth=movingWorld!=0?textureLod(sceneDepth,uv,0.).r:gl_FragCoord.z;
    vec2 screen=2.*uv-1.;
    vec2 ray=screen*projectionInfo.xy;
    float elevation=dot(vec3(ray,1.),vertical);
    // Estimate range from the wet asphalt plane and roadside guardrail/forest corridor.
    float ground=max(0.,-elevation)/max(.80,projectionInfo.z);
    float verge=abs(ray.x)/7.2;
    float inverseDepth=clamp(max(ground,verge),.006,.30);
    // Dynamically anchor focus to the true velocity vanishing point (shifts naturally during turns/drifts, never locked to screen center!).
    vec2 vanish=clamp(velocity.xy/max(14.,abs(velocity.z)+8.)/projectionInfo.xy,vec2(-.42),vec2(.42));
    vec2 fromFocus=screen-vanish;
    float focusDist=length(fromFocus*vec2(.92,.78));
    float peripheral=smoothstep(.16,1.05,focusDist);
    float sky=1.-.85*smoothstep(.14,.62,elevation);
    vec2 flow=(ray*velocity.z-velocity.xy)*projectionInfo.w*inverseDepth/(2.*projectionInfo.xy);
    flow*=mix(.08,1.22,peripheral)*sky;
    vec2 size=movingWorld!=0?vec2(1920.,1080.):vec2(textureSize(texture0,0));
    float pixels=length(flow*size);
    // Lengthen the existing shutter only at the fast-moving side verges.
    // Keep the original tap budget, focus point and sky attenuation.
    float rush=smoothstep(36.,68.,velocity.z)*smoothstep(.42,.93,abs(screen.x))
               *(1.-smoothstep(.24,.56,elevation))*smoothstep(.9,4.,pixels);
    flow*=1.+.32*rush;
    float limit=size.y*.062;
    flow*=min(1.,limit/max(.001,pixels*(1.+.32*rush)));
    vec3 center=textureLod(texture0,uv,0.).rgb;
    if(movingWorld!=0 && pixels<2.6){
        // Recover fine contrast around the focus point without sharpening trails.
        vec2 d=1./vec2(textureSize(texture0,0));
        vec3 mean=(textureLod(texture0,uv+vec2(d.x,0.),0.).rgb+
                   textureLod(texture0,uv-vec2(d.x,0.),0.).rgb+
                   textureLod(texture0,uv+vec2(0.,d.y),0.).rgb+
                   textureLod(texture0,uv-vec2(0.,d.y),0.).rgb)*.25;
        // Compensate for bilinear softness at fractional texel positions.
        // Avoid a bright outline along signs, lamps and brake lights.
        vec2 phase=fract(uv*vec2(textureSize(texture0,0))-.5);
        float softness=dot(phase,1.-phase)*2.;
        vec3 detail=center-mean;
        float contrast=max(abs(detail.r),max(abs(detail.g),abs(detail.b)));
        float gain=mix(.24,.56,softness)*(1.-smoothstep(.65,2.6,pixels));
        center=clamp(center+detail*(gain/(1.+18.*contrast)),0.,1.);
    }
    if(pixels<.65){finalColor=vec4(center,1.);return;}
    // Blue-noise jittered symmetric cinema shutter: silky continuous velocity streaks
    // without artificial radial lens distortion rings.
    int pairs=clamp(int(ceil(min(pixels,limit)*.18)),2,8);
    float jitter=ign(gl_FragCoord.xy)-.5;
    vec3 cLin=center*center;
    vec3 sum=cLin;
    float weight=1.;
    for(int i=1;i<=pairs;++i){
        float t=clamp((float(i)-.5+jitter)/float(pairs),.02,.98);
        float w=1.-.42*t*t;
        vec2 offset=flow*(.54*t);
        vec3 a=textureLod(texture0,clamp(uv+offset,vec2(.001),vec2(.999)),0.).rgb;
        vec3 b=textureLod(texture0,clamp(uv-offset,vec2(.001),vec2(.999)),0.).rgb;
        vec3 aLin=a*a,bLin=b*b;
        float ha=1.+.32*smoothstep(.35,.95,max(a.r,max(a.g,a.b)));
        float hb=1.+.32*smoothstep(.35,.95,max(b.r,max(b.g,b.b)));
        sum+=aLin*(w*ha)+bLin*(w*hb);
        weight+=w*(ha+hb);
    }
    vec3 blurred=sqrt(max(vec3(0.),sum/weight));
    finalColor=vec4(mix(center,blurred,.96*smoothstep(.65,2.6,pixels)),1.);
}
