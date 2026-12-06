using Cerulion.Geometry;
using Cerulion.Graphics;
using Cerulion.Render;
using System;
using System.IO;

namespace Cerulion.Util;

public class SaveGameScreenshotGenerator(Renderer renderer) : IScreenshotGenerator
{
    private readonly Renderer m_renderer = renderer;

    public Image GetImage() => m_renderer.GetScreenshotFrameBufferData();

    public void GeneratePngImage(Image image, Stream stream)
    {
        image.SavePng(stream, null);
    }
}
