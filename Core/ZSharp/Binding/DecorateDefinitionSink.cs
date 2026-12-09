using System;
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

    public bool IsWeapon(string className)
    {
        // Walk the raw DECORATE parent chain: binding runs before the definitions are
        // composed, so there is no resolved class pointer to ask yet.
        ActorDefinition? definition = m_definitions[className];

        for (int depth = 0; definition != null && depth < MaxParentChainDepth; depth++)
        {
            if (definition.Name.Equals(WeaponClassName, StringComparison.OrdinalIgnoreCase))
                return true;

            definition = definition.Parent != null ? m_definitions[definition.Parent] : null;
        }

        return false;
    }

    private const string WeaponClassName = "Weapon";
    private const int MaxParentChainDepth = 64;
}
