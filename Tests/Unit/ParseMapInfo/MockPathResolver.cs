using Cerulion.Resources.Archives.Entries;
using Cerulion.Resources.Definitions.MapInfo;

namespace Cerulion.Tests.Unit.ParseMapInfo;

internal sealed class MockPathResolver : IPathResolver
{
    public Entry? FindEntryByPath(string path)
    {
        return null;
    }
}
