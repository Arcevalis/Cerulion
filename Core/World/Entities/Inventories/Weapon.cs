using Cerulion.Util;
using Cerulion.World.Entities.Definition;
using Cerulion.World.Entities.Definition.States;
using Cerulion.World.Entities.Players;
using Cerulion.ZSharp.Runtime;
using NLog;
using static Cerulion.Util.Assertion.Assert;

namespace Cerulion.World.Entities.Inventories;

/// <summary>
/// A weapon the player owns. Its animation lives in the player's sprite table, on
/// layer <see cref="PSpriteLayers.Weapon"/> and <see cref="PSpriteLayers.Flash"/>, so
/// the engine's own weapon code and a mod's <c>A_Overlay</c> move the same chains.
/// </summary>
public class Weapon : InventoryItem, ITickable
{
    private static readonly Logger Log = LogManager.GetCurrentClassLogger();

    public readonly Player Owner;

    public readonly EntityDefinition? AmmoDefinition;
    public readonly string AmmoSprite;

    public bool ReadyToFire;
    public bool ReadyState;

    private bool m_tryingToFire;

    /// <summary>
    /// The hidden entity that runs this weapon's script class, or null when the
    /// weapon has none.
    /// </summary>
    private Entity? m_scriptEntity;

    public int KickBack => Definition.Properties.Weapons.DefaultKickBack ? WorldStatic.World.GameInfo.DefKickBack : 
        Definition.Properties.Weapons.KickBack;

    public Weapon(EntityDefinition definition, Player owner, EntityManager entityManager) : base(definition, 1)
    {
        Precondition(definition.IsType(EntityDefinitionType.Weapon), "Trying to create a weapon from a non-weapon type");

        Owner = owner;

        var table = entityManager.World.ArchiveCollection.Definitions.EntityFrameTable;
        AmmoDefinition = WorldStatic.EntityManager.DefinitionComposer.GetByName(definition.Properties.Weapons.AmmoType);
        if (AmmoDefinition != null && AmmoDefinition.States.Labels.TryGetValue(Constants.FrameStates.Spawn, out int frame) && frame < table.Frames.Count)
            AmmoSprite = table.Frames[frame].Sprite + "A0";
        else
            AmmoSprite = string.Empty;
    }

    /// <summary>The weapon's own layer, or null when no weapon is being animated.</summary>
    private PSprite? Sprite => Owner.PSprites.Find(PSpriteLayers.Weapon);

    /// <summary>
    /// The hidden entity that carries this weapon's script class, or null when the
    /// class has no behaviour. It is the actor a script sees as <c>invoker</c> on a
    /// weapon sprite frame, and as <c>self</c> inside the weapon class's own hooks.
    /// </summary>
    /// <remarks>
    /// A weapon is an inventory item, not an entity, so its script class needs one
    /// to own the behaviour. The holder is the same hidden entity a scripted item
    /// uses for its <c>DoEffect</c>: owned by the player, outside the blockmap,
    /// physics and rendering, saved with the player's inventory, and destroyed with
    /// it. Reading this never creates one, because a save restore must not spawn an
    /// entity while the world is still being rebuilt.
    /// </remarks>
    public Entity? ScriptEntity
    {
        get
        {
            if (Definition.ScriptBehavior == null)
                return null;

            if (m_scriptEntity is { IsDisposed: false })
                return m_scriptEntity;

            return m_scriptEntity = Owner.FindInventoryEffect(Definition.Name);
        }
    }

    /// <summary>
    /// The script behaviour of this weapon's class, or null when it has none. The
    /// engine runs the class's hooks and inline state code on the holder entity, so
    /// this is the instance that holds its fields.
    /// </summary>
    public ZBehavior? ScriptBehavior => ScriptEntity?.ScriptBehavior;

    /// <summary>
    /// Creates the hidden entity that runs this weapon's script class. Called when
    /// the weapon is given and once after a load, so a save written before the
    /// holder existed still gets one.
    /// </summary>
    /// <remarks>
    /// Only an owned weapon gets a holder. The player keeps ticking the weapon that
    /// is lowering after it has left the inventory, so creating one from there would
    /// resurrect a holder the removal just destroyed, and nothing would ever destroy
    /// it again: it would tick, run <c>PostBeginPlay</c> a second time and be saved.
    /// </remarks>
    internal void EnsureScriptEntity()
    {
        if (Definition.ScriptBehavior == null || ScriptEntity != null)
            return;

        if (!Owner.Inventory.Weapons.OwnsWeapon(Definition))
            return;

        if (!Owner.AddInventoryEffect(Definition, 1))
            return;

        m_scriptEntity = Owner.FindInventoryEffect(Definition.Name);
        if (m_scriptEntity == null)
            return;

        // A weapon's states are psprite states; its Spawn chain is the pickup
        // sprite. The holder must not tick that chain as if it were an actor state.
        m_scriptEntity.FrameState.SetFrameIndexNoAction(m_scriptEntity, Constants.NullFrameIndex);
    }

    /// <summary>
    /// Destroys the holder, which runs the class's <c>OnDestroy</c> hook. Called
    /// when the weapon leaves the inventory.
    /// </summary>
    internal void DestroyScriptEntity()
    {
        Entity? entity = ScriptEntity;
        m_scriptEntity = null;

        if (entity != null)
            Owner.World.EntityManager.Destroy(entity);
    }

    public void SetFlashState(EntityFrame frame)
    {
        PSprite? flash = Owner.PSprites.GetOrCreate(PSpriteLayers.Flash);
        if (flash == null)
            return;

        Owner.WeaponFlashState = true;
        flash.State.SetState(Owner, frame);
        Owner.WeaponFlashState = false;
    }

    public void RequestFire()
    {
        m_tryingToFire = true;
    }

    public void SetFireState()
    {
        Owner.PSprites.SetState(PSpriteLayers.Weapon, Constants.FrameStates.Fire);
    }

    public void SetFlashState(int offset = 0)
    {
        Owner.WeaponFlashState = true;
        Owner.PSprites.SetState(PSpriteLayers.Flash, Constants.FrameStates.Flash, offset, warn: false);
        Owner.WeaponFlashState = false;
    }

    public void SetReadyState()
    {
        Owner.PSprites.SetState(PSpriteLayers.Weapon, Constants.FrameStates.Ready);
    }

    public void Tick()
    {
        // A script can destroy the holder (TakeInventory on the same name), so the
        // raised weapon puts it back before its states run. A weapon that has left
        // the inventory gets nothing back: it is only still ticking because its
        // lower is playing.
        EnsureScriptEntity();

        ReadyState = false;
        ReadyToFire = false;

        // The table advances each layer with the dispatch context a frame action
        // reads: the definition whose frame runs and the caller that pointed the
        // layer (the weapon layer belongs to the animated weapon).
        if (Sprite is { } sprite)
            Owner.PSprites.TickLayer(sprite);

        Owner.WeaponFlashState = true;

        if (Owner.PSprites.Find(PSpriteLayers.Flash) is { } flash)
        {
            flash.CopyPreviousOffset();
            Owner.PSprites.TickLayer(flash);
        }

        Owner.WeaponFlashState = false;

        if (m_tryingToFire && ReadyToFire)
        {
            SetToFireState();
            ReadyState = false;
            ReadyToFire = false;
        }

        m_tryingToFire = false;
    }

    private void SetToFireState()
    {
        if (!Owner.PSprites.SetState(PSpriteLayers.Weapon, Constants.FrameStates.Fire))
            Log.Warn("Unable to find Fire state for weapon {0}", Definition.Name);
    }

    public override string ToString() => Definition.Name;
}
