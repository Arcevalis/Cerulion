using System;
using System.Collections.Generic;
using Cerulion.Geometry;
using Cerulion.Render.Common.Enums;
using Cerulion.Resources;
using Cerulion.Resources.Textures;
using Cerulion.Util;
using Cerulion.World;
using NLog;

namespace Cerulion.ZSharp.Runtime;

/// <summary>
/// The script facing <c>Screen</c> functions: the 2D drawing a status bar or an
/// overlay does.
/// </summary>
/// <remarks>
/// Every call needs a captured screen target (<see cref="ZScreen"/>), which only
/// exists while a frame hook is running. A call from a tic hook is dropped and
/// reported once per script class under <c>ZS0021</c>; the class keeps running,
/// because drawing from the wrong hook is a layout bug rather than a broken script.
/// <para>
/// Coordinates are real framebuffer pixels from the top left, unless the call asks
/// for a virtual space with <c>DTA_320x200</c>, <c>DTA_VirtualWidth</c> /
/// <c>DTA_VirtualHeight</c> or <c>DTA_Clean</c>.
/// </para>
/// </remarks>
public static class ZScreenNatives
{
    private static readonly Logger Log = LogManager.GetCurrentClassLogger();
    private static readonly HashSet<string> s_reportedNoTarget = new(StringComparer.OrdinalIgnoreCase);
    private static readonly object s_lock = new();

    /// <summary>The aspect ratio a <c>320x200</c> virtual space is displayed at.</summary>
    private const float DoomAspect = 4.0f / 3.0f;

    /// <summary>The screen target, or null after reporting that there is none.</summary>
    private static IZScreenTarget? Target(string scriptClass)
    {
        IZScreenTarget? target = ZScreen.Current;
        if (target != null)
            return target;

        lock (s_lock)
        {
            if (!s_reportedNoTarget.Add(scriptClass))
                return null;
        }

        Log.Warn("{0}: ZScript class '{1}' called Screen outside a frame hook; the drawing was dropped. "
                 + "Draw from BaseStatusBar.Draw, RenderOverlay or RenderUnderlay",
            Diagnostics.ZSharpDiagnosticCode.ScreenOutsideFrameHook, scriptClass);

        return null;
    }

    public static int GetWidth(string scriptClass) => Query()?.Width ?? 0;

    public static int GetHeight(string scriptClass) => Query()?.Height ?? 0;

    public static double GetAspectRatio(string scriptClass)
    {
        IZScreenTarget? target = Query();
        return target == null || target.Height == 0 ? 1.0 : target.Width / (double)target.Height;
    }

    public static ZVec2 GetTextScreenSize(string scriptClass)
    {
        IZScreenTarget? target = Query();
        return target == null ? ZVec2.Zero : new ZVec2(target.Width, target.Height);
    }

    /// <summary>
    /// The surface for a measurement. Measuring is legal outside a frame hook (a bar
    /// lays itself out in <c>Init</c>), so this returns null silently instead of
    /// reporting a dropped draw: nothing was dropped.
    /// </summary>
    private static IZScreenTarget? Query() => ZScreen.Current;

    public static void DrawTexture(string scriptClass, string texture, bool animate, double x, double y,
        object?[] tags)
    {
        IZScreenTarget? target = Target(scriptClass);
        if (target == null || string.IsNullOrEmpty(texture))
            return;

        // `animate` is accepted for compatibility: the texture manager already
        // resolves an animated texture to its current image.
        ZDrawTags parsed = ZDrawTags.Parse(new ZVarArgs(tags));

        bool pushed = PushVirtual(target, in parsed);
        try
        {
            DrawTextureCore(target, texture, x, y, in parsed);
        }
        finally
        {
            if (pushed)
                target.PopVirtualDimension();
        }
    }

