using System;
using Cerulion.Geometry;
using Cerulion.Graphics;
using Cerulion.Graphics.Geometry;
using Cerulion.Layer.Worlds;
using Cerulion.Render.Common;
using Cerulion.Render.Common.Enums;
using Cerulion.Render.Common.Renderers;
using Cerulion.Render.Common.Textures;
using Cerulion.Resources;
using Cerulion.ZSharp.Runtime;
using FluentAssertions;
using NSubstitute;
using Xunit;

namespace Cerulion.Tests.Unit.ZSharp;

/// <summary>
/// The render seam M2.5 adds: the ambient screen target a script's drawing calls
/// reach, and the HUD backed implementation of it. No world and no window, so
/// these run with the rest of the frontend tests.
/// </summary>
public class ZScriptScreenTargetTests
{
    private static IHudRenderContext NewContext(int width = 640, int height = 400)
    {
        IHudRenderContext context = Substitute.For<IHudRenderContext>();
        context.Dimension.Returns(new Dimension(width, height));
        context.GetFontMaxHeight(Arg.Any<string>(), Arg.Any<int>()).Returns(12);
        return context;
    }

    [Fact(DisplayName = "ZScript screen has no target outside a frame hook")]
    public void NoTargetOutsideFrameHook()
    {
        ZScreen.IsActive.Should().BeFalse();
        ZScreen.Current.Should().BeNull();
    }

    [Fact(DisplayName = "ZScript screen captures a target for the duration of a hook")]
    public void CapturesTarget()
    {
        IHudRenderContext context = NewContext();
        HudScreenTarget target = new(context);
        ZRenderFrame frame = new(new ZVec3(1, 2, 3), 90, 10, 0, 0.5, default);

        try
        {
            ZScreen.Begin(target, frame);

            ZScreen.IsActive.Should().BeTrue();
            ZScreen.Current.Should().BeSameAs(target);
            ZScreen.Frame.CameraPosition.Should().Be(new ZVec3(1, 2, 3));
            ZScreen.Frame.CameraAngle.Should().Be(90);
            ZScreen.Frame.FracTic.Should().Be(0.5);
        }
        finally
        {
            ZScreen.End();
        }

        ZScreen.IsActive.Should().BeFalse();
        ZScreen.Frame.CameraAngle.Should().Be(0);
    }

    [Fact(DisplayName = "ZScript screen end is safe without a begin")]
    public void EndWithoutBegin()
    {
        ZScreen.End();
        ZScreen.IsActive.Should().BeFalse();
    }

    [Fact(DisplayName = "HUD screen target reports the context dimension")]
    public void ReportsDimension()
    {
        HudScreenTarget target = new(NewContext(320, 200));

        target.Width.Should().Be(320);
        target.Height.Should().Be(200);
    }

    [Fact(DisplayName = "HUD screen target fills a rectangle through the context")]
    public void FillsRectangle()
    {
        IHudRenderContext context = NewContext();
        HudScreenTarget target = new(context);

        target.FillRect(10, 20, 30, 40, unchecked((int)0xFF102030), 0.5f);

        context.Received(1).FillBox(new HudBox((10, 20), (40, 60)),
            new Color(unchecked((uint)0xFF102030)), Arg.Any<Align>(), Arg.Any<Align>(), 0.5f);
    }

    [Fact(DisplayName = "HUD screen target ignores an empty rectangle")]
    public void IgnoresEmptyRectangle()
    {
        IHudRenderContext context = NewContext();
        HudScreenTarget target = new(context);

        target.FillRect(10, 20, 0, 40, 0, 1f);
        target.FillRect(10, 20, 30, -1, 0, 1f);

        context.DidNotReceiveWithAnyArgs().FillBox(default, default, default, default, default);
    }

