namespace Cerulion.Models;

/// <summary>
/// One player sprite layer in a save game: which layer it is, the definition its
/// state belongs to, where in that state chain it is, and the drawing values a mod
/// may have changed. Layer 1's offset is the player's weapon offset, so it is
/// restored from here rather than from a field of its own.
/// </summary>
public sealed class PSpriteModel
{
    public int Id;
    public string Definition = string.Empty;

    /// <summary>
    /// The weapon that pointed the layer, or empty when the player pawn did. It is
    /// what a frame action sees as <c>invoker</c>, so an overlay a weapon created
    /// keeps its caller across a load. The class whose block runs is
    /// <see cref="Definition"/>, which may differ.
    /// </summary>
    public string Caller = string.Empty;
    public int FrameIndex;
    public int Tics;
    public double X;
    public double Y;
    public double Alpha = 1;
    public double ScaleX = 1;
    public double ScaleY = 1;
    public int Flags;
}
