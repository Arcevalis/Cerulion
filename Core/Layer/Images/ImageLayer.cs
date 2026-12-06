using Cerulion.Graphics;
using Cerulion.Render.Common.Renderers;
using Cerulion.Util.Timing;
using Cerulion.Window;

namespace Cerulion.Layer.Images;

public class ImageLayer : IGameLayer
{
    public string Image { get; protected set; }

    public ImageLayer(string image)
    {
        Image = image;
    }

    public virtual void HandleInput(IConsumableInput input)
    {
        // Not used.
    }

    public virtual void RunLogic(TickerInfo tickerInfo)
    {
        // Not used.
    }

    public virtual void Render(IHudRenderContext hud)
    {
        hud.Clear(Color.Black);

        hud.DoomVirtualResolution((int value) =>
        {
            hud.Image(Image, (0, 0));
        }, 0);
    }

    public void Dispose()
    {
        // Nothing to dispose.
    }
}
