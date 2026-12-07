using System;
using System.Collections.Generic;
using System.Text;
using Cerulion.Graphics;

namespace Cerulion.Util.Consoles;

/// <summary>
/// Translates ZDoom's inline console colour codes into a console message colour.
/// The console renders one colour per message, so the first code that names a
/// colour decides the whole line and every code is stripped from the text.
/// </summary>
public static class ConsoleText
{
    private const string Prefix = "\\c";

    private static readonly Dictionary<string, Color> NamedColors = new(StringComparer.OrdinalIgnoreCase)
    {
        ["BLACK"] = Color.Black,
        ["BLUE"] = Color.Blue,
        ["BROWN"] = Color.Brown,
        ["CYAN"] = Color.Cyan,
        ["DARKBLUE"] = (0x00, 0x00, 0x64),
        ["DARKGRAY"] = Color.DarkGray,
        ["DARKGREY"] = Color.DarkGray,
        ["DARKGREEN"] = Color.DarkGreen,
        ["DARKRED"] = Color.DarkRed,
        ["GOLD"] = Color.Gold,
        ["GRAY"] = Color.Gray,
        ["GREY"] = Color.Gray,
        ["GREEN"] = Color.Green,
        ["LIGHTBLUE"] = Color.LightBlue,
        ["LIGHTGREEN"] = Color.LightGreen,
        ["OLIVE"] = Color.Olive,
        ["ORANGE"] = Color.Orange,
        ["PURPLE"] = Color.Purple,
        ["RED"] = Color.Red,
        ["TAN"] = Color.Tan,
        ["WHITE"] = Color.White,
        ["YELLOW"] = Color.Yellow
    };

    /// <summary>
    /// Returns the text without colour codes and the colour the first code named,
    /// or null when the line has no colour code.
    /// </summary>
    public static (string Text, Color? Color) DecodeColors(string text)
    {
        int firstCode = text.IndexOf(Prefix, StringComparison.Ordinal);
        if (firstCode < 0)
            return (text, null);

        StringBuilder builder = new(text.Length);
        Color? result = null;
        builder.Append(text, 0, firstCode);

        for (int i = firstCode; i < text.Length; i++)
        {
            if (text[i] == '\\' && i + 1 < text.Length && text[i + 1] == 'c')
            {
                if (i + 2 < text.Length && text[i + 2] == '[')
                {
                    int end = text.IndexOf(']', i + 3);
                    if (end > 0)
                    {
                        if (result == null && NamedColors.TryGetValue(text[(i + 3)..end], out Color color))
                            result = color;

                        i = end;
                        continue;
                    }
                }
                else if (i + 2 < text.Length && text[i + 2] == '-')
                {
                    // A reset only matters for a renderer that draws a line in
                    // segments; the whole line keeps the first colour here.
                    i += 2;
                    continue;
                }
            }

            builder.Append(text[i]);
        }

        return (builder.ToString(), result);
    }
}