    [Fact(DisplayName = "HUD screen target draws a texture without a source rectangle")]
    public void DrawsWholeTexture()
    {
        IHudRenderContext context = NewContext();
        HudScreenTarget target = new(context);

        target.Image("HUDICON", 5, 6, 16, 16, 0, 0, 0, 0, unchecked((int)0xFFFFFFFF), 1f);

        context.Received(1).Image("HUDICON", new HudBox((5, 6), (21, 22)),
            resourceNamespace: Arg.Any<ResourceNamespace>(), color: Arg.Any<Color?>(), alpha: Arg.Any<float>(),
            crop: Arg.Any<ImageBox2I?>());
    }

    [Fact(DisplayName = "HUD screen target turns a source rectangle into a crop")]
    public void CropsTexture()
    {
        IHudRenderContext context = NewContext();
        IRenderableTextureHandle handle = Substitute.For<IRenderableTextureHandle>();
        handle.Dimension.Returns(new Dimension(64, 32));
        context.Textures.TryGet("SHEET", out Arg.Any<IRenderableTextureHandle?>(), Arg.Any<ResourceNamespace?>())
            .Returns(x =>
            {
                x[1] = handle;
                return true;
            });

        HudScreenTarget target = new(context);
        target.Image("SHEET", 0, 0, 8, 8, 16, 8, 8, 8, 0, 1f);

        context.Received(1).Image("SHEET", new HudBox((0, 0), (8, 8)),
            resourceNamespace: Arg.Any<ResourceNamespace>(), color: Arg.Any<Color?>(), alpha: Arg.Any<float>(),
            crop: new ImageBox2I(16, 8, 24, 16));
    }

    [Fact(DisplayName = "HUD screen target clamps a source rectangle to the texture")]
    public void ClampsCrop()
    {
        IHudRenderContext context = NewContext();
        IRenderableTextureHandle handle = Substitute.For<IRenderableTextureHandle>();
        handle.Dimension.Returns(new Dimension(16, 16));
        context.Textures.TryGet("SHEET", out Arg.Any<IRenderableTextureHandle?>(), Arg.Any<ResourceNamespace?>())
            .Returns(x =>
            {
                x[1] = handle;
                return true;
            });

        HudScreenTarget target = new(context);
        target.Image("SHEET", 0, 0, 8, 8, 8, 8, 64, 64, 0, 1f);

        context.Received(1).Image("SHEET", Arg.Any<HudBox>(),
            resourceNamespace: Arg.Any<ResourceNamespace>(), color: Arg.Any<Color?>(), alpha: Arg.Any<float>(),
            crop: new ImageBox2I(8, 8, 16, 16));
    }

    [Fact(DisplayName = "HUD screen target draws nothing for a missing texture name")]
    public void IgnoresEmptyTexture()
    {
        IHudRenderContext context = NewContext();
        HudScreenTarget target = new(context);

        target.Image(string.Empty, 0, 0, 8, 8, 0, 0, 0, 0, 0, 1f);

        context.DidNotReceiveWithAnyArgs().Image(default!, default(HudBox), default, default, default, default);
    }

    [Fact(DisplayName = "HUD screen target draws text at the font's own height")]
    public void DrawsText()
    {
        IHudRenderContext context = NewContext();
        HudScreenTarget target = new(context);

        target.Text("HEALTH", "SmallFont", 4, 8, 1.0f, unchecked((int)0xFFFFFFFF), 1f);

        context.Received(1).Text("HEALTH", "SmallFont", 12, (4, 8), TextAlign.Left,
            Arg.Any<Align>(), Arg.Any<Align>(), Arg.Any<Align?>(), Arg.Any<int>(), Arg.Any<int>(),
            Arg.Any<Color?>(), Arg.Any<float>(), 1f);
    }

    [Fact(DisplayName = "HUD screen target measures text through the context")]
    public void MeasuresText()
    {
        IHudRenderContext context = NewContext();
        context.MeasureText(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<int>(), Arg.Any<int>(), Arg.Any<int>(),
            Arg.Any<float>()).Returns(new Dimension(40, 12));

        HudScreenTarget target = new(context);

        target.MeasureText("HEALTH", "SmallFont").Should().Be(new Dimension(40, 12));
        target.MeasureText(string.Empty, "SmallFont").Should().Be(new Dimension(0, 0));
    }

