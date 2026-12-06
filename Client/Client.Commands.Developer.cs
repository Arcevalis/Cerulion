using Cerulion.Util.Consoles;
using Cerulion.Util.Consoles.Commands;

namespace Cerulion.Client;

public partial class Client
{
    [ConsoleCommand("dumpbuffers", "Writes OpenGL TBO buffer data")]
    private void DumpBuffers(ConsoleCommandEventArgs args)
    {
        m_window.Renderer.DumpBuffers();
    }
}
