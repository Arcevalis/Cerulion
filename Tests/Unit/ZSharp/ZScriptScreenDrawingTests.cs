using System;
using System.Collections.Generic;
using System.Linq;
using Cerulion.Geometry;
using Cerulion.Render.Common.Enums;
using Cerulion.ZSharp.Runtime;
using FluentAssertions;
using Xunit;

namespace Cerulion.Tests.Unit.ZSharp;

/// <summary>
/// A recording <see cref="IZScreenTarget"/>, so the drawing natives can be checked
/// without a window: every call is captured with the values the renderer would get.
/// </summary>
internal sealed class RecordingScreenTarget : IZScreenTarget
{
    public readonly List<string> Calls = [];
    public readonly Dictionary<string, Dimension> Textures = new(StringComparer.OrdinalIgnoreCase);

    public int Width { get; set; } = 640;
    public int Height { get; set; } = 400;
    public int FontHeight { get; set; } = 12;

    public int LastX { get; private set; }
    public int LastY { get; private set; }
    public int LastWidth { get; private set; }
    public int LastHeight { get; private set; }
    public int LastSourceX { get; private set; }
    public int LastSourceY { get; private set; }
    public int LastSourceWidth { get; private set; }
    public int LastSourceHeight { get; private set; }
    public int LastColor { get; private set; }
    public float LastAlpha { get; private set; }
    public float LastScale { get; private set; } = 1.0f;
    public string LastText { get; private set; } = string.Empty;
    public string LastFont { get; private set; } = string.Empty;

    public void Image(string texture, int x, int y, int width, int height, int sourceX, int sourceY,
        int sourceWidth, int sourceHeight, int rgba, float alpha)
    {
        Calls.Add($"Image {texture}");
        LastX = x;
        LastY = y;
        LastWidth = width;
        LastHeight = height;
        LastSourceX = sourceX;
        LastSourceY = sourceY;
        LastSourceWidth = sourceWidth;
        LastSourceHeight = sourceHeight;
        LastColor = rgba;
        LastAlpha = alpha;
    }

    public void Text(string text, string font, int x, int y, float scale, int rgba, float alpha)
    {
        Calls.Add($"Text {text}");
        LastText = text;
        LastFont = font;
        LastX = x;
        LastY = y;
        LastColor = rgba;
        LastAlpha = alpha;
        LastScale = scale;
    }

    public Dimension MeasureText(string text, string font) => (text.Length * 8, FontHeight);

    public void Line(int x0, int y0, int x1, int y1, int rgba, float alpha) => Calls.Add($"Line {x0},{y0}-{x1},{y1}");

    public void FillRect(int x, int y, int width, int height, int rgba, float alpha)
    {
        Calls.Add("FillRect");
        LastX = x;
        LastY = y;
        LastWidth = width;
        LastHeight = height;
        LastColor = rgba;
        LastAlpha = alpha;
    }

    public void SetClipRect(int x, int y, int width, int height) => Calls.Add($"Clip {x},{y},{width},{height}");

    public void ClearClipRect() => Calls.Add("ClearClip");

    public void PushOffset(int x, int y) => Calls.Add($"PushOffset {x},{y}");

    public void PopOffset() => Calls.Add("PopOffset");

    public void PushVirtualDimension(int width, int height, ResolutionScale scale, float aspectRatio) =>
        Calls.Add($"Virtual {width}x{height}");

    public void PopVirtualDimension() => Calls.Add("PopVirtual");

    public int GetFontHeight(string font) => FontHeight;

    public bool TryGetTextureSize(string texture, out int width, out int height)
    {
        if (Textures.TryGetValue(texture, out Dimension size))
        {
            width = size.Width;
            height = size.Height;
            return true;
        }

        width = 0;
        height = 0;
        return false;
    }

    public bool TryGetTextureOffset(string texture, out int left, out int top)
    {
        left = 0;
        top = 0;
        return Textures.ContainsKey(texture);
    }
}

/// <summary>
/// The drawing natives against a recording target: tag parsing, the coordinate
/// model and the virtual dimension handling, all without a window.
/// </summary>
public class ZScriptScreenDrawingTests
{
    private static RecordingScreenTarget Target(out IDisposable scope)
    {
        RecordingScreenTarget target = new();
        target.Textures["PIC"] = new Dimension(32, 16);
        ZRenderFrame frame = new(ZVec3.Zero, 0, 0, 0, 0, default);
        ZScreen.Begin(target, frame);
        scope = new Scope();
        return target;
    }

