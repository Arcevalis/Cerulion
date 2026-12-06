using System;

namespace Cerulion.Layer;

public interface IGameLayerManager : IGameLayerParent
{
    event EventHandler<IGameLayer> GameLayerAdded;
}
