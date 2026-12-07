using Cerulion.Geometry.Vectors;
using Cerulion.Render.OpenGL.Renderers.Legacy.World.Models;
using FluentAssertions;
using GlmSharp;
using Xunit;

namespace Cerulion.Tests.Unit.Model;

/// <summary>
/// The model transform. There is no GL context in the test suite, so the math is
/// pinned here and the draw path only has to feed it.
/// </summary>
public class ModelTransformTests
{
    [Fact(DisplayName = "Model transform scales then translates")]
    public void ScalesAndTranslates()
    {
        mat4 transform = ModelRenderer.CreateTransform(new Vec3D(10, 20, 30), 0, new Vec3D(2, 3, 4), 0, 0);

        vec4 point = transform * new vec4(1, 1, 1, 1);

        point.x.Should().BeApproximately(12, 0.0001f);
        point.y.Should().BeApproximately(23, 0.0001f);
        point.z.Should().BeApproximately(34, 0.0001f);
    }

    [Fact(DisplayName = "Model transform rotates around the actor angle")]
    public void Rotates()
    {
        mat4 transform = ModelRenderer.CreateTransform(Vec3D.Zero, System.Math.PI / 2, new Vec3D(1, 1, 1), 0, 0);

        vec4 point = transform * new vec4(1, 0, 0, 1);

        point.x.Should().BeApproximately(0, 0.0001f);
        point.y.Should().BeApproximately(1, 0.0001f);
    }

    [Fact(DisplayName = "Modeldef angle offset is added to the actor angle")]
    public void AngleOffset()
    {
        mat4 withOffset = ModelRenderer.CreateTransform(Vec3D.Zero, 0, new Vec3D(1, 1, 1), 90, 0);
        mat4 withAngle = ModelRenderer.CreateTransform(Vec3D.Zero, System.Math.PI / 2, new Vec3D(1, 1, 1), 0, 0);

        vec4 a = withOffset * new vec4(1, 0, 0, 1);
        vec4 b = withAngle * new vec4(1, 0, 0, 1);

        a.x.Should().BeApproximately(b.x, 0.0001f);
        a.y.Should().BeApproximately(b.y, 0.0001f);
    }

    [Fact(DisplayName = "Modeldef z offset lifts the model")]
    public void ZOffset()
    {
        mat4 transform = ModelRenderer.CreateTransform(new Vec3D(0, 0, 100), 0, new Vec3D(1, 1, 1), 0, 5);

        vec4 point = transform * new vec4(0, 0, 0, 1);

        point.z.Should().BeApproximately(105, 0.0001f);
    }

    [Fact(DisplayName = "Modeldef z offset is not multiplied by the model scale")]
    public void ZOffsetIsUnscaled()
    {
        // Model offsets do not depend on model scaling, so a model scaled up 2x
        // still rises by exactly the declared offset.
        mat4 transform = ModelRenderer.CreateTransform(Vec3D.Zero, 0, new Vec3D(2, 2, 2), 0, 5);

        vec4 origin = transform * new vec4(0, 0, 0, 1);
        vec4 top = transform * new vec4(0, 0, 1, 1);

        origin.z.Should().BeApproximately(5, 0.0001f);
        top.z.Should().BeApproximately(7, 0.0001f);
    }
}
