using System;
using System.Collections.Generic;
using System.Globalization;
using Cerulion.World.Entities.Definition;
using Cerulion.World.Entities.Definition.States;
using Cerulion.World.Entities.Inventories;
using NLog;

namespace Cerulion.World.Entities.Players;

/// <summary>
/// The player's sprite layers, ordered by id. Layer 1 is the weapon and 1000 its
/// flash, which the engine creates and ticks itself; every other layer is a mod's
/// overlay, created with <c>A_Overlay</c> and drawn over the weapon.
/// </summary>
/// <remarks>
/// The table owns the animation of every layer. The weapon and the flash no longer
/// carry a frame state of their own, so <c>A_Overlay(PSP_WEAPON, "Fire")</c> moves
/// the same chain the engine's own weapon code advances. Layer 1's offset is the
/// player's weapon offset, because that is the value the HUD interpolates and the
/// raise/lower actions already move.
/// </remarks>
public sealed class PSpriteTable
{
    private static readonly Logger Log = LogManager.GetCurrentClassLogger();

    private readonly Player m_player;
    private readonly SortedDictionary<int, PSprite> m_layers = new();
    private readonly List<PSprite> m_tickScratch = [];

    /// <summary>
    /// How deep a state set is already dispatching frame actions. Setting a frame runs
    /// that frame's action, and an action may call <c>A_Overlay</c> again, so a state
    /// that re-points its own layer at itself would recurse until the process dies.
    /// Past this depth the frame is set without running its action, which ends the
    /// cycle; the layer still ends up on the state the mod asked for.
    /// </summary>
    private const int MaxNestedStateSets = 8;

    private int m_stateSetDepth;

    public PSpriteTable(Player player)
    {
        m_player = player;
    }

    public int Count => m_layers.Count;

    /// <summary>Every layer, in ascending id order, which is the draw order.</summary>
    public SortedDictionary<int, PSprite>.ValueCollection Layers => m_layers.Values;

    public PSprite? Find(int layer) => m_layers.TryGetValue(layer, out PSprite? sprite) ? sprite : null;

    /// <summary>
    /// The layer, created when it does not exist yet. A weapon or flash layer needs
    /// an animation weapon to belong to; without one there is nothing to create.
    /// </summary>
    public PSprite? GetOrCreate(int layer) => GetOrCreate(layer, CallerFor(layer));

    /// <summary>
    /// The layer, created with an explicit caller. <c>A_Overlay</c> passes the state
    /// owner of the call, which is the reference's rule even for the weapon layer: a
    /// player state that sets layer 1 owns it with the pawn, not the weapon.
    /// </summary>
    private PSprite? GetOrCreate(int layer, Weapon? caller)
    {
        if (m_layers.TryGetValue(layer, out PSprite? existing))
            return existing;

        EntityDefinition? definition = LayerDefinition(layer);
        if (definition == null)
            return null;

        FrameStateOptions options = layer == PSpriteLayers.Weapon
            ? FrameStateOptions.PlayerSprite
            : FrameStateOptions.None;

        PSprite sprite = new(layer, m_player, definition, new FrameState(options))
        {
            Caller = caller
        };
        m_layers[layer] = sprite;
        return sprite;
    }

    public void Remove(int layer) => m_layers.Remove(layer);

    /// <summary>
    /// Moves a layer to a state label. The label may carry the reference's
    /// <c>"Label+2"</c> offset, which is added to <paramref name="offset"/>.
    /// </summary>
    /// <remarks>
    /// This is the engine's own entry point, so a new layer starts under
    /// <see cref="CallerFor"/>; <c>A_Overlay</c> goes through
    /// <see cref="Overlay"/> and stamps the state owner of the call instead.
    /// </remarks>
    public bool SetState(int layer, string label, int offset = 0, bool warn = true) =>
        SetState(layer, label, offset, warn, CallerFor(layer));

