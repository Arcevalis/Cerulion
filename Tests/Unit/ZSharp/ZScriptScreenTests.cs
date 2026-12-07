using System;
using System.Linq;
using Cerulion.ZSharp.Compilation;
using Cerulion.ZSharp.Compiler;
using Cerulion.ZSharp.Diagnostics;
using Cerulion.ZSharp.Runtime;
using Cerulion.ZSharp.Semantic;
using FluentAssertions;
using Xunit;

namespace Cerulion.Tests.Unit.ZSharp;

/// <summary>
/// The script facing <c>Screen</c>, <c>Font</c> and <c>TexMan</c> calls: the
/// binder resolves them, the generator emits the right host call, and a drawing
/// call outside a frame hook is reported and dropped rather than faulting.
/// </summary>
public class ZScriptScreenTests
{
    private static string Generated(string zscript)
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        var tree = ZSharpTestHelper.BindSemantics(zscript, diagnostics);
        diagnostics.ErrorCount.Should().Be(0,
            string.Join("\n", diagnostics.Diagnostics) + "\nthe test script must type check before it is compiled");

        ZSharpCompilationResult result =
            new RoslynZSharpCompilerBackend().Compile(new ZSharpCompilationRequest(tree, "Cerulion.ZSharp.Test"));
        result.Success.Should().BeTrue(string.Join("\n", result.Diagnostics));
        return result.GeneratedSource!;
    }

    private static void ShouldReject(string zscript, string message)
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        ZSharpTestHelper.BindSemantics(zscript, diagnostics);

        diagnostics.Diagnostics.Should().Contain(x =>
                x.Code == ZSharpDiagnosticCode.SemanticError && x.Message.Contains(message),
            $"'{message}' should be reported");
    }

    [Fact(DisplayName = "ZScript calls a Screen function and passes the class name")]
    public void CallsScreenWithClassName()
    {
        string source = Generated("""
            class ZsHandler : EventHandler
            {
                override void WorldTick()
                {
                    int w = Screen.GetWidth();
                }
            }
            """);

        source.Should().Contain("ZScreenNatives.GetWidth(\"ZsHandler\")");
    }

    [Fact(DisplayName = "ZScript draws a texture with a tag list")]
    public void DrawsTexture()
    {
        string source = Generated("""
            class ZsHandler : EventHandler
            {
                override void WorldTick()
                {
                    Screen.DrawTexture("HUDICON", false, 4, 8, DTA_Alpha, 0.5, DTA_320x200, true);
                }
            }
            """);

        source.Should().Contain(
            "ZScreenNatives.DrawTexture(\"ZsHandler\", \"HUDICON\", false, 4.0d, 8.0d, " +
            "new object[] { (object)(1073746827), (object)(0.5d), (object)(1073746832), (object)(true) })");
    }

    [Fact(DisplayName = "ZScript draws text through a Font")]
    public void DrawsText()
    {
        string source = Generated("""
            class ZsHandler : EventHandler
            {
                override void WorldTick()
                {
                    Screen.DrawText(SmallFont, Font.CR_RED, 10, 20, "HEALTH");
                }
            }
            """);

        source.Should().Contain("ZScreenNatives.DrawText(\"ZsHandler\", ZGlobals.SmallFont, 6, 10.0d, 20.0d, " +
                                 "\"HEALTH\", new object[] { })");
    }

    [Fact(DisplayName = "ZScript measures text through a Font")]
    public void MeasuresFont()
    {
        string source = Generated("""
            class ZsHandler : EventHandler
            {
                override void WorldTick()
                {
                    int width = SmallFont.StringWidth("HEALTH");
                    int height = SmallFont.GetHeight();
                    bool canPrint = SmallFont.CanPrint("x");
                }
            }
            """);

        source.Should().Contain("ZFontNatives.StringWidth(ZGlobals.SmallFont, \"HEALTH\", true)");
        source.Should().Contain("ZFontNatives.GetHeight(ZGlobals.SmallFont)");
        source.Should().Contain("ZFontNatives.CanPrint(ZGlobals.SmallFont, \"x\", true)");
    }

    [Fact(DisplayName = "ZScript finds a font by name")]
    public void FindsFont()
    {
        string source = Generated("""
            class ZsHandler : EventHandler
            {
                Font label;
                override void WorldTick() { label = Font.FindFont("SmallFont"); }
            }
            """);

        source.Should().Contain("ZFontNatives.FindFont(\"SmallFont\")");
    }

    [Fact(DisplayName = "ZScript looks a texture up through TexMan")]
    public void LooksUpTexture()
    {
        string source = Generated("""
            class ZsHandler : EventHandler
            {
                TextureID icon;
                override void WorldTick()
                {
                    icon = TexMan.CheckForTexture("HUDICON", TexMan.Type_MiscPatch);
                    Vector2 size = TexMan.GetScaledSize(icon);
                    string name = TexMan.GetName(icon);
                }
            }
            """);

        source.Should().Contain("ZTexManNatives.CheckForTexture(\"HUDICON\", 8, 1)");
        source.Should().Contain("ZTexManNatives.GetScaledSize(F0_0)");
        source.Should().Contain("ZTexManNatives.GetName(F0_0)");
    }

    [Fact(DisplayName = "ZScript reads the 320x200 HUD grid factors")]
    public void ReadsCleanFactors()
    {
        string source = Generated("""
            class ZsHandler : EventHandler
            {
                int factor;
                override void WorldTick() { factor = CleanXFac * CleanYFac; }
            }
            """);

        source.Should().Contain("ZGlobals.CleanXFac");
        source.Should().Contain("ZGlobals.CleanYFac");
    }

    [Fact(DisplayName = "ZScript rejects a Screen member this engine does not implement")]
    public void RejectsUnimplementedScreenMember()
    {
        ShouldReject("""
            class ZsHandler : EventHandler
            {
                override void WorldTick() { Screen.Dim(0, 0.5, 0, 0, 10, 10); }
            }
            """, "Class 'Screen' has no function 'Dim'");
    }

    [Fact(DisplayName = "ZScript rejects a Screen texture query without a size")]
    public void RejectsWrongArity()
    {
        ShouldReject("""
            class ZsHandler : EventHandler
            {
                override void WorldTick() { int w = Screen.GetWidth(320); }
            }
            """, "expects 0 argument(s) but was given 1");
    }

    [Fact(DisplayName = "ZScript rejects a Color argument that is a Font")]
    public void RejectsWrongArgumentType()
    {
        ShouldReject("""
            class ZsHandler : EventHandler
            {
                override void WorldTick() { Screen.DrawText(SmallFont, SmallFont, 0, 0, "x"); }
            }
            """, "Argument 2 of 'Screen.DrawText' is 'int' but got 'Font'");
    }

    [Fact(DisplayName = "A Screen query outside a frame hook returns a default without reporting")]
    public void QueriesOutsideFrameHookAreSilent()
    {
        // Measuring is legal outside a drawing hook: a bar lays itself out in Init,
        // where there is no surface yet. Nothing was dropped, so nothing is reported.
        ZScreenNatives.GetWidth("ZsNoHook").Should().Be(0);
        ZScreenNatives.GetHeight("ZsNoHook").Should().Be(0);
        ZScreenNatives.GetAspectRatio("ZsNoHook").Should().Be(1.0);
        ZScreenNatives.GetTextScreenSize("ZsNoHook").Should().Be(ZVec2.Zero);
    }

    [Fact(DisplayName = "A drawing call outside a frame hook is dropped instead of faulting")]
    public void DropsDrawingOutsideFrameHook()
    {
        // No target is captured, so every drawing call drops the draw and returns a
        // default instead of throwing into the script. The ZS0021 report itself is
        // once per class, which the repeated calls here also exercise.
        ZScreenNatives.SetOffset("ZsNoHook", 4, 5).Should().Be(ZVec2.Zero);

        ZScreenNatives.DrawTexture("ZsNoHook", "HUDICON", false, 0, 0, []);
        ZScreenNatives.DrawText("ZsNoHook", "SmallFont", 0, 0, 0, "x", []);
        ZScreenNatives.DrawLine("ZsNoHook", 0, 0, 10, 10, 0, 255);
        ZScreenNatives.DrawLineFrame("ZsNoHook", 0, 0, 0, 10, 10, 1);
        ZScreenNatives.Clear("ZsNoHook", 0, 0, 10, 10, 0, -1);
        ZScreenNatives.SetClipRect("ZsNoHook", 0, 0, 10, 10);
        ZScreenNatives.ClearClipRect("ZsNoHook");

        // A second call from the same class is still dropped without throwing.
        ZScreenNatives.DrawTexture("ZsNoHook", "HUDICON", false, 0, 0, []);
    }

    [Fact(DisplayName = "The clean factors are 1 when nothing is being drawn")]
    public void CleanFactorsOutsideDrawing()
    {
        ZScreen.CleanXFac.Should().Be(1);
        ZScreen.CleanYFac.Should().Be(1);
        ZScreen.CleanWidth.Should().Be(320);
        ZScreen.CleanHeight.Should().Be(200);
        ZGlobals.CleanXFac.Should().Be(1);
    }

    [Fact(DisplayName = "A font colour range maps to a distinct packed colour")]
    public void FontColors()
    {
        ZScreenNatives.FontColor(6).Should().Be(unchecked((int)0xFFFF0000));
        ZScreenNatives.FontColor(3).Should().Be(unchecked((int)0xFF00A000));
        ZScreenNatives.FontColor(99).Should().Be(unchecked((int)0xFFFFFFFF));
    }

    [Fact(DisplayName = "A missing texture measures as zero")]
    public void MissingTextureIsZero()
    {
        ZScreenNatives.GetTextureWidth("NOSUCHTEXTURE", false).Should().Be(0);
        ZScreenNatives.GetTextureLeftOffset("NOSUCHTEXTURE", false).Should().Be(0);
        ZTexManNatives.CheckForTexture("NOSUCHTEXTURE", 0, 1).Should().BeEmpty();
        ZTexManNatives.GetName("PIC").Should().Be("PIC");
    }

    [Fact(DisplayName = "Every drawing tag the runtime knows matches the semantic table")]
    public void TagsMatchConstants()
    {
        AssertTag("DTA_DestWidth", ZSharpTags.DestWidth);
        AssertTag("DTA_DestHeight", ZSharpTags.DestHeight);
        AssertTag("DTA_Alpha", ZSharpTags.Alpha);
        AssertTag("DTA_FillColor", ZSharpTags.FillColor);
        AssertTag("DTA_Clean", ZSharpTags.Clean);
        AssertTag("DTA_320x200", ZSharpTags.Size320x200);
        AssertTag("DTA_CleanNoMove", ZSharpTags.CleanNoMove);
        AssertTag("DTA_VirtualWidth", ZSharpTags.VirtualWidth);
        AssertTag("DTA_VirtualHeight", ZSharpTags.VirtualHeight);
        AssertTag("DTA_TopOffset", ZSharpTags.TopOffset);
        AssertTag("DTA_LeftOffset", ZSharpTags.LeftOffset);
        AssertTag("DTA_CenterOffset", ZSharpTags.CenterOffset);
        AssertTag("DTA_KeepRatio", ZSharpTags.KeepRatio);
        AssertTag("DTA_DestWidthF", ZSharpTags.DestWidthF);
        AssertTag("DTA_DestHeightF", ZSharpTags.DestHeightF);
        AssertTag("DTA_TopOffsetF", ZSharpTags.TopOffsetF);
        AssertTag("DTA_LeftOffsetF", ZSharpTags.LeftOffsetF);
        AssertTag("DTA_VirtualWidthF", ZSharpTags.VirtualWidthF);
        AssertTag("DTA_VirtualHeightF", ZSharpTags.VirtualHeightF);
        AssertTag("DTA_Color", ZSharpTags.Color);
        AssertTag("DTA_SrcX", ZSharpTags.SrcX);
        AssertTag("DTA_SrcY", ZSharpTags.SrcY);
        AssertTag("DTA_SrcWidth", ZSharpTags.SrcWidth);
        AssertTag("DTA_SrcHeight", ZSharpTags.SrcHeight);
        AssertTag("DTA_ScaleX", ZSharpTags.ScaleX);
        AssertTag("DTA_ScaleY", ZSharpTags.ScaleY);
        AssertTag("TAG_USER", ZSharpTags.TagUser);
        AssertTag("DTA_Base", ZSharpTags.Base);
    }

    private static void AssertTag(string name, int expected) =>
        ZSharpNativeConstants.Resolve(name)!.Integer.Should().Be(expected, $"{name} must match the reference");
}
