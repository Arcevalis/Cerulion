using Cerulion.Geometry;
using Cerulion.Graphics;
using Cerulion.Render.Common.Enums;
using Cerulion.Util;
using Cerulion.World.Acs;
using System;

namespace Cerulion.Render.Common.Renderers;

/// <summary>
/// Draws the HUD a script owns: the screen fade and the messages a <c>HudMessage</c> drew.
/// </summary>
/// <remarks>
/// Everything goes through <see cref="IHudRenderContext"/>, so this shares the engine's draw queue
/// and painter order instead of owning a command list. Coordinates follow the reference: a position
/// below 1 is a fraction of the view, a position at or above 1 is HUD size units, and the tenths
/// digit of a HUD size position picks the alignment (0 centred, 1 left, 2 right).
/// </remarks>
public static class AcsHudRenderer
{
    public static void Draw(IHudRenderContext hud, AcsHud acsHud)
    {
        DrawFade(hud, acsHud);

        // A script draws in truecolour: with palette drawing on, a truecolour picture font would be
        // translated through the palette and come out black. The engine's own HUD draws after this
        // with the palette back on, so it is restored even if a message throws.
        hud.DrawPalette(false);
        try
        {
            DrawMessages(hud, acsHud);
        }
        finally
        {
            hud.DrawPalette(true);
        }
    }

    private static void DrawFade(IHudRenderContext hud, AcsHud acsHud)
    {
        AcsHudFade fade = acsHud.Fade;
        if (!fade.IsActive)
            return;

        float amount = (float)fade.AmountAt(acsHud.Tick);
        if (amount <= 0)
            return;

        hud.Clear(fade.Color, amount);
    }

    private static void DrawMessages(IHudRenderContext hud, AcsHud acsHud)
    {
        if (acsHud.Messages.Count == 0)
            return;

        // The view a message without a HUD size is a fraction of. A message that has one is drawn
        // inside that space instead, so this is read before pushing it.
        Dimension view = hud.Dimension;

        foreach (AcsHudMessage message in acsHud.Messages)
        {
            double alpha = message.AlphaAt(acsHud.Tick);
            if (alpha <= 0 || message.Text.Length == 0)
                continue;

            // A message is drawn with the font and the HUD size it was created under.
            Color? tint = AcsHudColors.ToColor(message.Color);
            string font = FontFor(message.FontName, tint);
            int fontSize = message.FontSizeFor(hud.GetFontMaxHeight(font));
            if (fontSize <= 0)
                continue;

            Dimension hudSize = message.HudSize;
            bool sized = hudSize.Width > 0 && hudSize.Height > 0;

            // Drawing in the HUD size is what the reference's DTA_VirtualWidth/DTA_VirtualHeight
            // pair does: it scales the message's position and its glyphs by the same amount, so a
            // font is drawn at its own height in HUD units. The window's aspect ratio has to be
            // passed explicitly, or a HUD size whose aspect differs from the window's would be
            // letterboxed instead of stretched, and its x scale would not be the window's.
            if (sized)
                hud.PushVirtualDimension(hudSize, ResolutionScale.None, (float)view.AspectRatio);

            try
            {
                DrawMessage(hud, message, font, fontSize, tint, (float)alpha, hudSize, view);
            }
            finally
            {
                if (sized)
                    hud.PopVirtualDimension();
            }
        }
    }

    /// <summary>
    /// The font to draw a message's text with, given the colour it asked for.
    /// </summary>
    /// <remarks>
    /// Doom's font is stored already coloured, so a tint only multiplies it: <c>CR_GRAY</c> text in
    /// the red Doom font comes out dark red. The reference instead translates each glyph through the
    /// palette, which recolours it, so a tinted message is drawn with the grayscale variant of the
    /// font and the tint then decides the colour. This is the same reason HudLab draws with
    /// <c>SmallFontGrayscale</c>, and an untinted message (<c>CR_UNTRANSLATED</c>) keeps the font's
    /// own colours, as the reference does.
    /// </remarks>
    public static string FontFor(string font, Color? tint)
    {
        if (tint == null || font != Constants.Fonts.Small)
            return font;

        return Constants.Fonts.SmallGray;
    }

