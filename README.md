<div align="center">
  <img src="Assets/Misc/Cerulion.png" width="200" alt="Cerulion logo" />
  <h1>Cerulion</h1>
  <p><b>A Doom engine built for the maps that break other Doom engines.</b></p>
  <p>Static world rendering with dynamic state reconciliation, so Sunder-sized slaughter maps stay on the GPU and
  off the CPU. Maps stay playable on modern hardware and on iGPUs that had no business running them.</p>
  <p>
    <img src="https://img.shields.io/badge/.NET-10-512BD4?style=flat-square&logo=dotnet&logoColor=white" alt=".NET 10" />
    <img src="https://img.shields.io/badge/OpenGL-3.3-5586A4?style=flat-square&logo=opengl&logoColor=white" alt="OpenGL 3.3" />
    <img src="https://img.shields.io/badge/Windows%20%7C%20Linux%20%7C%20macOS-x64%20%2F%20arm64-4B275F?style=flat-square" alt="Platforms" />
    <img src="https://img.shields.io/badge/license-GPL--3.0-blue?style=flat-square" alt="GPL-3.0" />
    <img src="https://img.shields.io/badge/tests-2411%20passing-brightgreen?style=flat-square" alt="Tests" />
  </p>
</div>

## What is this?

Cerulion is a Doom engine written from scratch in C#/.NET. Classic Doom renderers walk the BSP tree every frame,
so every moving door, scrolling wall and rising floor on a large map costs CPU time per frame. Cerulion
instead bakes the map into static geometry once and then *reconciles* the changes Doom allows (moving sectors,
scrolling textures, doors, lifts, crushers, 3D floors, portals) against that static set. The CPU hands the GPU a
world that is mostly already built, and only the things that actually changed get rebuilt.

The practical result: maps that sit at 20–40 fps elsewhere hold high framerates here, including on hardware that
would normally be a slideshow.

It supports WADs targeting **vanilla, Boom, MBF, MBF21, UDMF (partial) and ID24**, with DEHACKED, ACS, DECORATE-ish
actor definitions, MAPINFO/ZMAPINFO/UMAPINFO, ANIMDEFS and the usual Doom modding surface. **ZScript runs too**, as
compiled C# instead of an interpreted VM. Supported feature sets are tracked honestly in [`ZSHARP.md`](ZSHARP.md),
[`ACS.md`](ACS.md) and [`UDMF.md`](UDMF.md).

## Highlights

- **Static world rendering.** Geometry is injected into static buffers (and skipped entirely for sky/void surfaces),
  with per-sector state tracking deciding what must be refreshed. Flood-fill sector classification finds the
  connected areas that must be drawn when a portal or 3D floor is involved.
- **True-colour or palette rendering.** Run the original 256-colour look, or true colour with dynamic light, fog,
  brightmaps and coloured sectors, switchable at runtime rather than at compile time.
- **Real Boom/MBF21/UDMF coverage.** Line specials, generalized actions, transfer heights, 3D sectors, sector
  effects, scrolling, friction, pushers, colormaps and MBF21 flags and codepointers, all driven from the map data.
- **ACS + scripting.** ACS runs through the `Cerulion.CerulionACS` runtime with world callbacks implemented here; ID24
  and UDMF-specific actions are supported alongside the vanilla and Boom sets.
- **ZScript, compiled rather than interpreted.** Scripts are parsed and type checked at map load and compiled to C#
  that runs natively: actor classes, weapon classes with their own fields and inline state code, event handlers a
  MAPINFO lists, scripted status bars, player sprite overlays and named random streams, with a per-tick work budget
  and a fault that loses one class instead of the world.
  [`ZSHARP.md`](ZSHARP.md) lists what the subset covers.
- **Save games, demos, chase cam, automap, hud with alternate fonts, profiling view.** Not a renderer demo: it
  plays Doom, with menus, options, key bindings, controller support and Discord presence.
- **Three shipping shapes.** Self-contained single-file builds, fully AOT-compiled native builds, and an AppImage /
  `.deb` for Linux. Scripts need the former: an AOT build loads ZScript declarations but cannot compile them.

## Requirements

