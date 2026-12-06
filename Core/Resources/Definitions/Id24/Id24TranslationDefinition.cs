using Cerulion.Resources.Archives.Entries;
using NLog;
using System;
using System.Collections.Generic;
using System.Text.Json;
using Cerulion.Util.SerializationContexts;

namespace Cerulion.Resources.Definitions.Id24;

public class Id24TranslationDefinition
{
    private static readonly Logger Log = LogManager.GetCurrentClassLogger();

    public Dictionary<string, TranslationDef> Translations = [];

    public TranslationDef? Parse(Entry entry)
    {
        if (Translations.TryGetValue(entry.Path.Name, out var existing))
            return existing;

        try
        {
            using var stream = entry.GetStream();
            var translation = JsonSerializer.Deserialize(stream, TranslationDefSerializationContext.Default.TranslationDef);
            if (translation == null)
            {
                Log.Error(ParseUtil.GetParseError(entry, "translation"));
                return null;
            }

            Translations[entry.Path.Name] = translation;
            return translation;
        }
        catch (Exception ex)
        {
            Log.Error(ex, ParseUtil.GetParseError(entry, "translation"));
        }

        return null;
    }
}
