using Cerulion.Geometry;
using Cerulion.Geometry.Vectors;
using Cerulion.Graphics;
using Cerulion.Graphics.Fonts;
using Cerulion.Render.Common;
using Cerulion.Render.Common.Enums;
using Cerulion.Render.Common.Renderers;
using Cerulion.Resources.IWad;
using Cerulion.Util;
using Cerulion.World.Acs;
using Cerulion.World.Entities.Players;
using Cerulion.World.Impl.SinglePlayer;
using FluentAssertions;
using NSubstitute;
using System.Linq;
using Xunit;

namespace Cerulion.Tests.Unit.GameAction.ACS;

/// <summary>
/// The HUD an ACS script owns, through a map whose ENTER script calls every supported call in order:
/// music volume, an instant fade, a HUD size, a picture font, one message, a freeze, then — after a
/// delay — a second message with its own font and HUD size, the fade back, the unfreeze and a tid
/// change that proves the script ran to the end.
/// </summary>
[Collection("GameActions")]
public class AcsHudTests
{
    private readonly SinglePlayerWorld World;
    private Player Player => World.Player;

    public AcsHudTests()
    {
        World = WorldAllocator.LoadMap("Resources/acs-intro.zip", "acs-intro.wad", "MAP01", GetType().Name,
            _ => { }, IWadType.Doom2, cacheWorld: false);
    }

    [Fact(DisplayName = "ACS hud: the ENTER script sets the fade, a frozen player and two messages")]
    public void IntroState()
    {
        // 40 tics is past the script's first Delay(35), so both messages exist.
        GameActions.TickWorld(World, 40);

        var hud = World.AcsHud;

        hud.Fade.Color.Should().Be(new Color(255, 0, 0));
        hud.Fade.TargetAmount.Should().Be(1.0);
        hud.Fade.AmountAt(hud.Tick).Should().Be(1.0);

        World.MusicVolume.Should().Be(0.0);
        Player.TotallyFrozen.Should().BeTrue();

        hud.Messages.Should().HaveCount(2);
    }

    [Fact(DisplayName = "ACS hud: a message keeps the font and HUD size it was drawn under")]
    public void MessageCapturesFontAndSize()
    {
        GameActions.TickWorld(World, 40);

        var hud = World.AcsHud;

        // The first message was created before SetFont("TESTPIC2") and SetHudSize(640, 400).
        AcsHudMessage first = hud.FindMessage(0)!;
        first.Should().NotBeNull();
        first.FontName.Should().Be("TESTPIC");
        first.HudSize.Should().Be(new Cerulion.Geometry.Dimension(320, 200));
        first.Type.Should().Be(AcsHudMessageType.FadeInOut);
        first.Color.Should().Be(AcsHudColors.Gray);
        first.X.Should().Be(0.5);
        first.Y.Should().Be(0.5);
        first.HoldTime.Should().Be(4.0);
        first.InTime.Should().Be(1.0);
        first.OutTime.Should().Be(1.0);
        first.Alpha.Should().Be(1.0);
        first.Text.Should().Be("A");

        AcsHudMessage second = hud.FindMessage(1)!;
        second.Should().NotBeNull();
        second.FontName.Should().Be("TESTPIC2");
        second.HudSize.Should().Be(new Cerulion.Geometry.Dimension(640, 400));
        second.Type.Should().Be(AcsHudMessageType.Plain);
        second.Color.Should().Be(AcsHudColors.Red);
        second.HoldTime.Should().Be(0.0);
        second.Alpha.Should().Be(1.0);
    }

    [Fact(DisplayName = "ACS hud: a picture font name becomes one glyph that covers the image")]
    public void PictureFonts()
    {
        GameActions.TickWorld(World, 40);

        Font? font = World.ArchiveCollection.GetFont("TESTPIC");
        font.Should().NotBeNull();
        font!.MaxHeight.Should().Be(32);
        font.TryGet('A', out Glyph glyph).Should().BeTrue();
        glyph.Area.Width.Should().Be(64);
        glyph.Area.Height.Should().Be(32);
        font.Count().Should().Be(1);

        Font? second = World.ArchiveCollection.GetFont("TESTPIC2");
        second.Should().NotBeNull();
        second!.MaxHeight.Should().Be(16);
        second.TryGet('A', out Glyph secondGlyph).Should().BeTrue();
        secondGlyph.Area.Width.Should().Be(32);
    }

