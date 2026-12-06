using Cerulion.Audio.Sounds;
using Cerulion.Util;
using System.Collections.Generic;

namespace Cerulion.Audio;

public class WaitingSoundList : LinkedList<WaitingSound>
{
    public void Free(LinkedListNode<WaitingSound> node, DataCache dataCache)
    {
        Remove(node);
        dataCache.FreeWaitingSoundNode(node);
    }
}
