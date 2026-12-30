#version 300 es
precision highp float;
precision highp int;
precision highp sampler2D;
in vec3 vertexPosition,vertexNormal;
in vec4 vertexTangent,vertexColor;
in vec2 vertexTexCoord2;
in vec2 vertexTexCoord;
uniform mat4 mvp,matModel;
uniform vec3 pose,seatShift;
uniform vec4 control; // wheel, side, lean, nod
uniform int piece;
uniform vec3 wristPos[2],elbowPos[2];
uniform vec4 pedalPose;
uniform vec4 grips[2]; // angle, finger extension, clearance, crossover
out vec3 normal,world,rest;
out vec2 uv,sleeve;
mat2 spin(float a){return mat2(cos(a),sin(a),-sin(a),cos(a));}
const vec3 hub=vec3(-.378,.917,-.251);
vec3 column(vec3 p,float a,float side){
    p.x*=side;
    p.xy=spin(a*side)*p.xy;
    p.yz=spin(-asin(.38))*p.yz;
    return p;
}
// Solve the arm towards the palm so the sleeve and glove share a wrist.
vec3 elbowFor(vec3 shoulder,vec3 end,float lower,float side){
    vec3 axis=end-shoulder;
    float span=max(.001,length(axis));
    axis/=span;
    float reach=(.307*.307-lower*lower+span*span)/(2.*span);
    vec3 bend=vec3(side*.26,-1.,.12);
    bend=normalize(bend-axis*dot(axis,bend));
    // Ease into full extension rather than snapping the elbow straight.
    float h2=.307*.307-reach*reach;
    float height=sqrt(.00045+.5*(h2+sqrt(h2*h2+.000016)));
    return shoulder+axis*min(reach,.307)+bend*height;
}
void main(){
    vec3 p=vertexPosition,n=vertexNormal;
    rest=p;
    sleeve=vertexTangent.yw;
    uv=vertexTexCoord;
    float side=piece==0?(rest.x<-.378?-1.:1.):control.y;
    vec4 handPose=grips[side>0.?1:0];
    if(piece==0){
        if(uv.y>.5){
            sleeve=vec2(0);
            float lower=vertexTangent.x;
            float boot=vertexTangent.y;
            if(vertexTangent.z>0.){
                vec3 pivot=vec3(-.275,.337,-.535);
                float press=boot*(.132*pedalPose.z-.105*pedalPose.y);
                p.yz=spin(-press)*(p.yz-pivot.yz)+pivot.yz;
                n.yz=spin(-press)*n.yz;
                p.x-=.116*pedalPose.x*lower;
                p.z+=.030*pedalPose.y*lower;
                p.y+=.014*pedalPose.y*lower;
            }
        }else{
            float chest=smoothstep(.64,.89,p.y)*(1.-smoothstep(1.07,1.20,p.y));
            p.z-=pedalPose.w*chest;
            p.y+=pedalPose.w*chest*.5;
        }
        float upper=smoothstep(.57,1.20,p.y);
        p.x+=control.z*upper;
        p.z+=control.w*upper;
        float look=-control.x*.069*smoothstep(1.09,1.14,p.y);
        p.xz=spin(look)*(p.xz-vec2(-.378,.32))+vec2(-.378,.32);
        n.xz=spin(look)*n.xz;
    }
    if(piece==1 || sleeve.y>.001){
        float a=handPose.x;
        float open=handPose.y;
        float lift=handPose.z;
        vec4 other=grips[side>0.?0:1];
        float over=handPose.w;
        // Measure separation on the wheel in the two mirrored frames.
        // The moving glove passes on the driver side of the loaded wrist.
        float proximity=1.-smoothstep(.32,1.18,abs(cos(.5*(a+other.x)))*2.);
        float clearance=lift*lift*proximity;

        // Unhook the fingers first. Move radially clear of the leather
        // before withdrawing the palm towards the driver.
        vec3 grip=vec3(.171+.034*lift,0.,.003+.051*lift*lift);
        grip.z+=.061*over+.060*clearance;
        grip.x-=.035*over;
        vec3 arcOffset=vec3(-side*.045,.043,0.)*over;
        arcOffset.yz=spin(-asin(.38))*arcOffset.yz;
        vec3 contact=hub+column(grip,a,side);
        contact+=arcOffset;
        vec3 shoulder=vec3(-.378+side*.181+control.z*.78,.993,.283+control.w*.75);
        int id=side>0.?1:0;
        bool useLiveArm=piece==0 && length(elbowPos[id])>.1;
        // Extend the shoulder slightly at the top of a turn for the legacy arm.
        if(!useLiveArm)
            shoulder+=clamp(length(contact-shoulder)-.565,0.,.078)*normalize(contact-shoulder);

        vec3 tangent=column(vec3(0.,1.,0.),a,side);
        vec3 back=column(vec3(0.,0.,1.),a,side);
        // The authored palm stays rigid. Only the collar follows the arm.
        vec3 wristOffset=vec3(.010,-.028,.080);
        vec3 wrist=contact+column(wristOffset,a,side);
        vec3 elbow=elbowFor(shoulder,wrist,.305,side);
        // Keep the forearms on separate paths even at a rapid reversal.
        elbow.x+=side*(.041*over+.027*clearance+.021*other.w);
        elbow.y+=.054*over-.033*other.w;
        elbow.z+=.026*over;
        if(useLiveArm){
            elbow=elbowPos[id];
            wrist=wristPos[id];
        }
        if(piece==1){
            // The little finger peels away first and closes last.
            float stagger=.14*smoothstep(-.045,.04,p.y);
            float release=smoothstep(stagger,.86+stagger,open);
            // Keep a relaxed curl while transferring instead of splaying
            // the fingers completely straight on every quick reversal.
            float curl=release;
            vec3 mid=vertexColor.rgb*.255-.127;
            vec3 hand=mix(p,vertexTangent.xyz,curl)+4.*curl*(1.-curl)*(mid-.5*(p+vertexTangent.xyz));
            vec3 released=vec3(vertexTexCoord2,1.-abs(vertexTexCoord2.x)-abs(vertexTexCoord2.y));
            if(released.z<0.)released.xy=(1.-abs(released.yx))*sign(released.xy);
            n=normalize(mix(n,normalize(released),curl));
            p=contact+column(hand,a,side);
            n=column(n,a,side);
            // Align only the last section of the wrist with the sleeve.
            vec3 axis=normalize(elbow-wrist);
            vec3 heel=normalize(back-.28*tangent);
            vec3 turn=cross(heel,axis);
            float k=smoothstep(.054,.091,rest.z)*(1.-smoothstep(.006,.030,rest.y));
            float inv=1./max(.1,1.+dot(heel,axis));
            vec3 off=p-wrist;
            p+=k*(cross(turn,off)+cross(turn,cross(turn,off))*inv);
            n=normalize(n+k*(cross(turn,n)+cross(turn,cross(turn,n))*inv));
        }else{
            float t=vertexTangent.y;
            // Stop the gauntlet at the wrist crease, clear of the palm.
            if(piece==2)t-=.035*smoothstep(.84,1.04,t);
            vec3 u=elbow-shoulder,v=wrist-elbow;
            // Rounded elbow, continuous sleeve between shoulder and cuff.
            float k=t-.5;
            float hinge=abs(k)<.095?.5*(k+.095)*(k+.095)/.19:max(0.,k);
            vec3 center=shoulder+2.*(u*t+(v-u)*hinge);
            vec3 along=normalize(mix(u,v,clamp((k+.095)/.19,0.,1.)));
            // Shortest rotation from a hanging sleeve to the solved arm.
            // This frame stays continuous when an elbow passes the vertical.
            vec3 axis=cross(vec3(0.,-1.,0.),along);
            float inv=1./max(.01,1.-along.y);
            vec3 offset=vec3(vertexTangent.x,0.,vertexTangent.z);
            if(piece==0)offset*=1.+.215*smoothstep(.01,.21,t);
            if(piece==2)offset*=.86+.055*smoothstep(.86,.99,t);
            vec3 rotated=offset+cross(axis,offset)+cross(axis,cross(axis,offset))*inv;
            vec3 sleeveN=n+cross(axis,n)+cross(axis,cross(axis,n))*inv;
            // Distribute pronation along the forearm, with the elbow fixed.
            float turn=smoothstep(.53,1.,t)*side*(.32*a);
            rotated=rotated*cos(turn)+cross(along,rotated)*sin(turn);
            sleeveN=sleeveN*cos(turn)+cross(along,sleeveN)*sin(turn)
                    +along*dot(along,sleeveN)*(1.-cos(turn));
            p=mix(p,center+rotated,vertexTangent.w);
            n=normalize(mix(n,sleeveN,vertexTangent.w));
        }
    }
    p+=seatShift;
    p.y-=.45;
    p.xy=spin(pose.y)*p.xy;n.xy=spin(pose.y)*n.xy;
    p.yz=spin(pose.z)*p.yz;n.yz=spin(pose.z)*n.yz;
    p.y+=.45+pose.x;
    world=(matModel*vec4(p,1.)).xyz;
    normal=mat3(matModel)*n;
    gl_Position=mvp*vec4(p,1.);
}