    private bool SetState(int layer, string label, int offset, bool warn, Weapon? caller)
    {
        // Resolve first: a label that does not exist must not leave an empty layer
        // behind, or a later nooverride call would be refused by the layer it made.
        if (!TryFindFrame(layer, label, out EntityDefinition? definition, out int frameIndex))
        {
            if (warn)
            {
                Log.Warn("Unable to find state label {0} for player sprite layer {1} of {2}", label, layer,
                    definition?.Name ?? m_player.Definition.Name);
            }

            return false;
        }

        PSprite? sprite = GetOrCreate(layer, caller);
        if (sprite == null)
            return false;

        sprite.Definition = definition;

        // The caller is the state owner of the call that moved the layer, which is
        // what the reference stamps as DPSprite.Caller: the weapon for a weapon
        // state, the player pawn (null here) for the player's own state. The class
        // whose block runs is the definition the label resolved to, not this.
        sprite.Caller = caller;
        int target = frameIndex + offset;

        if (m_stateSetDepth >= MaxNestedStateSets)
        {
            Log.Warn("A sprite layer re-pointed itself too often while setting state {0}; the frame action is skipped",
                label);
            sprite.State.SetFrameIndexNoAction(m_player, target);
            return true;
        }

        // Setting a frame runs its action, and the action reads the definition the
        // frame belongs to and the caller it was pointed by.
        EntityDefinition? previousDefinition = m_player.StateDefinition;
        Weapon? previousCaller = m_player.StateCallerWeapon;
        m_player.StateDefinition = definition;
        m_player.StateCallerWeapon = sprite.Caller;

        m_stateSetDepth++;
        try
        {
            sprite.State.SetFrameIndex(m_player, target);
        }
        finally
        {
            m_stateSetDepth--;
            m_player.StateDefinition = previousDefinition;
            m_player.StateCallerWeapon = previousCaller;
        }

        return true;
    }

    /// <summary>
    /// Points a layer at a frame that came from the vanilla frame map. DEHACKED and
    /// the save game resolve frames by index, not by label.
    /// </summary>
    public void SetFrame(int layer, EntityFrame frame)
    {
        PSprite? sprite = GetOrCreate(layer);
        if (sprite == null)
            return;

        sprite.Caller = CallerFor(layer);

        EntityDefinition? previousDefinition = m_player.StateDefinition;
        Weapon? previousCaller = m_player.StateCallerWeapon;
        m_player.StateDefinition = sprite.Definition;
        m_player.StateCallerWeapon = sprite.Caller;

        try
        {
            sprite.State.SetState(m_player, frame);
        }
        finally
        {
            m_player.StateDefinition = previousDefinition;
            m_player.StateCallerWeapon = previousCaller;
        }
    }

    /// <summary>Empties a layer, which stops it drawing anything.</summary>
    public void SetNullState(int layer)
    {
        PSprite? sprite = Find(layer);
        if (sprite == null)
            return;

        FrameStateOptions options = layer == PSpriteLayers.Weapon
            ? FrameStateOptions.PlayerSprite
            : FrameStateOptions.None;

        sprite.State = new FrameState(options);
    }

    /// <summary>
    /// <c>A_Overlay</c>: creates or re-points a layer. A layer that already exists is
    /// left alone when <paramref name="noOverride"/> is set, which is how a mod adds an
    /// effect without replacing one a weapon already uses. An empty label allocates the
    /// layer without a state, as the reference's default <c>null</c> state does.
    /// </summary>
    public bool Overlay(int layer, string label, bool noOverride)
    {
        if (layer == 0)
            layer = PSpriteLayers.Weapon;

        if (noOverride && m_layers.ContainsKey(layer))
            return false;

        // The caller is the state owner of the state that ran A_Overlay, not the
        // animated weapon: the reference hands the action's stateowner to
        // P_CreatePsprite even for the weapon layer, so a player state owns layer 1
        // with the pawn.
        Weapon? caller = m_player.StateCallerWeapon;

        if (string.IsNullOrEmpty(label))
            return GetOrCreate(layer, caller) != null;

        return SetState(layer, label, 0, true, caller);
    }

    /// <summary><c>A_OverlayOffset</c>, and <c>A_WeaponOffset</c> for layer 1.</summary>
    public void Offset(int layer, double x, double y, int flags)
    {
        if (layer == 0)
            layer = PSpriteLayers.Weapon;

        if ((flags & PSpriteOffsetFlags.KeepX) != 0 && (flags & PSpriteOffsetFlags.KeepY) != 0)
            return;

        PSprite? sprite = Find(layer);
        if (sprite == null)
            return;

        bool add = (flags & PSpriteOffsetFlags.Add) != 0;

        if ((flags & PSpriteOffsetFlags.KeepX) == 0)
            sprite.X = add ? sprite.X + x : x;

        if ((flags & PSpriteOffsetFlags.KeepY) == 0)
            sprite.Y = add ? sprite.Y + y : y;

        if ((flags & (PSpriteOffsetFlags.Add | PSpriteOffsetFlags.Interpolate)) == 0)
            sprite.ResetInterpolation();
    }

