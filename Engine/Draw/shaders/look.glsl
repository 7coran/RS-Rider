// How one style looks at one time of day: StyleLook in StyleTown.cs, field by field. Colours are linear.
struct Look
{
    vec4 fog, corner, rim, top, low, rays, cloud, disc, up, down, side, dye, own;       // fog.a: how fast it thickens; corner.a, rim.a: how strong; disc: way to the sun or moon, and its size; own: a variant's own: metres a tile of cobbles covers (0: the usual), how truly metal, wet stone and glass catch the light, soot, how large its stones are (1: the usual)
    float fogStart, glow, lit, wet, gain, calm, eclipse, stars, exposure, bloom, bloomFrom, haze, pad0, pad1, pad2; uint style;       // pad0: how much brighter, pad1: how much nearer to silver the player's own body is; style: 0 grim, 1 eclipse, 2 painted
    vec4 fire[8];       // where fires burn, and how tall; none: 0
    vec4 feet[24];      // what stands on the street near the eye, four to a row: six rows of x, then of y, of z, and of how wide; none: 0 wide
};
