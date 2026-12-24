using SDL;
using static SDL.SDL3;

namespace Rider.Voice;

/// <summary>The computer's own microphone, through SDL, which the game's window uses already. It is shared: a stream or a call can use it at the same time. It shows up in Windows' list of programs that use the microphone, and Windows can forbid it.</summary>
public sealed unsafe class SdlMicrophone : IMicrophone
{
    SDL_AudioStream* _from; readonly ulong _opened; ulong _last; bool _came, _loud;
    public string Name { get; } = "Microphone"; public string? Trouble { get; private set; }

    /// <summary>Names of all microphones. Looking at the list turns none of them on.</summary>
    public static string[] List() { if (!SDL_InitSubSystem(SDL_InitFlags.SDL_INIT_AUDIO)) return []; using var ids = SDL_GetAudioRecordingDevices(); var all = new List<string>(); if (ids != null) for (int i = 0; i < ids.Count; i++) all.Add(SDL_GetAudioDeviceName(ids[i]) ?? "Microphone"); SDL_QuitSubSystem(SDL_InitFlags.SDL_INIT_AUDIO); return [.. all]; }

    /// <param name="wanted">A name from <see cref="List"/>, or empty for the one Windows uses.</param>
    public SdlMicrophone(string wanted = "")
    {
        _opened = _last = SDL_GetTicks(); if (!SDL_InitSubSystem(SDL_InitFlags.SDL_INIT_AUDIO)) { Trouble = "This computer gives no access to microphones"; return; }
        using var ids = SDL_GetAudioRecordingDevices(); if (ids == null || ids.Count == 0) { Trouble = "No microphone found"; return; }
        var pick = SDL_AUDIO_DEVICE_DEFAULT_RECORDING; for (int i = 0; i < ids.Count; i++) if (wanted != "" && SDL_GetAudioDeviceName(ids[i]) == wanted) pick = ids[i];
        Name = SDL_GetAudioDeviceName(pick) ?? Name; var want = new SDL_AudioSpec { format = SDL_AudioFormat.SDL_AUDIO_F32LE, channels = 1, freq = Bands.Rate };
        _from = SDL_OpenAudioDeviceStream(pick, &want, null, 0); if (_from == null || !SDL_ResumeAudioStreamDevice(_from)) Trouble = "The microphone can't be opened. Windows: Settings, Privacy, Microphone, allow desktop apps";
    }
    public int Read(Span<float> into)
    {
        if (_from == null) return 0; int got; fixed (float* to = into) got = SDL_GetAudioStreamData(_from, (nint)to, into.Length * sizeof(float));
        ulong now = SDL_GetTicks(); if (got < 0) { Trouble = "The microphone has gone. Plug it in and turn voice on again"; return 0; }
        int n = got / sizeof(float);
        if (n > 0) { (_last, _came) = (now, true); if (!_loud) foreach (float s in into[..n]) if (s != 0) { _loud = true; break; } }
        // Windows gives perfect silence to a program that may not listen
        Trouble = now - _last > 3000 ? _came ? "The microphone has gone. Plug it in and turn voice on again" : "The microphone sends nothing" : !_loud && now - _opened > 4000 ? "Only silence. Is the microphone muted, or forbidden in Windows' privacy settings?" : null;
        return n;
    }
    public void Dispose() { if (_from != null) { SDL_DestroyAudioStream(_from); _from = null; } SDL_QuitSubSystem(SDL_InitFlags.SDL_INIT_AUDIO); }
}
