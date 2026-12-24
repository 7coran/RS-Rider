using System.Collections.Concurrent;

namespace Rider.Voice;

/// <summary>One thing that can be said, in all the ways it may be said. Words in small letters; a letter or number is written as it is spoken: "eff three".</summary>
public sealed record Phrase(string Id, params string[] Says)
{
    /// <summary>It may be guessed at: when nothing else that can be said comes near, it is handed over although it wasn't clear, with <see cref="Heard.Sure"/> below <see cref="Ears.Clear"/>. Only for what the game shows first and does after a yes.</summary>
    public bool Guess { get; init; }
}

/// <summary>A command that was understood. <paramref name="Sure"/> runs from 0 to 1.</summary>
public readonly record struct Heard(string Id, string Said, float Sure);

/// <summary>Where sound comes from: the computer's microphone, or a file in tests. 16000 samples a second, one channel.</summary>
public interface IMicrophone : IDisposable
{
    string Name { get; } string? Trouble { get; }
    /// <summary>Takes what came in since the last time and never waits.</summary>
    /// <returns>How many samples were written.</returns>
    int Read(Span<float> into);
}

/// <summary>
/// Listens for the few phrases the game gives it and for nothing else. Sound is worked on in memory, on this computer, and forgotten within seconds: never written, never sent.
/// Nobody is heard until <see cref="Listen"/>. Then a command counts only after the game's name for itself ("hey rider, turn round") or within a few seconds of <see cref="Attend"/>.
/// </summary>
public sealed partial class Ears : IDisposable
{
    readonly ConcurrentQueue<Heard> _heard = new(); readonly string _models;
    /// <param name="models">The folder with the nets, see <see cref="Fetched"/>.</param>
    public Ears(string models) => _models = models;

    /// <summary>What the player says first, as it is shown to them.</summary>
    public const string Name = "Hey Rider";
    /// <summary>From here on something was heard clearly; below, it is a guess.</summary>
    public const float Clear = 0.4f;
    /// <summary>What can be said at this moment. May change at any time; the same list again costs nothing.</summary>
    public IReadOnlyList<Phrase> Phrases { get; set; } = [];
    /// <summary>The name doesn't count: only a button or a question of the game (<see cref="Attend"/>) opens the ears.</summary>
    public bool OnlyAsked { get; set; }
    /// <summary>The game itself is saying words that could be taken for a command: what comes in meanwhile is silence to the ears.</summary>
    public bool Deaf { get; set; }
    /// <summary>For so many seconds from now a command counts without the name. For a button, and after a question.</summary>
    public void Attend(float seconds) => _attend = Math.Max(_attend, _clock + seconds);
    /// <summary>The microphone is open.</summary>
    public bool Listening { get; private set; }
    /// <summary>The name was heard or a button pressed: a command counts now.</summary>
    public bool Attends => Listening && (_open || _attend > _clock);
    /// <summary>How loud it is at the microphone, 0 to 1, for the little bar.</summary>
    public float Level { get; private set; }
    /// <summary>What is wrong, in words for the player, or null.</summary>
    public string? Trouble { get; private set; }
    /// <summary>The next command that was understood. A phrase that sounded like one but wasn't clear enough comes with an empty Id, once, and only after the name.</summary>
    public bool TryHear(out Heard heard) => _heard.TryDequeue(out heard);
    /// <summary>For tests and pictures: as if it had been said.</summary>
    public void Pretend(Heard heard) => _heard.Enqueue(heard);
    /// <summary>For tests and pictures: as if the microphone were open.</summary>
    public void Pretend(bool listening, float level = 0.3f) => (Listening, Level) = (listening, level);
    double _attend; double _clock;
}
