using System.Globalization;
using Rider.Game;

// Rider ride | film OUT | try: Docs/DEVELOPING.md. Only ride opens a window.
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
// options alone mean the game itself, and so does a rider's file that was double-clicked
if (args.FirstOrDefault() is { } first && (first.StartsWith('-') || Report.Brought(first))) args = ["ride", .. args];
return args.FirstOrDefault() switch
{
    "try" => Trial.Run(args),
    "keys" => Trial.Keys(args),
    "listen" => Listen.Run(args),
    "sounds" => SoundTrial.Run(args),
    "swap" => SwapTrial.Run(args),
    "weight" => WeightTrial.Run(args),
    "bench" => BenchTrial.Run(),
    "train" => Trial.Train(args),
    "outing" => TrialOuting.Run(args),
    "feel" => Feel.Run(args),
    "routes" => RouteTrial.Run(args),
    "trips" => TripTrial.Run(args),
    "just" => JustTrial.Run(args),
    "steer" => SteerTrial.Run(args),
    "travel" => TravelTrial.Run(args),
    "film-route" => Rides.FilmRoute(args),
    "film" => Rides.Film(args),
    "spots" => Rides.Spots(args),
    "heads" => Look.Heads(args),
    "chart" => Rides.Chart(args),
    "views" => Views.Pictures(args),
    "settle" => Settle.Run(args),
    "weather" => Sky.Told(args),
    "trees" => Growing.Find(args),
    "lanterns" => AfterDark.Find(args),
    "shades" => AfterDark.Shade(args),
    "roofs" => Roofs.Find(args),
    "shore" => Shore.Find(args),
    "grass" => Lawn.Find(args),
    "pace" => Views.Pace(args),
    "people" => Look.People(args),
    "saddle" => SaddleTrial.Run(args),
    "things" => Shelf.Show(args),
    "film-bike" => FilmBike.Run(args),
    "film-meet" => FilmMeet.Run(args),
    "film-ride" => FilmRide.Run(args),
    "film-just" => FilmJust.Run(args),
    "steps" => StepTrial.Run(args),
    "ride-sound" => HearRide.Run(args),
    "film-options" => FilmOptions.Run(args),
    "film-test" => FilmTest.Run(args),
    "film-next" => FilmNext.Run(args),
    "film-statistics" => FilmStatistics.Run(args),
    "look" => Rider.Bike.Radios.Look(Console.Out),
    null or "ride" => Report.Safely(args, Rides.Window),
    // everything newer finds itself: [Verb("name")] on a static int X(string[] args), see Extras.cs
    _ => Extras.Do(args[0], args) ?? Unknown(args[0]),
};
static int Unknown(string what) { Console.WriteLine($"There is no \"{what}\". ride | film OUT [-moments 5,60] | try [-minutes 30] | routes [part of an id]"); return 1; }
