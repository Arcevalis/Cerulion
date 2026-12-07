using Cerulion.World.Entities.Players;

namespace Cerulion.ZSharp.Runtime;

/// <summary>
/// The <c>A_Overlay</c> family. Every entry resolves the caller's player and hands the
/// work to <see cref="PSpriteTable"/>, so a script call and a DECORATE action cannot
/// diverge.
/// </summary>
public static class ZPSpriteNatives
{
    /// <summary>
    /// Creates or re-points a sprite layer. False when the player has no weapon to take
    /// the state from, when the label does not exist, or when the layer already exists
    /// and <paramref name="noOverride"/> is set.
    /// </summary>
    public static bool Overlay(ZEntityRef self, int layer, string label, bool noOverride) =>
        PlayerOf(self)?.PSprites.Overlay(layer, label, noOverride) ?? false;

    public static void OverlayOffset(ZEntityRef self, int layer, double x, double y, int flags) =>
        PlayerOf(self)?.PSprites.Offset(layer, x, y, flags);

    public static void WeaponOffset(ZEntityRef self, double x, double y, int flags) =>
        PlayerOf(self)?.PSprites.Offset(PSpriteLayers.Weapon, x, y, flags);

    public static void OverlayAlpha(ZEntityRef self, int layer, double alpha) =>
        PlayerOf(self)?.PSprites.SetAlpha(layer, alpha);

    public static void OverlayScale(ZEntityRef self, int layer, double x, double y, int flags) =>
        PlayerOf(self)?.PSprites.ScaleBy(layer, x, y, flags);

    public static void OverlayFlags(ZEntityRef self, int layer, int flags, bool set) =>
        PlayerOf(self)?.PSprites.SetFlags(layer, flags, set);

    public static int ClearOverlays(ZEntityRef self, int start, int stop, bool safety) =>
        PlayerOf(self)?.PSprites.Clear(start, stop, safety) ?? 0;

    private static Player? PlayerOf(ZEntityRef self) => self.Resolve()?.PlayerObj;
}
