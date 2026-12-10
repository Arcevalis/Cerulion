using Cerulion.Geometry.Boxes;
using Cerulion.Geometry.Planes;
using Cerulion.Geometry.Quads;
using Cerulion.Geometry.Rays;
using Cerulion.Geometry.Segments;
using Cerulion.Geometry.Triangles;
using Cerulion.Geometry.Vectors;
using Cerulion.Graphics;
using Cerulion.Render.Common.Context;
using Cerulion.Render.Common.Renderers;
using Cerulion.Render.Common.World;
using Cerulion.Render.OpenGL.Commands;
using Cerulion.World;

namespace Cerulion.Render.OpenGL;

public class GLWorldRenderContext : IWorldRenderContext
{
    private readonly Shared.OldCamera m_oldCamera = new(Vec3F.Zero, Vec3F.Zero, 0, 0);
    private readonly RenderCommands m_commands;
    private WorldRenderContext? m_context;

    public GLWorldRenderContext(RenderCommands commands)
    {
        m_commands = commands;
    }

    internal void Begin(WorldRenderContext context)
    {
        m_context = context;
    }

    public void Draw(IWorld world)
    {
        if (m_context == null)
            return;

        Camera camera = m_context.Camera;
        m_oldCamera.Set(camera.PositionInterpolated, camera.Position, camera.YawRadians, camera.PitchRadians);

        // Note: We never draw the automap for this, that should be handled
        // elsewhere.
        m_commands.DrawWorld(world, m_oldCamera, world.Gametick, m_context.InterpolationFrac,
            world.GetCameraPlayer().ViewEntity, m_context.DrawAutomap, m_context.AutomapOffset,
            m_context.AutomapScale);
    }

    public void DrawAutomap(IWorld world)
    {
        if (m_context == null)
            return;
        Camera camera = m_context.Camera;
        m_oldCamera.Set(camera.PositionInterpolated, camera.Position, camera.YawRadians, camera.PitchRadians);

        m_commands.DrawAutomap(world, m_oldCamera, world.Gametick, m_context.InterpolationFrac,
            world.GetCameraPlayer().ViewEntity, m_context.DrawAutomap, m_context.AutomapOffset,
            m_context.AutomapScale);
    }

    public void DrawLine(Seg3D seg, Color color)
    {
        // Not implemented in the legacy renderer.
    }

    public void DrawLines(Seg3D[] segs, Color color)
    {
        // Not implemented in the legacy renderer.
    }

    public void DrawRay(Ray3D ray, Color color)
    {
        // Not implemented in the legacy renderer.
    }

    public void DrawRays(Ray3D[] rays, Color color)
    {
        // Not implemented in the legacy renderer.
    }

    public void DrawTriangle(Triangle3D triangle, Color color)
    {
        // Not implemented in the legacy renderer.
    }

    public void DrawTriangles(Triangle3D[] triangles, Color color)
    {
        // Not implemented in the legacy renderer.
    }

    public void FillTriangle(Triangle3D triangle, Color color)
    {
        // Not implemented in the legacy renderer.
    }

    public void FillTriangles(Triangle3D[] triangles, Color color)
    {
        // Not implemented in the legacy renderer.
    }

    public void DrawQuad(Quad3D quad, Color color)
    {
        // Not implemented in the legacy renderer.
    }

    public void DrawQuads(Quad3D[] quads, Color color)
    {
        // Not implemented in the legacy renderer.
    }

    public void FillQuad(Quad3D quad, Color color)
    {
        // Not implemented in the legacy renderer.
    }

    public void FillQuads(Quad3D[] quads, Color color)
    {
        // Not implemented in the legacy renderer.
    }

    public void FillPlane(PlaneD plane, Color color)
    {
        // Not implemented in the legacy renderer.
    }

    public void FillPlanes(PlaneD[] planes, Color color)
    {
        // Not implemented in the legacy renderer.
    }

    public void DrawBox(Box3D box, Color color)
    {
        // Not implemented in the legacy renderer.
    }

    public void DrawBoxes(Box3D[] boxes, Color color)
    {
        // Not implemented in the legacy renderer.
    }

    public void FillBox(Box3D box, Color color)
    {
        // Not implemented in the legacy renderer.
    }

    public void FillBoxes(Box3D[] boxes, Color color)
    {
        // Not implemented in the legacy renderer.
    }

    public void DrawImage(string texture, Quad3D quad, Color? color = null)
    {
        // Not implemented in the legacy renderer.
    }

    public void DrawSurface(string surfaceName, Quad3D quad, Color? color = null)
    {
        // Not implemented in the legacy renderer.
    }

    public void Dispose()
    {
        // Nothing to do.
    }
}
