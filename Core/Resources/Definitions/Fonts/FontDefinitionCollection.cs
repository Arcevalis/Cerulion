using System;
using System.Collections.Generic;
using Cerulion.Resources.Archives.Entries;
using Cerulion.Resources.Definitions.Fonts.Definition;

namespace Cerulion.Resources.Definitions.Fonts;

/// <summary>
/// A collection of fonts that have been parsed.
/// </summary>
public class FontDefinitionCollection
{
    private readonly Dictionary<string, FontDefinition> m_definitions = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Gets a parsed definition with the case-insensitive name provided.
    /// </summary>
    /// <param name="name">The name of the font.</param>
    /// <returns>The font definition, or null if a definition does not
    /// exist.</returns>
    public FontDefinition? Get(string name)
    {
        return m_definitions.TryGetValue(name, out FontDefinition? definition) ? definition : null;
    }

    internal void AddFontDefinitions(Entry entry)
    {
        FontDefinitionParser parser = new();
        if (!parser.Parse(entry))
            return;

        // A later definition replaces an earlier one of the same name, the way every other
        // definition collection here layers: a mod that ships FONTDEFS for a font the IWAD already
        // defines is the normal case, not an error.
        foreach (FontDefinition fontDefinition in parser.Definitions)
            if (fontDefinition.IsValid())
                m_definitions[fontDefinition.Name] = fontDefinition;
    }
}
