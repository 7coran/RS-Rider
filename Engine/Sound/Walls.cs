namespace Sapien.Sound;

/// <summary>From the level's solids (<see cref="ISolids"/>) to what sound asks about them.</summary>
public static class Walls
{
    /// <summary>For <see cref="SoundEngine"/>: asked from the game's thread and from the echo's.</summary>
    public static SoundRay In(ISolids solids) => (System.Numerics.Vector3 from, System.Numerics.Vector3 way, float far, out SoundHit hit) =>
    {
        bool met = solids.Ray(from, way, far, out Touch touch);
        hit = met ? new SoundHit { Far = touch.Far, Normal = touch.Normal, Matter = touch.Surface == Surface.Tree ? Matter.Cloth : MatterOf(touch.Surface) } /* leaves give nothing back */ : default;
        return met;
    };

    public static Matter MatterOf(Surface s) => s switch
    {
        Surface.Earth or Surface.Green or Surface.Yard => Matter.Earth,
        Surface.Wood or Surface.Tree => Matter.Wood,
        Surface.Metal => Matter.Metal,
        Surface.Water or Surface.RiverBed => Matter.Water, // the river stands over its bed
        Surface.Cloth => Matter.Cloth,
        Surface.Glass => Matter.Glass,
        Surface.Bone => Matter.Bone,
        _ => Matter.Stone,
    };

    /// <summary>For <see cref="BodySeen.Under"/>.</summary>
    public static Ground GroundOf(Surface s) => s switch
    {
        Surface.Earth or Surface.Yard => Ground.Gravel,
        Surface.Green => Ground.Grass,
        Surface.Wood or Surface.Tree => Ground.Wood,
        Surface.Metal => Ground.Metal,
        Surface.Water or Surface.RiverBed => Ground.Water,
        Surface.Bone => Ground.Bones,
        Surface.Street => Ground.Cobble,
        _ => Ground.Stone,
    };
}
