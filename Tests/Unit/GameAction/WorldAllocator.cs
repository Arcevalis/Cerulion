using FluentAssertions;
using Cerulion.Audio.Impl;
using Cerulion.Layer.Worlds;
using Cerulion.Maps.Shared;
using Cerulion.Models;
using Cerulion.Resources.Archives.Collection;
using Cerulion.Resources.Archives.Locator;
using Cerulion.Resources.IWad;
using Cerulion.Util;
using Cerulion.Util.Configs.Impl;
using Cerulion.Util.Extensions;
using Cerulion.Util.Profiling;
using Cerulion.Util.RandomGenerators;
using Cerulion.World;
using Cerulion.World.Entities.Players;
using Cerulion.World.Impl.SinglePlayer;
using System;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.IO.Compression;
using Cerulion.Maps.Bsp.Zdbsp;
using NLog;
using Cerulion.Resources.Archives;
using Cerulion.Resources.Archives.Entries;
using System.Collections.Generic;

namespace Cerulion.Tests.Unit.GameAction;

public static class WorldAllocator
{
    static WorldAllocator()
    {
        // World tests compile real ZScript, so they install the compiler the same
        // way the game does. The cache is per test process run: a persistent one
        // would validate old generated code whenever a codegen change forgets to
        // bump the backend version.
        string cacheDirectory = Path.Combine(Path.GetTempPath(), "cerulion-zsharp-test-cache-" +
            Environment.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture));

        Cerulion.ZSharp.Compilation.ZSharpCompilationHost.Install(
            new Cerulion.ZSharp.Compiler.RoslynZSharpCompilerBackend(), cacheDirectory);

