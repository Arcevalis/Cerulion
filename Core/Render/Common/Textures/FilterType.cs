using System.ComponentModel;

namespace Cerulion.Render.Common.Textures;

public enum FilterType
{
    Nearest,
    Bilinear,
    Trilinear,
    [Description("Nearest to bilinear")]
    NeareastBilinear,
    [Description("Nearest to trilinear")]
    NearestTrilinear
}
