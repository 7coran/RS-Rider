using System.Globalization;
using Rider.Body.Tests;

// The camera side's tests, without a camera: dotnet run -c Release --project Tests/Body [part of a name]
// With real films: films OUT FILE... (saves joints only), then tracks FILE... (counts steps in them)
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
return args.FirstOrDefault() switch { "tracks" => Tracks.Run(args[1..]), "films" => Films.Run(args[1..]), var only => Check.All(only ?? "") };
