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
    /// The weapon whose state chain the layer runs, or empty for the player's own.
    /// It is what a frame action sees as <c>invoker</c>, so an overlay a weapon
    /// created keeps its owner across a load.
    /// </summary>
    public string OwnerWeapon = string.Empty;
    public int FrameIndex;
    public int Tics;
    public double X;
    public double Y;
    public double Alpha = 1;
    public double ScaleX = 1;
    public double ScaleY = 1;
    public int Flags;
}
