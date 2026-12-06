using Cerulion.ZSharp.Runtime;

namespace Cerulion.World.Entities;

/// <summary>
/// Script behavior support for entities. The behavior is the compiled ZScript
/// class of the entity's definition; entities of vanilla and DECORATE definitions
/// have none and pay only one null check per tic.
/// </summary>
public partial class Entity
{
    internal ZBehavior? ScriptBehavior;

    /// <summary>
    /// Creates and initializes the behavior for this entity's definition.
    /// </summary>
    /// <param name="postBeginPlay">
    /// True for a fresh spawn. A restored save keeps the behavior but does not
    /// repeat PostBeginPlay, matching how the engine restores state rather than
    /// replaying spawn logic.
    /// </param>
    internal void InitializeScriptBehavior(bool postBeginPlay)
    {
        if (Definition.ScriptBehavior == null)
            return;

        ZSharpRuntime runtime = World.ArchiveCollection.Definitions.ZScript.Runtime;
        ZBehavior? behavior = runtime.Create(Definition.ScriptBehavior.ClassName, ZEntityRef.From(this));
        if (behavior == null)
            return;

        ScriptBehavior = behavior;

        // Field initializers first, then PostBeginPlay, so a script sees its own
        // defaults in PostBeginPlay.
        behavior.Initialize();

        if (!postBeginPlay)
            return;

        // While a map is populating, PostBeginPlay waits until every thing exists
        // and its per thing data has been applied, which is when ZDoom runs it.
        if (World.EntityManager.DefersScriptPostBeginPlay)
            World.EntityManager.DeferScriptPostBeginPlay(behavior);
        else
            behavior.PostBeginPlay();
    }

    internal void DisposeScriptBehavior()
    {
        ScriptBehavior?.Destroy();
        ScriptBehavior = null;
    }
}
