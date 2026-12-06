using Cerulion.Graphics;
using System;
using System.IO;
namespace Cerulion.Util;

public interface IScreenshotGenerator
{
    Image? GetImage();
    void GeneratePngImage(Image image, Stream stream);
}
