using Cerulion.Resources.Archives.Collection;
using Cerulion.Resources.Archives.Locator;
using Cerulion.Resources.Definitions.MapInfo;
using FluentAssertions;
using Xunit;

namespace Cerulion.Tests.Unit.ZSharp;

/// <summary>
/// ZMAPINFO <c>DoomEdNums</c>: the block must be tolerant of a broken entry and
/// must not disturb how the rest of the MAPINFO is parsed.
/// </summary>
public class ZSharpDoomEdNumsTests
{
    private static MapInfoDefinition ParseMapInfo(string text)
    {
        ArchiveCollection collection = new(new FilesystemArchiveLocator(), new(), new());
        MapInfoDefinition definition = collection.Definitions.MapInfoDefinition;
        definition.Parse(collection, text, false);
        return definition;
    }

    [Fact(DisplayName = "DoomEdNums maps editor numbers to class names")]
    public void ParsesEditorNumbers()
    {
        var definition = ParseMapInfo("""
            doomednums
            {
                30001 = "ZsImp"
                30002 = "ZsBaron"
            }
            """);

        definition.DoomEdNums.Should().HaveCount(2);
        definition.DoomEdNums[30001].Should().Be("ZsImp");
        definition.DoomEdNums[30002].Should().Be("ZsBaron");
    }

    [Fact(DisplayName = "DoomEdNums keeps the entries it can read from a broken block")]
    public void SkipsMalformedEntries()
    {
        var definition = ParseMapInfo("""
            doomednums
            {
                30001 = "ZsImp"
                abc = "Bad"
                30002 "MissingEquals"
                30003 = "ZsThird"
            }
            """);

        definition.DoomEdNums.Should().ContainKey(30001);
        definition.DoomEdNums.Should().ContainKey(30003);
        definition.DoomEdNums.Should().NotContainKey(30002);
    }

    [Fact(DisplayName = "DoomEdNums does not break the map definitions that follow it")]
    public void KeepsFollowingMapDefinitions()
    {
        var definition = ParseMapInfo("""
            doomednums
            {
                30001 = "ZsImp"
            }
            map MAP01 "Test"
            """);

        definition.DoomEdNums.Should().ContainKey(30001);
        definition.MapInfo.GetMapInfoOrDefault("MAP01").MapName.Should().Be("MAP01");
    }

    [Fact(DisplayName = "A repeated editor number keeps the last class")]
    public void LastEntryWins()
    {
        var definition = ParseMapInfo("""
            doomednums
            {
                30001 = "ZsFirst"
                30001 = "ZsSecond"
            }
            """);

        definition.DoomEdNums[30001].Should().Be("ZsSecond");
    }
}
