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

    /// <summary>
    /// Whether a class of this name descends from the weapon root. A script class
    /// that extends a DECORATE weapon resolves its base to the native
    /// <c>Weapon</c> class, so <c>self.AmmoUse1</c> binds the way it does in the
    /// reference. A sink that only knows names cannot answer, so the default is
    /// false and such a class resolves to <c>Actor</c>.
    /// </summary>
    bool IsWeapon(string className) => false;
}
