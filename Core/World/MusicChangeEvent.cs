using Cerulion.Resources.Archives.Entries;

namespace Cerulion.World
{
    public readonly record struct MusicChangeEvent(Entry Entry, MusicFlags MusicFlags);
}
