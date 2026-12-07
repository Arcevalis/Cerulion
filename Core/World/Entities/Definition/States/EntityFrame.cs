using System;
using System.Collections.Generic;
using Cerulion.Resources.Definitions.Decorate.States;
using Cerulion.Util;
using static Cerulion.Util.Assertion.Assert;
using static Cerulion.World.Entities.Definition.States.EntityActionFunctions;

namespace Cerulion.World.Entities.Definition.States;

public class EntityFrame
{
    public string VanillaActorName;
    public string Sprite;
    public int SpriteIndex;
    public string OriginalSprite;
    public int Frame;
    public int Ticks;
    public bool IsInvisible;
    public EntityFrameProperties Properties;

    /// <summary>
    /// The action this frame runs, by the name the definition wrote. It is kept even
    /// when the action has no zero argument implementation, so an action that is
    /// only dispatched through <see cref="FrameActionFunction"/> can be resolved and
    /// reported by name.
    /// </summary>
    public string ActionName { get; private set; }

    /// <summary>
    /// The action this frame runs. Setting it re-resolves
    /// <see cref="FrameActionFunction"/>, because the two must describe the same
    /// action: DEHACKED replaces the action on an existing frame, and a stale argument
    /// taking delegate would otherwise win at dispatch and ignore the patch.
    /// </summary>
    public ActionFunction? ActionFunction
    {
        get => m_actionFunction;
        set
        {
            m_actionFunction = value;
            ActionName = value?.Method.Name ?? string.Empty;
            FrameActionFunction = FindWithArguments(ActionName);
        }
    }

    /// <summary>
    /// The argument taking implementation of the same action, when it has one. It is
    /// set only by <see cref="EntityActionFunctions.FindWithArguments"/>, so every
    /// action written before that existed is untouched.
    /// </summary>
    public FrameActionFunction? FrameActionFunction;
    public int NextFrameIndex;
    public ActorStateBranch BranchType;

    public int DehackedMisc1;
    public int DehackedMisc2;
    public int DehackedArgs1;
    public int DehackedArgs2;
    public int DehackedArgs3;
    public int DehackedArgs4;
    public int DehackedArgs5;
    public int DehackedArgs6;
    public int DehackedArgs7;
    public int DehackedArgs8;
    public int MasterFrameIndex;
    public int VanillaIndex;
    public FrameArgs Args = FrameArgs.Default;
    public EntityFrame NextFrame => m_table.Frames[NextFrameIndex];
    public bool IsNullFrame => MasterFrameIndex == Constants.NullFrameIndex;
    public readonly bool IsSlowTickChase;
    public readonly bool IsSlowTickLook;
    public readonly bool IsSlowTickTracer;

    private readonly EntityFrameTable m_table;

    private ActionFunction? m_actionFunction;

    public EntityFrame(EntityFrameTable table, string sprite, int frame, int ticks, in EntityFrameProperties properties,
        ActionFunction? actionFunction, int nextFrameIndex, string vanillaActorName, IList<object>? frameArgs = null,
        string? actionName = null)
    {
        Precondition(nextFrameIndex >= 0, "Cannot have a negative 'next frame index' for an entity frame");
        m_table = table;
        VanillaActorName = vanillaActorName;
        Sprite = sprite;
        OriginalSprite = sprite;
        Frame = frame;
        Ticks = ticks;
        Properties = properties;

        // The name is authoritative. An action that has only an argument taking
        // implementation has no zero argument delegate, and resolving through the
        // delegate would lose it.
        ActionName = actionName ?? actionFunction?.Method.Name ?? string.Empty;
        m_actionFunction = actionFunction;
        FrameActionFunction = FindWithArguments(ActionName);
        NextFrameIndex = nextFrameIndex;
        BranchType = ActorStateBranch.None;

        if (frameArgs != null)
            Args = new FrameArgs(frameArgs);

        IsSlowTickChase = ActionFunction == EntityActionFunctions.A_Chase || ActionFunction == EntityActionFunctions.A_VileChase ||
            ActionFunction == EntityActionFunctions.A_HealChase;
        IsSlowTickLook = ActionFunction == EntityActionFunctions.A_Look;
        IsSlowTickTracer = ActionFunction == EntityActionFunctions.A_Tracer || ActionFunction == EntityActionFunctions.A_SeekTracer;

        CheckSetInvisible();
    }

    public void SetSprite(string sprite)
    {
        Sprite = sprite;
        SpriteIndex = m_table.GetSpriteIndex(sprite);
        CheckSetInvisible();
    }

    public override string ToString() => $"{Sprite} {Frame} {Ticks} action={ActionString} flow={BranchType} next={NextFrameIndex}]";

    private string ActionString =>
        ActionFunction == null ? "none" : ActionFunction.Method.Name;

    private void CheckSetInvisible() =>
        IsInvisible = Sprite.Equals(Constants.InvisibleSprite, StringComparison.OrdinalIgnoreCase);
}
