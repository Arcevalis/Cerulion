using Cerulion.Graphics;
using Cerulion.Render.Common.Renderers;
using Cerulion.Render.Common.Textures;
using Cerulion.Util.Extensions;
using Cerulion.World.Save;
using Cerulion.World.Util;
using System;

namespace Cerulion.Menus.Impl;

public class SaveGameSummary(SaveGame saveGame)
{
    public const string TEXTURENAME = "SAVEGAMETHUMBNAIL";

    public readonly IRenderableTextureHandle? SaveGameImage;
    public readonly string MapName = saveGame.Model?.MapName ?? string.Empty;
    public readonly string Date = $"{saveGame.Model?.Date}";
    public readonly string[] Stats = saveGame.Model?.SaveGameStats == null
            ? []
            : [
                $"Kills: {saveGame.Model.SaveGameStats.KillCount} / {saveGame.Model.SaveGameStats.TotalMonsters}",
                $"Secrets: {saveGame.Model.SaveGameStats.SecretCount} / {saveGame.Model.SaveGameStats.TotalSecrets}",
                $"Elapsed: {TimeSpan.FromSeconds(saveGame.Model.SaveGameStats.LevelTime / 35)}"
            ];
    public SaveVerificationResult VerificationResult => saveGame.VerificationResult;
    private readonly Image? m_saveGameImage = saveGame.GetSaveGameImage();

    public IRenderableTextureHandle? UpdateSaveGameTexture(IHudRenderContext hud)
    {
        if (m_saveGameImage != null)
        {
            return hud.CreateOrReplaceImage(m_saveGameImage, TEXTURENAME, Resources.ResourceNamespace.Textures, false);
        }

        return null;
    }
}