    /// <summary><c>A_OverlayScale</c>: a zero <paramref name="y"/> copies <paramref name="x"/>.</summary>
    public void ScaleBy(int layer, double x, double y, int flags)
    {
        if (layer == 0)
            layer = PSpriteLayers.Weapon;

        if ((flags & PSpriteOffsetFlags.KeepX) != 0 && (flags & PSpriteOffsetFlags.KeepY) != 0)
            return;

        PSprite? sprite = Find(layer);
        if (sprite == null)
            return;

        if ((flags & PSpriteOffsetFlags.ZeroY) == 0 && y == 0.0)
            y = x;

        bool add = (flags & PSpriteOffsetFlags.Add) != 0;

        double scaleX = (flags & PSpriteOffsetFlags.KeepX) != 0
            ? sprite.Scale.X
            : add ? sprite.Scale.X + x : x;

        double scaleY = (flags & PSpriteOffsetFlags.KeepY) != 0
            ? sprite.Scale.Y
            : add ? sprite.Scale.Y + y : y;

        sprite.Scale = (scaleX, scaleY);
    }

    /// <summary><c>A_OverlayAlpha</c>: the value is clamped to 0..1 as the reference does.</summary>
    public void SetAlpha(int layer, double alpha)
    {
        if (layer == 0)
            layer = PSpriteLayers.Weapon;

        PSprite? sprite = Find(layer);
        if (sprite == null)
            return;

        sprite.Alpha = System.Math.Clamp(alpha, 0.0, 1.0);
    }

    /// <summary><c>A_OverlayFlags</c>.</summary>
    public void SetFlags(int layer, int flags, bool set)
    {
        if (layer == 0)
            layer = PSpriteLayers.Weapon;

        PSprite? sprite = Find(layer);
        if (sprite == null)
            return;

        sprite.Flags = set ? sprite.Flags | flags : sprite.Flags & ~flags;
    }

    /// <summary>
    /// <c>A_ClearOverlays</c>: removes the layers in the range and returns how many
    /// went. A range of 0..0 means "everything", and <paramref name="safety"/> keeps
    /// the layers the engine owns plus the targeter range.
    /// </summary>
    public int Clear(int start, int stop, bool safety)
    {
        if (start == 0 && stop == 0)
        {
            start = int.MinValue;
            stop = safety ? PSpriteLayers.TargetCenter - 1 : int.MaxValue;
        }

        List<int>? remove = null;
        int count = 0;

        foreach (PSprite sprite in m_layers.Values)
        {
            int id = sprite.Id;

            if (id < start || id == 0)
                continue;

            if (id > stop)
                break;

            if (safety)
            {
                if (id >= PSpriteLayers.TargetCenter)
                    break;

                if (id is PSpriteLayers.StrifeHands or PSpriteLayers.Weapon or PSpriteLayers.Flash)
                    continue;
            }

            (remove ??= []).Add(id);
            count++;
        }

        if (remove != null)
        {
            foreach (int id in remove)
                m_layers.Remove(id);
        }

        return count;
    }

    /// <summary>
    /// Advances every layer the engine does not tick itself, in id order. Layer 1 and
    /// 1000 are advanced by <see cref="Weapon.Tick"/>, because a weapon's fire logic
    /// runs between the two.
    /// </summary>
    public void TickOverlays()
    {
        m_tickScratch.Clear();

        foreach (PSprite sprite in m_layers.Values)
        {
            if (sprite.Id is PSpriteLayers.Weapon or PSpriteLayers.Flash)
                continue;

            m_tickScratch.Add(sprite);
        }

        for (int i = 0; i < m_tickScratch.Count; i++)
        {
            PSprite sprite = m_tickScratch[i];

            // A state block can clear its own layer or another one, so the entry has
            // to be checked before it is advanced.
            if (!m_layers.ContainsKey(sprite.Id))
                continue;

            sprite.CopyPreviousOffset();
            TickLayer(sprite);
        }
    }

    /// <summary>
    /// Advances one layer's state chain with the dispatch context a frame action
    /// reads: the definition whose frame is running, and the caller that pointed the
    /// layer (null for the player's own states). Every entry into a layer's chain
    /// goes through here or through <see cref="SetState"/>, so a block always sees
    /// the right <c>self</c> and <c>invoker</c>.
    /// </summary>
    internal void TickLayer(PSprite sprite)
    {
        EntityDefinition? previousDefinition = m_player.StateDefinition;
        Weapon? previousCaller = m_player.StateCallerWeapon;
        m_player.StateDefinition = sprite.Definition;
        m_player.StateCallerWeapon = sprite.Caller;

        try
        {
            sprite.State.TickPlayerSprite(m_player);
        }
        finally
        {
            m_player.StateDefinition = previousDefinition;
            m_player.StateCallerWeapon = previousCaller;
        }
    }