    private static void DrawTextureCore(IZScreenTarget target, string texture, double x, double y,
        in ZDrawTags tags)
    {
        if (!target.TryGetTextureSize(texture, out int textureWidth, out int textureHeight))
            return;

        int sourceX = tags.HasSource ? tags.SrcX : 0;
        int sourceY = tags.HasSource ? tags.SrcY : 0;
        int sourceWidth = tags.HasSource && tags.SrcWidth > 0 ? tags.SrcWidth : textureWidth - sourceX;
        int sourceHeight = tags.HasSource && tags.SrcHeight > 0 ? tags.SrcHeight : textureHeight - sourceY;

        if (sourceWidth <= 0 || sourceHeight <= 0)
            return;

        int destWidth = tags.DestWidth > 0 ? tags.DestWidth : (int)Math.Round(sourceWidth * tags.ScaleX);
        int destHeight = tags.DestHeight > 0 ? tags.DestHeight : (int)Math.Round(sourceHeight * tags.ScaleY);

        if (destWidth <= 0 || destHeight <= 0)
            return;

        double px = x;
        double py = y;

        // An offset replaces the texture's own, and a centre offset shifts by half
        // the destination so the point given is the graphic's middle.
        px -= tags.HasLeftOffset ? tags.LeftOffset : 0;
        py -= tags.HasTopOffset ? tags.TopOffset : 0;

        if (tags.CenterOffset)
        {
            px -= destWidth / 2.0;
            py -= destHeight / 2.0;
        }

        ApplyCleanFactor(target, ref px, ref py, ref destWidth, ref destHeight, in tags);

        int color = tags.HasColor ? tags.Color : unchecked((int)0xFFFFFFFF);
        target.Image(texture, (int)Math.Round(px), (int)Math.Round(py), destWidth, destHeight,
            sourceX, sourceY, tags.HasSource ? sourceWidth : 0, tags.HasSource ? sourceHeight : 0,
            color, tags.HasAlpha ? tags.Alpha : 1.0f);
    }

    public static void DrawText(string scriptClass, string font, int normalColor, double x, double y, string text,
        object?[] tags)
    {
        IZScreenTarget? target = Target(scriptClass);
        if (target == null || string.IsNullOrEmpty(text))
            return;

        ZDrawTags parsed = ZDrawTags.Parse(new ZVarArgs(tags));
        bool pushed = PushVirtual(target, in parsed);

        try
        {
            string resolved = ResolveFont(font);
            double px = x;
            double py = y;

            // DTA_Clean moves the text into the 320x200 grid; the glyphs have to grow
            // with it or a clean-space layout draws one pixel text at 1080p.
            // DTA_CleanNoMove keeps the position in real pixels and still scales.
            bool scaleForClean = parsed.Clean || parsed.CleanNoMove;

            if (parsed.Clean)
            {
                px *= ZScreen.CleanXFac;
                py *= ZScreen.CleanYFac;
            }

            int color = parsed.HasColor ? parsed.Color : FontColor(normalColor);

            // The target applies the drawing offset itself, so the position passed
            // here is the unshifted one. Text scales uniformly, so the smaller of the
            // two factors wins when a call asks for different ones.
            float textScale = MathF.Min(parsed.ScaleX, parsed.ScaleY);
            if (scaleForClean)
                textScale *= ZScreen.CleanYFac;

            target.Text(text, resolved, (int)Math.Round(px), (int)Math.Round(py),
                textScale <= 0 ? 1.0f : textScale, color, parsed.HasAlpha ? parsed.Alpha : 1.0f);
        }
        finally
        {
            if (pushed)
                target.PopVirtualDimension();
        }
    }

    public static void DrawChar(string scriptClass, string font, int normalColor, double x, double y, int character,
        object?[] tags)
    {
        if (character <= 0 || character > char.MaxValue)
            return;

        DrawText(scriptClass, font, normalColor, x, y, ((char)character).ToString(), tags);
    }

    public static void DrawLine(string scriptClass, double x0, double y0, double x1, double y1, int color, int alpha)
    {
        IZScreenTarget? target = Target(scriptClass);
        if (target == null)
            return;

        target.Line((int)Math.Round(x0), (int)Math.Round(y0), (int)Math.Round(x1), (int)Math.Round(y1), color,
            AlphaOf(alpha));
    }

