// What the time of the year does to whatever grows (Mood.Season): g.season holds how far it is spring, autumn and winter.
void Season(Object o, uint kind, vec3 world, vec3 face, inout vec3 albedo, inout float rough)
{
    if ((o.flags & (SWAYS | STIRS)) == 0) return;
    vec3 autumn = vec3(1.9, 0.95, 0.35) * Lum(albedo) * 1.5; albedo = mix(albedo, autumn, g.season.y * 0.8);
}
