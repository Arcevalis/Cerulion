using System;
using Cerulion.Util.Timing;
using Cerulion.Window;

namespace Cerulion.Layer;

public interface IGameLayer : IDisposable
{
    void OnShow() { }
    void HandleInput(IConsumableInput input);
    void RunLogic(TickerInfo tickerInfo);
}
