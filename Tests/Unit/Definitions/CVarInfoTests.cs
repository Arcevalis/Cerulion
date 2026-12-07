using Cerulion.Resources.Definitions.CVarInfo;
using FluentAssertions;
using Xunit;

namespace Cerulion.Tests.Unit.Definitions;

/// <summary>
/// <c>CVARINFO</c> declarations and the live values they create.
/// </summary>
public class CVarInfoTests
{
    [Fact(DisplayName = "CVARINFO parses a server int declaration")]
    public void ParsesServerInt()
    {
        CVarInfoDefinition definitions = new();
        definitions.Parse("server int radiusdebugmode = 0;", "cvarinfo.lmp");

        definitions.TryGet("radiusdebugmode", out CVarInfo? info).Should().BeTrue();
        info!.Type.Should().Be(CVarValueType.Int);
        info.DefaultInt.Should().Be(0);
        info.Name.Should().Be("radiusdebugmode");
    }

    [Fact(DisplayName = "CVARINFO parses every value type and flag")]
    public void ParsesTypesAndFlags()
    {
        CVarInfoDefinition definitions = new();
        definitions.Parse("""
            server int count = 5;
            user float speed = 1.5;
            bool toggle = true;
            nosave string label = "hello world";
            cheat int mode = 0x10;
            latch int latched = -2;
            """, "cvarinfo.lmp");

        definitions.Count.Should().Be(6);

        definitions.TryGet("count", out CVarInfo? count).Should().BeTrue();
        count!.DefaultInt.Should().Be(5);

        definitions.TryGet("speed", out CVarInfo? speed).Should().BeTrue();
        speed!.IsUser.Should().BeTrue();
        speed.DefaultDouble.Should().Be(1.5);

        definitions.TryGet("toggle", out CVarInfo? toggle).Should().BeTrue();
        toggle!.DefaultBool.Should().BeTrue();

        definitions.TryGet("label", out CVarInfo? label).Should().BeTrue();
        label!.IsNoSave.Should().BeTrue();
        label.DefaultString.Should().Be("hello world");

        definitions.TryGet("mode", out CVarInfo? mode).Should().BeTrue();
        mode!.IsCheat.Should().BeTrue();
        mode.DefaultInt.Should().Be(0x10);

        definitions.TryGet("latched", out CVarInfo? latched).Should().BeTrue();
        latched!.IsLatch.Should().BeTrue();
        latched.DefaultInt.Should().Be(-2);
    }

    [Fact(DisplayName = "CVARINFO keeps the last duplicate declaration")]
    public void DuplicateWins()
    {
        CVarInfoDefinition definitions = new();
        definitions.Parse("int mode = 1; int mode = 2;", "cvarinfo.lmp");

        definitions.TryGet("mode", out CVarInfo? info).Should().BeTrue();
        info!.DefaultInt.Should().Be(2);
    }

    [Fact(DisplayName = "CVARINFO skips a bad declaration and keeps parsing")]
    public void SkipsBadDeclaration()
    {
        CVarInfoDefinition definitions = new();
        definitions.Parse("bogus int broken = 1; int working = 2;", "cvarinfo.lmp");

        definitions.TryGet("broken", out _).Should().BeFalse();
        definitions.TryGet("working", out CVarInfo? working).Should().BeTrue();
        working!.DefaultInt.Should().Be(2);
    }

    [Fact(DisplayName = "CVar registry keeps values across a reinitialize")]
    public void RegistryKeepsValues()
    {
        CVarInfoDefinition definitions = new();
        definitions.Parse("int count = 5; int gone = 1;", "cvarinfo.lmp");

        CVarRegistry registry = new();
        registry.Initialize(definitions);

        registry.TryGet("count", out CVar? count).Should().BeTrue();
        count!.AsInt.Should().Be(5);
        count.Set("7").Should().BeTrue();
        count.AsInt.Should().Be(7);
        count.Set("not a number").Should().BeFalse();
        count.AsInt.Should().Be(7);

        // A new definition set keeps what still exists and drops what is gone.
        CVarInfoDefinition next = new();
        next.Parse("int count = 5;", "cvarinfo.lmp");
        registry.Initialize(next);

        registry.TryGet("count", out count).Should().BeTrue();
        count!.AsInt.Should().Be(7);
        registry.TryGet("gone", out _).Should().BeFalse();
    }

    [Fact(DisplayName = "A computed cvar is read only and always current")]
    public void ComputedCVar()
    {
        CVarInfo info = new("compat_nopassover", CVarValueType.Bool, 0, 0, false, string.Empty,
            isUser: false, isNoSave: true, isCheat: false, isLatch: false);
        string value = "false";

        CVarRegistry registry = new();
        registry.RegisterComputed(info, () => value);

        registry.TryGet("compat_nopassover", out CVar? cvar).Should().BeTrue();
        cvar!.IsReadOnly.Should().BeTrue();
        cvar.AsBool.Should().BeFalse();

        // The provider is read on access, not cached.
        value = "true";
        cvar.AsBool.Should().BeTrue();

        cvar.Set("false").Should().BeFalse();
        cvar.AsBool.Should().BeTrue();

        // A declaration reload keeps computed values even though no mod declares them.
        registry.Initialize(new CVarInfoDefinition());
        registry.TryGet("compat_nopassover", out _).Should().BeTrue();
    }

    [Fact(DisplayName = "CVar setters narrow to the declared type")]
    public void SettersNarrow()
    {
        CVarInfoDefinition definitions = new();
        definitions.Parse("int count = 0; bool toggle = false; string label = \"a\";", "cvarinfo.lmp");

        CVarRegistry registry = new();
        registry.Initialize(definitions);

        registry.TryGet("count", out CVar? count).Should().BeTrue();
        count!.SetDouble(2.9);
        count.AsInt.Should().Be(2);

        registry.TryGet("toggle", out CVar? toggle).Should().BeTrue();
        toggle!.SetInt(1);
        toggle.AsBool.Should().BeTrue();

        registry.TryGet("label", out CVar? label).Should().BeTrue();
        label!.SetString("b");
        label.AsString.Should().Be("b");
    }
}
