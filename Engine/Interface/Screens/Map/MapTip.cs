namespace Sapien.Interface;

/// <summary>What is told about the mark or room under the pointer.</summary>
public sealed class MapTip
{
    public string Title = "", Kind = "", Text = "", Note = "";
    /// <summary>Chance of finding each quality, or none.</summary>
    public readonly float[] Chances = new float[5];
    public bool HasChances;
    public int Quality;

    public void Clear() { Title = Kind = Text = Note = ""; HasChances = false; Quality = -1; }
}
