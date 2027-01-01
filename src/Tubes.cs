using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ArsenalBirdTest;

// One launch tube, as the game's weapon menu sees it: one round, that comes back once a drone has been rearmed inside. Carrier.cs does the launching.
internal sealed class DroneTube : Weapon
{
	public string kit; // the game's own mount this drone and its load come from
	public int number; // in its launcher, from 0

	private Carrier carrier;
	internal Launcher Launcher { get; private set; }
	internal WeaponStation Station => weaponStation;
	internal bool Leaving;

	internal bool CanFire => ammo > 0 && !Leaving && carrier != null && Works;
	internal bool Works => hardpoint == null || !Ship.Gone(hardpoint.part);

	public override void AttachToHardpoint(Aircraft aircraft, Hardpoint hardpoint, WeaponMount weaponMount)
	{
		base.AttachToHardpoint(aircraft, hardpoint, weaponMount);
		if (aircraft.TryGetComponent(out carrier)) Launcher = carrier.Fit(this, hardpoint.transform.name);
	}

	public override void Fire(Unit owner, Unit target, Vector3 inheritedVelocity, WeaponStation weaponStation, GlobalPosition aimpoint)
	{
		if (!CanFire) return;
		ammo = 0;
		Leaving = true;
		var ship = (Aircraft)owner;
		if (ship.IsServer)
		{
			ship.RpcLaunchMissile(weaponStation.Number, target, aimpoint);
			carrier.TellLeaves(this);
		}
		else if (ship.HasAuthority) ship.CmdLaunchMissile(weaponStation.Number, target, aimpoint);
	}

	// Not by a supply crate (Spares.cs): by a mod that refills whatever is empty. The new drones are then built as always.
	public override void Rearm(int ammoToRearm, WeaponStation weaponStation)
	{
		if (carrier != null) carrier.Restock();
	}

	public override void SetAmmoLevel(float ratio) => ammo = Mathf.RoundToInt(ratio);

	public override int GetAmmoLoaded() => ammo;

	public override int GetAmmoTotal() => ammo;
}

// "Recall drones" in the ship's radial menu. For the player who sails her.
internal sealed class Recall : MenuAction
{
	public static Recall Make() => New<Recall>("arsenalbird_recall", "Recall Drones", "recall-icon.png");

	public override bool Allowed(Aircraft aircraft) => Ship.Is(aircraft) && (aircraft.IsServer || aircraft.HasAuthority);

	public override void Trigger(Aircraft aircraft) => aircraft.GetComponent<Carrier>().Recall();
}
