using Cerulion.Resources.Definitions.Decorate;
using Cerulion.ZSharp.Ast;
using Cerulion.ZSharp.Diagnostics;

namespace Cerulion.ZSharp.Binding;

/// <summary>
/// Adds lowered ZScript classes to the same definition store DECORATE uses, so
/// inheritance, flag application and state composition treat both languages
/// identically.
/// </summary>
public sealed class DecorateDefinitionSink(DecorateDefinitions definitions) : IDefinitionSink
{
    private readonly DecorateDefinitions m_definitions = definitions;

    public void Add(ActorDefinition definition) => m_definitions.AddDefinition(definition);

    public bool Contains(string className) => m_definitions[className] != null;
}
