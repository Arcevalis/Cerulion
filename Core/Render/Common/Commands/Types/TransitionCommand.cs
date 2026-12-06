using Cerulion.World;
using System.Runtime.InteropServices;

namespace Cerulion.Render.OpenGL.Commands.Types;

[StructLayout(LayoutKind.Sequential)]
public readonly struct TransitionCommand(TransitionType type, float? progress, bool? init)
{
    public readonly TransitionType Type = type;
    public readonly float? Progress = progress;
    public readonly bool? Init = init;
}