    [Fact(DisplayName = "ACS hud: a totally frozen player only keeps use")]
    public void TotallyFrozenKeepsOnlyUse()
    {
        World.Tick();
        Player.TotallyFrozen.Should().BeTrue();

        var start = Player.Position;
        double angle = Player.AngleRadians;

        var command = new TickCommand
        {
            ForwardMoveSpeed = 3.125,
            SideMoveSpeed = 1.0,
            AngleTurn = 0.5,
            PitchTurn = 0.25,
        };
        command.Add(TickCommands.Attack);
        World.SetTickCommand(Player, command);

        Player.HandleTickCommand();

        // Every input is cleared, the attack included: that is what stops the weapon tick from
        // firing during a frozen intro. Use is read before the command is cleared.
        Player.TickCommand.ForwardMoveSpeed.Should().Be(0.0);
        Player.TickCommand.SideMoveSpeed.Should().Be(0.0);
        Player.TickCommand.AngleTurn.Should().Be(0.0);
        Player.TickCommand.PitchTurn.Should().Be(0.0);
        Player.TickCommand.Has(TickCommands.Attack).Should().BeFalse();
        Player.Position.Should().Be(start);
        Player.AngleRadians.Should().Be(angle);
    }

    [Fact(DisplayName = "ACS hud: a message under BIGFONT keeps the reference font's height")]
    public void BigFontMessage()
    {
        // The fixture ships its own FONTDEFS for SmallFont, which is what a test IWAD lacks; it also
        // proves a mod's definition replaces the one this engine's assets declare instead of failing.
        Font? small = World.ArchiveCollection.GetFont(Cerulion.Util.Constants.Fonts.Small);
        small.Should().NotBeNull("the fixture script's BIGFONT has to resolve for this test to mean anything");
        small!.MaxHeight.Should().Be(32, "the fixture's SmallFont is its TESTPIC picture");

        // 150 tics is past the script's Delay(105) and Delay(14), so the BIGFONT message exists.
        GameActions.TickWorld(World, 150);

        AcsHudMessage message = World.AcsHud.FindMessage(2)!;
        message.Should().NotBeNull();

        // The name resolves to this engine's Doom text font, and the reference big font's height
        // travels with the message: that pair is what makes its text readable.
        message.FontName.Should().Be(Cerulion.Util.Constants.Fonts.Small);
        message.FontHeight.Should().Be(AcsHud.BigFontHeight);
        message.FontSizeFor(8).Should().Be(AcsHud.BigFontHeight);
        message.Text.Should().Be("Big");
    }

    [Fact(DisplayName = "ACS hud: the second half of the script fades out, unfreezes and finishes")]
    public void IntroEnd()
    {
        for (int i = 0; i < 160; i++)
            World.Tick();

        var hud = World.AcsHud;
        hud.Fade.TargetAmount.Should().Be(0.0);
        Player.TotallyFrozen.Should().BeFalse();
        Player.ThingId.Should().Be(1234);
    }
}

/// <summary>
/// The HUD model on its own: the replacement, expiry and interpolation rules the reference defines,
/// with no world and no renderer involved.
/// </summary>
public class AcsHudModelTests
{
    private static AcsHudMessage Message(int id, double holdTime = 1.0, AcsHudMessageType type = AcsHudMessageType.FadeInOut) =>
        new() { Id = id, Type = type, HoldTime = holdTime, InTime = 1.0, OutTime = 1.0, Text = "A" };

    [Fact(DisplayName = "ACS hud model: a message replaces its own id only")]
    public void Replacement()
    {
        var hud = new AcsHud();
        hud.AddMessage(Message(0), 0);
        hud.AddMessage(Message(1), 0);
        hud.AddMessage(Message(0), 0);

        hud.Messages.Should().HaveCount(2);
        hud.FindMessage(0)!.StartTick.Should().Be(0);
        hud.FindMessage(1).Should().NotBeNull();
    }

    [Fact(DisplayName = "ACS hud model: only a plain message's zero hold time means forever")]
    public void ZeroHoldTime()
    {
        var hud = new AcsHud();
        hud.AddMessage(Message(0, holdTime: 0, type: AcsHudMessageType.Plain), 0);
        hud.TickHud(35 * 60);
        hud.Messages.Should().HaveCount(1);

        // A faded message with no hold time still ends when its fades are over, as the reference's
        // DHUDMessageFade* classes do.
        hud.AddMessage(Message(1, holdTime: 0), 0);
        hud.TickHud(35 * 3);
        hud.Messages.Should().HaveCount(1);
    }

