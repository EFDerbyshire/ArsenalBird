using System.Collections.Generic;
using System.Linq;
using Cysharp.Threading.Tasks;
using HarmonyLib;
using UnityEngine;

namespace ArsenalBirdTest;

// New drones for those that were lost, built aboard one after the other, and what a supply crate brings for the drones. Only on the host.
// There are as many spare drones of a kind as the ship has tubes for it, shared by all of those; each new one goes into the tube of the one it replaces.
internal sealed partial class Carrier
{
	private const int Stock = 3 * Tubes; // times a drone can be rearmed before more has to be brought

	private int stock = Stock;
	private readonly Dictionary<string, int> spent = new(); // spare drones used, by kind
	private readonly List<int> lost = new(); // tubes whose drone was lost, in that order
	private int making; // the tube the drone being built is for, or 0
	private float made; // when it is ready
	private readonly List<Drone> dry = new(); // aboard, with no weapons left for them

	private IEnumerable<DroneTube> AllTubes => launchers.SelectMany(l => l.Tubes).Where(t => t != null);
	internal IEnumerable<string> Kits => AllTubes.Select(t => t.kit).Distinct();
	internal int Spares(string kit) => AllTubes.Count(t => t.kit == kit) - spent.GetValueOrDefault(kit);

	/// <summary>Nothing in it, and nobody in the air who comes back to it.</summary>
	private bool Vacant(int number) => TubeOf(number) is { ammo: 0, Leaving: false, Works: true } && Out(number) == null;

	/// <summary>Whether there will be a new drone for this tube with the spares there are now: those lost before it come first.</summary>
	private bool Awaits(int number) => lost.Contains(number) && lost.TakeWhile(n => n != number).Count(n => TubeOf(n)?.kit == TubeOf(number)?.kit) < Spares(TubeOf(number)?.kit);

	// For the log: where and how it was lost.
	private void Tell(Drone drone)
	{
		if (drone.Craft is not { } craft || craft == null) { Plugin.Log.LogInfo($"Drone {drone.Number} lost: nothing left of it"); return; }
		var at = craft.transform.position;
		var near = UnitRegistry.allAircraft.Where(c => c != null && c != craft && c != ship).OrderBy(c => (c.transform.position - at).sqrMagnitude).FirstOrDefault();
		var by = craft.damageCredit == null ? "" : string.Join(", ", craft.damageCredit.OrderByDescending(d => d.Value).Take(3).Select(d => $"{(UnitRegistry.TryGetPersistentUnit(d.Key, out var unit) ? unit.unitName + (unit.GetHQ() == ship.NetworkHQ ? " (own side)" : "") : "unknown")} {d.Value:0}"));
		var since = drone.Number <= Tubes ? Time.timeSinceLevelLoad - bays[drone.Number - 1].Dropped : -1f;
		Plugin.Log.LogInfo($"Drone {drone.Number} ({drone.Kit}) lost at {Time.timeSinceLevelLoad:0.0} s, {since:0.0} s after its cell last let one go, {craft.pilots[0].currentState?.GetType().Name ?? "no pilot"}, order {drone.Duty.Order}: {craft.radarAlt:0} m over the ground, {craft.speed:0} m/s, from her {transform.InverseTransformPoint(at):0}; nearest {(near == null ? "none" : $"{near.unitName} {Markings.Of(near)} at {(near.transform.position - at).magnitude:0.0} m")}; harmed by: {(by == "" ? "nobody" : by)}");
	}

	private void Lose(Drone drone)
	{
		Tell(drone);
		waiting.Remove(drone.Number);
		if (Vacant(drone.Number)) lost.Add(drone.Number);
		Say($"Drone {drone.Number} lost{(!lost.Contains(drone.Number) ? "" : Awaits(drone.Number) ? ", to be replaced" : ", no spares left")}");
	}

	private void Replace()
	{
		lost.RemoveAll(n => !Vacant(n)); // the launcher is gone, or a drone without a tube of its own has moved in
		if (making > 0)
		{
			var tube = TubeOf(making);
			var fits = Vacant(making);
			if (fits && Time.timeSinceLevelLoad < made) return;
			making = 0;
			if (fits) Stand(tube, "replaced");
			else spent[tube.kit]--;
		}
		making = lost.FirstOrDefault(Awaits);
		if (making == 0) return;
		lost.Remove(making);
		made = Time.timeSinceLevelLoad + Plugin.ReplaceSeconds.Value;
		var kit = TubeOf(making).kit;
		spent[kit] = spent.GetValueOrDefault(kit) + 1;
		ship.RequestRearm();
	}

	/// <summary>A drone stands in its tube again, and leaves at once if it has an order.</summary>
	private void Stand(DroneTube tube, string how)
	{
		var number = NumberOf(tube);
		tube.ammo = 1;
		tube.Station.AccountAmmo();
		tube.Station.Updated();
		ship.SendRpcSyncAmmoCount(tube.Station.Number);
		if (WillLaunch(number)) Fire(tube);
		else
		{
			waiting.Remove(number);
			Say($"Drone {number} {how} and ready to launch");
		}
	}

