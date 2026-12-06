using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using Cerulion.Audio.Sounds;
using Cerulion.Resources.Archives.Collection;
using Cerulion.Util.Extensions;

namespace Cerulion.Layer.Images;

public class ReadThisLayer : CycleImageLayer
{
    private ReadThisLayer(IGameLayerParent parent, SoundManager soundManager, IList<string> images) :
        base(parent, soundManager, images)
    {
    }

    public static bool TryCreate(IGameLayerParent parent, SoundManager soundManager,
        ArchiveCollection archiveCollection, [NotNullWhen(true)] out ReadThisLayer? layer)
    {
        IList<string> infoPages = archiveCollection.Definitions.MapInfoDefinition.GameDefinition.InfoPages;
        if (infoPages.Empty())
        {
            layer = null;
            return false;
        }

        layer = new ReadThisLayer(parent, soundManager, infoPages);
        return true;
    }
}
