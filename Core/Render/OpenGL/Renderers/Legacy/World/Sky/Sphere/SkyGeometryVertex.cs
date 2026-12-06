using System.Runtime.InteropServices;
using Cerulion.Render.OpenGL.Vertex;

namespace Cerulion.Render.OpenGL.Renderers.Legacy.World.Sky.Sphere;

[StructLayout(LayoutKind.Sequential, Pack = 1)]
public struct SkyGeometryVertex
{
    [VertexAttribute("pos", size: 3)]
    public float X;
    public float Y;
    public float Z;

    [VertexAttribute("prevZ", required: false)]
    public float PrevZ;
}
