using System;
using System.Collections.Generic;
using Cerulion.Resources.Archives.Collection;
using Cerulion.Resources.Archives.Locator;
using Cerulion.Resources.Definitions.Decorate;
using Cerulion.ZSharp;
using Cerulion.ZSharp.Ast;
using Cerulion.ZSharp.Binding;
using Cerulion.ZSharp.Diagnostics;
using Cerulion.ZSharp.Parser;
using Cerulion.ZSharp.Semantic;

namespace Cerulion.Tests.Unit.ZSharp;

/// <summary>
/// Shared helpers for the ZSharp frontend tests. None of these touch a world,
/// so they stay fast and do not need the GameActions collection.
/// </summary>
public static class ZSharpTestHelper
{
    public const string FileName = "zscript.zs";

    public static ZSharpDiagnosticBag NewDiagnostics() => new();

    public static ZSharpScript Parse(string text, ZSharpDiagnosticBag diagnostics) =>
        Parse(text, diagnostics, new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase));

    public static ZSharpScript Parse(string text, ZSharpDiagnosticBag diagnostics, Dictionary<string, string> includes)
    {
        ZSharpIncludeResolver resolver = (includingFile, includePath) =>
        {
            string key = includePath.Replace('\\', '/');
            return includes.TryGetValue(key, out string? includeText)
                ? new ZSharpSourceFile(key, includeText)
                : null;
        };

        return ZSharpParser.Parse([new ZSharpSourceFile(FileName, text)], resolver, diagnostics);
    }

    public static ZSharpClassDecl ParseSingleClass(string text, ZSharpDiagnosticBag diagnostics)
    {
        ZSharpScript script = Parse(text, diagnostics);
        return script.Classes[0];
    }

    public static ZSharpEmission Emit(ZSharpClassDecl declaration, ZSharpDiagnosticBag diagnostics) =>
        new ZScriptToDecorateEmitter(diagnostics).Emit(declaration);
    public static string EmitText(ZSharpClassDecl declaration, ZSharpDiagnosticBag diagnostics) =>
        Emit(declaration, diagnostics).Text;

    /// <summary>
    /// Parses and type checks <paramref name="zscript"/>.
    /// <paramref name="knownActors"/> names the non script classes a test
    /// pretends DECORATE already defined, such as <c>DoomImp</c>.
    /// </summary>
    public static ZSharpBoundTree BindSemantics(string zscript, ZSharpDiagnosticBag diagnostics,
        params string[] knownActors)
    {
        ZSharpScript script = Parse(zscript, diagnostics);
        // The sources travel with the tree: the compilation cache is keyed by
        // their text, so an empty list would make every unit share one key.
        return new ZSharpSemanticBinder(diagnostics, new KnownActorSink(knownActors))
            .Bind(script, [new ZSharpSourceFile(FileName, zscript)]);
    }

    /// <summary>
    /// Binds like <see cref="BindSemantics"/>, but also tells the binder which known
    /// parents descend from the weapon root, so a class extending a DECORATE weapon
    /// resolves its base the way the real definition store resolves it.
    /// </summary>
    public static ZSharpBoundTree BindSemanticsWithWeapons(string zscript, ZSharpDiagnosticBag diagnostics,
        IEnumerable<string> knownActors, IEnumerable<string> weapons)
    {
        ZSharpScript script = Parse(zscript, diagnostics);
        return new ZSharpSemanticBinder(diagnostics, new KnownActorSink(knownActors, weapons))
            .Bind(script, [new ZSharpSourceFile(FileName, zscript)]);
    }

    private sealed class KnownActorSink(IEnumerable<string> names, IEnumerable<string>? weapons = null)
        : IDefinitionSink
    {
        private readonly HashSet<string> m_names = new(names, StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> m_weapons = new(weapons ?? [], StringComparer.OrdinalIgnoreCase);

        public void Add(ActorDefinition definition) => m_names.Add(definition.Name);

        public bool Contains(string className) => m_names.Contains(className);

        public bool IsWeapon(string className) => m_weapons.Contains(className);
    }

    public static List<ActorDefinition> Bind(ZSharpClassDecl declaration, ZSharpDiagnosticBag diagnostics)
    {
        CollectingSink sink = new();
        new ZScriptClassBinder(diagnostics).TryBind(declaration, sink);
        return sink.Definitions;
    }

    /// <summary>
    /// Parses <paramref name="zscript"/>, lowers every class and registers the
    /// results in a definition store that already contains
    /// <paramref name="decorateSeed"/>.
    /// </summary>
    public static (List<ActorDefinition> Definitions, DecorateDefinitions Store) BindIntoStore(
        string decorateSeed, string zscript, ZSharpDiagnosticBag diagnostics)
    {
        DecorateDefinitions store = new(new ArchiveCollection(new FilesystemArchiveLocator(), new(), new()));

        if (!string.IsNullOrEmpty(decorateSeed))
            store.AddDecorateDefinitions("seed.txt", decorateSeed);

        CollectingSink sink = new(store);
        ZSharpScript script = Parse(zscript, diagnostics);
        new ZScriptClassBinder(diagnostics).TryBindAll(script.Classes, sink);
        return (sink.Definitions, store);
    }

    private sealed class CollectingSink(DecorateDefinitions? store = null) : IDefinitionSink
    {
        public readonly List<ActorDefinition> Definitions = [];
        private readonly DecorateDefinitionSink? m_store = store != null ? new DecorateDefinitionSink(store) : null;

        public void Add(ActorDefinition definition)
        {
            Definitions.Add(definition);
            m_store?.Add(definition);
        }

        public bool Contains(string className)
        {
            if (m_store != null)
                return m_store.Contains(className);

            foreach (var definition in Definitions)
            {
                if (string.Equals(definition.Name, className, StringComparison.OrdinalIgnoreCase))
                    return true;
            }

            return false;
        }
    }
}