    /// <summary>
    /// A line with thickness, drawn as a run of parallel one pixel lines. The HUD
    /// has no thick line primitive, and a scripted HUD draws few of them.
    /// </summary>
    public static void DrawThickLine(string scriptClass, double x0, double y0, double x1, double y1,
        double thickness, int color, int alpha)
    {
        IZScreenTarget? target = Target(scriptClass);
        if (target == null)
            return;

        int steps = Math.Max(1, (int)Math.Round(thickness));
        double dx = x1 - x0;
        double dy = y1 - y0;
        double length = Math.Sqrt((dx * dx) + (dy * dy));
        if (length < 0.0001)
            return;

        // The perpendicular unit vector, so the copies sit beside the line.
        double nx = -dy / length;
        double ny = dx / length;
        float a = AlphaOf(alpha);

        for (int i = 0; i < steps; i++)
        {
            double offset = i - ((steps - 1) / 2.0);
            target.Line((int)Math.Round(x0 + (nx * offset)), (int)Math.Round(y0 + (ny * offset)),
                (int)Math.Round(x1 + (nx * offset)), (int)Math.Round(y1 + (ny * offset)), color, a);
        }
    }

    public static void DrawLineFrame(string scriptClass, int color, int x, int y, int width, int height,
        int thickness)
    {
        IZScreenTarget? target = Target(scriptClass);
        if (target == null || width <= 0 || height <= 0)
            return;

        int t = Math.Max(1, thickness);

        target.FillRect(x, y, width, t, color, 1.0f);
        target.FillRect(x, y + height - t, width, t, color, 1.0f);
        target.FillRect(x, y, t, height, color, 1.0f);
        target.FillRect(x + width - t, y, t, height, color, 1.0f);
    }

    public static void Clear(string scriptClass, int left, int top, int right, int bottom, int color, int palColor)
    {
        IZScreenTarget? target = Target(scriptClass);
        if (target == null)
            return;

        target.FillRect(left, top, right - left, bottom - top, color, 1.0f);
    }

    public static void SetClipRect(string scriptClass, int x, int y, int width, int height)
    {
        Target(scriptClass)?.SetClipRect(x, y, width, height);
    }

    public static void ClearClipRect(string scriptClass)
    {
        Target(scriptClass)?.ClearClipRect();
    }

    /// <summary>
    /// Replaces the drawing offset and returns the previous one, so a script can
    /// restore it.
    /// </summary>
    public static ZVec2 SetOffset(string scriptClass, double x, double y)
    {
        // An offset only means something for drawing that follows it, so outside a
        // hook it is dropped without a report: nothing was drawn.
        IZScreenTarget? target = Query();
        if (target == null)
            return ZVec2.Zero;

        int nx = (int)Math.Round(x);
        int ny = (int)Math.Round(y);
        (int X, int Y) previous = ZScreen.SetOffset(nx, ny);

        // The target keeps one accumulated offset, so the change is applied as a
        // delta rather than as a new absolute value.
        target.PushOffset(nx - previous.X, ny - previous.Y);
        return new ZVec2(previous.X, previous.Y);
    }

    // ── Texture measurements ────────────────────────────────────────────────
    // These read the archive collection, so they work outside a frame hook too:
    // a status bar lays out in Init() and only draws in Draw().

    public static double GetTextureWidth(string texture, bool animated) =>
        ZTextures.TryGetSize(texture, out Dimension size) ? size.Width : 0;

    public static double GetTextureHeight(string texture, bool animated) =>
        ZTextures.TryGetSize(texture, out Dimension size) ? size.Height : 0;

    /// <summary>
    /// Always 0: this engine's texture resources do not carry a drawing offset, so
    /// there is nothing to report. Use <c>DTA_LeftOffset</c> to place a graphic.
    /// </summary>
    public static double GetTextureLeftOffset(string texture, bool animated) => 0;

    /// <summary>Always 0, for the same reason as <see cref="GetTextureLeftOffset"/>.</summary>
    public static double GetTextureTopOffset(string texture, bool animated) => 0;

    // ── Helpers ─────────────────────────────────────────────────────────────

    // An explicit 0 is a real value and means invisible: the parameter defaults to 255,
    // so treating 0 as "unset" would turn a fade-out into a solid line.
    private static float AlphaOf(int alpha) => Math.Clamp(alpha, 0, 255) / 255.0f;

    /// <summary>
    /// Pushes the virtual dimension a call asked for, or returns false when it did
    /// not ask for one.
    /// </summary>
    private static bool PushVirtual(IZScreenTarget target, in ZDrawTags tags)
    {
        if (tags.Use320x200)
        {
            target.PushVirtualDimension(320, 200, ResolutionScale.Center, DoomAspect);
            return true;
        }

        if (tags.VirtualWidth > 0 && tags.VirtualHeight > 0)
        {
            float aspect = tags.KeepRatio
                ? DoomAspect
                : tags.VirtualWidth / (float)tags.VirtualHeight;

            target.PushVirtualDimension(tags.VirtualWidth, tags.VirtualHeight, ResolutionScale.Center, aspect);
            return true;
        }

        return false;
    }

