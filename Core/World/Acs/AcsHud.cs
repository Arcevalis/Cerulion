using Cerulion.Geometry;
using Cerulion.Graphics;
using Cerulion.Util;
using System;
using System.Collections.Generic;

namespace Cerulion.World.Acs;

/// <summary>
/// The kind of a HUD message: the reference's <c>type &amp; 0xFF</c>.
/// </summary>
public enum AcsHudMessageType
{
    /// <summary>Shown at full alpha for its hold time.</summary>
    Plain = 0,
    /// <summary>Full alpha, then fades out.</summary>
    FadeOut = 1,
    /// <summary>Fades in, then out. The reference's type-on animation is not reproduced.</summary>
    TypeOnFadeOut = 2,
    /// <summary>Fades in, holds, then fades out.</summary>
    FadeInOut = 3,
}

/// <summary>
/// One message a script drew with <c>HudMessage</c>, in the terms the script used.
/// </summary>
/// <remarks>
/// The values are kept exactly as ACS passed them (fixed point, HUD size units or a fraction of
/// the view) so a renderer can decide the projection and a test can assert what the script asked
/// for instead of what a particular screen made of it.
/// </remarks>
public sealed class AcsHudMessage
{
    public AcsHudMessageType Type;
    public int Id;

    /// <summary>An <see cref="AcsHudColors"/> index, including a colour name the script passed.</summary>
    public int Color = AcsHudColors.Untranslated;

    /// <summary>True when the script set HUDMSG_ALPHA, the only case the reference applies <see cref="Alpha"/>.</summary>
    public bool HasAlphaFlag;

    /// <summary>
    /// The font the message was created with. A message keeps the font and the HUD size it was
    /// drawn under, as the reference's DHUDMessage does: a script may select another font for a
    /// later message while an earlier one is still fading out.
    /// </summary>
    public string FontName = AcsHud.DefaultFont;

    /// <summary>
    /// The height to draw the text at, in HUD size units, or zero to use the height of the font that
    /// was resolved. The reference's own big font is taller than the Doom font this engine ships, so
    /// a message a script asked <c>BIGFONT</c> for keeps the reference's height and the Doom font is
    /// drawn scaled up to it; see <see cref="AcsHud.ResolveFont"/>.
    /// </summary>
    public int FontHeight;

    /// <summary>The HUD size at creation, or zero when the script had not set one.</summary>
    public Dimension HudSize;

    /// <summary>X position: below 1 it is a fraction of the view, at or above 1 it is HUD size units.</summary>
    public double X;

    /// <summary>Y position, with the same convention as <see cref="X"/>.</summary>
    public double Y;

    /// <summary>Seconds to keep the message once it is fully shown. Zero means forever.</summary>
    public double HoldTime;

    /// <summary>Multiplier on the message's alpha. Only meaningful when the script set HUDMSG_ALPHA.</summary>
    public double Alpha = 1.0;

    public double InTime;
    public double OutTime;

    public string Text = string.Empty;

    /// <summary>The height to draw the text at, given the height of the font that resolved.</summary>
    public int FontSizeFor(int nativeHeight) => FontHeight > 0 ? FontHeight : nativeHeight;

    /// <summary>The world tick the message was created on.</summary>
    public int StartTick;

    private double TotalSeconds =>
        (Type == AcsHudMessageType.FadeInOut ? InTime + OutTime : 0) +
        (Type is AcsHudMessageType.FadeOut or AcsHudMessageType.TypeOnFadeOut ? OutTime : 0) +
        HoldTime;

    /// <summary>
    /// True once the message is over. A hold time of zero means "until it is replaced", as in the
    /// reference, so such a message never expires on its own.
    /// </summary>
    public bool IsExpired(int tick)
    {
        // Only a plain message treats a zero hold time as "until it is replaced". A message with a
        // fade ends when its fades are over, exactly as the reference's DHUDMessageFade* classes do.
        if (HoldTime <= 0 && Type == AcsHudMessageType.Plain)
            return false;

        return (tick - StartTick) / (double)Constants.TicksPerSecond > TotalSeconds;
    }

