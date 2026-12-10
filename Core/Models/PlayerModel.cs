using Cerulion.World.Entities.Players;
using System.Collections.Generic;

namespace Cerulion.Models;

public class PlayerModel : EntityModel
{
    // JSON calls default constructor so the list allocations are in static Create methods
    public static PlayerModel Create()
    {
        return new()
        {
            Inventory = InventoryModel.Create(),
            Cheats = []
        };
    }

    public int Number;
    public double PitchRadians;

    /// <summary>
    /// The entity id of the actor the view was drawn from, or null for the player's
    /// own body. This is the reference's <c>player_t::camera</c>. It cannot be
    /// resolved while the player is restored, because the camera may be created
    /// after the player in the same save, so
    /// <c>Player.ResolveSavedCamera</c> rebinds it once every entity is linked.
    /// </summary>
    public int? Camera;

    /// <summary>
    /// The reference's <c>CF_REVERTPLEASE</c>, saved alongside the camera.
    /// </summary>
    public bool? RevertCamera;

    public int DamageCount;
    public int BonusCount;
    public int ExtraLight;
    public bool IsJumping;
    public int JumpTics;
    public int DeathTics;
    public double ViewHeight;
    public double ViewZ;
    public double DeltaViewHeight;
    public double Bob;
    public double? WeaponBobX;
    public double? WeaponBobY;
    public int? Killer;
    public int? Attacker;
    public int KillCount;
    public int ItemCount;
    public int SecretsFound;
    public string? Weapon;
    public string? PendingWeapon;
    public string? AnimationWeapon;
    public int WeaponSlot;
    public int WeaponSubSlot;
    public InventoryModel Inventory = null!;

    /// <summary>
    /// Every sprite layer, including the weapon and its flash. Their offsets, alpha,
    /// scale and flags are saved here too, so a mod that changed them mid-level gets
    /// the same picture back after a load.
    /// </summary>
    public List<PSpriteModel> PSprites = [];
    public List<int> Cheats = null!;
    public bool AttackDown;
    public PlayerStats PlayerStats;
    public int? AirTicks;
}