| Requirement | Notes |
|---|---|
| An IWAD | Doom, Doom II, Final Doom, Chex Quest, Heretic/Hexen or Freedoom; the Doom family is the primary target. **Not bundled**: you supply the game data. |
| Windows x64, Linux x64, macOS on Apple silicon | Intel Macs are not supported; the macOS build targets arm64 only. |
| OpenGL 3.3 GPU or iGPU | Anything from the last decade, including integrated graphics. |
| `libsndfile` + `mpg123` (Linux) | Present on most desktop distributions; needed for music and sound decoding. |
| .NET 10 SDK | Only to build. Release archives are self-contained (and the AOT ones need nothing at all). |

## Quick start

### Play

Grab a build for your platform (self-contained zip, AOT zip, or `Cerulion.AppImage` on Linux), unpack, and launch:

```sh
./Cerulion -iwad /path/to/doom2.wad
```

Steam installs are found automatically; otherwise pass `-iwad`, or set `DOOMWADDIR`/`DOOMWADPATH`. You can also
just run the binary with no arguments: it opens an IWAD selection screen and remembers folder choices in the config.
Details, console commands and troubleshooting live in the bundled [game documentation](Assets/Documentation/README.md).

### Build from source

```sh
dotnet build              # all projects + assets.pk3 (Debug)
dotnet run --project Client -- -iwad /path/to/doom.wad
```

`dotnet build` also packs `Assets/Assets/**` into `assets.pk3`; the tests and the game both need that file to exist.
Full platform prerequisites (native dev packages, AOT toolchain) are in [`INSTALL.adoc`](INSTALL.adoc).

### Ship a build

```sh
cd Client
dotnet publish -c Release -r linux-x64 -p:SelfContainedRelease=true   # → ../Publish/linux-x64_SelfContained
dotnet publish -c Release -r linux-x64 -p:AOT=true                    # → ../Publish/linux-x64_AOT
```

`-r win-x64` and `-r osx-arm64` work the same way; AOT builds must be produced on the target OS.

Linux packaging (both scripted, both consume the self-contained publish, because a packaged build has to run ZScript):

```sh
./Scripts/buildAndPackageAppImage.sh       # → Cerulion.AppImage
./Scripts/buildAndPackageDeb.sh 1.2.0.0    # → Cerulion-1.2.0.0.deb
```

There is a [`Justfile`](Justfile) with shortcuts for those plus system-wide and single-user installs.

## Running it

| Thing | Where it lives |
|---|---|
| Config | `Saved Games\Cerulion` (Windows), `$XDG_CONFIG_HOME/Cerulion` or `~/.config/Cerulion` (Linux), `~/Library/Application Support/Cerulion` (macOS) |
| Portable mode | Drop a `config.ini` next to the executable, or pass `-portable` |
| Logs | `cerulion.log` (normal), `errorlog.txt` (crash detail) in the user folder |
| Screenshots | `cerulion_<date>_<time>.png` next to the executable |
| Console | Tilde key; tab-completion; command list in the game docs |
| Graphics | Options → Render / Video; every config key is also settable from the console |

Minimum requirement is an OpenGL 3.3 context. If the window never appears, `errorlog.txt` will say whether the GL
context failed, the IWAD was rejected, or a native dependency (`libsndfile`, `mpg123`, OpenAL) is missing.

## How it works

| Piece | What it does |
|---|---|
| `World/` | Simulation at 35 tics/second: sectors, lines, entities, physics, blockmap/BSP traversal, specials. |
| `Render/` | OpenGL 3.3 renderer. Static geometry build + dynamic reconciliation, portals via flood fill, 3D sectors, sprites, sky spheres, HUD, transitions. |
| `Resources/` | WAD/PK3/directory archives, texture and flat management, definitions (DEHACKED, DECORATE, MAPINFO, ANIMDEFS, …), `assets.pk3`. |
| `Maps/` | Doom/Hexen/UDMF map parsing, BSP construction (built-in zdbsp-sharp), GL nodes, UDMF writer. |
| `Layer/` | Game layers: world, menus, console, options, intermission, endgame, titlepic, loading, IWAD selection. |
| `ZSharp/` | ZScript frontend (lexer, parser, binder) and the compiled runtime: behaviors, weapon behaviours, event handlers, status bars. |
| `Compiler/` | The Roslyn backend behind `IZSharpCompilerBackend`; in every build except an AOT publish. |
| `Client/` | Window, input, music, console commands, startup and config persistence. |

The engine is deliberately one simulation on one thread at a fixed tic rate; rendering interpolates between tics.
Nothing in `Core` talks to a window or a GDI handle, which is what makes the whole engine testable outside the game.

## Project layout

