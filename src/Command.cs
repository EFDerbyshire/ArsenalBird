using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ArsenalBirdTest;

internal enum Berth { None, Broken, Ready, Leaving, Out, Rearming, Building, Waits, Dry, Lost } // Building: a new drone for it; Waits: its turn for one comes later

// The captain's orders. A drone has the number of the tube it left: 1 to 20 in the starboard wing next to her middle, 21 to 40 the same to port, 41 to 60 further out to starboard, 61 to 80 to port. Decided on the host, like all else about the drones; a guest's orders come to it through Remote.cs.
internal sealed partial class Carrier
{
	internal const int Tubes = 4 * Each;
	private const float Dawdles = 1.5f, Patience = 45f, RunsDry = 15f; // s without anything to shoot at before it goes back to circling; without a sign of its target; without weapons before it comes home

	internal readonly SortedSet<int> Picked = new();
	internal bool Again = true; // drones go on with their orders after rearming
	private readonly Dictionary<int, Duty> waiting = new(); // orders for drones that are still, or first come back, inside

	internal IReadOnlyList<Drone> Flying => flying;
	internal int Loads => stock;
	internal IReadOnlyList<Bay> Bays => bays;

	/// <summary>The drone of an Carrier on this machine that this aircraft is.</summary>
	internal static Drone Of(Aircraft craft)
	{
		foreach (var carrier in all)
			foreach (var drone in carrier.flying)
				if (ReferenceEquals(drone.Craft, craft)) return carrier.ship == null || carrier.ship.disabled ? null : drone;
		return null;
	}

	private static readonly List<Carrier> all = new();
	private void OnEnable() => all.Add(this);
	private void OnDisable() => all.Remove(this);

	// ---- numbers

	internal DroneTube TubeOf(int number) => number is < 1 or > Tubes ? null : launchers[(number - 1) / Each].Tubes[(number - 1) % Each];

	internal int NumberOf(DroneTube tube) => Each * System.Array.IndexOf(launchers, tube.Launcher) + tube.number + 1;

	internal static readonly string[] Places = { "INNER STBD", "INNER PORT", "MID STBD", "MID PORT" }; // as in launchers

	/// <summary>The launcher a drone belongs to, and its kind, as the drone panel calls them.</summary>
	internal string Place(int number) => Places.ElementAtOrDefault(System.Array.IndexOf(launchers, Out(number)?.From ?? TubeOf(number)?.Launcher));
	internal string Sort(int number) => Arsenal.Tag(Out(number)?.Kit ?? TubeOf(number)?.kit);

	internal Drone Out(int number) => flying.FirstOrDefault(d => d.Number == number);

	private bool Taken(int number) => Out(number) != null || rearming.Any(r => r.Drone.Number == number);

	/// <summary>Something (a mission's script) has filled a tube whose drone is still about: that one gets a number of its own.</summary>
	private void MakeWay(int number)
	{
		var drone = Out(number) ?? rearming.Select(r => r.Drone).FirstOrDefault(d => d.Number == number);
		if (drone == null) return;
		var free = Tubes + 1;
		while (Taken(free)) free++;
		Renumber(drone, free);
	}

	private void Renumber(Drone drone, int number)
	{
		if (drone.Number == number) return;
		if (waiting.Remove(drone.Number, out var duty)) waiting[number] = duty;
		if (Picked.Remove(drone.Number)) Picked.Add(number);
		foreach (var its in flying.Select(d => d.Duty).Concat(waiting.Values).SelectMany(d => new[] { d, d.After }))
			if (its != null && its.Lead == drone.Number) its.Lead = number; // its escorts
		drone.Number = number;
		if (drone.Craft != null) Markings.Put(drone.Craft, number);
	}

	/// <summary>Its own tube, or else one that nobody comes back to.</summary>
	private DroneTube Room(Drone drone)
	{
		bool Fits(DroneTube tube) => tube != null && tube.Launcher == drone.From && tube.kit == drone.Kit && tube.ammo == 0 && !tube.Leaving && tube.Works;
		if (TubeOf(drone.Number) is { } own && Fits(own)) return own;
		for (var number = 1; number <= Tubes; number++)
			if (Fits(TubeOf(number)) && !Taken(number) && number != making && dry.All(d => d.Number != number)) return TubeOf(number);
		return null;
	}