    private sealed class Scope : IDisposable
    {
        public void Dispose() => ZScreen.End();
    }

    [Fact(DisplayName = "DrawTexture draws at the given point with the texture's own size")]
    public void DrawsTexture()
    {
        RecordingScreenTarget target = Target(out IDisposable scope);
        using (scope)
        {
            ZScreenNatives.DrawTexture("ZsBar", "PIC", false, 10, 20, []);

            target.LastX.Should().Be(10);
            target.LastY.Should().Be(20);
            target.LastWidth.Should().Be(32);
            target.LastHeight.Should().Be(16);
            target.LastSourceWidth.Should().Be(0, "no source rectangle means the whole texture");
        }
    }

    [Fact(DisplayName = "DrawTexture honours the alpha and source tags")]
    public void HonoursTags()
    {
        RecordingScreenTarget target = Target(out IDisposable scope);
        using (scope)
        {
            ZScreenNatives.DrawTexture("ZsBar", "PIC", false, 0, 0,
            [
                ZSharpTags.Alpha, 0.25, ZSharpTags.SrcX, 4, ZSharpTags.SrcY, 2,
                ZSharpTags.SrcWidth, 8, ZSharpTags.SrcHeight, 6
            ]);

            target.LastAlpha.Should().BeApproximately(0.25f, 0.001f);
            target.LastSourceX.Should().Be(4);
            target.LastSourceY.Should().Be(2);
            target.LastSourceWidth.Should().Be(8);
            target.LastSourceHeight.Should().Be(6);
            target.LastWidth.Should().Be(8, "the destination follows the source when none is given");
            target.LastHeight.Should().Be(6);
        }
    }

    [Fact(DisplayName = "DrawTexture honours an explicit destination size and scale")]
    public void HonoursDestinationSize()
    {
        RecordingScreenTarget target = Target(out IDisposable scope);
        using (scope)
        {
            ZScreenNatives.DrawTexture("ZsBar", "PIC", false, 0, 0,
                [ZSharpTags.DestWidth, 64, ZSharpTags.DestHeight, 48]);
            target.LastWidth.Should().Be(64);
            target.LastHeight.Should().Be(48);

            ZScreenNatives.DrawTexture("ZsBar", "PIC", false, 0, 0,
                [ZSharpTags.ScaleX, 2.0, ZSharpTags.ScaleY, 3.0]);
            target.LastWidth.Should().Be(64);
            target.LastHeight.Should().Be(48);
        }
    }

    [Fact(DisplayName = "DrawTexture applies a centre offset")]
    public void AppliesCentreOffset()
    {
        RecordingScreenTarget target = Target(out IDisposable scope);
        using (scope)
        {
            ZScreenNatives.DrawTexture("ZsBar", "PIC", false, 100, 100, [ZSharpTags.CenterOffset, true]);

            target.LastX.Should().Be(84);
            target.LastY.Should().Be(92);
        }
    }

    [Fact(DisplayName = "DrawTexture applies an explicit drawing offset")]
    public void AppliesDrawingOffset()
    {
        RecordingScreenTarget target = Target(out IDisposable scope);
        using (scope)
        {
            ZScreenNatives.DrawTexture("ZsBar", "PIC", false, 10, 10,
                [ZSharpTags.LeftOffset, 4, ZSharpTags.TopOffset, 6]);

            target.LastX.Should().Be(6);
            target.LastY.Should().Be(4);
        }
    }

    [Fact(DisplayName = "DrawTexture enters and leaves a 320x200 virtual space")]
    public void Uses320x200()
    {
        RecordingScreenTarget target = Target(out IDisposable scope);
        using (scope)
        {
            ZScreenNatives.DrawTexture("ZsBar", "PIC", false, 0, 0, [ZSharpTags.Size320x200, true]);

            target.Calls.Should().Equal("Virtual 320x200", "Image PIC", "PopVirtual");
        }
    }

    [Fact(DisplayName = "DrawTexture enters and leaves a virtual space of its own size")]
    public void UsesVirtualSize()
    {
        RecordingScreenTarget target = Target(out IDisposable scope);
        using (scope)
        {
            ZScreenNatives.DrawTexture("ZsBar", "PIC", false, 0, 0,
                [ZSharpTags.VirtualWidth, 320, ZSharpTags.VirtualHeight, 240]);

            target.Calls.Should().Equal("Virtual 320x240", "Image PIC", "PopVirtual");
        }
    }

