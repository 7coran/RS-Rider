using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using SDL;
using static SDL.SDL3;

namespace Sapien.Sound
{
    /// <summary>The computer's default sound device, through SDL3. It follows when the player plugs in headphones.</summary>
    sealed unsafe class SoundCard : IDisposable
    {
        readonly Mixer _mixer;
        readonly float[] _part = new float[4096];
        GCHandle _self;
        SDL_AudioStream* _stream;

        SoundCard(Mixer mixer) => _mixer = mixer;

        /// <summary>Null when there is none.</summary>
        public static SoundCard? TryOpen(Mixer mixer)
        {
            if (!SDL_InitSubSystem(SDL_InitFlags.SDL_INIT_AUDIO)) return null;
            var card = new SoundCard(mixer);
            card._self = GCHandle.Alloc(card);
            var spec = new SDL_AudioSpec { format = BitConverter.IsLittleEndian ? SDL_AudioFormat.SDL_AUDIO_F32LE : SDL_AudioFormat.SDL_AUDIO_F32BE, channels = 2, freq = Mixer.Rate };
            card._stream = SDL_OpenAudioDeviceStream(SDL_AUDIO_DEVICE_DEFAULT_PLAYBACK, &spec, &More, GCHandle.ToIntPtr(card._self));
            if (card._stream != null && SDL_ResumeAudioStreamDevice(card._stream)) return card;
            card.Dispose();
            return null;
        }

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
        static void More(nint user, SDL_AudioStream* stream, int wanted, int total)
        {
            var card = (SoundCard)GCHandle.FromIntPtr(user).Target!;
            for (int left = wanted / sizeof(float); left > 0;)
            {
                int n = Math.Min(left, card._part.Length);
                card._mixer.Render(card._part.AsSpan(0, n));
                fixed (float* p = card._part) SDL_PutAudioStreamData(stream, (nint)p, n * sizeof(float));
                left -= n;
            }
        }

        public void Dispose()
        {
            if (_stream != null) SDL_DestroyAudioStream(_stream); // waits for the last call of More
            _stream = null;
            if (_self.IsAllocated) _self.Free();
            SDL_QuitSubSystem(SDL_InitFlags.SDL_INIT_AUDIO);
        }
    }
}