    [Fact(DisplayName = "ACS hud model: a message expires after fade in, hold and fade out")]
    public void Expiry()
    {
        var hud = new AcsHud();
        hud.AddMessage(Message(0, holdTime: 1.0), 0);

        // 1 + 1 + 1 seconds, so it is still there one tic before and gone one tic after.
        hud.TickHud(35 * 3 - 1);
        hud.Messages.Should().HaveCount(1);

        hud.TickHud(35 * 3 + 1);
        hud.Messages.Should().BeEmpty();
    }

    [Fact(DisplayName = "ACS hud model: a fade in out message interpolates its alpha")]
    public void Alpha()
    {
        var message = Message(0, holdTime: 1.0);
        message.StartTick = 0;

        message.AlphaAt(0).Should().Be(0.0, "the fade in starts at zero");
        message.AlphaAt(17).Should().BeApproximately(0.5, 0.05);
        message.AlphaAt(70).Should().Be(1.0, "the hold is fully opaque");
        message.AlphaAt(35 * 2 + 17).Should().BeApproximately(0.5, 0.05);
        message.AlphaAt(35 * 3).Should().Be(0.0);
    }

    [Fact(DisplayName = "ACS hud model: a fade moves to its target over its duration and cancels")]
    public void Fade()
    {
        var hud = new AcsHud();
        hud.FadeTo(new Color(0, 0, 0), 1.0, 0.0, 0);
        hud.Fade.AmountAt(0).Should().Be(1.0, "a zero duration applies the fade immediately");

        hud.FadeTo(new Color(0, 0, 0), 0.0, 2.0, 0);
        hud.Fade.AmountAt(0).Should().Be(1.0, "it starts where the previous fade left off");
        hud.Fade.AmountAt(35).Should().BeApproximately(0.5, 0.05);
        hud.Fade.AmountAt(70).Should().Be(0.0);

        hud.FadeTo(new Color(0, 0, 0), 1.0, 0.0, 100);
        hud.CancelFade();
        hud.Fade.IsActive.Should().BeFalse();
        hud.Fade.AmountAt(100).Should().Be(0.0);
    }

    [Fact(DisplayName = "ACS hud model: the colour table is the reference's EColorRange")]
    public void Colours()
    {
        AcsHudColors.Untranslated.Should().Be(-1);
        AcsHudColors.Gray.Should().Be(2);
        AcsHudColors.Red.Should().Be(6);
        AcsHudColors.Black.Should().Be(12);
        AcsHudColors.LightBlue.Should().Be(13);
        AcsHudColors.Teal.Should().Be(25);

        AcsHudColors.ToColor(AcsHudColors.Untranslated).Should().BeNull();
        AcsHudColors.ToColor(11).Should().BeNull("11 is the hole in the reference's enum");
        AcsHudColors.ToColor(AcsHudColors.Teal).Should().NotBeNull();
        AcsHudColors.FromName("lightblue").Should().Be(AcsHudColors.LightBlue);
        AcsHudColors.FromName("notacolour").Should().Be(AcsHudColors.Untranslated);
    }
}

/// <summary>
/// How a message's text is sized and placed: the font substitution, the height a built-in name keeps
/// and the position rules <c>DHUDMessage::Draw</c> defines. No world and no window.
/// </summary>
public class AcsHudFontTests
{
    [Fact(DisplayName = "ACS hud font: BIGFONT keeps the reference font's height")]
    public void BuiltInFonts()
    {
        // The reference's big font is its own typeface, 12 units tall: the Doom font this engine
        // ships is drawn at that height so a caption is the size the script asked for. The status bar
        // number font is not a text font and must never be substituted for it.
        AcsHud.ResolveFont("BIGFONT").Should().Be((Constants.Fonts.Small, AcsHud.BigFontHeight));
        AcsHud.ResolveFont("bigfont").Should().Be((Constants.Fonts.Small, AcsHud.BigFontHeight));
        AcsHud.ResolveFont("SMALLFONT").Should().Be((Constants.Fonts.Small, 0));
        AcsHud.ResolveFont("consolefont").Should().Be((Constants.Fonts.Console, 0));

        // Anything else is left alone, so a mapset's own FONTDEFS or picture still wins.
        AcsHud.ResolveFont("TESTPIC").Should().Be(("TESTPIC", 0));
    }