```
Cerulion.slnx            # solution (Core, Client, Compiler, Tests, BenchmarkSuite)
Core/                    # engine library: simulation, renderer, resources, maps, layers
Core/ZSharp/             # ZScript frontend (lexer, parser, semantic binder) and compiled runtime
Compiler/                # the only Roslyn user: ZScript to C# code generation, behind an interface
Client/                  # the executable: window, input, music, console commands
Tests/                   # xunit tests (2411), GameActions map-driven harness
BenchmarkSuite/          # BenchmarkDotNet; benchmark WADs in Resources/
Assets/Assets/           # game content, packed into assets.pk3 at build time
Assets/Misc/             # logo, desktop entry
Assets/Documentation/    # user-facing game docs, shipped next to the binary
Scripts/                 # AppImage / deb packaging, icon resources
```

Docs beside the code: [`ZSHARP.md`](ZSHARP.md), [`ACS.md`](ACS.md) and [`UDMF.md`](UDMF.md) track support, and
[`AGENTS.md`](AGENTS.md) records the invariants a change has to respect.

## Tests

```sh
dotnet test                                           # everything (~2.5 min)
dotnet test Tests/Tests.csproj --filter "FullyQualifiedName~SectorFlood"
```

`Tests/` runs the real engine against real maps: `WorldAllocator` loads a map from a zipped WAD, and the `GameActions`
helpers drive it (cross lines, tick the world, inspect sectors and entities). That harness keeps one cached world per
test class, so ordering and leftover state are observable. See [`AGENTS.md`](AGENTS.md) before touching it.

## Relationship to Helion

Cerulion is a rebranded fork of [Helion](https://github.com/Helion-Engine/Helion), the engine written by the Helion
Engine team, used under the GNU GPLv3 (see [`LICENSE`](LICENSE)). The simulation and renderer are their work; this
fork changes the project's identity and naming:

- Namespaces, assemblies and the executable are `Cerulion` (`Cerulion.exe`, `./Cerulion`).
- User data lives in `Cerulion` folders; logs, screenshots and bundled graphics use the `cerulion` prefix.
- The engine-specific UDMF namespace token is `cerulion`. Maps declaring the legacy `helion` namespace still load.
- Third-party pieces keep their upstream names: the `Helion.ZMusic`, `Helion.GLFW`, `Helion.OpenALSoft` and
  `Helion.SDLControllerWrapper` NuGet packages, and the upstream project links below.
- The ACS runtime is ours: a fork of [HelionACS](https://github.com/Helion-Engine/HelionACS) published as
  `Cerulion.CerulionACS` (CLR namespace `CerulionACS`, native library `CerulionACS-native`). It is forked rather than
  consumed as-is because the engine needs host calls upstream does not expose; see its `README.md` for the additions
  and how to build and pack it.

Upstream is still the authoritative project for the original engine; bugs that reproduce there belong in the
[upstream issue tracker](https://github.com/Helion-Engine/Helion/issues).

## Troubleshooting

| Symptom | Likely cause / fix |
|---|---|
| `Could not find IWAD` / IWAD selection screen loops | Pass `-iwad <path>`, set `DOOMWADDIR`, or drop the IWAD next to the executable. |
| Window never opens, process exits immediately | Read `errorlog.txt` in the user folder. Usually a missing GL 3.3 driver, a missing native lib, or an unsupported CPU/RID. |
| No music, or a crash in the audio init | Install `libsndfile` and `mpg123` (Linux), or fix the OpenAL runtime. |
| `errorlog.txt` mentions `CerulionACS-native` or native link errors | You built AOT without the native dev packages; see [`INSTALL.adoc`](INSTALL.adoc). |
| Maps render but play slowly on a huge map | Check Options → Render; make sure the static renderer is on and the shading/true-colour settings match your GPU. |
| Settings seem to reset | You are in portable mode (a `config.ini` next to the binary) and writing to a read-only folder. |
| Old saves fail to load after an update | Save files record the engine version that wrote them; keep the matching build or start a new game. |

## Contact

- [Doomworld thread](https://www.doomworld.com/forum/topic/132153-helion-c-0940-824-goodbye-bsp-tree-rendering/) and the
  [Helion Discord](https://discord.gg/uCpmHdqnRc) for engine discussion.
- Report Cerulion bugs on this fork's issue tracker; upstream bugs at
  [Helion-Engine/Helion](https://github.com/Helion-Engine/Helion/issues).
