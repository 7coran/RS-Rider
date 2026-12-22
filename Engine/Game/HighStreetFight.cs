using System.Numerics;
using Sapien.Abilities;
using Sapien.Dungeon;
using Sapien.Loot;
using Sapien.Net;
using Sapien.Zone;

namespace Sapien.Game
{
    /// <summary>The slice's fight, beat by beat (Docs/SLICE.md): who comes into the street, where from, and what makes them come. Starts over when everybody there has died.</summary>
    sealed class HighStreetFight
    {
        /// <summary>One group. It comes once somebody is past <see cref="Past"/> (metres east), or once everybody before it is beaten and they have had a breath.</summary>
        readonly record struct Beat(float Past, Vector2 At, float Yaw, float Roams, MobKind[] Who, float Health = 1f);

        /// <summary>A bruiser takes a whole magazine, so that its long blow has to be broken or dodged.</summary>
        const float Big = 4f;

        /// <summary>Their guns against somebody in street clothes, who has eight of them to get past. The bruiser hits as hard as ever: he can be dodged.</summary>
        const float Shot = 0.6f;

        static readonly Beat[] Beats =
        [
            // two of them by the fruit stall, not looking
            new(-99f, new(11f, -5.5f), 90f, 9f, [MobKind.SmugglerHand, MobKind.SmugglerHand]),
            // the one with the long rifle under the far tree, and a hand with it: there from the start, too far off to be seen coming
            new(-99f, new(49f, -9.5f), 270f, 12f, [MobKind.SmugglerLookout, MobKind.SmugglerHand]),
            // before the cathedral
            new(4f, new(80f, -9f), 270f, 60f, [MobKind.SmugglerBruiser], Big),
            new(4f, new(77f, -7f), 270f, 60f, [MobKind.SmugglerHand]),
            // out of the lane, in the back of whoever walks on
            new(16f, new(-4.5f, 13f), 180f, 90f, [MobKind.SmugglerHand, MobKind.SmugglerHand]),
            // and two more the same way, for whoever stays at the far stalls
            new(40f, new(-4.5f, 13f), 180f, 110f, [MobKind.SmugglerHand, MobKind.SmugglerHand]),
        ];
        /// <summary>To try the prize on: comes a while after it has dropped, once in a night.</summary>
        static readonly Beat[] Encore = [new(0f, new(-4.5f, 13f), 180f, 110f, [MobKind.SmugglerHand, MobKind.SmugglerHand]), new(0f, new(-3f, 16f), 180f, 110f, [MobKind.SmugglerBruiser], Big)];
        const int EncoreAfter = 10 * 60;
        const int Breath = 6 * 60;
        /// <summary>Back at the gate after winning, this far west: the street fills again.</summary>
        const float Gate = -22f;

        readonly Realm _realm;
        readonly FoeStreet _street;
        readonly List<Squad?> _came = [];
        int _beatenAt, _encoreAt;
        bool _lost, _ready, _won;

        /// <summary>Something to read in the middle of the picture.</summary>
        public Action<string> Say = _ => { };
        /// <summary>For looking at the prize: it lies there a second after the start, and nobody comes.</summary>
        public bool AtOnce;

        public HighStreetFight(Realm realm, FoeStreet street)
        {
            (_realm, _street) = (realm, street);
            street.Ready = _ => { _came.Clear(); (_lost, _ready, _won, _beatenAt) = (false, true, false, 0); };
            street.Each = Step;
        }

        /// <summary>How many of the groups are beaten, and whether that is all of them.</summary>
        public int Beaten => _came.Count(Down);
        public bool Won => _came.Count >= Beats.Length && _came.All(Down);
        static bool Down(Squad? s) => s == null || s.Members.TrueForAll(f => f.Dead);

        /// <summary>The last of them is down: everybody finds the prize where they stand, a step ahead.</summary>
        void Finish(int tick)
        {
            _won = true;
            _encoreAt = tick + EncoreAfter;
            Console.WriteLine($"High Street: won at {tick / 60f:0.0} s");
            Say("The High Street is yours");
            foreach (var p in _realm.Players)
                // as good as this player can hold at once
                if (!p.Dead) p.Goods.Lay([Item.Gear(ItemCatalog.WeaponId(WeaponKind.Bellringer), p.Goods.Goods.Level + GearRules.LevelsAhead, Rarity.Epic, Trait.Slipstream)], Realm.On(_realm.Fight.Solids, p.Feet, p.Yaw, 0f, 1.5f), false);
        }

        void Step(int tick)
        {
            if (!_ready || _realm.Players.Count == 0) return;
            if (AtOnce) { if (!_won && tick > 660) Finish(tick); return; }
            bool all = true;
            float furthest = float.MinValue;
            foreach (var p in _realm.Players) { all &= p.Dead; if (!p.Dead) furthest = MathF.Max(furthest, p.Feet.X); }
            if (all) { _lost = true; return; }
            // somebody is back on their feet: the street is as it was
            if (_lost) { _ready = false; _street.Again(); return; }
            if (_won && _came.Count > Beats.Length && Won && furthest < Gate) { _ready = false; Say("Another night on the High Street"); _street.Again(); return; }
            if (_came.Count >= Beats.Length)
            {
                if (!_won && Won) Finish(tick);
                else if (_won && _came.Count == Beats.Length && tick >= _encoreAt) foreach (var last in Encore) Come(last, tick);
                return;
            }
            if (_came.Count > 0 && _came.TrueForAll(Down)) { if (_beatenAt == 0) _beatenAt = tick; } else _beatenAt = 0;
            var next = Beats[_came.Count];
            if (furthest < next.Past && (_beatenAt == 0 || tick < _beatenAt + Breath)) return;
            Come(next, tick);
        }

        void Come(in Beat next, int tick)
        {
            var at = Realm.On(_realm.Fight.Solids, new(next.At.X, 0f, next.At.Y), 0f, 0f, 0f);
            Console.WriteLine($"High Street: group {_came.Count + 1} comes at {tick / 60f:0.0} s, {Beaten} beaten");
            var squad = _street.Ground.Come(next.Who, at, at, next.Roams, next.Yaw, next.Health, next.Who[0] == MobKind.SmugglerBruiser ? 1f : Shot);
            // one street, one fight: whoever hears it comes, however far their own ground is
            if (squad != null) squad.Answers = 200f;
            _came.Add(squad);
            _beatenAt = 0;
        }
    }
}
