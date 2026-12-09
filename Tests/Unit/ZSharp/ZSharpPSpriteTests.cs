using System.Linq;
using Cerulion.World.Entities.Players;
using Cerulion.ZSharp.Ast;
using Cerulion.ZSharp.Compilation;
using Cerulion.ZSharp.Compiler;
using Cerulion.ZSharp.Diagnostics;
using Cerulion.ZSharp.Semantic;
using FluentAssertions;
using Xunit;

namespace Cerulion.Tests.Unit.ZSharp;

/// <summary>
/// The psprites surface: the <c>PSprite</c> type, <c>PlayerInfo.FindPSprite</c>,
/// <c>Actor.player</c> and the <c>A_Overlay</c> family, lowered to the runtime calls
/// that drive the player's layer table.
/// </summary>
public class ZSharpPSpriteTests
{
    private static string Script(string body) =>
        $"class ZsPSprite : Actor {{ override void Tick() {{ {body} }} }}";

    private static string Generated(string body) => GeneratedSource(Script(body));

    private static string GeneratedSource(string zscript)
    {
        ZSharpDiagnosticBag diagnostics = ZSharpTestHelper.NewDiagnostics();
        ZSharpBoundTree tree = ZSharpTestHelper.BindSemantics(zscript, diagnostics);
        diagnostics.ErrorCount.Should().Be(0,
            string.Join(" | ", diagnostics.Diagnostics.Select(x => x.Message)));

        ZSharpCompilationResult result =
            new RoslynZSharpCompilerBackend().Compile(new ZSharpCompilationRequest(tree, "Cerulion.ZSharp.Test"));

        result.Success.Should().BeTrue(string.Join("\n", result.Diagnostics));
        return result.GeneratedSource!;
    }

    [Fact(DisplayName = "ZSharp compiles A_Overlay to the player sprite table")]
    public void CompilesOverlay()
    {
        string source = Generated("A_Overlay(PSP_FLASH, \"Flash\");");

        source.Should().Contain("ZPSpriteNatives.Overlay(Self, 1000, \"Flash\", false)");
    }

    [Fact(DisplayName = "A_OverlayOffset defaults to the weapon layer and its offset")]
    public void CompilesOverlayOffsetDefaults()
    {
        string source = Generated("A_OverlayOffset(PSP_FLASH, 3);");

        // layer 1000, wx 3, wy defaults to 32, flags 0.
        source.Should().Contain("ZPSpriteNatives.OverlayOffset(Self, 1000, 3.0d, 32.0d, 0)");
    }

    [Fact(DisplayName = "A_WeaponOffset compiles to the weapon layer")]
    public void CompilesWeaponOffset()
    {
        string source = Generated("A_WeaponOffset(1, 2, WOF_ADD);");

        source.Should().Contain("ZPSpriteNatives.WeaponOffset(Self, 1.0d, 2.0d, 4)");
    }

    [Fact(DisplayName = "ZSharp compiles the remaining overlay actions")]
    public void CompilesOtherOverlayActions()
    {
        Generated("A_OverlayAlpha(PSP_FLASH, 0.5);")
            .Should().Contain("ZPSpriteNatives.OverlayAlpha(Self, 1000, 0.5d)");

        Generated("A_OverlayScale(PSP_FLASH, 2);")
            .Should().Contain("ZPSpriteNatives.OverlayScale(Self, 1000, 2.0d, 0.0d, 0)");

        Generated("A_OverlayFlags(PSP_FLASH, PSPF_ADDWEAPON, false);")
            .Should().Contain("ZPSpriteNatives.OverlayFlags(Self, 1000, 1, false)");

        Generated("A_ClearOverlays();")
            .Should().Contain("ZPSpriteNatives.ClearOverlays(Self, 0, 0, true)");
    }

    [Fact(DisplayName = "Actor.player gives the player whose body this is")]
    public void CompilesPlayerField()
    {
        // A wrapper class is a CLR reference, so the truth test has to tolerate a null
        // one: `Self.Player?.IsValid == true`.
        Generated("if (player) { A_Log(\"has player\"); }")
            .Should().Contain("Self.Player?.IsValid == true");
    }

    [Fact(DisplayName = "FindPSprite returns a PSprite a script can test")]
    public void CompilesFindPSprite()
    {
        string source = GeneratedSource("""
            class ZsPSprite : Actor
            {
                override void Tick()
                {
                    let psp = player.FindPSprite(PSP_WEAPON);
                    if (psp)
                        psp.Alpha = 0.5;
                }
            }
            """);

        source.Should().Contain("Self.Player.FindPSprite(1)");
        source.Should().Contain(".IsValid");
        source.Should().Contain(".Alpha = 0.5d");
    }

    [Fact(DisplayName = "A PSprite local can start as null")]
    public void CompilesNullPSprite()
    {
        string source = GeneratedSource("""
            class ZsPSprite : Actor
            {
                override void Tick()
                {
                    PSprite psp = null;
                    if (psp == null) { Health = 1; }
                }
            }
            """);

        // A wrapper class is a CLR reference, so its null is `null`, not the entity
        // handle's default.
        source.Should().Contain("ZPSprite L0 = null;");
        source.Should().Contain("= null;");
    }

