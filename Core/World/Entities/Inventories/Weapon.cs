using Cerulion.Util;
using Cerulion.World.Entities.Definition;
using Cerulion.World.Entities.Definition.States;
using Cerulion.World.Entities.Players;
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
        ReadyState = false;
        ReadyToFire = false;

        Sprite?.State.TickPlayerSprite(Owner);

        Owner.WeaponFlashState = true;

        if (Owner.PSprites.Find(PSpriteLayers.Flash) is { } flash)
        {
            flash.CopyPreviousOffset();
            flash.State.TickPlayerSprite(Owner);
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