	private void Reload(Drone drone)
	{
		stock--;
		rearming.Add((drone, Time.timeSinceLevelLoad + Plugin.RearmSeconds.Value));
		Repeat(drone);
		ship.RequestRearm();
	}

	private void ReloadDry()
	{
		for (; dry.Count > 0 && stock > 0; dry.RemoveAt(0)) Reload(dry[0]);
	}

	// ---- supplies

	/// <summary>Everything at once, for mods that refill weapons without a supply crate.</summary>
	internal void Restock()
	{
		stock = Stock;
		spent.Clear();
		if (making > 0) spent[TubeOf(making).kit] = 1; // that one is in work, not in store
		ReloadDry();
	}

	/// <summary>What a crate, or a supply ship, still holds after the ship's own weapons: first spare drones, then weapons for drones. By weight and price, as the game does it for all other ammunition.</summary>
	internal void Supply(Rearmer from)
	{
		if (!AllTubes.Any()) return;
		var player = ship.Player;
		float room = from.Capacity, money = player != null ? player.Allocation : float.MaxValue, paid = 0f;
		bool heavy = false, dear = false;

		int Take(int missing, float mass, float cost)
		{
			if (missing <= 0) return 0;
			var fits = Mathf.FloorToInt(Mathf.Clamp(room / mass, 0f, missing));
			var affordable = Mathf.FloorToInt(Mathf.Clamp(money / Mathf.Max(cost, 0.0001f), 0f, missing));
			heavy |= fits < missing;
			dear |= affordable < missing;
			var taken = Mathf.Min(fits, affordable);
			(room, money, paid) = (room - taken * mass, money - taken * cost, paid + taken * cost);
			return taken;
		}

		var drones = 0;
		foreach (var kit in Kits.ToList())
		{
			var taken = Take(spent.GetValueOrDefault(kit), Model(kit).mass + LoadOf(kit).Mass, Cargo(kit).info.costPerRound);
			if (taken > 0) spent[kit] -= taken;
			drones += taken;
		}
		// Weapons for drones aren't kept apart by kind: they weigh and cost what those of all its tubes do on average.
		var loads = Take(Stock - stock, AllTubes.Average(t => LoadOf(t.kit).Mass), AllTubes.Average(t => LoadOf(t.kit).Cost));
		stock += loads;

		if (drones + loads > 0)
		{
			if (player != null) player.AddAllocation(-paid);
			if (from.ownerPlayer != null && from.ownerPlayer != player) from.attachedUnit.NetworkHQ.ReportSupplyAction(from.ownerPlayer, ship, paid);
			from.attachedUnit.RpcUpdateRearmerCapacity(room);
			Say($"Supplied: {drones} spare drone{(drones == 1 ? "" : "s")}, {loads} drone reload{(loads == 1 ? "" : "s")} - cost: {UnitConverter.ValueReading(paid)}");
		}
		else if (dear) Say("Insufficient funds for drone supplies");
		var left = room / from.GetMaxCapacity();
		if (from.singleUse && ((heavy && left < 0.5f) || left < 0.01f)) from.EmptyDisable().Forget();
		ReloadDry();

		// The game takes a drone in the air for a missing round and would go on asking for supplies, and it knows nothing of the spares.
		var full = stock == Stock && spent.Values.All(n => n <= 0) && ship.weaponStations.All(s => s.Weapons[0] is DroneTube || s.GetAmmoTotal() == s.FullAmmo);
		if (ship.HasRequestedRearm == !full) return;
		// Not RequestRearm: that starts a second search beside the one that has just brought us here.
		ship.HasRequestedRearm = !full;
		if (full) ship.NetworkHQ.RearmMissionController.DeregisterNeedsRearm(ship);
		else ship.NetworkHQ.RearmMissionController.RegisterNeedsRearm(ship);
	}

	private static (float Mass, float Cost) LoadOf(string kit)
	{
		var mounts = Cargo(kit).loadout.mounts.Where(m => m.WeaponMount != null).Select(m => m.WeaponMount).ToList();
		return (mounts.Sum(m => m.ammo * m.info.massPerRound), mounts.Sum(m => m.ammo * m.info.costPerRound));
	}
}

// The game leaves the tubes alone, because their "round" weighs nothing (Arsenal.cs): it would fill those whose drones are only out.
[HarmonyPatch(typeof(Rearmer), nameof(Rearmer.ProcessRearmRequest))]
internal static class SupplyPatch
{
	private static void Postfix(Rearmer __instance, Unit unitToRearm)
	{
		if (unitToRearm.TryGetComponent<Carrier>(out var carrier)) carrier.Supply(__instance);
	}
}
