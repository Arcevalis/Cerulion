namespace Cerulion.ZSharp.Runtime;

/// <summary>
/// Packs the <c>Color</c> values scripts build. A <c>Color</c> is a plain
/// <c>0xAARRGGBB</c> integer, exactly as the reference describes it, so a script
/// can pass one where an integer is expected and store one in an <c>int</c> field.
/// </summary>
/// <remarks>
/// The reference's own constructor takes <c>(alpha, red, green, blue)</c>, and its
/// three argument form leaves alpha at 0. Both are reproduced here rather than
/// "fixed", because a mod that relies on either has to see the reference's result.
/// </remarks>
public static class ZColors
{
    /// <summary>Fully opaque, which is the alpha a HUD colour usually wants.</summary>
    public const int Opaque = 255;

    public static int Pack(int alpha, int red, int green, int blue) =>
        (Clamp(alpha) << 24) | (Clamp(red) << 16) | (Clamp(green) << 8) | Clamp(blue);

    /// <summary>The three argument form, whose alpha is 0 like the reference's.</summary>
    public static int Pack(int red, int green, int blue) => Pack(0, red, green, blue);

    /// <summary>Packs an RGB triple with an explicit alpha of 255.</summary>
    public static int PackOpaque(int red, int green, int blue) => Pack(Opaque, red, green, blue);

    public static int Alpha(int color) => (color >> 24) & 0xFF;
    public static int Red(int color) => (color >> 16) & 0xFF;
    public static int Green(int color) => (color >> 8) & 0xFF;
    public static int Blue(int color) => color & 0xFF;

    /// <summary>A component outside 0..255 is clamped, which is what the reference does.</summary>
    private static int Clamp(int value) => value < 0 ? 0 : value > 255 ? 255 : value;
}
