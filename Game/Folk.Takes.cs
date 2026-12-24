using System.Numerics;
using System.Runtime.InteropServices;
using Sapien.Engine;
using Sapien.Motion;

namespace Rider.Game
{
    /// <summary>For <see cref="Taker"/>: who stands on the stage and how, and the same put there again.</summary>
    sealed partial class Folk
    {
        /// <summary>The rider, ghosts, rivals and foes; everybody after them lives in the town.</summary>
        public const int Movers = Moving;
        public bool Stands(int i, out People.Standing seen) => _people.See(i, out seen);
        public (PersonModel?, float, uint) Dressed(int i) => _people.Dressed(i);
        public void Dresses(int i, PersonModel model, float size, uint paint) { if (model.Beast != null) _people.Dress(i, model, size); else _people.Dress(i, model); _people.Paint(i, paint); }
        public void Puts(int i, PersonModel model, float size, uint paint, ReadOnlySpan<Rows> bones, Vector3 at, float yaw, float speed, int doing)
        {
            Dresses(i, model, size, paint); if (model.Beast is { } beast) _people.ShowAnimal(i, new() { At = at, Yaw = yaw, Speed = speed, Doing = Has(beast, doing) ? doing : -1 }); else _people.Show(i, bones, at, yaw);
        }
        /// <summary>A file of another version may ask for a clip that isn't there.</summary>
        static bool Has(Sapien.Motion.Beast beast, int clip) { if (clip < 0) return false; try { return beast.Seconds(clip) > 0; } catch (IndexOutOfRangeException) { return false; } }
        /// <summary>Ends a frame in which the moving ones were put there by somebody else; the townspeople do what they do.</summary>
        public void Stage(Vector3 eye, float dt)
        {
            _dt = dt; var by = Passes; Passes = default; foreach (var p in _all) if (!p.Gone && Vector3.DistanceSquared(p.At, eye) < Far * Far) Stand(p); else _people.Hide(p.Number); Passes = by; _people.Update(eye, dt);
        }
        /// <summary>A model by a name that holds from one start of the game to the next, and back. Null for what this version no longer has.</summary>
        public string? Called(PersonModel m)
        {
            if (_dresser.Called(m) is { } worn) return "worn " + worn; foreach (var (name, b) in _beasts) if (b == m) return "beast " + name; foreach (var (name, p) in _puppets) if (p.Model == m) return "puppet " + name; return null;
        }
        public PersonModel? Model1(string called) => called.Split(' ', 2) switch { ["worn", var w] => _dresser.Known(w), ["beast", var b] => _beasts.GetValueOrDefault(b), ["puppet", var p] => _puppets.GetValueOrDefault(p)?.Model, _ => null };
    }

    sealed partial class Dresser
    {
        public string? Called(PersonModel m) { foreach (var (key, worn) in _worn) if (worn == m) return key; return null; }
        /// <summary>Somebody dressed as a key of <see cref="_worn"/> says, out of pieces that were read at the start.</summary>
        public PersonModel? Known(string key)
        {
            if (_worn.TryGetValue(key, out var made)) return made; string[] all = key.Split('|'), who = all[0].Split(' '); if (who.Length != 6 || !_bodies.ContainsKey(who[0])) return null; var what = new (string, int)[all.Length - 1];
            for (int i = 0; i < what.Length; i++) { string p = all[i + 1]; if (p.Length < 2 || !char.IsAsciiDigit(p[^1]) || !_pieces.ContainsKey(who[0] + "|" + p[..^1])) return null; what[i] = (p[..^1], p[^1] - '0'); }
            if (who[1] == "") return Wearing(who[0], null, what); if (!int.TryParse(who[1], out int hair) || !int.TryParse(who[2], out int skin) || !int.TryParse(who[3], out int jersey) || !int.TryParse(who[4], out int shorts) || (hair | skin | jersey | shorts) is < 0 or > 99) return null;
            var kind = Guise.Of(who[0]); int cut = 0; for (; cut < 20 && (kind.Haired(cut) is "" or "bald") != (who[5] == "True"); cut++) { } return Wearing(who[0], new Looks { Hair = cut % 20, HairHue = hair, Skin = skin, Jersey = jersey, Shorts = shorts }, what);
        }
    }
}

namespace Sapien.Engine
{
    sealed partial class People
    {
        /// <summary>Somebody as they stand: posed from outside, with their bones, or an animal in a clip, without.</summary>
        public ref struct Standing { public PersonModel Model; public float Size, Yaw, Speed; public uint Paint; public int Doing; public Vector3 At; public ReadOnlySpan<Rows> Bones; }
        public bool See(int i, out Standing seen)
        {
            seen = default; var p = _all[i]; if (!p.Shown || p.Model is not { } m || !p.Posed && m.Beast == null) return false; seen = new() { Model = m, Size = p.Size, Paint = p.Paint, At = p.State.At, Yaw = p.State.Yaw, Doing = -1 };
            if (m.Beast != null) (seen.Speed, seen.Doing) = (p.Does.Speed, p.Does.Doing); else seen.Bones = MemoryMarshal.Cast<Row3, Rows>(_scene.Bones.AsSpan(_firstBone + i * Bones, m.Far != null ? Math.Min(m.Made.Bones.Length, Bones) : Bones)); return true;
        }
        public (PersonModel?, float, uint) Dressed(int i) => (_all[i].Model, _all[i].Size, _all[i].Paint);
    }
}
