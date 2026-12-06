using System.Collections.Generic;

namespace Cerulion.Util.Profiling;

public class GCProfiler : ProfileComponent<GCProfiler>
{
    public override List<ProfilerPath> Profilers { get; } = [];
}
