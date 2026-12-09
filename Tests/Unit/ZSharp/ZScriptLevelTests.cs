using System;
using System.Linq;
using Cerulion.ZSharp.Compilation;
using Cerulion.ZSharp.Compiler;
using Cerulion.ZSharp.Diagnostics;
using Cerulion.ZSharp.Semantic;
using FluentAssertions;
using Xunit;

namespace Cerulion.Tests.Unit.ZSharp;

/// <summary>
/// The level and geometry surface a script sees: <c>Level</c> is a real <c>LevelLocals</c>
/// value, a sector, line and side are handles the wrapper owns, and the array of them is
/// the same type a script-made array is.
/// </summary>
public class ZScriptLevelTests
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

    [Fact(DisplayName = "Level reads its clock, number and name through LevelLocals")]
    public void ReadsLevelScalars()
    {
        string source = Generated("""
            class ZsProbe : Actor
            {
                int t;
                int num;
                string lump;

                override void Tick()
                {
                    t = Level.time;
                    num = Level.levelnum;
                    lump = Level.mapname;
                }
            }
            """);

        source.Should().Contain("ZGlobals.Level.Time");
        source.Should().Contain("ZGlobals.Level.LevelNum");
        source.Should().Contain("ZGlobals.Level.MapName");
    }

    [Fact(DisplayName = "Level is a value of type LevelLocals")]
    public void LevelIsTyped()
    {
        // Binding Level as a normal global is what lets it be stored and passed, which the
        // old hard-coded member lookup could not do.
        string source = Generated("""
            class ZsProbe : Actor
            {
                int t;

                override void Tick()
                {
                    LevelLocals level = Level;
                    t = level.time;
                }
            }
            """);

        source.Should().Contain("ZLevelLocals L0 = ZGlobals.Level;");
        source.Should().Contain("L0.Time");
    }

    [Fact(DisplayName = "Level geometry arrays are indexed and sized")]
    public void ReadsGeometryArrays()
    {
        string source = Generated("""
            class ZsProbe : Actor
            {
                int count;
                int light;

                override void Tick()
                {
                    count = Level.Sectors.Size();
                    light = Level.Sectors[0].lightlevel;
                    if (Level.Lines[0].backsector)
                        count = count + 1;
                }
            }
            """);

        source.Should().Contain("ZGlobals.Level.Sectors.Size()");
        source.Should().Contain("ZGlobals.Level.Sectors[0].LightLevel");
        source.Should().Contain("ZGlobals.Level.Lines[0].BackSector?.IsValid == true");
    }

    [Fact(DisplayName = "A sector handle comes back from PointInSector and reads its planes")]
    public void ReadsSectorMembers()
    {
        string source = Generated("""
            class ZsProbe : Actor
            {
                int index;
                double floor;

                override void Tick()
                {
                    Sector sector = Level.PointInSector((pos.X, pos.Y));
                    index = sector.Index();
                    floor = sector.CenterFloor() + sector.floorplane.ZatPoint((pos.X, pos.Y));
                }
            }
            """);

        source.Should().Contain("ZSector L0 = ZGlobals.Level.PointInSector(new ZVec2(Self.Pos.X, Self.Pos.Y))");
        source.Should().Contain("L0.Index()");
        source.Should().Contain("L0.CenterFloor()");
        source.Should().Contain("L0.FloorPlane.ZatPoint(");
    }

    [Fact(DisplayName = "A handle test is null safe and a handle identity test is too")]
    public void HandleTruthAndIdentityAreNullSafe()
    {
        string source = Generated("""
            class ZsProbe : Actor
            {
                Sector mark;

                override void Tick()
                {
                    Sector sector = Level.Sectors[0];
                    if (sector)
                        mark = sector;

                    if (mark == sector)
                        mark = null;
                }
            }
            """);

        source.Should().Contain("L0?.IsValid == true");
        source.Should().Contain("== null");
    }

    [Fact(DisplayName = "A sector field is saved as its index")]
    public void SectorFieldIsSaved()
    {
        string source = Generated("""
            class ZsProbe : Actor
            {
                Sector mark;

                override void Tick()
                {
                    mark = Level.Sectors[0];
                }
            }
            """);

        source.Should().Contain("ZScriptState.WriteSector(writer, F");
        source.Should().Contain("= ZScriptState.ReadSector(reader)");
    }

    [Fact(DisplayName = "A script array and a level array are one type")]
    public void ArrayKindsShareOneType()
    {
        // The array kind is one script type, so a local can hold either kind and still
        // answer Size() and indexing.
        string source = Generated("""
            class ZsProbe : Actor
            {
                override void Tick()
                {
                    int made[] = { 1, 2, 3 };
                    let sectors = Level.Sectors;
                    int total = made.Size() + sectors.Size();
                }
            }
            """);

        source.Should().Contain("IZScriptArray<int> L0 = new ZArray<int>(1, 2, 3)");
        source.Should().Contain("IZScriptArray<ZSector> L1 = ZGlobals.Level.Sectors");
        source.Should().Contain("L0.Size()");
        source.Should().Contain("L1.Size()");
    }

    [Fact(DisplayName = "A LevelLocals field is rejected because it cannot be saved")]
    public void RejectsUnsavedWrapperField()
    {
        ShouldReject("""
            class ZsProbe : Actor
            {
                LevelLocals cached;
            }
            """, "cannot be saved");
    }

    [Fact(DisplayName = "A status bar may hold a wrapper field because it is never saved")]
    public void AllowsWrapperFieldOnStatusBar()
    {
        // The bar is rebuilt from the live world, so the field is not part of a blob and
        // the class still compiles; a saved class rejects the same field above.
        string source = Generated("""
            class ZsBar : BaseStatusBar
            {
                PlayerInfo watched;

                override void Draw(int state, double TicFrac)
                {
                    if (watched)
                        TicFrac = TicFrac + 1.0;
                }
            }
            """);

        source.Should().Contain("ZPlayerInfo");
        source.Should().NotContain("ZScriptState.WriteEntity(writer, ");
    }

    [Fact(DisplayName = "A handle's engine owned members are read only")]
    public void RejectsHandleWrite()
    {
        // A sector's number names it in the world's list, so it cannot be written; the
        // mutable members are covered by ZScriptGeometryTests.
        ShouldReject("""
            class ZsProbe : Actor
            {
                override void Tick()
                {
                    Level.Sectors[0].sectornum = 2;
                }
            }
            """, "is read only");
    }

    [Fact(DisplayName = "An is check on a native handle is rejected instead of not compiling")]
    public void RejectsHandleIsCheck()
    {
        ShouldReject("""
            class ZsProbe : Actor
            {
                override void Tick()
                {
                    Sector sector = Level.Sectors[0];
                    if (sector is Sector)
                        A_Log("same");
                }
            }
            """, "cannot test the native handle class");
    }

    [Fact(DisplayName = "A plane answers its slope and side tests")]
    public void ReadsPlaneMembers()
    {
        // `isSlope` is the one wrapper member whose ZScript spelling differs from its CLR
        // spelling, so this pins the CLR name mapping.
        string source = Generated("""
            class ZsProbe : Actor
            {
                int side;

                override void Tick()
                {
                    SecPlane plane = Level.Sectors[0].floorplane;
                    if (plane.isSlope())
                        side = plane.PointOnSide((1.0, 2.0, 3.0));

                    double z = plane.ZatPoint((4.0, 5.0));
                }
            }
            """);

        source.Should().Contain(".IsSlope()");
        source.Should().Contain(".PointOnSide(");
        source.Should().Contain(".ZatPoint(");
    }

    [Fact(DisplayName = "A tag iterator can be tested and compared")]
    public void ComparesTagIterator()
    {
        // An iterator is a wrapper too, so the binder's truth and identity tests have to
        // find their members on it or the whole assembly fails.
        string source = Generated("""
            class ZsProbe : Actor
            {
                int walked;

                override void Tick()
                {
                    SectorTagIterator first = Level.CreateSectorTagIterator(1);
                    SectorTagIterator second = Level.CreateSectorTagIterator(2);

                    if (first && !(first == second))
                    {
                        int index = first.Next();
                        while (index >= 0)
                        {
                            walked++;
                            index = first.Next();
                        }
                    }
                }
            }
            """);

        source.Should().Contain(".IsValid");
        source.Should().Contain(".SameAs(");
    }

    [Fact(DisplayName = "A member call is found whatever its casing")]
    public void MemberNamesAreCaseInsensitive()
    {
        // ZScript is case insensitive, so `size()` is the same member as `Size()`.
        string source = Generated("""
            class ZsProbe : Actor
            {
                int count;

                override void Tick()
                {
                    count = Level.Sectors.size();
                }
            }
            """);

        source.Should().Contain(".Size()");
    }

    [Fact(DisplayName = "A local shadows a native type's constants")]
    public void LocalShadowsPlaneConstants()
    {
        // Without the shadow check `sector.floor` would silently fold to the constant 0,
        // which is the kind of silent zero the binder exists to prevent.
        ShouldReject("""
            class ZsProbe : Actor
            {
                override void Tick()
                {
                    Sector sector = Level.Sectors[0];
                    double wrong = sector.floor;
                }
            }
            """, "has no member 'floor'");
    }

    [Fact(DisplayName = "A local shadows a native type name in a call")]
    public void LocalShadowsNativeTypeCall()
    {
        // The native class names are matched case insensitively, so a local called `sector`
        // must be a value and not the `Sector(...)` cast.
        ShouldReject("""
            class ZsProbe : Actor
            {
                override void Tick()
                {
                    Sector sector = Level.Sectors[0];
                    int index = sector.Index;
                }
            }
            """, "must be called");
    }

    [Fact(DisplayName = "The Level constants for planes and texture tiers resolve")]
    public void PlaneConstantsResolve()
    {
        string source = Generated("""
            class ZsProbe : Actor
            {
                string flat;

                override void Tick()
                {
                    string floor = Level.Sectors[0].GetTexture(Sector.floor);
                    flat = Level.Sides[0].GetTexture(Side.mid);
                }
            }
            """);

        // `Sector.floor` and `Side.mid` fold to the reference's numbers.
        source.Should().Contain("GetTexture(0)");
        source.Should().Contain("GetTexture(1)");
    }

    [Fact(DisplayName = "A handle can be a parameter and a return value")]
    public void HandleParameterAndReturn()
    {
        string source = Generated("""
            class ZsProbe : Actor
            {
                Sector Pick(Sector first, int index)
                {
                    if (first)
                        return Level.Sectors[index];

                    return null;
                }

                override void Tick()
                {
                    Sector sector = Pick(Level.Sectors[0], 0);
                    int index = sector.Index();
                }
            }
            """);

        source.Should().Contain("internal ZSector");
        source.Should().Contain("(ZSector P0, int P1)");
        source.Should().Contain("return null;");
    }
}