    [Fact(DisplayName = "DrawTexture ignores an unknown tag and still draws")]
    public void IgnoresUnknownTag()
    {
        RecordingScreenTarget target = Target(out IDisposable scope);
        using (scope)
        {
            ZScreenNatives.DrawTexture("ZsBar", "PIC", false, 1, 2, [ZSharpTags.RenderStyle, 7]);

            target.Calls.Should().Contain("Image PIC");
            target.LastX.Should().Be(1);
        }
    }

    [Fact(DisplayName = "DrawTexture ignores a missing texture")]
    public void IgnoresMissingTexture()
    {
        RecordingScreenTarget target = Target(out IDisposable scope);
        using (scope)
        {
            ZScreenNatives.DrawTexture("ZsBar", "NOPE", false, 0, 0, []);
            ZScreenNatives.DrawTexture("ZsBar", string.Empty, false, 0, 0, []);

            target.Calls.Should().BeEmpty();
        }
    }

    [Fact(DisplayName = "DrawTexture drops a source rectangle that is entirely outside the texture")]
    public void DropsOutOfRangeSource()
    {
        RecordingScreenTarget target = Target(out IDisposable scope);
        using (scope)
        {
            ZScreenNatives.DrawTexture("ZsBar", "PIC", false, 0, 0,
                [ZSharpTags.SrcX, 32, ZSharpTags.SrcY, 0, ZSharpTags.SrcWidth, 8, ZSharpTags.SrcHeight, 8]);

            target.LastSourceWidth.Should().Be(8);
            target.LastWidth.Should().Be(8);
        }
    }

    [Fact(DisplayName = "DrawText maps a font colour range to a packed colour")]
    public void DrawsText()
    {
        RecordingScreenTarget target = Target(out IDisposable scope);
        using (scope)
        {
            ZScreenNatives.DrawText("ZsBar", "SmallFont", 6, 12, 34, "HEALTH", []);

            target.LastText.Should().Be("HEALTH");
            target.LastFont.Should().Be("SmallFont");
            target.LastX.Should().Be(12);
            target.LastY.Should().Be(34);
            target.LastColor.Should().Be(unchecked((int)0xFFFF0000));
            target.LastAlpha.Should().Be(1.0f);
        }
    }

    [Fact(DisplayName = "DrawChar draws one character")]
    public void DrawsChar()
    {
        RecordingScreenTarget target = Target(out IDisposable scope);
        using (scope)
        {
            ZScreenNatives.DrawChar("ZsBar", "SmallFont", 9, 0, 0, 'A', []);
            target.LastText.Should().Be("A");
        }
    }

    [Fact(DisplayName = "DrawChar ignores a code that is not a character")]
    public void IgnoresBadChar()
    {
        RecordingScreenTarget target = Target(out IDisposable scope);
        using (scope)
        {
            ZScreenNatives.DrawChar("ZsBar", "SmallFont", 9, 0, 0, 0, []);
            ZScreenNatives.DrawChar("ZsBar", "SmallFont", 9, 0, 0, -5, []);
            ZScreenNatives.DrawChar("ZsBar", "SmallFont", 9, 0, 0, 70000, []);

            target.Calls.Should().BeEmpty();
        }
    }

    [Fact(DisplayName = "DrawLine and DrawLineFrame reach the target")]
    public void DrawsLines()
    {
        RecordingScreenTarget target = Target(out IDisposable scope);
        using (scope)
        {
            ZScreenNatives.DrawLine("ZsBar", 0, 0, 10, 5, 0, 255);
            ZScreenNatives.DrawLineFrame("ZsBar", 0, 1, 1, 20, 10, 1);

            target.Calls[0].Should().Be("Line 0,0-10,5");
            target.Calls.Count(x => x == "FillRect").Should().Be(4);
        }
    }

    [Fact(DisplayName = "DrawThickLine draws one line per pixel of thickness")]
    public void DrawsThickLine()
    {
        RecordingScreenTarget target = Target(out IDisposable scope);
        using (scope)
        {
            ZScreenNatives.DrawThickLine("ZsBar", 0, 0, 10, 0, 3, 0, 255);

            target.Calls.Count(x => x.StartsWith("Line", StringComparison.Ordinal)).Should().Be(3);
        }
    }

