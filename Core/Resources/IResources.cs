using Cerulion.Dehacked;
using Cerulion.Graphics.Palettes;
using Cerulion.Maps;
using Cerulion.Resources.Archives;
using Cerulion.Resources.Archives.Entries;
using Cerulion.Resources.Definitions.Animdefs;
using Cerulion.Resources.Definitions.Boom;
using Cerulion.Resources.Definitions.Compatibility;
using Cerulion.Resources.Definitions.Decorate;
using Cerulion.Resources.Definitions.Language;
using Cerulion.Resources.Definitions.Locks;
using Cerulion.Resources.Definitions.MapInfo;
using Cerulion.Resources.Definitions.SoundInfo;
using Cerulion.Resources.IWad;
using Cerulion.World.Entities.Definition;
using Cerulion.World.Entities.Definition.Composer;
using System;
using System.Collections.Generic;
using Cerulion.Graphics.Fonts;
using Cerulion.Resources.Definitions.Texture;
using Cerulion.Resources.Textures;
using Cerulion.Resources.Images;
using Cerulion.Resources.Archives.Collection;

namespace Cerulion.Resources;

/// <summary>
/// A collection of all the resources that are loaded.
/// </summary>
public interface IResources : IDisposable
{
    IWadBaseType IWadType { get; }
    Palette Palette { get; }
    Colormap Colormap { get; }
    IWadInfo IWadInfo { get; }
    Archive? Assets { get; }
    Archive? IWad { get; }
    IEnumerable<Archive> Archives { get; }
    AnimatedDefinitions Animdefs { get; }
    BoomAnimatedDefinition BoomAnimated { get; }
    BoomSwitchDefinition BoomSwitches { get; }
    CompatibilityDefinitions Compatibility { get; }
    DecorateDefinitions Decorate { get; }
    FontManager Fonts { get; }
    IResourceTextureManager Textures { get; }
    ResourceTracker<TextureDefinition> TextureDefinitions { get; }
    SoundInfoDefinition SoundInfo { get; }
    LockDefinitions Locks { get; }
    LanguageDefinition Language { get; }
    MapInfoDefinition MapInfo { get; }
    EntityFrameTable EntityFrameTable { get; }
    EntityDefinitionComposer EntityDefinitionComposer { get; }
    DehackedDefinition? Dehacked { get; }
    IImageRetriever ImageRetriever { get; }

    Entry? FindEntry(string name, ResourceNamespace? priorityNamespace = null);
    Entry? FindEntryByPath(string path);
    IEnumerable<Entry> GetEntriesByNamespace(ResourceNamespace resourceNamespace);
    MapEntryCollection? GetMapEntryCollection(string mapName);
    IMap? FindMap(string mapName, FindMapOptions options = FindMapOptions.LoadMapData);
    Font? GetFont(string name);
    Archive? GetArchiveByFileName(string fileName);
}