    [Fact(DisplayName = "HUD screen target forwards a clip rectangle")]
    public void ForwardsClip()
    {
        IHudRenderContext context = NewContext();
        HudScreenTarget target = new(context);

        target.SetClipRect(1, 2, 3, 4);
        target.ClearClipRect();

        Received.InOrder(() =>
        {
            context.ClipRect(1, 2, 3, 4);
            context.ClearClipRect();
        });
    }

    [Fact(DisplayName = "HUD screen target unwinds a pushed offset")]
    public void UnwindsOffset()
    {
        IHudRenderContext context = NewContext();
        HudScreenTarget target = new(context);

        target.PushOffset(5, 7);
        target.PushOffset(1, 1);
        target.PopOffset();
        target.PopOffset();

        Received.InOrder(() =>
        {
            context.AddOffset((5, 7));
            context.AddOffset((1, 1));
            context.AddOffset((-1, -1));
            context.AddOffset((-5, -7));
        });
    }

    [Fact(DisplayName = "HUD screen target ignores a pop without a push")]
    public void IgnoresUnbalancedPop()
    {
        IHudRenderContext context = NewContext();
        HudScreenTarget target = new(context);

        target.PopOffset();
        target.PopVirtualDimension();
        target.ClearClipRect();

        context.DidNotReceiveWithAnyArgs().AddOffset(default);
    }

    [Fact(DisplayName = "HUD screen target pushes and pops a virtual dimension")]
    public void PushesVirtualDimension()
    {
        IHudRenderContext context = NewContext();
        HudScreenTarget target = new(context);

        target.PushVirtualDimension(320, 200, ResolutionScale.Center, 1.6f);
        target.PopVirtualDimension();

        Received.InOrder(() =>
        {
            context.PushVirtualDimension(new Dimension(320, 200), ResolutionScale.Center,
                Arg.Any<float?>());
            context.PopVirtualDimension();
        });
    }

    [Fact(DisplayName = "HUD screen target draws a horizontal line one pixel per column")]
    public void DrawsLine()
    {
        IHudRenderContext context = NewContext();
        HudScreenTarget target = new(context);

        target.Line(0, 0, 3, 0, 0, 1f);

        context.Received(4).FillBox(Arg.Any<HudBox>(), Arg.Any<Color>(), Arg.Any<Align>(), Arg.Any<Align>(),
            Arg.Any<float>());
    }

    [Fact(DisplayName = "HUD screen target reports a texture's size and offset")]
    public void ReportsTextureInfo()
    {
        IHudRenderContext context = NewContext();
        IRenderableTextureHandle handle = Substitute.For<IRenderableTextureHandle>();
        handle.Dimension.Returns(new Dimension(24, 12));
        handle.Offset.Returns((3, 4));
        context.Textures.TryGet("PIC", out Arg.Any<IRenderableTextureHandle?>(), Arg.Any<ResourceNamespace?>())
            .Returns(x =>
            {
                x[1] = handle;
                return true;
            });

        HudScreenTarget target = new(context);

        target.TryGetTextureSize("PIC", out int width, out int height).Should().BeTrue();
        width.Should().Be(24);
        height.Should().Be(12);

        target.TryGetTextureOffset("PIC", out int left, out int top).Should().BeTrue();
        left.Should().Be(3);
        top.Should().Be(4);
    }

    [Fact(DisplayName = "HUD screen target reports a missing texture")]
    public void ReportsMissingTexture()
    {
        HudScreenTarget target = new(NewContext());

        target.TryGetTextureSize("NOPE", out int width, out int height).Should().BeFalse();
        width.Should().Be(0);
        height.Should().Be(0);
        target.TryGetTextureSize(string.Empty, out _, out _).Should().BeFalse();
    }
}