    [Fact(DisplayName = "Clear fills the rectangle it is given")]
    public void Clears()
    {
        RecordingScreenTarget target = Target(out IDisposable scope);
        using (scope)
        {
            ZScreenNatives.Clear("ZsBar", 4, 6, 40, 26, unchecked((int)0xFF102030), -1);

            target.LastX.Should().Be(4);
            target.LastY.Should().Be(6);
            target.LastWidth.Should().Be(36);
            target.LastHeight.Should().Be(20);
            target.LastColor.Should().Be(unchecked((int)0xFF102030));
        }
    }

    [Fact(DisplayName = "The clip rectangle reaches the target")]
    public void Clips()
    {
        RecordingScreenTarget target = Target(out IDisposable scope);
        using (scope)
        {
            ZScreenNatives.SetClipRect("ZsBar", 1, 2, 3, 4);
            ZScreenNatives.ClearClipRect("ZsBar");

            target.Calls.Should().Equal("Clip 1,2,3,4", "ClearClip");
        }
    }

    [Fact(DisplayName = "SetOffset returns the previous offset and moves the target")]
    public void SetsOffset()
    {
        RecordingScreenTarget target = Target(out IDisposable scope);
        using (scope)
        {
            ZScreen.SetOffset(0, 0).Should().Be((0, 0));

            ZScreenNatives.SetOffset("ZsBar", 8, 4).Should().Be(ZVec2.Zero);
            ZScreen.SetOffset(8, 4).Should().Be((8, 4));
            ZScreenNatives.SetOffset("ZsBar", 0, 0).Should().Be(new ZVec2(8, 4));

            target.Calls.Should().Equal("PushOffset 8,4", "PushOffset -8,-4");
        }
    }

    [Fact(DisplayName = "The clean factors follow the target's size")]
    public void CleanFactorsFollowTarget()
    {
        RecordingScreenTarget target = Target(out IDisposable scope);
        target.Width = 1920;
        target.Height = 1080;

        using (scope)
        {
            // The reference derives one factor for both axes from a 400x240 grid and
            // steps down from 4: 1920/400 and 1080/240 are both 4, so the factor is 3
            // and the HUD measures 640x360 clean units.
            ZScreen.CleanXFac.Should().Be(3);
            ZScreen.CleanYFac.Should().Be(3);
            ZScreen.CleanWidth.Should().Be(640);
            ZScreen.CleanHeight.Should().Be(360);
        }
    }

    [Fact(DisplayName = "DTA_Clean scales the size and position of a texture")]
    public void CleanScales()
    {
        RecordingScreenTarget target = Target(out IDisposable scope);
        target.Width = 1920;
        target.Height = 1080;

        using (scope)
        {
            ZScreenNatives.DrawTexture("ZsBar", "PIC", false, 10, 20, [ZSharpTags.Clean, true]);

            target.LastX.Should().Be(30);
            target.LastY.Should().Be(60);
            target.LastWidth.Should().Be(96);
            target.LastHeight.Should().Be(48);
        }
    }

    [Fact(DisplayName = "DTA_Clean grows the text with the grid")]
    public void CleanScalesText()
    {
        RecordingScreenTarget target = Target(out IDisposable scope);
        target.Width = 1920;
        target.Height = 1080;

        using (scope)
        {
            ZScreenNatives.DrawText("ZsBar", "SmallFont", 0, 10, 20, "HI", [ZSharpTags.Clean, true]);

            // The glyphs have to grow with the position, or a clean-space layout
            // draws one pixel text on a 1080p screen.
            target.LastX.Should().Be(30);
            target.LastY.Should().Be(60);
            target.LastScale.Should().Be(3.0f);
        }
    }

    [Fact(DisplayName = "DTA_CleanNoMove scales the size but not the position")]
    public void CleanNoMoveScales()
    {
        RecordingScreenTarget target = Target(out IDisposable scope);
        target.Width = 1920;
        target.Height = 1080;

        using (scope)
        {
            ZScreenNatives.DrawTexture("ZsBar", "PIC", false, 10, 20, [ZSharpTags.CleanNoMove, true]);

            target.LastX.Should().Be(10);
            target.LastY.Should().Be(20);
            target.LastWidth.Should().Be(96);
            target.LastHeight.Should().Be(48);
        }
    }
}