    /// <summary>
    /// Forgets a weapon as the caller of every layer that pointed at it. A removed
    /// weapon is destroyed in the reference and its <c>DPSprite.Caller</c> pointer
    /// clears with it, so its layers keep animating but no longer run a block that
    /// needs a holder. A null <paramref name="weapon"/> clears every layer, which is
    /// what a cleared inventory needs.
    /// </summary>
    internal void ClearCaller(Weapon? weapon)
    {
        foreach (PSprite sprite in m_layers.Values)
        {
            if (weapon == null || ReferenceEquals(sprite.Caller, weapon))
                sprite.Caller = null;
        }
    }

    /// <summary>
    /// The state owner a new layer starts under: the animated weapon for the weapon
    /// and its flash, and the caller of the state running right now for every other
    /// layer, which is what <c>A_Overlay</c> was called from.
    /// </summary>
    private Weapon? CallerFor(int layer) =>
        layer is PSpriteLayers.Weapon or PSpriteLayers.Flash ? AnimatedWeapon : m_player.StateCallerWeapon;

    private EntityDefinition? LayerDefinition(int layer) => layer switch
    {
        PSpriteLayers.Weapon or PSpriteLayers.Flash => AnimatedWeapon?.Definition,
        _ => m_player.Definition
    };

    /// <summary>
    /// The weapon whose states the sprite layers belong to. The animated weapon is the
    /// one the HUD draws and the one whose states are running; the ready weapon is the
    /// fallback while nothing is animating, which is also when the raise starts.
    /// </summary>
    private Weapon? AnimatedWeapon => m_player.AnimationWeapon ?? m_player.Weapon;

    /// <summary>
    /// The frame a label names. The weapon and flash layers only ever resolve against
    /// the weapon. Any other layer resolves against the class the <c>A_Overlay</c>
    /// call is written in: the weapon whose state is running, else the player's own
    /// class. The animated weapon is the last fallback, so a weapon-only label stays
    /// reachable from a player state. A label both classes define (such as
    /// <c>Spawn</c>) therefore means the caller's.
    /// </summary>
    private bool TryFindFrame(int layer, string label, out EntityDefinition? definition, out int frameIndex)
    {
        string name = ParseLabel(label, out int offset);

        if (name.Length == 0)
        {
            definition = null;
            frameIndex = -1;
            return false;
        }

        if (layer is PSpriteLayers.Weapon or PSpriteLayers.Flash)
            return TryFindFrame(AnimatedWeapon?.Definition, name, offset, out definition, out frameIndex);

        Weapon? caller = m_player.StateCallerWeapon;
        if (caller?.Definition is { } callerDefinition &&
            TryFindFrame(callerDefinition, name, offset, out definition, out frameIndex))
        {
            return true;
        }

        if (TryFindFrame(m_player.Definition, name, offset, out definition, out frameIndex))
            return true;

        return TryFindFrame(AnimatedWeapon?.Definition, name, offset, out definition, out frameIndex);
    }

    private static bool TryFindFrame(EntityDefinition? definition, string name, int offset,
        out EntityDefinition? found, out int frameIndex)
    {
        found = definition;
        frameIndex = -1;

        if (definition == null || !definition.States.Labels.TryGetValue(name, out int start))
            return false;

        int index = start + offset;
        if (index < 0 || index >= WorldStatic.Frames.Count)
            return false;

        frameIndex = index;
        return true;
    }

    /// <summary>
    /// Splits the reference's <c>statelabel</c> syntax: a trailing <c>+N</c> or
    /// <c>-N</c> is an offset from the label, not part of its name.
    /// </summary>
    private static string ParseLabel(string label, out int offset)
    {
        offset = 0;

        for (int i = label.Length - 1; i > 0; i--)
        {
            if (label[i] != '+' && label[i] != '-')
                continue;

            if (!int.TryParse(label.AsSpan(i + 1), NumberStyles.None, CultureInfo.InvariantCulture, out int value))
                break;

            offset = label[i] == '-' ? -value : value;
            return label[..i];
        }

        return label;
    }
}
