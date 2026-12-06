using Cerulion.Render.Common.Textures;

namespace Cerulion.Render.OpenGL.Texture.Legacy;

public interface IArrayTexture
{
    string FetchTextureName { get; }
    IRenderableTextureHandle? Handle { get; set; }
    int ResolvedHeight { get; set; }
}