    /// <summary>
    /// The alpha for this tick, from the fade-in/out times. A message that has not started yet (a
    /// zero fade-in with a hold time that has not begun) still reports its target alpha.
    /// </summary>
    public double AlphaAt(int tick)
    {
        double seconds = (tick - StartTick) / (double)Constants.TicksPerSecond;

        if (Type == AcsHudMessageType.FadeInOut && InTime > 0 && seconds < InTime)
            return Alpha * (seconds / InTime);

        if (Type is AcsHudMessageType.FadeOut or AcsHudMessageType.TypeOnFadeOut or AcsHudMessageType.FadeInOut)
        {
            double fadeOutStart = (Type == AcsHudMessageType.FadeInOut ? InTime : 0) + HoldTime;
            if (OutTime > 0 && seconds > fadeOutStart)
                return Alpha * System.Math.Clamp(1.0 - (seconds - fadeOutStart) / OutTime, 0.0, 1.0);
        }

        return Alpha;
    }
}

/// <summary>
/// The screen fade a script asked for with <c>FadeTo</c>: a colour and an amount that moves from
/// where it was to its new value over a duration.
/// </summary>
public sealed class AcsHudFade
{
    public Color Color = Color.Black;

    /// <summary>Where the amount started, so a fade interrupted by another one blends instead of jumping.</summary>
    public double StartAmount;

    /// <summary>The amount at full strength, 0 (clear) to 1 (opaque).</summary>
    public double TargetAmount;

    public int StartTick;
    public int EndTick;

    public bool IsActive => EndTick > StartTick || TargetAmount > 0;

    public double AmountAt(int tick)
    {
        if (EndTick <= StartTick)
            return TargetAmount;

        double t = System.Math.Clamp((tick - StartTick) / (double)(EndTick - StartTick), 0.0, 1.0);
        return StartAmount + (TargetAmount - StartAmount) * t;
    }
}

/// <summary>
/// The per world HUD state a script owns: its active font, the HUD size it set, its screen fade and
/// the messages it drew.
/// </summary>
/// <remarks>
/// Nothing here is saved, matching the reference, which keeps all of it on the client: a save and
/// load in the middle of an intro must not restore a half faded screen. The world owns one
/// instance, ticks it once per tic after the ACS executor has run (so a message created this tic
/// starts at alpha zero of its fade) and the HUD pass draws it.
/// </remarks>
public sealed class AcsHud
{
    /// <summary>The font name the reference starts with, which is also what a script gets when SetFont fails.</summary>
    public const string DefaultFont = Constants.Fonts.Small;

    /// <summary>
    /// The height, in HUD size units, of the reference's <c>BIGFONT</c>.
    /// </summary>
    /// <remarks>
    /// The reference ships that font as its own typeface: the lump behind it is a FON2 font whose
    /// header gives a font height of 12. This engine ships no second Doom text font, so a script that
    /// asks for <c>BIGFONT</c> gets the Doom font drawn at that height rather than at its own 8
    /// units, which is what keeps a mapset's caption readable at the large <c>SetHudSize</c> these
    /// intros tend to use.
    /// </remarks>
    public const int BigFontHeight = 12;

    /// <summary>
    /// The font the last <c>SetFont</c> selected. <see cref="WorldExecutor"/> validates it and resets
    /// to <see cref="DefaultFont"/> when the name resolves to nothing, so a name set here directly is
    /// drawn with whatever the archive collection makes of it.
    /// </summary>
    public string FontName { get; private set; } = DefaultFont;

    /// <summary>The height to draw <see cref="FontName"/> at, or zero to use the font's own height.</summary>
    public int FontHeight { get; private set; }

    /// <summary>
    /// The HUD size <c>SetHudSize</c> set, or zero when it was never set. Only messages use it; the
    /// engine's own HUD and status bar keep their own coordinates.
    /// </summary>
    public Dimension Size { get; private set; }

    public bool SizeIsSet => Size.Width > 0 && Size.Height > 0;

    public readonly List<AcsHudMessage> Messages = [];

    public readonly AcsHudFade Fade = new();

    /// <summary>The world tick this HUD was last advanced to.</summary>
    public int Tick { get; private set; }