    [Fact(DisplayName = "A PSprite field is read without conversion")]
    public void CompilesFieldReads()
    {
        string source = GeneratedSource("""
            class ZsPSprite : Actor
            {
                override void Tick()
                {
                    let psp = player.FindPSprite(PSP_WEAPON);
                    if (psp)
                    {
                        int id = psp.ID;
                        double x = psp.X;
                        int tics = psp.Tics;
                        Health = id + tics;
                        Angle = x;
                    }
                }
            }
            """);

        source.Should().Contain("Self.Player.FindPSprite(1)");
        source.Should().Contain(".ID;");
        source.Should().Contain(".X;");
        source.Should().Contain(".Tics;");
    }

    [Fact(DisplayName = "A cast to a wrapper class is rejected instead of emitting an entity cast")]
    public void RejectsWrapperCast()
    {
        ZSharpDiagnosticBag diagnostics = ZSharpTestHelper.NewDiagnostics();
        ZSharpTestHelper.BindSemantics("""
            class ZsPSpriteCast : Actor
            {
                override void Tick()
                {
                    let psp = PSprite(self);
                }
            }
            """, diagnostics);

        // A wrapper is a CLR reference, so a cast between it and an entity handle has
        // no run time form. Rejecting it costs the class its behavior; emitting it
        // would fail the generated assembly and cost every class in the unit.
        diagnostics.Diagnostics.Should().Contain(
            x => x.Code == ZSharpDiagnosticCode.SemanticError && x.Message.Contains("Cannot cast"),
            string.Join(" | ", diagnostics.Diagnostics.Select(x => x.Message)));
        diagnostics.Diagnostics.Should().NotContain(x => x.Code == ZSharpDiagnosticCode.CodeGenerationFailed);
    }

    [Fact(DisplayName = "The psprite constants match the engine's own values")]
    public void ConstantsMatchEngine()
    {
        // The layer ids and flag bits are declared twice: once for scripts and once
        // for the engine. This pins the two copies together, because a script that
        // passes a stale bit is accepted silently.
        (string Name, long Value)[] pairs =
        [
            ("PSP_STRIFEHANDS", PSpriteLayers.StrifeHands),
            ("PSP_WEAPON", PSpriteLayers.Weapon),
            ("PSP_FLASH", PSpriteLayers.Flash),
            ("PSP_TARGETCENTER", PSpriteLayers.TargetCenter),
            ("PSP_TARGETLEFT", PSpriteLayers.TargetLeft),
            ("PSP_TARGETRIGHT", PSpriteLayers.TargetRight),
            ("WOF_KEEPX", PSpriteOffsetFlags.KeepX),
            ("WOF_KEEPY", PSpriteOffsetFlags.KeepY),
            ("WOF_ADD", PSpriteOffsetFlags.Add),
            ("WOF_INTERPOLATE", PSpriteOffsetFlags.Interpolate),
            ("WOF_RELATIVE", PSpriteOffsetFlags.Relative),
            ("WOF_ZEROY", PSpriteOffsetFlags.ZeroY),
            ("PSPF_ADDWEAPON", PSpriteFlags.AddWeapon),
            ("PSPF_ADDBOB", PSpriteFlags.AddBob),
            ("PSPF_POWDOUBLE", PSpriteFlags.PowDouble),
            ("PSPF_CVARFAST", PSpriteFlags.CVarFast),
            ("PSPF_INTERPOLATE", PSpriteFlags.Interpolate)
        ];

        foreach ((string name, long value) in pairs)
        {
            ZSharpConstantValue? constant = ZSharpNativeConstants.Resolve(name);
            constant.Should().NotBeNull(name);
            constant!.Integer.Should().Be(value, name);
        }

        ZSharpNativeConstants.Resolve("PSprite.WEAPON")!.Integer.Should().Be(PSpriteLayers.Weapon);
        ZSharpNativeConstants.Resolve("PSprite.FLASH")!.Integer.Should().Be(PSpriteLayers.Flash);
    }

    [Fact(DisplayName = "A weapon class binds the native Weapon root")]
    public void WeaponRootBinds()
    {
        // `invoker` is the weapon on a weapon sprite frame, so a mod names its type.
        // `self` is already the script class here, so casting it is an upcast that
        // needs no check; casting an Actor handle down to Weapon is the checked form.
        string source = GeneratedSource("""
            class ZsGun : Weapon
            {
                int shots;

                override void Tick()
                {
                    if (self is Weapon)
                        shots = 1;

                    Actor any = self;
                    Weapon gun = Weapon(any);
                    if (gun)
                        shots = shots + 1;
                }
            }
            """);

        source.Should().Contain("ZNative.IsA(Self, \"Weapon\")");
        source.Should().MatchRegex("ZNative\\.CastAs\\(L\\d+, \"Weapon\"\\)");
    }
}
