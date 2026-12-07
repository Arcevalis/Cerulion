using System;
using System.Globalization;
using System.Text;

namespace Cerulion.ZSharp.Runtime;

/// <summary>
/// The <c>printf</c> subset <c>Console.Printf</c> uses. ZDoom formats with the C
/// specifiers, so a mod's format string has to be honoured rather than printed
/// literally.
/// </summary>
public static class ZFormat
{
    public static string Sprintf(string format, object[] arguments)
    {
        StringBuilder builder = new(format.Length + 16);
        int argumentIndex = 0;

        for (int i = 0; i < format.Length; i++)
        {
            char c = format[i];
            if (c != '%')
            {
                builder.Append(c);
                continue;
            }

            if (i + 1 >= format.Length)
            {
                builder.Append('%');
                break;
            }

            char specifier = format[i + 1];
            i++;

            if (specifier == '%')
            {
                builder.Append('%');
                continue;
            }

            object? value = argumentIndex < arguments.Length ? arguments[argumentIndex] : null;

            switch (specifier)
            {
                case 's':
                    argumentIndex++;
                    builder.Append(value switch
                    {
                        null => "null",
                        string text => text,
                        IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture),
                        _ => value.ToString()
                    });
                    break;
                case 'd':
                case 'i':
                    argumentIndex++;
                    builder.Append(ToInt64(value).ToString(CultureInfo.InvariantCulture));
                    break;
                case 'u':
                    argumentIndex++;
                    builder.Append(unchecked((ulong)ToInt64(value)).ToString(CultureInfo.InvariantCulture));
                    break;
                case 'x':
                    argumentIndex++;
                    builder.Append(ToInt64(value).ToString("x", CultureInfo.InvariantCulture));
                    break;
                case 'X':
                    argumentIndex++;
                    builder.Append(ToInt64(value).ToString("X", CultureInfo.InvariantCulture));
                    break;
                case 'f':
                    argumentIndex++;
                    builder.Append(ToDouble(value).ToString("0.000000", CultureInfo.InvariantCulture));
                    break;
                default:
                    // An unknown specifier is printed as written and does not
                    // consume an argument.
                    builder.Append('%').Append(specifier);
                    break;
            }
        }

        return builder.ToString();
    }

    private static long ToInt64(object? value) => value switch
    {
        int integer => integer,
        long wide => wide,
        uint unsigned => unsigned,
        double real => (long)real,
        float single => (long)single,
        bool boolean => boolean ? 1 : 0,
        _ => 0
    };

    private static double ToDouble(object? value) => value switch
    {
        int integer => integer,
        long wide => wide,
        uint unsigned => unsigned,
        double real => real,
        float single => single,
        bool boolean => boolean ? 1 : 0,
        _ => 0
    };
}
