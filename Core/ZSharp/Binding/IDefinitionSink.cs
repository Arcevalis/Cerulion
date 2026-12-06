using Cerulion.Resources.Definitions.Decorate;
using Cerulion.ZSharp.Ast;
using Cerulion.ZSharp.Diagnostics;

namespace Cerulion.ZSharp.Binding;

/// <summary>
/// Destination for actor definitions produced from ZScript source. Kept as an
/// interface so the lowering can be tested without an archive collection.
/// </summary>
public interface IDefinitionSink
{
    void Add(ActorDefinition definition);

    /// <summary>
    /// Whether a class of this name is known to the sink. Used to report
    /// unknown parent classes before the definition composer quietly drops
    /// them.
    /// </summary>
    bool Contains(string className);
}