    [Fact(DisplayName = "ACS hud font: a message keeps the height it was created under")]
    public void MessageKeepsFontHeight()
    {
        var hud = new AcsHud();
        (string name, int height) = AcsHud.ResolveFont("BIGFONT");
        hud.SetFont(name, height);

        var message = new AcsHudMessage { FontName = hud.FontName, FontHeight = hud.FontHeight, Text = "A" };

        message.FontSizeFor(8).Should().Be(12, "the Doom font is 8 units tall but the caption keeps 12");
        message.FontSizeFor(0).Should().Be(12);

        // A font the script named itself is drawn at its own height.
        hud.SetFont("TESTPIC");
        new AcsHudMessage { FontName = hud.FontName, FontHeight = hud.FontHeight }.FontSizeFor(32)
            .Should().Be(32);

        // A map that reuses the world must not inherit the previous map's font height.
        (name, height) = AcsHud.ResolveFont("BIGFONT");
        hud.SetFont(name, height);
        hud.Clear();
        hud.FontName.Should().Be(AcsHud.DefaultFont);
        hud.FontHeight.Should().Be(0);
    }

    [Fact(DisplayName = "ACS hud font: HUD size positions use HUD units and the tenths alignment")]
    public void HudSizePosition()
    {
        var message = new AcsHudMessage { X = 240.0, Y = 40.0 };
        var hudSize = new Dimension(2560, 1440);
        var view = new Dimension(1920, 1080);
        var block = new Dimension(271, 12);

        // Tenths 0 centres the block on the position, as the reference does.
        AcsHudRenderer.GetPosition(message, hudSize, view, block).Should().Be((105, 34, false));

        // Tenths 1 is left aligned, tenths 2 right aligned.
        message.X = 240.1;
        message.Y = 40.1;
        AcsHudRenderer.GetPosition(message, hudSize, view, block).Should().Be((240, 40, false));

        message.X = 240.2;
        message.Y = 40.2;
        AcsHudRenderer.GetPosition(message, hudSize, view, block).Should().Be((240 - 271, 40 - 12, false));

        // A fourth tenth centres the text inside the box, which is how the reference's
        // "centres text inside it" position works.
        message.X = 240.4;
        message.Y = 40.4;
        AcsHudRenderer.GetPosition(message, hudSize, view, block).Should().Be((105, 34, true));
    }

    [Fact(DisplayName = "ACS hud font: a fraction past 1 is wrapped back into the view and centred")]
    public void FractionPosition()
    {
        var message = new AcsHudMessage { X = 0.5, Y = 0.5 };
        var view = new Dimension(1920, 1080);
        var block = new Dimension(100, 20);

        AcsHudRenderer.GetPosition(message, default, view, block).Should().Be((910, 530, false),
            "a positive fraction moves the block's far edge");

        message.X = -0.5;
        message.Y = -0.5;
        AcsHudRenderer.GetPosition(message, default, view, block).Should().Be((960, 540, false),
            "a negative fraction moves the block's near edge");

        // The reference wraps a fraction in [1, 2] back by one and centres the text, which is its
        // HudMessage(x: 1.5) mid-print idiom; past 2 it is simply the middle of the screen.
        message.X = 1.5;
        message.Y = 0.375;
        AcsHudRenderer.GetPosition(message, default, view, block).Should().Be((910, 397, true));

        message.X = 2.5;
        AcsHudRenderer.GetPosition(message, default, view, block).Should().Be((910, 397, true));
    }

    [Fact(DisplayName = "ACS hud font: a sized message is scaled to the window, not letterboxed")]
    public void HudSizeUsesTheWindowAspect()
    {
        // The reference scales a HUD size's x by the window width and its y by the window height
        // independently. Pushing the virtual dimension with the HUD size's own aspect ratio would
        // instead fit it inside the window's height and anchor it at x=0, so a 640x400 HUD would be
        // 1728 pixels wide on a 1920 pixel window and a centred message would land left of centre.
        var window = new Dimension(1920, 1080);
        var hudSize = new Dimension(640, 400);

        var stretched = new VirtualResolutionInfo(hudSize, ResolutionScale.None, window, (float)window.AspectRatio);
        ((double)stretched.Scale.X).Should().BeApproximately(1920.0 / 640.0, 0.001);
        ((double)stretched.Scale.Y).Should().BeApproximately(1080.0 / 400.0, 0.001);

        var letterboxed = new VirtualResolutionInfo(hudSize, ResolutionScale.None, window);
        ((double)letterboxed.Scale.X).Should().BeApproximately(1080.0 * hudSize.AspectRatio / 640.0, 0.001,
            "the HUD size's own aspect ratio would fit the height instead of the width");
    }

