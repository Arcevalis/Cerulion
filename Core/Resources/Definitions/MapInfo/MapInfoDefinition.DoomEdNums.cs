using System;
using System.Collections.Generic;
using Cerulion.Util.Parser;
using Cerulion.World.Entities.Definition;
using Cerulion.World.Entities.Definition.Composer;
using NLog;

namespace Cerulion.Resources.Definitions.MapInfo;

/// <summary>
/// ZMAPINFO <c>DoomEdNums</c> support. ZScript classes cannot carry an editor
/// number themselves, so maps place them through this block.
/// </summary>
/// <remarks>
/// The block is parsed directly from tokens instead of through the MAPINFO
/// brace helpers, because those mutate the instance wide legacy flag. A single
/// malformed entry is skipped instead of aborting the rest of the MAPINFO file.
/// </remarks>
public partial class MapInfoDefinition
{
    private static readonly string DoomEdNumsName = "doomednums";

    private readonly Dictionary<int, string> m_doomEdNums = [];

    /// <summary>
    /// Editor number to class name mappings in declaration order.
    /// </summary>
    public IReadOnlyDictionary<int, string> DoomEdNums => m_doomEdNums;

    private void ParseDoomEdNums(SimpleParser parser)
    {
        if (!parser.Peek('{'))
        {
            Log.Warn("MapInfo: DoomEdNums requires a braced block, skipped");
            return;
        }

        parser.ConsumeString("{");
        int warningCount = 0;

        while (!parser.IsDone() && !parser.Peek('}'))
        {
            string numberText = parser.ConsumeString();

            if (!int.TryParse(numberText, out int editorNumber))
            {
                if (ShouldWarn(ref warningCount))
                    Log.Warn("MapInfo: DoomEdNums entry '{0}' is not an editor number, skipped", numberText);
                SkipRestOfLine(parser);
                continue;
            }

            if (!parser.Peek('='))
            {
                if (ShouldWarn(ref warningCount))
                    Log.Warn("MapInfo: DoomEdNums entry for editor number {0} is missing '='", editorNumber);
                SkipRestOfLine(parser);
                continue;
            }

            parser.ConsumeString("=");
            string className = parser.ConsumeString();

            if (m_doomEdNums.TryGetValue(editorNumber, out string? previous) &&
                !previous.Equals(className, StringComparison.OrdinalIgnoreCase))
            {
                if (ShouldWarn(ref warningCount))
                {
                    Log.Warn("MapInfo: DoomEdNums editor number {0} was '{1}' and is now '{2}', the last one wins",
                        editorNumber, previous, className);
                }
            }

            m_doomEdNums[editorNumber] = className;
        }

        if (!parser.IsDone())
            parser.ConsumeString("}");
    }

    /// <summary>
    /// A broken block should not be able to flood the log, so warnings stop
    /// after the tenth one.
    /// </summary>
    private static bool ShouldWarn(ref int count)
    {
        if (count >= 10)
            return false;

        count++;
        return true;
    }

    private static void SkipRestOfLine(SimpleParser parser)
    {
        int line = parser.GetCurrentLine();
        while (!parser.IsDone() && !parser.Peek('}') && parser.GetCurrentLine() == line)
            parser.ConsumeString();
    }

    /// <summary>
    /// Assigns the collected editor numbers to composed entity definitions.
    /// Must run after all definitions are composed.
    /// </summary>
    public void ApplyDoomEdNums(EntityDefinitionComposer composer)
    {
        foreach (var pair in m_doomEdNums)
        {
            EntityDefinition? definition = composer.GetByName(pair.Value);
            if (definition == null)
            {
                Log.Warn("MapInfo: DoomEdNums maps editor number {0} to unknown class '{1}', skipped", pair.Key, pair.Value);
                continue;
            }

            EntityDefinition? existing = composer.GetByID(pair.Key);
            if (existing != null && !existing.Name.Equals(definition.Name, StringComparison.OrdinalIgnoreCase))
            {
                Log.Warn("MapInfo: editor number {0} already belongs to '{1}' and is reassigned to '{2}'",
                    pair.Key, existing.Name, definition.Name);
            }

            composer.ChangeEntityEditorID(definition, pair.Key);
        }
    }
}