    /// <summary>The message slot with this id, or null. Id 0 is the anonymous slot that HudMessage replaces.</summary>
    public AcsHudMessage? FindMessage(int id)
    {
        for (int i = 0; i < Messages.Count; i++)
        {
            if (Messages[i].Id == id)
                return Messages[i];
        }

        return null;
    }

    public void SetFont(string name, int height = 0)
    {
        if (string.IsNullOrEmpty(name))
            return;

        FontName = name;
        FontHeight = height;
    }

    /// <summary>
    /// Maps a font name to this engine's font of that name and to the height its text should be
    /// drawn at, zero meaning the font's own height.
    /// </summary>
    /// <remarks>
    /// A mod asks for <c>SetFont("BIGFONT")</c> and expects the big Doom font, and the reference has
    /// one: its built-in fonts are called BigFont, SmallFont and ConsoleFont. This engine ships a
    /// single Doom text font, so both of the reference's text fonts resolve to it, and the big one
    /// keeps the reference font's height (see <see cref="BigFontHeight"/>) so its text is still the
    /// size the mod asked for. Anything else is left alone so a mapset's own FONTDEFS, a TTF font or
    /// a picture still wins.
    /// </remarks>
    public static (string Name, int Height) ResolveFont(string name)
    {
        if (name.Equals("BIGFONT", StringComparison.OrdinalIgnoreCase))
            return (Constants.Fonts.Small, BigFontHeight);
        if (name.Equals("SMALLFONT", StringComparison.OrdinalIgnoreCase))
            return (Constants.Fonts.Small, 0);
        if (name.Equals("CONSOLEFONT", StringComparison.OrdinalIgnoreCase))
            return (Constants.Fonts.Console, 0);

        return (name, 0);
    }

    public void SetSize(int width, int height)
    {
        Size = width > 0 && height > 0 ? (width, height) : default;
    }

    /// <summary>
    /// Adds a message, replacing the one in its slot as the reference does: id 0 replaces the
    /// unnamed message and ids 1 to 3 replace their own slot only.
    /// </summary>
    public void AddMessage(AcsHudMessage message, int tick)
    {
        message.StartTick = tick;
        Messages.RemoveAll(existing => existing.Id == message.Id);
        Messages.Add(message);
    }

    /// <summary>
    /// Starts a fade to the given amount. A duration of zero applies it immediately; a fade already
    /// under way starts from where it currently is, so back to back fades do not jump.
    /// </summary>
    public void FadeTo(Color color, double amount, double seconds, int tick)
    {
        amount = System.Math.Clamp(amount, 0.0, 1.0);
        double from = Fade.IsActive ? Fade.AmountAt(tick) : 0.0;

        Fade.Color = color;
        Fade.StartAmount = from;
        Fade.TargetAmount = amount;
        Fade.StartTick = tick;
        Fade.EndTick = tick + (int)System.Math.Round(seconds * Constants.TicksPerSecond);
    }

    /// <summary>Clears the fade without animating, as <c>FadeCancel</c> does.</summary>
    public void CancelFade()
    {
        Fade.StartAmount = 0;
        Fade.TargetAmount = 0;
        Fade.StartTick = 0;
        Fade.EndTick = 0;
    }

    /// <summary>Drops everything, so a map that reuses a world does not inherit the last map's HUD.</summary>
    public void Clear()
    {
        Messages.Clear();
        CancelFade();
        Size = default;
        FontName = DefaultFont;
        FontHeight = 0;
        Tick = 0;
    }

    /// <summary>
    /// Advances the HUD by one tic: messages past their lifetime are dropped and the tick the fade
    /// and the message alphas interpolate against moves forward.
    /// </summary>
    public void TickHud(int tick)
    {
        Tick = tick;

        for (int i = Messages.Count - 1; i >= 0; i--)
        {
            if (Messages[i].IsExpired(tick))
                Messages.RemoveAt(i);
        }

        // A fade that has finished at zero is dropped, so the renderer stops filling the screen with
        // a fully transparent quad. A fade to full strength stays, as the reference's does until it
        // is cancelled or faded back.
        if (Fade.TargetAmount <= 0 && (Fade.EndTick <= Fade.StartTick || tick >= Fade.EndTick))
            CancelFade();
    }
}

