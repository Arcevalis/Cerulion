using Cerulion.Resources.Archives.Entries;

namespace Cerulion.Resources.Definitions.MapInfo;

public interface IPathResolver
{
    public Entry? FindEntryByPath(string path);
}
