using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;

namespace Rider.Voice;

/// <summary>
/// The net that hears the sounds of English: Kroko's streaming zipformer for English. It says how likely each piece of a word is, 25 times a second;
/// what words those are is decided in <see cref="Search"/>. One thread of the processor, never the graphics card.
/// </summary>
sealed class Net : IDisposable
{
    readonly InferenceSession _hears, _knows, _joins; readonly string[] _names, _results; readonly List<OrtValue> _state = []; readonly List<(long[] Shape, bool Whole)> _shapes = [];
    readonly Dictionary<(int, int), float[]> _after = []; readonly RunOptions _run = new(); readonly float[] _x;
    /// <summary>Hundredths of a second the net wants at once, and how many of them are new.</summary>
    public readonly int Wants, Moves; public readonly int Wide; public int Sounds { get; }

    public Net(string folder)
    {
        OrtEnv.Instance().DisableTelemetryEvents(); using var o = new SessionOptions { IntraOpNumThreads = 1, InterOpNumThreads = 1, ExecutionMode = ExecutionMode.ORT_SEQUENTIAL }; o.AddSessionConfigEntry("session.intra_op.allow_spinning", "0");
        (_hears, _knows, _joins) = (new(Path.Combine(folder, "hears.onnx"), o), new(Path.Combine(folder, "knows.onnx"), o), new(Path.Combine(folder, "joins.onnx"), o));
        var about = _hears.ModelMetadata.CustomMetadataMap; (Wants, Moves) = (int.Parse(about["T"]), int.Parse(about["decode_chunk_len"])); _x = new float[Wants * Bands.Many];
        _names = [.. _hears.InputMetadata.Keys.Order(StringComparer.Ordinal).OrderBy(n => n != "x")]; _results = ["encoder_out", .. _names.Skip(1).Select(n => "new_" + n)];
        foreach (string n in _names.Skip(1)) { var m = _hears.InputMetadata[n]; _shapes.Add(([.. m.Dimensions.Select(d => (long)Math.Max(d, 1))], m.ElementDataType == TensorElementType.Int64)); }
        Wide = _joins.InputMetadata["encoder_out"].Dimensions[1]; Sounds = _joins.OutputMetadata["logit"].Dimensions[1]; Forget();
    }
    /// <summary>As if nothing had been heard yet.</summary>
    public void Forget()
    {
        foreach (var v in _state) v.Dispose(); _state.Clear();
        foreach (var (shape, whole) in _shapes) { long n = 1; foreach (long d in shape) n *= d; _state.Add(whole ? OrtValue.CreateTensorValueFromMemory(new long[n], shape) : OrtValue.CreateTensorValueFromMemory(new float[n], shape)); }
    }
    /// <summary>Hears the next piece: <see cref="Wants"/> frames, of which the last few come again at the start of the next. Gives back a moment of <see cref="Wide"/> numbers for every four new ones.</summary>
    /// <param name="keep">False for a look ahead that leaves no trace: the same sound comes again, longer.</param>
    public float[] Hear(IReadOnlyList<float[]> frames, bool keep = true)
    {
        for (int i = 0; i < Wants; i++) frames[i].CopyTo(_x, i * Bands.Many);
        using var x = OrtValue.CreateTensorValueFromMemory(_x, [1, Wants, Bands.Many]); var into = new OrtValue[_names.Length]; into[0] = x; for (int i = 1; i < into.Length; i++) into[i] = _state[i - 1];
        var got = _hears.Run(_run, _names, into, _results); float[] all = got[0].GetTensorDataAsSpan<float>().ToArray(); got[0].Dispose();
        for (int i = 1; i < got.Count; i++) { if (!keep) { got[i].Dispose(); continue; } _state[i - 1].Dispose(); _state[i - 1] = got[i]; }
        return all;
    }
    /// <summary>What two sounds before do to the next one.</summary>
    float[] After((int, int) two)
    {
        if (_after.TryGetValue(two, out var known)) return known;
        using var y = OrtValue.CreateTensorValueFromMemory(new long[] { two.Item1, two.Item2 }, [1, 2]); using var got = _knows.Run(_run, ["y"], [y], ["decoder_out"]);
        if (_after.Count > 4000) _after.Clear(); return _after[two] = got[0].GetTensorDataAsSpan<float>().ToArray();
    }
    float[] _e = [], _d = [];
    /// <summary>How likely every sound is now, as logarithms, for each pair of sounds that may have come before.</summary>
    public void Join(ReadOnlySpan<float> moment, List<(int, int)> pairs, ref float[] into)
    {
        int n = pairs.Count, all = n * Wide; if (_e.Length < all) (_e, _d) = (new float[all * 2], new float[all * 2]); if (into.Length < n * Sounds) into = new float[n * Sounds * 2];
        for (int i = 0; i < n; i++) { moment.CopyTo(_e.AsSpan(i * Wide)); After(pairs[i]).CopyTo(_d, i * Wide); }
        using var e = OrtValue.CreateTensorValueFromMemory(OrtMemoryInfo.DefaultInstance, _e.AsMemory(0, all), [n, Wide]); using var d = OrtValue.CreateTensorValueFromMemory(OrtMemoryInfo.DefaultInstance, _d.AsMemory(0, all), [n, Wide]);
        using var got = _joins.Run(_run, ["encoder_out", "decoder_out"], [e, d], ["logit"]); var logit = got[0].GetTensorDataAsSpan<float>();
        for (int i = 0; i < n; i++)
        {
            var row = logit.Slice(i * Sounds, Sounds); float most = float.MinValue; foreach (float v in row) most = MathF.Max(most, v);
            float sum = 0; foreach (float v in row) sum += MathF.Exp(v - most); float less = most + MathF.Log(sum); for (int k = 0; k < Sounds; k++) into[i * Sounds + k] = row[k] - less;
        }
    }
    public void Dispose() { foreach (var v in _state) v.Dispose(); _state.Clear(); _hears.Dispose(); _knows.Dispose(); _joins.Dispose(); _run.Dispose(); }
}
