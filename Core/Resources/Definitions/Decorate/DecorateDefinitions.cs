using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Cerulion.Graphics.Palettes;
using Cerulion.Resources.Archives.Collection;
using Cerulion.Resources.Archives.Entries;
using Cerulion.Resources.Definitions.Decorate.Parser;

namespace Cerulion.Resources.Definitions.Decorate;

public class DecorateDefinitions
{
    public readonly HashSet<PaletteColor> BloodColors = [];

    private readonly Dictionary<string, ActorDefinition> m_definitions = new(StringComparer.OrdinalIgnoreCase);

    private readonly Dictionary<string, ActorDefinition>.AlternateLookup<ReadOnlySpan<char>> m_definitionsBySpan;
    private readonly Dictionary<int, ActorDefinition> m_definitionsByEditorNumber = new Dictionary<int, ActorDefinition>();
    private readonly ArchiveCollection m_archiveCollection;

    public ActorDefinition? this[ReadOnlySpan<char> name] => m_definitionsBySpan.TryGetValue(name, out ActorDefinition? def) ? def : null;
    public ActorDefinition? this[string name] => m_definitions.TryGetValue(name, out ActorDefinition? def) ? def : null;
    public ActorDefinition? this[int editorNum] => m_definitionsByEditorNumber.TryGetValue(editorNum, out ActorDefinition? def) ? def : null;

    public List<ActorDefinition> GetActorDefinitions() => m_definitions.Values.ToList();

    public DecorateDefinitions(ArchiveCollection archiveCollection)
    {
        m_archiveCollection = archiveCollection;
        m_definitionsBySpan = m_definitions.GetAlternateLookup<ReadOnlySpan<char>>();
    }

    public void AddDecorateDefinitions(Entry entry)
    {
        var parser = new DecorateParser(entry.Path.FullPath, MakeIncludeLocator());
        if (parser.Parse(entry))
        {
            foreach (var def in parser.ActorDefinitions)
                AddDefinition(def);
        }

        foreach (var color in parser.BloodColors)
            BloodColors.Add(color);
    }

    /// <summary>
    /// Parses DECORATE text from a string instead of an archive entry. Used by
    /// the ZScript lowering, which generates DECORATE source, and by tests.
    /// </summary>
    public bool AddDecorateDefinitions(string path, string text)
    {
        var parser = new DecorateParser(path, MakeIncludeLocator());
        if (!parser.Parse(text))
            return false;

        foreach (var def in parser.ActorDefinitions)
            AddDefinition(def);

        foreach (var color in parser.BloodColors)
            BloodColors.Add(color);

        return true;
    }

    private Func<string, string?> MakeIncludeLocator()
    {
        return path =>
        {
            Entry? entry = m_archiveCollection.Entries.FindByPath(path);
            return entry != null ? Encoding.UTF8.GetString(entry.ReadData()) : null;
        };
    }

    internal void AddDefinition(ActorDefinition definition)
    {
        m_definitions[definition.Name] = definition;

        if (definition.EditorNumber != null)
            m_definitionsByEditorNumber[definition.EditorNumber.Value] = definition;
    }
}
