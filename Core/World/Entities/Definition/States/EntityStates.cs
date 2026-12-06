using System;
using System.Collections.Generic;

namespace Cerulion.World.Entities.Definition.States;

public class EntityStates
{
    public int FrameCount { get; set; }
    public Dictionary<string, int> Labels = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
}
