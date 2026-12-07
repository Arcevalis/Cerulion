using Cerulion.Graphics;
using Cerulion.Util.Consoles;
using FluentAssertions;
using Xunit;

namespace Cerulion.Tests.Unit.Util;

/// <summary>
/// The ZDoom inline colour codes a script can put in <c>Console.Printf</c>.
/// </summary>
public class ConsoleTextTests
{
    [Fact(DisplayName = "Console colour codes are stripped and the first colour is kept")]
    public void DecodesColor()
    {
        (string text, Color? color) = ConsoleText.DecodeColors("mode set to \\c[CYAN]Monsters\\c- only");

        text.Should().Be("mode set to Monsters only");
        color.Should().Be(Color.Cyan);
    }

    [Fact(DisplayName = "Text without colour codes is unchanged")]
    public void LeavesPlainText()
    {
        (string text, Color? color) = ConsoleText.DecodeColors("plain message");

        text.Should().Be("plain message");
        color.Should().BeNull();
    }

    [Fact(DisplayName = "An unknown colour name is stripped and ignored")]
    public void IgnoresUnknownColor()
    {
        (string text, Color? color) = ConsoleText.DecodeColors("a \\c[NOTACOLOR]b");

        text.Should().Be("a b");
        color.Should().BeNull();
    }

    [Fact(DisplayName = "A reset code is stripped")]
    public void StripsReset()
    {
        (string text, Color? color) = ConsoleText.DecodeColors("\\c[RED]red\\c- white");

        text.Should().Be("red white");
        color.Should().Be(Color.Red);
    }
}