        AppDomain.CurrentDomain.ProcessExit += (_, _) => DeleteCacheDirectory(cacheDirectory);
    }

    private static void DeleteCacheDirectory(string directory)
    {
        try
        {
            if (Directory.Exists(directory))
                Directory.Delete(directory, recursive: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Leftover scratch data is not worth failing a test run over.
        }
    }

    public static int TotalTicks;
    private static SinglePlayerWorld? StaticWorld;
    private static string LastResource = string.Empty;
    private static string LastFileName = string.Empty;
    private static string LastMapName = string.Empty;
    private static string LastTestKey = string.Empty;
    private static string LastExtraFiles = string.Empty;

    private static readonly Logger Log = LogManager.GetCurrentClassLogger();

    public static SinglePlayerWorld LoadMap(string resourceZip, string fileName, string mapName, string testKey, Action<SinglePlayerWorld> onInit,
        IWadType iwadType = IWadType.Doom2, SkillLevel skillLevel = SkillLevel.Medium, Player? existingPlayer = null, WorldModel? worldModel = null,
        bool disposeExistingWorld = true, bool cacheWorld = true, bool gameConf = false,
        Action<ArchiveCollection>? onBeforeInit = null, Config? config = null, string? dehackedPatch = null, bool sameAsPreviousMap = false,
        IReadOnlyList<string>? extraFiles = null)
    {
        string extraFilesKey = extraFiles == null ? string.Empty : string.Join(';', extraFiles);

        if (disposeExistingWorld &&
            UseExistingWorld(resourceZip, fileName, mapName, testKey, extraFilesKey, cacheWorld, out SinglePlayerWorld? existingWorld))
        {
            return existingWorld;
        }

        // Assets.pk3 is copied from the assets project.
        File.Exists(Constants.AssetsFileName).Should().BeTrue();

        LastResource = resourceZip;
        LastFileName = fileName;
        LastMapName = mapName;
        LastTestKey = testKey;
        LastExtraFiles = extraFilesKey;

        using ZipArchive archive = ZipFile.OpenRead(resourceZip);
        archive.ExtractToDirectory(Directory.GetCurrentDirectory(), true);
        config ??= CreateConfig();
        var profiler = new Profiler();
        var audioSystem = new MockAudioSystem();

        if (!File.Exists(fileName))
            throw new Exception($"The file {fileName} does not exist");

        string iwadFileName = IWadInfo.GetDefaultFileName(iwadType);
        if (!File.Exists(iwadFileName))
            File.Copy("Resources/dummy.wad", iwadFileName, true);

        var iwadArchive = new Wad(new EntryPath(iwadFileName), new IndexGenerator())
        {
            ArchiveType = ArchiveType.IWAD,
            IWadInfo = IWadInfo.GetIWadInfo(iwadType),
        };

        ArchiveCollection archiveCollection = new(new FilesystemArchiveLocator(), config, new DataCache());
        archiveCollection.ArchiveLoaded += ArchiveCollection_ArchiveLoaded;
        archiveCollection.ArchiveRead += ArchiveCollection_ArchiveRead;
        List<string> loadFiles = [fileName];
        if (extraFiles != null)
            loadFiles.AddRange(extraFiles);
        if (gameConf)
        {
            var (iwad, pwads) = archiveCollection.GetWadsFromGameConfs(null, loadFiles);
            loadFiles = pwads;
        }
        archiveCollection.Load(loadFiles, iwad: null, iwadOverride: iwadArchive, checkGameConfArchives: gameConf).Should().BeTrue();

        archiveCollection.ArchiveLoaded -= ArchiveCollection_ArchiveLoaded;
        archiveCollection.ArchiveRead -= ArchiveCollection_ArchiveRead;

        if (dehackedPatch != null)
        {
            archiveCollection.Definitions.DehackedDefinition = new();
            archiveCollection.Definitions.DehackedDefinition.Parse(dehackedPatch);
            archiveCollection.ApplyDehackedPatch();
        }

        var mapDef = archiveCollection.Definitions.MapInfoDefinition.MapInfo.GetMapInfoOrDefault(mapName);
        var skillDef = archiveCollection.Definitions.MapInfoDefinition.MapInfo.GetSkill(skillLevel) ?? throw new Exception("Failed to load skill definition");
        var map = archiveCollection.FindMap(mapDef.MapName) ?? throw new Exception("Failed to load map");
        Zdbsp zdbsp = new();
        if (!zdbsp.RunZdbsp(map.ArchivePath, mapName, out var outputMap) || outputMap == null)
            throw new Exception("Failed to create bsp");

        outputMap.Behavior = map.Behavior;

        onBeforeInit?.Invoke(archiveCollection);

        DoomRandom random = worldModel == null ? new() : new(worldModel.RandomIndex);
        SinglePlayerWorld? world = WorldLayer.CreateWorldGeometry(new GlobalData(), config, audioSystem, archiveCollection, profiler, mapDef,
            skillDef, outputMap, existingPlayer, worldModel, random, unitTest: true, sameAsPreviousMap: sameAsPreviousMap) ?? throw new Exception("Failed to create world");
        StaticWorld = world;
        world.OnTick += World_OnTick;
        world.DisableAutomapMarker();
        world.Start(worldModel);
        world.OnDestroying += World_OnDestroying;
        onInit(world);
        return world;
    }

    private static void ArchiveCollection_ArchiveRead(object? sender, Archive e)
    {
        Log.Info($"Read {e.Path.NameWithExtension}");
    }

    private static void ArchiveCollection_ArchiveLoaded(object? sender, Archive e)
    {
        Log.Info($"Loaded {e.Path.NameWithExtension}");
    }

    private static void World_OnDestroying(object? sender, EventArgs e)
    {
        Log.Info("Total world test time: {time}", TimeSpan.FromSeconds(TotalTicks / Constants.TicksPerSecond));
    }

    private static void World_OnTick(object? sender, EventArgs e)
    {
        TotalTicks++;
    }

    public static Config CreateConfig()
    {
        Config config = new();
        return config;
    }

    private static bool UseExistingWorld(string resourceZip, string fileName, string mapName, string testKey,
        string extraFilesKey, bool cacheWorld, [NotNullWhen(true)] out SinglePlayerWorld? existingWorld)
    {
        existingWorld = StaticWorld;
        if (StaticWorld == null)
            return false;

        if (cacheWorld && existingWorld != null && resourceZip.EqualsIgnoreCase(LastResource) &&
            fileName.EqualsIgnoreCase(LastFileName) && mapName.EqualsIgnoreCase(LastMapName) &&
            testKey.EqualsIgnoreCase(LastTestKey) && extraFilesKey.Equals(LastExtraFiles, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        StaticWorld.ArchiveCollection.Dispose();
        StaticWorld.Dispose();
        return false;
    }
}