	/// <summary>What has become of a tube's drone, and for one that is being rearmed or built the seconds left.</summary>
	internal Berth At(int number, out float left)
	{
		left = 0f;
		if (Out(number) != null) return Berth.Out;
		if (Guest) return AsTold(number, out left);
		var tube = TubeOf(number);
		if (tube == null) return Berth.None;
		if (tube.Leaving) return Berth.Leaving;
		if (!tube.Works) return Berth.Broken;
		if (tube.ammo > 0) return Berth.Ready;
		foreach (var (drone, at) in rearming)
			if (drone.Number == number)
			{
				left = Mathf.Max(at - Time.timeSinceLevelLoad, 0f);
				return Berth.Rearming;
			}
		if (number == making)
		{
			left = Mathf.Max(made - Time.timeSinceLevelLoad, 0f);
			return Berth.Building;
		}
		return dry.Any(d => d.Number == number) ? Berth.Dry : Awaits(number) ? Berth.Waits : Berth.Lost;
	}

	/// <summary>Whether it is to be seen in its cell. Only the host and her captain know all of it; the others see whether it can be launched.</summary>
	internal bool Inside(int number) => At(number, out _) switch
	{
		Berth.Ready or Berth.Leaving or Berth.Rearming or Berth.Dry => true,
		Berth.None => TubeOf(number) is { ammo: > 0 },
		_ => false
	};

	internal bool MayPick(int number) => At(number, out _) is Berth.Ready or Berth.Leaving or Berth.Out or Berth.Rearming or Berth.Building or Berth.Waits;

	internal void Pick(int number)
	{
		if (!Picked.Remove(number) && MayPick(number)) Picked.Add(number);
	}

	// ---- orders

	/// <summary>An order for these, or for all that are picked. Returns those that can't: they carry nothing for it, or would escort themselves.</summary>
	internal List<int> Give(Duty duty, List<int> whom = null)
	{
		var unfit = new List<int>();
		foreach (var number in whom ?? Picked.ToList())
		{
			var its = duty.Copy();
			var where = At(number, out _);
			var drone = Out(number) ?? rearming.Select(r => r.Drone).FirstOrDefault(d => d.Number == number);
			if (duty.Order is Order.Attack or Order.Hunt && Guards(drone?.Kit ?? TubeOf(number)?.kit)) { unfit.Add(number); continue; }
			if (duty.Order == Order.Attack)
			{
				its.Targets.RemoveAll(t => !Carries(drone?.Kit ?? TubeOf(number)?.kit).Any(w => Prey.Suits(w, t)));
				if (its.Targets.Count == 0) { unfit.Add(number); continue; }
			}
			if (duty.Order == Order.Escort && duty.Lead > 0 && Follows(duty.Lead, number)) { unfit.Add(number); continue; }
			if (where == Berth.Out) Tell(drone, its);
			else if (where == Berth.Leaving) waiting[number] = its;
			else if (duty.Order == Order.Recall) waiting.Remove(number);
			else if (where == Berth.Ready)
			{
				waiting[number] = its;
				if (TubeOf(number).CanFire) Fire(TubeOf(number));
			}
			else if (where is Berth.Rearming or Berth.Building or Berth.Waits) waiting[number] = its;
		}
		return unfit;
	}

	private static bool Guards(string kit) => kit != null && Arsenal.Guards(Model(kit));

	private static IEnumerable<WeaponInfo> Carries(string kit) => kit == null ? Enumerable.Empty<WeaponInfo>() : Cargo(kit).loadout.mounts.Where(m => m.WeaponMount != null).Select(m => m.WeaponMount.info);

	private void Tell(Drone drone, Duty duty)
	{
		waiting.Remove(drone.Number);
		if (duty.Order != Order.Recall && (Spent(drone) || drone.Craft.pilots[0].currentState is Returning { MayTurnBack: false }))
		{
			// It can't go now: first home, and out again with that once it is rearmed.
			waiting[drone.Number] = duty;
			drone.Home = true;
			return;
		}
		if (duty.Order == Order.Attack) duty.After = drone.Duty.Order == Order.Attack ? drone.Duty.After : drone.Duty.Order is Order.Free or Order.Recall ? null : drone.Duty;
		drone.Duty = duty;
		drone.Home = duty.Order == Order.Recall;
		drone.Fresh = true;
		drone.With = null;
		(drone.Empty, drone.Looks, drone.Quiet, drone.Lost) = (-1f, 0f, 0f, 0f);
	}

	/// <summary>Back aboard: what it was told goes on after rearming.</summary>
	private void Repeat(Drone drone)
	{
		if (waiting.ContainsKey(drone.Number) || !drone.Duty.GoesOn()) return; // (for one that escorts another drone that is seen when it is ready: the other may still be on its way in)
		var duty = drone.Duty.Order == Order.Attack && drone.Duty.Targets.Count == 0 ? drone.Duty.After : drone.Duty;
		duty.Repeats = true;
		waiting[drone.Number] = duty;
	}

