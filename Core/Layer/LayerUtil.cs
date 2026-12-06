using System.Collections.Generic;
using System.Linq;
using Cerulion.Render.Common.Renderers;
using Cerulion.Resources;

namespace Cerulion.Layer;

public static class LayerUtil
{
    public static IList<string> GetRenderPages(IHudRenderContext hud, IList<string> pages,
        bool repeatIfNotExists)
    {
        if (pages.Count == 0)
            return pages;

        string lastPage = pages[0];
        List<string> newPages = new() { lastPage };

        foreach (string page in pages.Skip(1))
        {
            if (!hud.Textures.HasImage(page, ResourceNamespace.Undefined))
            {
                if (repeatIfNotExists)
                    newPages.Add(lastPage);
            }
            else
            {
                lastPage = page;
                newPages.Add(page);
            }
        }

        return newPages;
    }
}