    [Fact(DisplayName = "ACS hud font: a tinted message is drawn with the grayscale font")]
    public void TintedFont()
    {
        // Doom's font is stored already red, so the tint only multiplies it; the grayscale variant is
        // what lets CR_GRAY come out gray, as the reference's palette translation does.
        AcsHudRenderer.FontFor(Constants.Fonts.Small, new Color(200, 200, 200))
            .Should().Be(Constants.Fonts.SmallGray);

        // An untinted message keeps the font's own colours, and any other font is left alone.
        AcsHudRenderer.FontFor(Constants.Fonts.Small, null).Should().Be(Constants.Fonts.Small);
        AcsHudRenderer.FontFor("TESTPIC", new Color(200, 200, 200)).Should().Be("TESTPIC");
    }

    [Fact(DisplayName = "ACS hud font: a sized message is drawn inside its HUD size")]
    public void DrawsInTheHudSize()
    {
        IHudRenderContext context = Substitute.For<IHudRenderContext>();
        context.Dimension.Returns(new Dimension(1920, 1080));
        context.WindowDimension.Returns(new Dimension(1920, 1080));
        context.GetFontMaxHeight(Arg.Any<string>(), Arg.Any<int>()).Returns(8);

        var hud = new AcsHud();
        hud.SetSize(2560, 1440);
        (string name, int height) = AcsHud.ResolveFont("BIGFONT");
        hud.SetFont(name, height);
        hud.AddMessage(new AcsHudMessage
        {
            Type = AcsHudMessageType.Plain, FontName = hud.FontName, FontHeight = hud.FontHeight,
            HudSize = hud.Size, X = 240.0, Y = 40.0, Text = "Chapter One",
        }, 0);
        hud.TickHud(0);

        AcsHudRenderer.Draw(context, hud);

        // The reference draws a sized message with DTA_VirtualWidth/DTA_VirtualHeight set to the HUD
        // size, and the window aspect decides how that space is stretched onto the view.
        context.Received(1).PushVirtualDimension(new Dimension(2560, 1440), ResolutionScale.None,
            (float)new Dimension(1920, 1080).AspectRatio);
        context.Received(1).PopVirtualDimension();

        // A message without a HUD size is drawn where it is, in the view's own pixels.
        hud.Messages.Clear();
        hud.SetSize(0, 0);
        hud.AddMessage(new AcsHudMessage
        {
            Type = AcsHudMessageType.Plain, FontName = hud.FontName, X = 0.5, Y = 0.5, Text = "x",
        }, 0);
        hud.TickHud(0);

        AcsHudRenderer.Draw(context, hud);

        context.Received(1).PushVirtualDimension(Arg.Any<Dimension>(), Arg.Any<ResolutionScale?>(),
            Arg.Any<float?>());
    }

    [Fact(DisplayName = "ACS hud font: a tinted message draws with the tint and the grayscale font")]
    public void TintedMessageDrawsWithItsTint()
    {
        IHudRenderContext context = Substitute.For<IHudRenderContext>();
        context.Dimension.Returns(new Dimension(640, 400));
        context.WindowDimension.Returns(new Dimension(640, 400));
        context.GetFontMaxHeight(Arg.Any<string>(), Arg.Any<int>()).Returns(8);

        var hud = new AcsHud();
        hud.SetFont(Constants.Fonts.Small);
        hud.AddMessage(new AcsHudMessage
        {
            Type = AcsHudMessageType.Plain, FontName = hud.FontName, Color = AcsHudColors.Gray,
            X = 0.5, Y = 0.5, Text = "Chapter One",
        }, 0);
        hud.TickHud(0);

        AcsHudRenderer.Draw(context, hud);

        // The message reaches the draw with the substituted font, and the draw carries the colour:
        // a multiply tint alone would leave the red Doom font dark red, which is what the
        // substitution is for.
        context.Received().MeasureText("Chapter One", Constants.Fonts.SmallGray, Arg.Any<int>(),
            Arg.Any<int>(), Arg.Any<int>(), Arg.Any<float>());
        context.Received(1).Text("Chapter One", Constants.Fonts.SmallGray, Arg.Any<int>(),
            Arg.Any<Vec2I>(), Arg.Any<TextAlign>(), Arg.Any<Align>(), Arg.Any<Align>(), Arg.Any<Align?>(),
            Arg.Any<int>(), Arg.Any<int>(), AcsHudColors.ToColor(AcsHudColors.Gray), Arg.Any<float>(),
            Arg.Any<float>());
    }
}
