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
