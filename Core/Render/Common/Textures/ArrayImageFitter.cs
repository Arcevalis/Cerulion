using System.Collections.Generic;
using Cerulion.Geometry;
using Cerulion.Graphics;

namespace Cerulion.Render.Common.Textures;

/// <summary>
/// Fits images into the layers of one texture array. Every layer of an array has the
/// same size, so an image that is smaller is cropped into a scratch buffer of that size.
/// </summary>
/// <remarks>
/// The buffer is reused for every layer, because a sprite bucket holds most of a map's
/// sprites and allocating one buffer per layer would be pure garbage.
///
/// There is one buffer per <see cref="ImageType"/>, because the image type decides what
/// gets uploaded: an indexed image uploads its palette indices and a true color image
/// uploads its pixels. A map can put both in the same bucket, since a sprite may come
/// from a Doom patch (indexed) or from a png (true color), and a single buffer made from
/// the first image's type either wrote indices into an image that had none or dropped the
/// indices of every image after it.
///
/// The buffer is a copy of the source's pixels, indices and sprite metrics, not of its
/// whole state: the type it is created with is the source's, which is what the upload
/// reads.
/// </remarks>
public sealed class ArrayImageFitter(Dimension dimension)
{
    private readonly Dictionary<ImageType, Image> m_scratchByType = [];

    /// <summary>
    /// The image to upload for one layer: <paramref name="image"/> itself when it already
    /// has the array's size, otherwise a reused buffer with the image's own type.
    /// </summary>
    public Image Fit(Image image)
    {
        if (image.Dimension == dimension)
            return image;

        if (!m_scratchByType.TryGetValue(image.ImageType, out Image? fit))
        {
            fit = new Image(dimension, image.ImageType);
            m_scratchByType[image.ImageType] = fit;
        }

        // Clear first: this buffer holds the previous layer of the same type, and the
        // part the new image does not cover has to stay transparent.
        fit.ClearPixels();
        fit.CopyPixelsFrom(image);
        fit.Offset = image.Offset;
        fit.BlankRowsFromBottom = image.BlankRowsFromBottom;
        fit.BlankRowsFromTop = image.BlankRowsFromTop;
        return fit;
    }
}
