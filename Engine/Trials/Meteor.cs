namespace Sapien.Engine;

/// <summary>The change-speed trial's spell: a burning rock that lands 12 m ahead of the camera, and its button (G) on the hotbar.</summary>
sealed class Meteor
{
    const float Fall = 0.8f, After = 1.5f, Cooldown = 6;
    float _cast = float.NegativeInfinity, _x, _y, _z, _dirX, _dirZ;

    public void Press(float time, StreetCrowd crowd)
    {
        if (time - _cast < Cooldown) return;
        var c = crowd.Camera;
        float flat = MathF.Sqrt(c.LookX * c.LookX + c.LookZ * c.LookZ);
        (_dirX, _dirZ, _cast) = (c.LookX / flat, c.LookZ / flat, time);
        (_x, _z) = (c.X + _dirX * 12, c.Z + _dirZ * 12);
        _y = crowd.Ground(_x, _z);
    }

    /// <summary>Adds this moment's pieces, light and button to what the crowd has listed.</summary>
    public void Show(float time, StreetCrowd crowd)
    {
        float since = time - _cast;
        Button(crowd, since);
        if (since < 0 || since > Fall + After) return;
        if (since < Fall)
        {
            // from 25 m up and 10 m behind the target
            float t = since / Fall, k = 1 - t, x = _x - _dirX * 10 * k, y = _y + 25 * k, z = _z - _dirZ * 10 * k;
            for (int i = 0; i < 14; i++)
            {
                float back = i * 0.35f, wob = MathF.Sin(i * 2.4f + time * 9) * 0.12f * i / 4;
                float cool = 1 - i / 14f;
                Add(crowd, x - _dirX * back * 0.37f + _dirZ * wob, y + back * 0.93f, z - _dirZ * back * 0.37f - _dirX * wob, 0.75f - 0.02f * i, 9 * cool, 3.6f * cool * cool, 0.8f * cool * cool, 0.5f * cool);
            }
            Add(crowd, x, y, z, 0.6f, 14, 9, 4, 1);
            Light(crowd, x, y, z, 14, 30);
            return;
        }
        float age = since - Fall, left = 1 - age / After, soft = left * left;
        if (age < 0.25f) Add(crowd, _x, _y + 0.8f, _z, 2 + 8 * age, 16 * (1 - age * 4), 9 * (1 - age * 4), 4 * (1 - age * 4), 0);
        for (int i = 0; i < 60; i++)
        {
            float a = i * 2.39996f, out_ = 2.5f + i % 7 * 0.9f, rise = 3 + i % 5 * 1.4f, vy = rise - 9.8f * age, h = 0.2f + rise * age - 4.9f * age * age;
            if (h < 0) continue;
            float vx = MathF.Cos(a) * out_, vz = MathF.Sin(a) * out_;
            Add(crowd, _x + vx * age, _y + h, _z + vz * age, 0.03f, 10 * left, 4.5f * left, 1.2f * left, 0, -vx * 0.05f, -vy * 0.05f, -vz * 0.05f);
        }
        float ring = 1 + 4.5f * MathF.Sqrt(age / After);
        for (int i = 0; i < 40; i++)
        {
            float a = i * 0.15708f;
            Add(crowd, _x + MathF.Cos(a) * ring, _y + 0.1f, _z + MathF.Sin(a) * ring, 0.08f, 7 * soft, 2.6f * soft, 0.6f * soft, 0, -MathF.Sin(a) * ring * 0.16f, 0, MathF.Cos(a) * ring * 0.16f);
        }
        for (int i = 0; i < 18; i++)
        {
            float a = i * 2.39996f, r = (0.4f + i % 4 * 0.45f) * (0.6f + age), thick = 0.5f * soft;
            Add(crowd, _x + MathF.Cos(a) * r, _y + 0.5f + (0.5f + i % 3 * 0.5f) * age * 1.6f, _z + MathF.Sin(a) * r, 0.5f + 0.7f * age, 0.16f * thick, 0.13f * thick, 0.11f * thick, thick);
        }
        Light(crowd, _x, _y + 1.5f, _z, 14, 40 * soft);
    }

    static void Add(StreetCrowd c, float x, float y, float z, float size, float r, float g, float b, float a, float dx = 0, float dy = 0, float dz = 0)
    {
        if (c.SparkCount < StreetCrowd.MostSparks) c.Sparks[c.SparkCount++] = new() { X = x, Y = y, Z = z, Size = size, DX = dx, DY = dy, DZ = dz, Soft = 1, R = r, G = g, B = b, A = a };
    }

    static void Light(StreetCrowd c, float x, float y, float z, float range, float much)
    {
        if (c.LightCount < StreetCrowd.MostLights) c.Lights[c.LightCount++] = new() { X = x, Y = y, Z = z, Range = range, R = much, G = much * 0.45f, B = much * 0.12f };
    }

    static void Button(StreetCrowd c, float since)
    {
        const float X = 1362, Y = 984;
        c.Box(X, Y, 60, 60, 0, 0, 0, 0.75f);
        c.Box(X + 3, Y + 3, 54, 54, 0.85f, 0.38f, 0.08f, 1);
        c.Box(X + 18, Y + 20, 24, 24, 1, 0.8f, 0.35f, 1);
        if (since < Cooldown) c.Box(X + 3, Y + 3, 54, 54 * (1 - since / Cooldown), 0, 0, 0, 0.65f);
        c.Text("G", X + 7, Y + 4, 16, 1, 1, 1, 1);
    }
}
