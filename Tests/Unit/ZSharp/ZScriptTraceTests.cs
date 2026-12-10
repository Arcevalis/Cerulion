using Cerulion.ZSharp.Compilation;
using Cerulion.ZSharp.Compiler;
using Cerulion.ZSharp.Diagnostics;
using FluentAssertions;
using Xunit;

namespace Cerulion.Tests.Unit.ZSharp;

/// <summary>
/// The script side of the ray cast: <c>FLineTraceData</c> as a value a script declares, the
/// reference's <c>out</c> parameter that carries it, and the constants a trace is asked for.
/// </summary>
public class ZScriptTraceTests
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
            $"'{message}' should be reported, got: {string.Join("\n", diagnostics.Diagnostics)}");
    }

    [Fact(DisplayName = "A trace result is constructed when it is declared")]
    public void ConstructsTraceResult()
    {
        string source = Generated("""
            class ZsProbe : Actor
            {
                int hitType;

                override void Tick()
                {
                    FLineTraceData data;
                    if (LineTrace(0, 128, 0, 0, 32, 0, 0, data))
                        hitType = data.HitType;
                }
            }
            """);

        // The result is an object here, so a declaration has to make one: a null would fault
        // the first field read, where the reference has a zeroed struct.
        source.Should().Contain("ZLineTraceData L0 = new ZLineTraceData();");
        source.Should().Contain("ZNative.LineTrace(Self, 0.0d, 128.0d, 0.0d, 0, 32.0d, 0.0d, 0.0d, L0)");
        source.Should().Contain("F0_0 = L0.HitType;");
    }

    [Fact(DisplayName = "A trace result may be left out or passed as null")]
    public void AllowsMissingTraceResult()
    {
        string omitted = Generated("""
            class ZsProbe : Actor
            {
                bool hit;

                override void Tick()
                {
                    hit = LineTrace(0, 64, 0);
                }
            }
            """);

        // The reference declares the argument `out FLineTraceData data = null`, so both the
        // argument and its absence have to work.
        omitted.Should().Contain("ZNative.LineTrace(Self, 0.0d, 64.0d, 0.0d, 0, 0.0d, 0.0d, 0.0d, null)");

        string explicitNull = Generated("""
            class ZsProbe : Actor
            {
                bool hit;

                override void Tick()
                {
                    hit = LineTrace(0, 64, 0, 0, 0, 0, 0, null);
                }
            }
            """);

        explicitNull.Should().Contain("ZNative.LineTrace(Self, 0.0d, 64.0d, 0.0d, 0, 0.0d, 0.0d, 0.0d, null)");
    }

    [Fact(DisplayName = "An out parameter is accepted for an object and refused for a value")]
    public void ChecksOutParameters()
    {
        string source = Generated("""
            class ZsProbe : Actor
            {
                int hitType;

                bool TraceForward(out FLineTraceData data)
                {
                    return LineTrace(0, 128, 0, 0, 0, 0, 0, data);
                }

                override void Tick()
                {
                    FLineTraceData data;
                    if (TraceForward(data))
                        hitType = data.HitType;
                }
            }
            """);

        // The object is shared with the callee, so an out parameter needs no C# ref plumbing
        // and the generated call is an ordinary one.
        source.Should().Contain("ZNative.LineTrace(Self, 0.0d, 128.0d, 0.0d, 0, 0.0d, 0.0d, 0.0d, P0)");

        ShouldReject("""
            class ZsProbe : Actor
            {
                void Move(out int amount)
                {
                    amount = 1;
                }
            }
            """, "is declared out, which this engine only supports for an object type");
    }

    [Fact(DisplayName = "A trace result cannot be null")]
    public void RejectsNullTraceResult()
    {
        ShouldReject("""
            class ZsProbe : Actor
            {
                override void Tick()
                {
                    FLineTraceData data = null;
                }
            }
            """, "a value that cannot be null");

        ShouldReject("""
            class ZsProbe : Actor
            {
                override void Tick()
                {
                    FLineTraceData data;
                    data = null;
                }
            }
            """, "is a value, so it cannot be set to null");

        ShouldReject("""
            class ZsProbe : Actor
            {
                FLineTraceData Empty()
                {
                    return null;
                }

                override void Tick()
                {
                    FLineTraceData data = Empty();
                }
            }
            """, "a function cannot return null for it");

        ShouldReject("""
            class ZsProbe : Actor
            {
                void Show(FLineTraceData data)
                {
                }

                override void Tick()
                {
                    Show(null);
                }
            }
            """, "is 'FLineTraceData', a value that cannot be null");
    }

    [Fact(DisplayName = "The trace flags and results are the reference's numbers")]
    public void FoldTraceConstants()
    {
        string source = Generated("""
            class ZsProbe : Actor
            {
                int absolute;
                int blockSelf;
                int noSkyAndActors;
                int hitWall;
                int hitActor;

                override void Tick()
                {
                    absolute = TRF_ABSPOSITION;
                    blockSelf = TRF_BLOCKSELF;
                    noSkyAndActors = TRF_NOSKY | TRF_THRUACTORS;
                    hitWall = TRACE_HitWall;
                    hitActor = TRACE_HitActor;
                }
            }
            """);

        source.Should().Contain("F0_0 = 1;");
        source.Should().Contain("F0_1 = 1024;");

        // A mask of two engine constants is emitted as the expression it is, so the numbers
        // on both sides are what the reference declares.
        source.Should().Contain("F0_2 = (64 | 8);");
        source.Should().Contain("F0_3 = 3;");
        source.Should().Contain("F0_4 = 4;");
    }
}