/// <summary>
/// The reference's <c>EColorRange</c>: the colour names ACS passes to <c>HudMessage</c>.
/// </summary>
/// <remarks>
/// The reference maps these to palette translation ranges. This engine draws in true colour, so a
/// range is turned into a tint. <see cref="Untranslated"/> means "leave the font's own colours",
/// which is what a graphic used as a single picture font wants.
/// </remarks>
public static class AcsHudColors
{
    /// <summary>ACS passes -1 (as an unsigned value) for "leave the font's own colours".</summary>
    public const int Untranslated = -1;

    // The reference's EColorRange, which is also what ACC's zdefs.acs defines: 11 is a hole, so a
    // colour index of 11 is not one of these and draws untranslated.
    public const int Brick = 0;
    public const int Tan = 1;
    public const int Gray = 2;
    public const int Green = 3;
    public const int Brown = 4;
    public const int Gold = 5;
    public const int Red = 6;
    public const int Blue = 7;
    public const int Orange = 8;
    public const int White = 9;
    public const int Yellow = 10;
    public const int Black = 12;
    public const int LightBlue = 13;
    public const int Cream = 14;
    public const int Olive = 15;
    public const int DarkGreen = 16;
    public const int DarkRed = 17;
    public const int DarkBrown = 18;
    public const int Purple = 19;
    public const int DarkGray = 20;
    public const int Cyan = 21;
    public const int Ice = 22;
    public const int Fire = 23;
    public const int Sapphire = 24;
    public const int Teal = 25;

    private static readonly (string Name, int Index)[] Names =
    [
        ("brick", Brick), ("tan", Tan), ("gray", Gray), ("grey", Gray), ("green", Green),
        ("brown", Brown), ("gold", Gold), ("red", Red), ("blue", Blue), ("orange", Orange),
        ("white", White), ("yellow", Yellow), ("black", Black), ("lightblue", LightBlue),
        ("cream", Cream), ("olive", Olive), ("darkgreen", DarkGreen), ("darkred", DarkRed),
        ("darkbrown", DarkBrown), ("purple", Purple), ("darkgray", DarkGray), ("darkgrey", DarkGray),
        ("cyan", Cyan), ("ice", Ice), ("fire", Fire), ("sapphire", Sapphire), ("teal", Teal),
    ];

    /// <summary>
    /// The colour index a HUDMSG_COLORSTRING argument names, or <see cref="Untranslated"/> when the
    /// name is not one of the reference's colours.
    /// </summary>
    public static int FromName(ReadOnlySpan<char> name)
    {
        foreach ((string candidate, int index) in Names)
        {
            if (name.Equals(candidate, StringComparison.OrdinalIgnoreCase))
                return index;
        }

        return Untranslated;
    }

    /// <summary>The tint for a colour index, or null to leave the font's own colours alone.</summary>
    public static Color? ToColor(int index)
    {
        if (index == Untranslated)
            return null;

        return index switch
        {
            Brick => Color.Firebrick,
            Tan => (0xD2, 0xB4, 0x8C),
            Gray => (0xA0, 0xA0, 0xA0),
            Green => Color.Green,
            Brown => Color.Brown,
            Gold => Color.Gold,
            Red => (0xFF, 0x40, 0x40),
            Blue => (0x40, 0x40, 0xFF),
            Orange => (0xFF, 0xA0, 0x00),
            White => Color.White,
            Yellow => Color.Yellow,
            Black => Color.Black,
            LightBlue => Color.LightBlue,
            Cream => (0xFF, 0xF0, 0xC0),
            Olive => (0x80, 0x80, 0x00),
            DarkGreen => Color.DarkGreen,
            DarkRed => Color.DarkRed,
            DarkBrown => (0x40, 0x20, 0x10),
            Purple => (0x80, 0x00, 0x80),
            DarkGray => Color.DarkGray,
            Cyan => Color.Cyan,
            Ice => (0xA0, 0xE0, 0xFF),
            Fire => (0xFF, 0x80, 0x00),
            Sapphire => (0x00, 0x40, 0xA0),
            Teal => (0x00, 0x80, 0x80),
            _ => null,
        };
    }
}
