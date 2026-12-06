using Cerulion.Util.Profiling.Timers;

namespace Cerulion.Render;

public interface IProfilerRenderCounts
{
    public ref DrawCounts GetDrawCounts();
    public ref DrawCounts GetVertexCounts();
}