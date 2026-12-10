using Cerulion.Geometry;
using Cerulion.Graphics;
using Cerulion.Render.Common.Textures;
using Cerulion.Resources;
using FluentAssertions;
using Xunit;

namespace Cerulion.Tests.Unit.Render;

/// <summary>
/// Fitting sprite images into one texture array layer. A bucket of sprites can hold both
/// indexed images (a Doom patch) and true color ones (a png), and each layer has to be
/// uploaded from the right buffer of the right type.
/// </summary>
public class ArrayImageFitterTests
{
    private static readonly Dimension Layer = new(32, 32);

    private static Image Indexed(Dimension dimension, uint pixel, byte index)
    {
        uint[] pixels = new uint[dimension.Area];
        ushort[] indices = new ushort[dimension.Area];
        for (int i = 0; i < pixels.Length; i++)
        {
            pixels[i] = pixel;
            indices[i] = index;
        }

        return new Image(pixels, dimension, ImageType.PaletteWithArgb, default, ResourceNamespace.Sprites, indices);
    }

    private static Image Color(Dimension dimension, uint pixel, ImageType imageType = ImageType.Argb)
    {
        uint[] pixels = new uint[dimension.Area];
        for (int i = 0; i < pixels.Length; i++)
            pixels[i] = pixel;

        return new Image(pixels, dimension, imageType, default, ResourceNamespace.Sprites);
    }

    [Fact(DisplayName = "An image that already has the layer size is uploaded as it is")]
    public void ExactSizeIsNotCopied()
    {
        Image image = Indexed(Layer, 0xFF102030, 5);

        new ArrayImageFitter(Layer).Fit(image).Should().BeSameAs(image);
    }

    [Fact(DisplayName = "A smaller image is cropped into a buffer that keeps its indices")]
    public void IndexedImageKeepsItsIndices()
    {
        Image image = Indexed(new(8, 8), 0xFF102030, 5);
        image.BlankRowsFromBottom = 2;
        image.BlankRowsFromTop = 3;

        Image fit = new ArrayImageFitter(Layer).Fit(image);

        fit.Should().NotBeSameAs(image);
        fit.Dimension.Should().Be(Layer);
        fit.ImageType.Should().Be(ImageType.PaletteWithArgb);
        fit.Indices.Length.Should().Be(Layer.Area, "the buffer stores indices for every layer pixel");
        fit.Indices[0].Should().Be(5, "the source's index is copied");
        fit.Pixels[0].Should().Be(0xFF102030u);

        // The part the source does not cover stays transparent, so the layer does not
        // grow the sprite's silhouette to the whole bucket.
        fit.Pixels[(Layer.Width * 8) + 8].Should().Be(0u);
        fit.Indices[(Layer.Width * 8) + 8].Should().Be(0);

        // The sprite's own metrics travel with the layer, not the buffer's.
        fit.BlankRowsFromBottom.Should().Be(2);
        fit.BlankRowsFromTop.Should().Be(3);
    }

    [Fact(DisplayName = "A true color image fitted after an indexed one keeps its own type")]
    public void TrueColorAfterIndexed()
    {
        ArrayImageFitter fitter = new(Layer);
        fitter.Fit(Indexed(new(8, 8), 0xFF102030, 5));

        // A png sprite is Rgba and a bmp or jpg, which are loaded the same way, is Argb.
        // The old single buffer kept the first image's type, so a true color layer was
        // handed an indexed buffer and its indices no longer matched its pixels.
        ImageType[] trueColorTypes = [ImageType.Rgba, ImageType.Argb];
        foreach (ImageType type in trueColorTypes)
        {
            Image source = Color(new(8, 8), 0xFF405060, type);
            Image fit = fitter.Fit(source);

            fit.Should().NotBeSameAs(source);
            fit.Dimension.Should().Be(Layer);
            fit.ImageType.Should().Be(type, "the layer is uploaded the way its own image type says");
            fit.Indices.Length.Should().Be(0);
            fit.Pixels[0].Should().Be(0xFF405060u);
        }
    }

    [Fact(DisplayName = "An indexed image fitted after a true color one keeps its indices")]
    public void IndexedAfterTrueColor()
    {
        ArrayImageFitter fitter = new(Layer);
        fitter.Fit(Color(new(8, 8), 0xFF405060));

        Image source = Indexed(new(8, 8), 0xFF102030, 5);
        Image fit = fitter.Fit(source);

        // This is the order that crashed: the buffer was made for a true color image and
        // has no index array, so copying an indexed image into it wrote at index 0 of an
        // empty array. A release build threw IndexOutOfRangeException (a debug build,
        // which is what the tests run, trips CopyPixelsFrom's precondition first).
        fit.Should().NotBeSameAs(source);
        fit.Dimension.Should().Be(Layer);
        fit.ImageType.Should().Be(ImageType.PaletteWithArgb);
        fit.Indices.Length.Should().Be(Layer.Area);
        fit.Indices[0].Should().Be(5, "a buffer made for a true color image has no indices to copy into");
        fit.Pixels[0].Should().Be(0xFF102030u);
    }

    [Fact(DisplayName = "The scratch buffer is reused and cleared between layers")]
    public void BufferIsReusedAndCleared()
    {
        ArrayImageFitter fitter = new(Layer);

        Image first = fitter.Fit(Indexed(new(16, 16), 0xFF102030, 5));
        first.Pixels[(Layer.Width * 10) + 10].Should().Be(0xFF102030u);

        // A smaller layer of the same type reuses the buffer, so the pixels the first
        // one wrote outside the second one's extent have to be gone.
        Image second = fitter.Fit(Indexed(new(4, 4), 0xFF0A0B0C, 7));

        second.Should().BeSameAs(first);
        second.Pixels[(Layer.Width * 10) + 10].Should().Be(0u, "the buffer is cleared for every layer");
        second.Pixels[0].Should().Be(0xFF0A0B0Cu);
        second.Indices[0].Should().Be(7);
    }
}
