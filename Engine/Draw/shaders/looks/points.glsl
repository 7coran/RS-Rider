// What a look's own shader is told and may change. Each look has one file here, NAME.glsl, with Name_Surface, Name_Light, Name_Sky, Name_Picture and Name_Print; only the look of
// the scene is compiled in (LOOK, from Scene.Looks), so nothing here costs another look anything. For the trial of whole looks (Trials/Looks).

// role (a material's extras.role): what a thing is there. 1 to 15 are the soldiers' parts, the same in every look; 32 and up are the look's own.
const uint R_PLATE = 1, R_TRIM = 2, R_GOLD = 3, R_CLOTH = 4, R_CAPE = 5, R_WOOD = 6, R_LIGHT = 7, R_HELMET = 8, R_FINGER = 9, R_STRAP = 10, R_STUD = 11, R_UNDER = 12, R_BODY = 15;

float LookNoise(vec3 p) { vec3 i = floor(p), u = fract(p); u = u * u * (3 - 2 * u); float r[8]; for (int k = 0; k < 8; k++) { uvec3 c = uvec3(ivec3(i) + ivec3(k & 1, k >> 1 & 1, k >> 2) + 4096); r[k] = float(Hash(c.x + Hash(c.y + Hash(c.z))) >> 8) / 16777216.0; }
    return mix(mix(mix(r[0], r[1], u.x), mix(r[2], r[3], u.x), u.y), mix(mix(r[4], r[5], u.x), mix(r[6], r[7], u.x), u.y), u.z); }
// a few sizes of noise, 0 to 1 round 0.5
float LookCloud(vec3 p) { return LookNoise(p) * 0.5 + LookNoise(p * 2.03 + 7) * 0.27 + LookNoise(p * 4.1 + 13) * 0.15 + LookNoise(p * 8.3 + 29) * 0.08; }
// the normal bent by a height given in metres at three places a little apart
vec3 LookBump(vec3 normal, float here, float x, float y, float z, float apart) { vec3 d = vec3(x - here, y - here, z - here) / apart; return normalize(normal - (d - normal * dot(d, normal))); }
