#version 300 es
precision highp float;
precision highp int;
precision highp sampler2D;
in vec2 fragTexCoord;
uniform sampler2D texture0;
uniform vec2 texel;
uniform float radius;
out vec4 finalColor;

void main() {
    // 9-tap circular Kawase/Gaussian blur kernel for creamy GTA V-style frosted glass.
    vec2 o = texel * radius;
    vec3 c = texture(texture0, fragTexCoord).rgb * 0.20;
    c += texture(texture0, fragTexCoord + vec2( o.x,  0.0)).rgb * 0.12;
    c += texture(texture0, fragTexCoord + vec2(-o.x,  0.0)).rgb * 0.12;
    c += texture(texture0, fragTexCoord + vec2( 0.0,  o.y)).rgb * 0.12;
    c += texture(texture0, fragTexCoord + vec2( 0.0, -o.y)).rgb * 0.12;
    c += texture(texture0, fragTexCoord + vec2( o.x,  o.y) * 0.72).rgb * 0.08;
    c += texture(texture0, fragTexCoord + vec2(-o.x,  o.y) * 0.72).rgb * 0.08;
    c += texture(texture0, fragTexCoord + vec2( o.x, -o.y) * 0.72).rgb * 0.08;
    c += texture(texture0, fragTexCoord + vec2(-o.x, -o.y) * 0.72).rgb * 0.08;
    finalColor = vec4(c, 1.0);
}
