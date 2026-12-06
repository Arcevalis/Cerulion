using Cerulion.Geometry;
using Cerulion.Render.Common.Renderers;
using Cerulion.Util.Configs.Components;
using Cerulion.Window;

namespace Cerulion.Layer.Options;

public interface IRenderControl
{
    public Dimension Render(ConfigWindow config, IRenderableSurfaceContext ctx, IHudRenderContext hudCtx);
    public void HandleInput(IConsumableInput input);
}