    /// <summary>
    /// Applies <c>DTA_Clean</c> / <c>DTA_CleanNoMove</c>: the size always follows
    /// the clean factor, the position only when <c>DTA_Clean</c> asked for it.
    /// </summary>
    private static void ApplyCleanFactor(IZScreenTarget target, ref double x, ref double y, ref int width,
        ref int height, in ZDrawTags tags)
    {
        if (!tags.Clean && !tags.CleanNoMove)
            return;

        int scaleX = ZScreen.CleanXFac;
        int scaleY = ZScreen.CleanYFac;
        width *= scaleX;
        height *= scaleY;

        if (tags.Clean)
        {
            x *= scaleX;
            y *= scaleY;
        }
    }

    private static string ResolveFont(string font) =>
        string.IsNullOrEmpty(font) ? Constants.Fonts.Small : font;

    /// <summary>
    /// Turns a <c>Font.CR_*</c> range into the colour a text draw tints with. The
    /// reference maps these through a per range colour ramp from game data, which
    /// this engine does not read, so the value here is the ramp's representative
    /// colour: close enough to tell a red bar from a green one, not exact.
    /// </summary>
    public static int FontColor(int range) => range switch
    {
        0 => unchecked((int)0xFF800000),  // CR_BRICK
        1 => unchecked((int)0xFFC8A060),  // CR_TAN
        2 => unchecked((int)0xFFA0A0A0),  // CR_GRAY
        3 => unchecked((int)0xFF00A000),  // CR_GREEN
        4 => unchecked((int)0xFF805000),  // CR_BROWN
        5 => unchecked((int)0xFFD0B000),  // CR_GOLD
        6 => unchecked((int)0xFFFF0000),  // CR_RED
        7 => unchecked((int)0xFF0000FF),  // CR_BLUE
        8 => unchecked((int)0xFFFF8000),  // CR_ORANGE
        9 => unchecked((int)0xFFFFFFFF),  // CR_WHITE
        10 => unchecked((int)0xFFFFFF00), // CR_YELLOW
        11 => unchecked((int)0xFFFFFFFF), // CR_UNTRANSLATED, the font's own colours
        12 => unchecked((int)0xFF000000), // CR_BLACK
        13 => unchecked((int)0xFF8080FF), // CR_LIGHTBLUE
        14 => unchecked((int)0xFFFFF0C8), // CR_CREAM
        15 => unchecked((int)0xFF808000), // CR_OLIVE
        16 => unchecked((int)0xFF006000), // CR_DARKGREEN
        17 => unchecked((int)0xFF800000), // CR_DARKRED
        18 => unchecked((int)0xFF402000), // CR_DARKBROWN
        19 => unchecked((int)0xFF800080), // CR_PURPLE
        20 => unchecked((int)0xFF606060), // CR_DARKGRAY
        21 => unchecked((int)0xFF00FFFF), // CR_CYAN
        22 => unchecked((int)0xFF80C8FF), // CR_ICE
        23 => unchecked((int)0xFFFF4000), // CR_FIRE
        24 => unchecked((int)0xFF0040FF), // CR_SAPPHIRE
        25 => unchecked((int)0xFF00A0A0), // CR_TEAL
        _ => unchecked((int)0xFFFFFFFF)
    };
}

/// <summary>
/// Texture measurements that do not need a screen: they go through the world's
/// archive collection, so they also work before the first frame is drawn.
/// </summary>
internal static class ZTextures
{
    public static bool TryGetSize(string name, out Dimension size)
    {
        size = default;

        if (string.IsNullOrEmpty(name) || !HasWorld)
            return false;

        IResourceTextureManager textures = WorldStatic.World.ArchiveCollection.Textures;
        if (!textures.TryGet(name, ResourceNamespace.Undefined, out ResourceTexture texture))
            return false;

        size = texture.Image.Dimension;
        return true;
    }

    private static bool HasWorld => WorldStatic.World is { ArchiveCollection: not null };
}
