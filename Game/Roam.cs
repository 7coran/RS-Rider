using System.Numerics;
using Rider.Rules;
using SDL;

namespace Rider.Game
{
    /// <summary>
    /// Free-roam: the adventure with everything in it and no goal. Nobody is sent anywhere: the sign stays empty until the rider clicks a place or picks something from "What next?",
    /// and is empty again when that is over. Quests go on being counted, foes, work and people answer whoever stops at them. The other way is led: a preset adventure, or the next goal of the story.
    /// </summary>
    public sealed partial class Play
    {
        /// <summary>The rider wants no goals. Remembered from one start to the next.</summary>
        public bool Roams { get; private set; }
        /// <summary>No goal stands on the sign now: whatever was picked meanwhile leads as it always does, to its end.</summary>
        public bool Roaming => Roams && !JustRiding && !Tour.On;
        /// <summary>Told when it changes, for whoever remembers it.</summary>
        public Action? Roamed;

        /// <summary>The kind of last time, and nothing that is going on ends for it.</summary>
        public void Remember(bool free) { Roams = free; Fresh(); }
        /// <summary>Free from now on, or led again. Going free lets go of whatever goal there was; a trip of the rider's own keeps its stops.</summary>
        public void Roam(bool free, bool say = true)
        {
            bool had = free && !JustRiding && (Tour.On || !Roams); Roams = free;
            if (free)
            {
                // what a quick thing had set aside comes back when it is stopped, so everything is stopped
                if (Tour.On) { if (Routes.Now != RouteRide.Stage.None) Routes.Leave(); while (Tour.On) Tour.Stop(); }
                if (Wish != null) Lead((Spot?)null); (_beaten, _aim) = (0, "");
            }
            else Riding.Drift = null;
            Fresh(); Roamed?.Invoke(); if (!say) return;
            if (had) { Tell("Free-roam", 1); Put($"No goal any more: ride where you like, and stop for whatever you like. {(ByKeys ? "N" : "Back")} shows what there is to do.", Channel.Game, "", 0x0000B0); }
            else if (!free) Put("You are led to your next goal again.", Channel.Game, "", 0x0000B0);
        }
        /// <summary>May the goal be dropped just now? Not in the middle of a fight.</summary>
        public bool MayRoam => !JustRiding && Game.Fight == null && Game.Doing != Doing.Fighting;

        /// <summary>The sign of somebody who roams: only what they clicked themselves.</summary>
        void Aimless()
        {
            var was = Goal; (_at, _want) = (was?.What, null); _full &= Hero.Load > Hero.Room * 0.6f;
            (Goal, GoalName, GoalText) = (Wish, Wish == null ? "" : "Way to", Wish?.Say ?? ""); if (Goal != was && _left == Goal) _left = null;
            if (Routes.Now == RouteRide.Stage.None && (Goal != was || Riding.Goal == null != (Goal == null))) Riding.Lead(Goal?.At);
        }
        /// <summary>Whoever has their turns taken for them is shown around; whoever steers rides straight on until they do.</summary>
        bool Shown => Roaming && Follows && Wish == null && Routes.Now == RouteRide.Stage.None;
    }

    sealed class RoamKeys : Extra
    {
        public override IEnumerable<Shortcut> Keys => [new(SDL_Scancode.SDL_SCANCODE_O, "O", "no goal, or goals", () => S.Play.Roam(!S.Play.Roaming), () => S.Play.MayRoam)];
        protected override void Opened() { S.Play.Remember(S.Wants.Roams); S.Play.Roamed = () => { if (S.Wants.Roams == S.Play.Roams) return; S.Wants.Roams = S.Play.Roams; S.Remember(); }; }
    }
}

namespace Rider.Game.Old
{
    public sealed partial class Wants
    {
        /// <summary>The adventure is free-roam: no goals.</summary>
        public bool Roams { get; set; }
    }
}
