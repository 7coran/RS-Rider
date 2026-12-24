// Snow that lies on whatever the sky can see (Mood.White).
void Snow(Object o, uint kind, vec3 world, vec3 face, inout vec3 albedo, inout vec3 normal, inout float rough, inout float metal)
{
    if (kind == K_WATER || kind == M_GLASS || kind == M_FLAME || o.body != NONE) return;
    float lies = g.white * smoothstep(0.35, 0.75, face.y) * Rained(world + face * 0.35);
    albedo = mix(albedo, vec3(0.82, 0.86, 0.92), lies); rough = mix(rough, 0.8, lies); metal *= 1 - lies;
}
