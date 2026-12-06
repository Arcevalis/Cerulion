using Cerulion.Maps.Bsp.Node;

namespace Cerulion.Maps.Bsp;

public interface IBspBuilder
{
    int GetNodeCount();
    int GetSubsectorCount();
    int GetSegmentCount();
    BspNode? Build();
}