    private static void DrawMessage(IHudRenderContext hud, AcsHudMessage message, string font, int fontSize,
        Color? tint, float alpha, Dimension hudSize, Dimension view)
    {
        // The reference lays out the whole block first (its Width is the widest line and its Height
        // the font height times the line count) and draws every line from the same place.
        (Dimension block, int lines) = MeasureLines(hud, message.Text, font, fontSize);
        (int x, int y, bool centerText) = GetPosition(message, hudSize, view, block);

        string remaining = message.Text;
        for (int line = 0; line < lines; line++)
        {
            int lineBreak = remaining.IndexOf('\n');
            string chars = lineBreak < 0 ? remaining : remaining[..lineBreak];
            if (chars.Length > 0)
            {
                // The reference centres each line inside the box when the message asked for it,
                // which its text renderer cannot do from a line's own width, so the offset is ours.
                int lineX = centerText ? x + (block.Width - hud.MeasureText(chars, font, fontSize).Width) / 2 : x;
                hud.Text(chars, font, fontSize, (lineX, y + line * fontSize), TextAlign.Left,
                    Align.TopLeft, Align.TopLeft, color: tint, alpha: alpha);
            }

            if (lineBreak < 0)
                break;

            remaining = remaining[(lineBreak + 1)..];
        }
    }

    private static (Dimension Block, int Lines) MeasureLines(IHudRenderContext hud, string text, string font,
        int fontSize)
    {
        int lines = 0;
        int width = 0;
        int height = 0;
        string remaining = text;

        while (true)
        {
            int lineBreak = remaining.IndexOf('\n');
            string chars = lineBreak < 0 ? remaining : remaining[..lineBreak];
            Dimension area = hud.MeasureText(chars, font, fontSize);
            width = Math.Max(width, area.Width);
            height += fontSize;
            lines++;

            if (lineBreak < 0)
                break;

            remaining = remaining[(lineBreak + 1)..];
        }

        return ((width, height), lines);
    }

    /// <summary>
    /// Where a message's text block starts, in the coordinates it is drawn in, and whether each line
    /// is centred inside the block.
    /// </summary>
    /// <remarks>
    /// The rules are <c>DHUDMessage</c>'s. A message with a HUD size is positioned in that size's
    /// units, its tenths digit picks the alignment (0 centred, 1 left, 2 right) and a fourth tenth
    /// centres the text inside the box. A message without one is positioned as a fraction of the
    /// view, where a positive value moves the block's far edge and a negative one moves its near
    /// edge; a fraction past 1 or 2 is wrapped back into the view and the text is centred, which is
    /// the reference's <c>HudMessage(x: 1.5)</c> mid-print idiom.
    /// </remarks>
    public static (int X, int Y, bool CenterText) GetPosition(AcsHudMessage message, Dimension hudSize,
        Dimension view, Dimension block)
    {
        if (hudSize.Width <= 0 || hudSize.Height <= 0)
        {
            double left;
            bool centerText;

            if (Math.Abs(message.X) > 2)
            {
                left = 0.5;
                centerText = true;
            }
            else
            {
                left = message.X < -1 ? message.X + 1 : message.X > 1 ? message.X - 1 : message.X;
                centerText = Math.Abs(message.X) > 1;
            }

            int x = left > 0
                ? (int)((view.Width - block.Width) * left)
                : (int)(view.Width * -left);
            int y = message.Y > 0
                ? (int)((view.Height - block.Height) * message.Y)
                : (int)(view.Height * -message.Y);
            return (x, y, centerText);
        }

        double xPosition = Math.Truncate(message.X);
        int xTenths = (int)(Math.Abs(message.X - xPosition) * 10 + 0.5);
        double yPosition = Math.Truncate(message.Y);
        int yFraction = (int)(Math.Abs(message.Y - yPosition) * 10 + 0.5) & 3;

        xPosition -= (xTenths & 3) switch
        {
            0 => block.Width / 2,
            2 => block.Width,
            _ => 0,
        };

        yPosition -= yFraction switch
        {
            0 => block.Height / 2,
            2 => block.Height,
            _ => 0,
        };

        return ((int)xPosition, (int)yPosition, (xTenths & 4) != 0);
    }
}
