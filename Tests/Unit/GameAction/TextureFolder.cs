using System;
using System.IO;
using System.IO.Compression;
using System.Text;
using Cerulion.Geometry;
using Cerulion.Resources;
using Cerulion.Resources.IWad;
using Cerulion.Util;
using Cerulion.World.Impl.SinglePlayer;
using FluentAssertions;
using Xunit;

namespace Cerulion.Tests.Unit.GameAction;

[Collection("GameActions")]
public class TextureFolder : IDisposable
{
    // 2x2 opaque green png.
    private const string PngBase64 =
        "iVBORw0KGgoAAAANSUhEUgAAAAIAAAACCAYAAABytg0kAAAAEUlEQVR4nGNQOODwH4QZYAwASDQIfe+/dvIAAAAASUVORK5CYII=";

    private readonly SinglePlayerWorld World;
    private readonly string m_tempDirectory;

    public TextureFolder()
    {
        m_tempDirectory = Path.Combine(Path.GetTempPath(), $"cerulion-texture-folder-{Guid.NewGuid():N}");
        Directory.CreateDirectory(m_tempDirectory);
        var pk3Path = Path.Combine(m_tempDirectory, "texturefolder.pk3");
        CreatePk3(pk3Path);

        World = WorldAllocator.LoadMap("Resources/box.zip", "box.WAD", "MAP01", GetType().Name, (world) => { },
            IWadType.Doom2, cacheWorld: false, extraFiles: [pk3Path]);
    }

    [Fact(DisplayName = "An image in a pk3 textures folder is a texture")]
    public void ImageInPk3TexturesFolderIsTexture()
    {
        var definition = World.ArchiveCollection.Definitions.Textures.GetOnly("TESTPIX", ResourceNamespace.Textures);
        definition.Should().NotBeNull();

        var texture = World.ArchiveCollection.TextureManager.GetTexture("TESTPIX",
            ResourceNamespace.Global, ResourceNamespace.Textures);

        texture.Name.Should().Be("TESTPIX");
        texture.Index.Should().NotBe(Constants.NoTextureIndex);
    }

    [Fact(DisplayName = "A pk3 textures folder texture is an image texture definition")]
    public void Pk3TexturesFolderTextureIsImageTextureDefinition()
    {
        var definition = World.ArchiveCollection.Definitions.Textures.GetOnly("TESTPIX", ResourceNamespace.Textures);

        definition.Should().NotBeNull();
        definition!.Name.Should().Be("TESTPIX");
        definition.Namespace.Should().Be(ResourceNamespace.Textures);
        // An image texture is sized and drawn by the entry itself, so it has no declared dimension.
        definition.IsAutoImageTexture.Should().BeTrue();
        definition.Dimension.Should().Be(new Dimension(0, 0));
    }

    [Fact(DisplayName = "A declared texture wins over a same named textures folder image")]
    public void DeclaredTextureWinsOverTexturesFolderImage()
    {
        var definition = World.ArchiveCollection.Definitions.Textures.GetOnly("FOOX", ResourceNamespace.Textures);

        definition.Should().NotBeNull();
        definition!.IsAutoImageTexture.Should().BeFalse();
        definition.Dimension.Should().Be(new Dimension(64, 64));
    }

    [Fact(DisplayName = "A patches folder image is not a texture")]
    public void PatchesFolderImageIsNotTexture()
    {
        World.ArchiveCollection.Definitions.Textures.GetOnly("PATCHPIX", ResourceNamespace.Textures).Should().BeNull();
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(m_tempDirectory, true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // The archive can still hold the file open. The temp folder is expendable.
        }
    }

    private static void CreatePk3(string path)
    {
        using var stream = File.Create(path);
        using var archive = new ZipArchive(stream, ZipArchiveMode.Create);
        // Two images so the texture the engine selects to stand in for no texture is not the one
        // under test.
        WriteEntry(archive, "Textures/AAAPIX.png");
        WriteEntry(archive, "Textures/TESTPIX.png");
        // FOOX is declared by a TEXTURES lump and also shipped as an image. The declaration wins.
        WriteEntry(archive, "Textures/FOOX.png");
        WriteEntry(archive, "TEXTURES", "Texture FOOX, 64, 64 { Patch FOOX, 0, 0 }");
        // A patches folder shares the textures namespace but does not define a texture.
        WriteEntry(archive, "Patches/PATCHPIX.png");
    }

    private static void WriteEntry(ZipArchive archive, string name, string? text = null)
    {
        var entry = archive.CreateEntry(name);
        using var entryStream = entry.Open();
        entryStream.Write(text == null ? Convert.FromBase64String(PngBase64) : Encoding.UTF8.GetBytes(text));
    }
}
