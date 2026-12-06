using System;
using System.Collections.Generic;

namespace Cerulion.Resources.Definitions.Compatibility;

public class CompatibilityDefinition
{
    public readonly Dictionary<string, CompatibilityMapDefinition> MapDefinitions = new(StringComparer.OrdinalIgnoreCase);
    public bool SetSpawnMultiToCoopOnly;
}