	private void Fire(DroneTube tube)
	{
		var station = tube.Station;
		station.LaunchMount(ship, null, TubePatch.Name(station.Weapons.IndexOf(tube)));
		station.AccountAmmo();
	}

	internal bool WillLaunch(int number) => Guest ? told != null && number is >= 1 and <= Tubes && told[number].Goes : waiting.TryGetValue(number, out var duty) && (Again || !duty.Repeats) && Goes(duty);

	// ---- in the air

	private static bool Armed(Aircraft craft) => craft.weaponStations.Any(s => s.Ammo > 0);

	private static bool Low(Aircraft craft) => craft.GetFuelLevel() < craft.GetAircraftParameters().lowFuelThreshold;

	private static bool Spent(Drone drone) => !Armed(drone.Craft) || Low(drone.Craft);

	private static bool Lands(PilotBaseState state) => state is AIPilotLandingState or AIPilotShortLandingState;

	/// <summary>Whether it is to come home now; if not, its pilot is set to what it was told.</summary>
	private bool ComesHome(Drone drone, PilotBaseState state)
	{
		var (craft, now) = (drone.Craft, Time.timeSinceLevelLoad);
		if (Armed(craft)) drone.Empty = -1f;
		else if (drone.Empty < 0f) drone.Empty = now;
		if (drone.Home || (drone.Empty >= 0f && now > drone.Empty + RunsDry)) return true;
		if (drone.Duty.Order == Order.Free) return Lands(state);
		if (Low(craft)) return true;
		if (now < drone.Looks && !Lands(state)) return false;
		var since = drone.Looks > 0f ? now - drone.Looks + 1f : 0f;
		drone.Looks = now + 1f;

		if (drone.Duty.Order == Order.Attack)
		{
			drone.Duty.Forget();
			if (drone.Duty.Targets.Count == 0)
			{
				Say($"Drone {drone.Number}: targets destroyed{(drone.Duty.After == null ? ", coming home" : "")}");
				if (drone.Duty.After == null) return drone.Home = true;
				(drone.Duty, drone.Fresh) = (drone.Duty.After, true);
			}
		}

		if (drone.Duty.Order == Order.Escort && Leaves(drone)) return drone.Home = true;

		var pilot = craft.pilots[0];
		var combat = state as AIPilotCombatModes;
		var found = Prey.Choose(drone, craft.weaponStations);
		var alarmed = craft.GetMissileWarningSystem().knownMissiles.Count > 0; // it may dodge, whatever it was told
		if (drone.Duty.Order == Order.Attack && drone.Empty < 0f)
		{
			var gone = found.target == null || (!craft.NetworkHQ.IsTargetBeingTracked(found.target) && craft.NetworkHQ.TryGetKnownPosition(found.target, out var seen) && FastMath.InRange(seen, craft.GlobalPosition(), 6000f));
			drone.Lost = gone ? drone.Lost + since : 0f;
			if (drone.Lost > Patience)
			{
				if (found.target == null) drone.Duty.Targets.Clear();
				else drone.Duty.Targets.Remove(found.target);
				drone.Lost = 0f;
				Say($"Drone {drone.Number}: target not found");
				if (drone.Duty.Targets.Count > 0) return false;
				if (drone.Duty.After == null) return drone.Home = true;
				(drone.Duty, drone.Fresh, drone.Looks) = (drone.Duty.After, true, 0f);
				return false;
			}
		}
		if (found.target != null || alarmed)
		{
			drone.Quiet = 0f;
			if (combat == null || drone.Fresh) Fight(pilot);
		}
		else
		{
			// One that waits for what its missiles do goes on as it is.
			drone.Quiet = found.waitingForAlliedAttacks && combat != null ? 0f : drone.Quiet + since;
			if (state is not Circling && (combat == null || drone.Fresh || drone.Quiet > Dawdles)) pilot.SwitchState(new Circling(drone));
		}
		drone.Fresh = false;
		return false;
	}

	/// <summary>A combat pilot with a clear head, that looks for its target at once.</summary>
	private static void Fight(Pilot pilot)
	{
		var combat = new AIPilotCombatModes(pilot.aircraft);
		pilot.AICombatState = combat;
		pilot.SwitchState(combat);
		combat.AssessHQTargets();
	}
}
