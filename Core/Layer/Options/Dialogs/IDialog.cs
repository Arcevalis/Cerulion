using Cerulion.Geometry.Vectors;
using Cerulion.Render.Common.Renderers;
using System;

namespace Cerulion.Layer.Options.Dialogs;

public record struct DialogCloseArgs(bool Accepted);

internal interface IDialog : IGameLayer
{
    public event EventHandler<DialogCloseArgs>? OnClose;
    public void Render(IRenderableSurfaceContext ctx, IHudRenderContext hud);
    public bool OnClickableItem(Vec2I mousePosition);
}
